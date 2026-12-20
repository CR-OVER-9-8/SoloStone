using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using EngineCard = SabberStoneCore.Model.Card;

public enum CraftDirection { Craft, Disenchant, Upgrade }
public enum CraftIneligibility { None, UnknownCard, NotCollectible, CoreCard, FreeCard, NotInCraftableSets, HeroOrNonCard, Premium, GrantOnly }
public sealed class CraftCardDelta
{
    public string CardId;
    public int Premium;
    public int CountDelta;
    public int CountBefore;
    public int AcquiredBefore;
    public int AcquiredAfter;
}
public sealed class CraftPlan
{
    public bool Ok;
    public string Error;
    public long DustDelta;
    // Set when a ranked craft token pays for this Normal craft (#74): DustDelta is then 0 and one token of it is spent.
    public LocalTokenRarity? TokenRarity;
    public List<CraftCardDelta> Cards = new List<CraftCardDelta>();
}
public sealed class CraftLedgerView
{
    public long Dust;
    public IReadOnlyDictionary<string, int> Counts;
    public IReadOnlyDictionary<string, int> Acquired;
    public bool PackRevealPending;
    // Craft tokens a Normal craft may spend; null spends none (an infinite-dust profile never spends them).
    public LocalCardTokens Tokens;
}
public static class LocalCrafting
{
    public const int CommonCraft = 40, RareCraft = 100, EpicCraft = 400, LegendaryCraft = 1600;
    private static readonly IReadOnlyDictionary<string, EngineCard> Definitions =
        Cards.All.ToDictionary(card => card.Id, StringComparer.Ordinal);
    private static readonly HashSet<string> CraftableIds = new HashSet<string>(
        // Fabled primaries and sideboard owners are ordinary legendaries here (owner 2026-10-30).
        LocalShop.StandardCollectionCards.Concat(LocalDecks.ClassicCards.Value).Concat(LocalDecks.WildCards.Value).Select(card => card.Id), StringComparer.Ordinal);

    private static readonly HashSet<string> GrantOnlyIds = new HashSet<string>(
        LocalWelcomeGift.HistoricalCardIds, StringComparer.Ordinal);

    // Every card the ledger crafts at Normal (and so may upgrade): native registers Normal and Golden collectible
    // entries for these, so unowned copies list as missing and CanUpgradeCardToGolden finds the Golden version.
    // Core, free/starter, grant-only and non-collectible (Fabled companion) cards stay out, exactly as TryGetPrice refuses
    // them. Fabled primaries and sideboard owners are in: ordinary legendaries since owner 2026-10-30.
    internal static IReadOnlyList<string> CraftableCardIds => craftableCardIds.Value;
    private static readonly Lazy<string[]> craftableCardIds = new Lazy<string[]>(() =>
        CraftableIds.Where(id => GetIneligibility(id) == CraftIneligibility.None).OrderBy(id => id, StringComparer.Ordinal).ToArray());

    public static CraftIneligibility GetIneligibility(string cardId)
    {
        if (string.IsNullOrEmpty(cardId)) return CraftIneligibility.UnknownCard;
        if (GrantOnlyIds.Contains(cardId)) return CraftIneligibility.GrantOnly;
        if (LocalCardCatalog.IsCore(cardId)) return CraftIneligibility.CoreCard;
        if (!Definitions.TryGetValue(cardId, out var card)) return CraftIneligibility.UnknownCard;
        if (card[GameTag.PREMIUM] != 0) return CraftIneligibility.Premium;
        if (!PricedType(card)) return CraftIneligibility.HeroOrNonCard;
        if (!card.Collectible) return CraftIneligibility.NotCollectible;
        if (card.Rarity == Rarity.FREE) return CraftIneligibility.FreeCard;
        // The starter list is historical (#87): no fresh save owns its Classic/Basic cards, and the admitted Wild pack cards
        // on it (CS2_181, EX1_091, EX1_402, EX1_556) are sold in Wild packs, so the ledger crafts and disenchants them too.
        if (LocalEconomy.StarterCollection.ContainsKey(cardId) && !LocalDecks.IsAdmittedWildCard(cardId)) return CraftIneligibility.FreeCard;
        if (LocalDecks.HiddenClassicCard(cardId) || !CraftableIds.Contains(cardId)) return CraftIneligibility.NotInCraftableSets;
        return CraftIneligibility.None;
    }

    // #490: collectible playable Hero cards (Deathwing, Worldbreaker CATA_190h; the admitted Frozen Throne hero cards
    // ICC_828 and so on) are ordinary craftable legendaries. Only base hero portraits and HERO_SKINS stay out.
    private static bool IsPlayableHeroCard(EngineCard card) =>
        card.Type == CardType.HERO && card.Set != CardSet.HERO_SKINS && !LocalCoreProgression.Heroes.Contains(card.Id);

    // The card types the ledger prices, at Normal and at every premium quality alike. Location is absent from the legacy engine enum.
    private static bool PricedType(EngineCard card) =>
        card.Type == CardType.MINION || card.Type == CardType.SPELL || card.Type == CardType.WEAPON
        || card.Type == (CardType)39 || IsPlayableHeroCard(card);

    public static bool TryGetPrice(string cardId, out int craftCost, out int disenchantValue)
    {
        craftCost = disenchantValue = 0;
        if (GetIneligibility(cardId) != CraftIneligibility.None) return false;
        switch (Definitions[cardId].Rarity)
        {
            case Rarity.COMMON: craftCost = CommonCraft; break;
            case Rarity.RARE: craftCost = RareCraft; break;
            case Rarity.EPIC: craftCost = EpicCraft; break;
            case Rarity.LEGENDARY: craftCost = LegendaryCraft; break;
            default: return false;
        }
        disenchantValue = craftCost / 2;
        return true;
    }

    // Ranked milestone craft tokens (#74, owner 2026-11-13): a Normal craft of a card whose rarity matches a held token
    // costs no dust and spends one token of that rarity, automatically. One token makes one copy: a Normal batch of more
    // than one copy is refused while such a token is held (the card view allows one copy per close, see NativeCrafting).
    // Premium crafts and upgrades never use tokens. The token-made copy disenchants like any other copy.
    public static bool TryGetTokenRarity(string cardId, out LocalTokenRarity rarity)
    {
        rarity = LocalTokenRarity.Common;
        if (!TryGetPrice(cardId, out _, out _)) return false;
        switch (Definitions[cardId].Rarity)
        {
            case Rarity.COMMON: rarity = LocalTokenRarity.Common; return true;
            case Rarity.RARE: rarity = LocalTokenRarity.Rare; return true;
            case Rarity.EPIC: rarity = LocalTokenRarity.Epic; return true;
            case Rarity.LEGENDARY: rarity = LocalTokenRarity.Legendary; return true;
            default: return false;
        }
    }

    public static int TokenCount(LocalCardTokens tokens, LocalTokenRarity rarity)
    {
        if (tokens == null) return 0;
        switch (rarity)
        {
            case LocalTokenRarity.Common: return tokens.Common;
            case LocalTokenRarity.Rare: return tokens.Rare;
            case LocalTokenRarity.Epic: return tokens.Epic;
            case LocalTokenRarity.Legendary: return tokens.Legendary;
            default: return 0;
        }
    }

    /// <summary>True when a Normal craft of this card would be paid by a held token.</summary>
    public static bool CraftsWithToken(LocalCardTokens tokens, string cardId) =>
        TryGetTokenRarity(cardId, out var rarity) && TokenCount(tokens, rarity) > 0;

    internal static void SpendToken(LocalCardTokens tokens, LocalTokenRarity rarity)
    {
        if (TokenCount(tokens, rarity) < 1) throw new InvalidOperationException("No craft token of this rarity is held.");
        switch (rarity)
        {
            case LocalTokenRarity.Common: tokens.Common--; break;
            case LocalTokenRarity.Rare: tokens.Rare--; break;
            case LocalTokenRarity.Epic: tokens.Epic--; break;
            case LocalTokenRarity.Legendary: tokens.Legendary--; break;
        }
    }

    // Placeholder #52: all premium qualities use half the retail Golden craft cost.
    private static readonly IReadOnlyDictionary<Rarity, int> PremiumDust = new Dictionary<Rarity, int> {
        [Rarity.COMMON] = 200, [Rarity.RARE] = 400, [Rarity.EPIC] = 800, [Rarity.LEGENDARY] = 1600
    };

    public static bool TryGetUpgradePrice(string cardId, out int cost)
    {
        cost = 0;
        if (!TryGetPrice(cardId, out int normal, out _) || !TryGetPrice(cardId, 1, out _, out _)
            || !LocalClassRewards.IsAvailable(cardId)) return false;
        switch (Definitions[cardId].Rarity)
        {
            case Rarity.COMMON: cost = 400 - normal; break;
            case Rarity.RARE: cost = 800 - normal; break;
            case Rarity.EPIC: cost = 1600 - normal; break;
            case Rarity.LEGENDARY: cost = 3200 - normal; break;
            default: return false;
        }
        return true;
    }

    public static CraftPlan PlanUpgrade(CraftLedgerView view, string cardId, int count, int goldenCount,
        int goldenAcquired, int expectedNormal, int expectedGolden)
    {
        if (!ValidView(view) || goldenCount < 0 || goldenAcquired < 0) return Refuse("Invalid crafting ledger.");
        if (view.PackRevealPending) return Refuse("Finish the pending pack reveal first.");
        if (!TryGetUpgradePrice(cardId, out int cost)) return Refuse("This card cannot be upgraded.");
        int normal = Owned(view.Counts, cardId), acquired = Owned(view.Acquired, cardId);
        if (normal < 0 || acquired < 0) return Refuse("Invalid card counts.");
        if (normal != expectedNormal || goldenCount != expectedGolden) return Refuse("Owned count changed.");
        if (count < 1 || normal < count) return Refuse("Not enough Normal copies to upgrade.");
        if ((long)goldenCount + count > Playset(cardId)) return Refuse("Golden upgrade limit reached.");
        long dustDelta = -(long)count * cost;
        if (view.Dust + dustDelta < 0) return Refuse("Not enough dust.");
        return new CraftPlan { Ok = true, DustDelta = dustDelta, Cards = new List<CraftCardDelta> {
            new CraftCardDelta { CardId = cardId, Premium = 0, CountDelta = -count, CountBefore = normal,
                AcquiredBefore = acquired, AcquiredAfter = acquired },
            new CraftCardDelta { CardId = cardId, Premium = 1, CountDelta = count, CountBefore = goldenCount,
                AcquiredBefore = goldenAcquired, AcquiredAfter = (int)Math.Min(2, (long)goldenAcquired + count) }
        } };
    }

    // The card view quotes the shown printing. A counterpart can pay that quote only at the same dust price.
    internal static IEnumerable<string> SalePrintings(string cardId, int premium)
    {
        if (!TryGetPrice(cardId, premium, out _, out int price)) yield break;
        yield return cardId;
        string counterpart = LocalDecks.ClassicCounterpart(cardId);
        if (TryGetPrice(counterpart, premium, out _, out int other) && other == price) yield return counterpart;
    }

    internal static List<CraftCardDelta> DebitCopies(IEnumerable<LocalCardCount> rows, IEnumerable<string> printings,
        int count, Func<LocalCardCount, int> available = null)
    {
        var changes = new List<CraftCardDelta>();
        foreach (string id in printings)
        {
            var row = rows.SingleOrDefault(card => card.Id == id);
            if (row == null) continue;
            int debit = Math.Min(count, available?.Invoke(row) ?? row.Count);
            if (debit == 0) continue;
            changes.Add(new CraftCardDelta { CardId = row.Id, Premium = row.Premium, CountDelta = -debit,
                CountBefore = row.Count, AcquiredBefore = row.Acquired, AcquiredAfter = row.Acquired });
            count -= debit;
            if (count == 0) return changes;
        }
        throw new InvalidOperationException("Not enough copies eligible for this crafting transaction.");
    }

    public static CraftPlan CommitUpgrade(LocalProfile profile, string cardId, int count, int expectedNormal, int expectedGolden)
    {
        if (profile == null || profile.OwnedCount(cardId, 1) != expectedGolden) return Refuse("Owned count changed.");
        try
        {
            return profile.CommitChange(next => {
                var plan = PlanUpgrade(new CraftLedgerView {
                    Dust = profile.InfiniteDust ? ProfileCatalog.UnlimitedDust : next.DustBalance,
                    PackRevealPending = next.PackRevealPending,
                    Counts = LocalProfile.OwnedCollection(next),
                    Acquired = next.Collection.ToDictionary(row => row.Id, row => row.Acquired)
                }, cardId, count, profile.OwnedCount(cardId, 1), 0, expectedNormal, expectedGolden);
                if (!plan.Ok) throw new InvalidOperationException(plan.Error);
                TryGetUpgradePrice(cardId, out int cost);
                var printings = LocalDecks.VisibleCollectionPrintings(cardId)
                    .Where(id => TryGetUpgradePrice(id, out int other) && cost == other);
                var debits = DebitCopies(next.Collection, printings, count);
                plan.Cards.Clear();
                foreach (var debit in debits)
                {
                    next.Collection.Single(row => row.Id == debit.CardId).Count += debit.CountDelta;
                    var upgraded = next.PremiumCollection.SingleOrDefault(row => row.Id == debit.CardId && row.Premium == 1);
                    if (upgraded == null)
                    {
                        upgraded = new LocalCardCount { Id = debit.CardId, Premium = 1 };
                        next.PremiumCollection.Add(upgraded);
                    }
                    var addition = new CraftCardDelta { CardId = debit.CardId, Premium = 1, CountDelta = -debit.CountDelta,
                        CountBefore = upgraded.Count, AcquiredBefore = upgraded.Acquired };
                    upgraded.Count = checked(upgraded.Count + addition.CountDelta);
                    upgraded.Acquired = addition.AcquiredAfter = Math.Min(Playset(debit.CardId), checked(upgraded.Acquired + addition.CountDelta));
                    plan.Cards.Add(debit);
                    plan.Cards.Add(addition);
                    LocalProfile.SeeOnAcquire(next, addition.CardId, 1, addition.CountDelta);
                }
                var decks = next.CustomDecks.AsEnumerable();
                if (next.CustomDeck != null && !next.CustomDecks.Contains(next.CustomDeck)) decks = decks.Append(next.CustomDeck);
                foreach (var deck in decks)
                    foreach (string id in LocalDecks.VisibleCollectionPrintings(cardId))
                        ReconcileUpgradeDeck(deck, id, expectedNormal - count, expectedGolden + count);
                if (!profile.InfiniteDust) next.DustBalance = checked(next.DustBalance + plan.DustDelta);
                next.CraftSequence = checked(next.CraftSequence + 1);
                next.LastCraft = new LocalCraftReceipt {
                    Sequence = next.CraftSequence, Op = LocalCraftOp.Upgrade, DustDelta = plan.DustDelta, Undoable = false,
                    Cards = plan.Cards.Select(delta => new LocalCraftCard {
                        CardId = delta.CardId, Premium = delta.Premium, CountDelta = delta.CountDelta,
                        AcquiredBefore = Math.Min(Playset(delta.CardId), delta.AcquiredBefore)
                    }).ToList()
                };
                LocalProfile.ReconcileCollectionAchievement(next);
                return plan;
            });
        }
        catch (Exception error) { return Refuse(error.Message); }
    }

    internal static int PremiumQuality(int premium) => premium == 2 ? 3 : premium == 3 ? 2 : premium;

    // Reserve valid explicit versions first; only unavailable slots fall back to the best free version.
    // Main deck and sideboards share the same per-card budget, as CollectionDeck does.
    // preferBest (fresh decks only): ignore the slots' current versions and hand out the best owned versions first.
    internal static List<string> AssignOwnedPremiums(LocalCustomDeck deck, Func<string, int, int> owned, bool preferBest = false)
    {
        var changes = new List<string>();
        var entries = deck.CardEntries.Concat(deck.Sideboards.SelectMany(board => board.CardEntries)).ToList();
        var companions = new HashSet<string>(entries.SelectMany(card => LocalDecks.FabledBundle(card.Id)), StringComparer.Ordinal);
        foreach (var group in entries.Where(card => !companions.Contains(card.Id)).GroupBy(card => card.Id, StringComparer.Ordinal)) {
            var free = Enumerable.Range(0, 4).ToDictionary(premium => premium, premium => owned(group.Key, premium));
            var missing = new List<LocalDeckCard>();
            foreach (var card in group) {
                if (!preferBest && free[card.Premium] > 0) free[card.Premium]--;
                else missing.Add(card);
            }
            foreach (var card in missing) {
                int replacement = free.Keys.Where(premium => free[premium] > 0)
                    .OrderByDescending(PremiumQuality).DefaultIfEmpty(-1).First();
                if (replacement < 0) continue; // Keep genuinely unowned slots; never remove cards or grant copies.
                free[replacement]--;
                if (replacement == card.Premium) continue;
                changes.Add(card.Id + ":" + card.Premium + "->" + replacement);
                card.Premium = replacement;
            }
        }
        foreach (string id in companions.OrderBy(id => id, StringComparer.Ordinal)) {
            var versions = new Queue<int>(entries.Where(card => LocalDecks.FabledBundle(card.Id).Contains(id)).Select(card => card.Premium));
            foreach (var card in entries.Where(card => card.Id == id)) {
                if (versions.Count == 0) break;
                int premium = versions.Dequeue();
                if (card.Premium == premium) continue;
                changes.Add(card.Id + ":" + card.Premium + "->" + premium); card.Premium = premium;
            }
        }
        return changes;
    }

    internal static int MissingDeckSlots(LocalCustomDeck deck, Func<string, int, int> owned, bool normalToo = true)
    {
        var entries = deck.CardEntries.Concat(deck.Sideboards.SelectMany(board => board.CardEntries)).ToList();
        var bundled = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var primary in entries.GroupBy(card => card.Id + ":" + card.Premium, StringComparer.Ordinal)) {
            var card = primary.First();
            int count = Math.Min(primary.Count(), owned(card.Id, card.Premium));
            foreach (string companion in LocalDecks.FabledBundle(card.Id)) {
                string key = companion + ":" + card.Premium;
                bundled[key] = (bundled.TryGetValue(key, out int before) ? before : 0) + count;
            }
        }
        return entries.GroupBy(card => card.Id + ":" + card.Premium, StringComparer.Ordinal).Sum(group => {
            var card = group.First();
            if (!normalToo && card.Premium == 0) return 0;
            return Math.Max(0, group.Count() - owned(card.Id, card.Premium)
                - (bundled.TryGetValue(group.Key, out int count) ? count : 0));
        });
    }

    internal static void ReconcileUpgradeDeck(LocalCustomDeck deck, string cardId, int lower, int owned, int premium = 1)
    {
        var allEntries = deck.CardEntries.Concat(deck.Sideboards.SelectMany(board => board.CardEntries)).ToList();
        var entries = allEntries.Where(card => card.Id == cardId).ToList();
        int convert = Math.Min(Math.Max(0, entries.Count(card => PremiumQuality(card.Premium) < PremiumQuality(premium)) - lower),
            Math.Max(0, owned - entries.Count(card => card.Premium == premium)));
        foreach (var card in entries.Where(card => PremiumQuality(card.Premium) < PremiumQuality(premium)).Take(convert)) {
            card.Premium = premium;
            foreach (string companionId in LocalDecks.FabledBundle(cardId)) {
                var companion = allEntries.FirstOrDefault(entry => entry.Id == companionId && PremiumQuality(entry.Premium) < PremiumQuality(premium));
                if (companion != null) companion.Premium = premium;
            }
        }
    }

    public static bool TryGetPrice(string cardId, int premium, out int craftCost, out int disenchantValue)
    {
        if (premium == 0) return TryGetPrice(cardId, out craftCost, out disenchantValue);
        craftCost = disenchantValue = 0;
        if (GetIneligibility(cardId) == CraftIneligibility.GrantOnly) return false;
        // Premium copies are rewards (including Core cards), so the Normal craftable-set filter does not apply. The card types
        // are the Normal ones (PricedType): a playable Hero card upgrades to Golden and its Golden copy disenchants.
        return premium >= 1 && premium <= 3 && !string.IsNullOrEmpty(cardId) && Definitions.TryGetValue(cardId, out var card)
            && card[GameTag.PREMIUM] == 0 && card.Collectible && PricedType(card)
            && PremiumDust.TryGetValue(card.Rarity, out disenchantValue);
    }

    // The Normal ledger remains unchanged; premium sales share its planner and atomic profile commit.
    public static CraftPlan CommitPremiumBatch(LocalProfile profile, string cardId, int premium,
        CraftDirection direction, int count, int expectedOwnedCount)
    {
        if (profile == null || premium < 1 || premium > 3 || profile.OwnedCount(cardId, premium) != expectedOwnedCount)
            return Refuse("Invalid premium ownership.");
        if (direction == CraftDirection.Disenchant && count > profile.DisenchantablePremiumCount(cardId, premium))
            return Refuse("Premium cards earned through progression cannot be disenchanted.");
        try
        {
            return profile.CommitChange(next => {
                var rows = next.PremiumCollection.Where(card => card.Premium == premium).ToArray();
                var plan = PlanBatch(new CraftLedgerView {
                    Dust = profile.InfiniteDust ? ProfileCatalog.UnlimitedDust : next.DustBalance,
                    PackRevealPending = next.PackRevealPending,
                    Counts = new Dictionary<string, int> { [cardId] = expectedOwnedCount },
                    Acquired = new Dictionary<string, int>()
                }, cardId, direction, count, expectedOwnedCount, premium);
                if (!plan.Ok) throw new InvalidOperationException(plan.Error);
                plan.Cards = DebitCopies(rows, SalePrintings(cardId, premium), count,
                    row => LocalProfile.DisenchantablePremiumCount(next, row.Id, premium));
                foreach (var debit in plan.Cards) rows.Single(row => row.Id == debit.CardId).Count += debit.CountDelta;
                if (!profile.InfiniteDust || plan.DustDelta > 0)
                    next.DustBalance = checked(next.DustBalance + plan.DustDelta);
                next.CraftSequence = checked(next.CraftSequence + 1);
                next.LastCraft = new LocalCraftReceipt {
                    Sequence = next.CraftSequence, Op = LocalCraftOp.Disenchant, DustDelta = plan.DustDelta,
                    Cards = plan.Cards.Select(debit => new LocalCraftCard { CardId = debit.CardId, Premium = premium,
                        CountDelta = debit.CountDelta, AcquiredBefore = Math.Min(Playset(debit.CardId), debit.AcquiredBefore) }).ToList()
                };
                return plan;
            });
        }
        catch (Exception error) { return Refuse(error.Message); }
    }

    public static int Playset(string cardId) => cardId != null && Definitions.TryGetValue(cardId, out var card)
        && card.Rarity == Rarity.LEGENDARY ? 1 : 2;

    private static CraftPlan Refuse(string error) => new CraftPlan { Error = error };
    private static int Owned(IReadOnlyDictionary<string, int> counts, string cardId) =>
        counts.TryGetValue(cardId, out int count) ? count : 0;
    private static bool ValidView(CraftLedgerView view) => view != null && view.Dust >= 0
        && view.Counts != null && view.Acquired != null;

    public static CraftPlan PlanBatch(CraftLedgerView view, string cardId, CraftDirection direction, int count, int expectedOwnedCount, int premium = 0)
    {
        if (premium != 0 && direction != CraftDirection.Disenchant) return Refuse("Premium crafting is disabled.");
        if (!ValidView(view)) return Refuse("Invalid crafting ledger.");
        if (view.PackRevealPending) return Refuse("Finish the pending pack reveal first.");
        if (!TryGetPrice(cardId, premium, out int craftCost, out int disenchantValue)) return Refuse("Card is not craftable: " + GetIneligibility(cardId));
        if (count < 1) return Refuse("Count must be positive.");
        if (direction != CraftDirection.Craft && direction != CraftDirection.Disenchant) return Refuse("Invalid crafting direction.");
        int before = Owned(view.Counts, cardId), acquired = Owned(view.Acquired, cardId);
        if (before < 0 || acquired < 0) return Refuse("Invalid card counts.");
        if (before != expectedOwnedCount) return Refuse("Owned count changed.");
        try
        {
            int delta = direction == CraftDirection.Craft ? count : -count;
            int after = checked(before + delta);
            if (after < 0) return Refuse("Not enough owned copies.");
            if (direction == CraftDirection.Craft && after > Playset(cardId)) return Refuse("Craft limit reached.");
            var tokens = view.Tokens;
            if (tokens != null && (tokens.Common < 0 || tokens.Rare < 0 || tokens.Epic < 0 || tokens.Legendary < 0))
                return Refuse("Invalid craft tokens.");
            bool token = direction == CraftDirection.Craft && premium == 0 && CraftsWithToken(tokens, cardId);
            if (token && count != 1) return Refuse("A craft token makes one copy. Craft one, close the card, then craft the next.");
            long dustDelta = token ? 0 : direction == CraftDirection.Craft ? checked(-(long)count * craftCost)
                : checked((long)count * disenchantValue);
            if (checked(view.Dust + dustDelta) < 0) return Refuse("Not enough dust.");
            LocalTokenRarity? rarity = null;
            if (token && TryGetTokenRarity(cardId, out var held)) rarity = held;
            return new CraftPlan { Ok = true, DustDelta = dustDelta, TokenRarity = rarity, Cards = new List<CraftCardDelta> {
                new CraftCardDelta { CardId = cardId, Premium = premium, CountDelta = delta, CountBefore = before,
                    AcquiredBefore = acquired, AcquiredAfter = direction == CraftDirection.Craft
                        ? checked((int)Math.Min(Playset(cardId), checked((long)acquired + count))) : acquired }
            } };
        }
        catch (OverflowException) { return Refuse("Crafting arithmetic overflow."); }
    }

    /// <summary>Normal copies beyond the playset: what PlanMassDisenchant removes for one card (premium never counts).</summary>
    public static int MassExtras(IReadOnlyDictionary<string, int> normalCounts, string cardId) =>
        Math.Max(0, (normalCounts != null && cardId != null && normalCounts.TryGetValue(cardId, out int count) ? count : 0) - Playset(cardId));

    public static CraftPlan PlanMassDisenchant(CraftLedgerView view)
    {
        if (!ValidView(view)) return Refuse("Invalid crafting ledger.");
        if (view.PackRevealPending) return Refuse("Finish the pending pack reveal first.");
        var plan = new CraftPlan();
        try
        {
            foreach (var entry in view.Counts.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (!TryGetPrice(entry.Key, out _, out int value)) continue;
                int acquired = Owned(view.Acquired, entry.Key);
                if (entry.Value < 0 || acquired < 0) return Refuse("Invalid card counts.");
                int extras = checked(entry.Value - Playset(entry.Key));
                if (extras <= 0) continue;
                plan.DustDelta = checked(plan.DustDelta + (long)extras * value);
                plan.Cards.Add(new CraftCardDelta { CardId = entry.Key, CountDelta = -extras,
                    CountBefore = entry.Value, AcquiredBefore = acquired, AcquiredAfter = acquired });
            }
            if (plan.Cards.Count == 0) return Refuse("No extra copies to disenchant.");
            _ = checked(view.Dust + plan.DustDelta);
            plan.Ok = true;
            return plan;
        }
        catch (OverflowException) { return Refuse("Crafting arithmetic overflow."); }
    }
}
