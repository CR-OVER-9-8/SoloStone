using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using System.Xml.Serialization;

// #602 random bonus post-game rewards: deterministic roll, same-commit grant, receipt persistence, eligibility gates,
// pool fallback and the presentation items.
internal static class BonusRewardChecks
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private static void Reject(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException error) when (error.Message == message) { return; }
        throw new Exception("Expected rejection: " + message);
    }

    // GrantBonusDrop's weighted category of a roll seed: 0 card, 1 card back, 2 hero skin.
    private static int Category(int rollSeed)
    {
        int roll = LocalEconomy.BonusCategory(rollSeed);
        return roll < LocalEconomy.BonusCardWeight ? 0
            : roll < LocalEconomy.BonusCardWeight + LocalEconomy.BonusCardBackWeight ? 1 : 2;
    }

    private static bool Drops(int rollSeed) => LocalEconomy.BonusDrop(rollSeed);

    // Begins unstarted matches until one rolls the wanted category (0/1/2), cancelling the rest; the pending record is
    // left in place for the caller to settle or cancel.
    private static LocalMatchRecord FindDrop(LocalProfile profile, int wanted, int limit = 30000)
    {
        for (int seed = 0; seed < limit; seed++)
        {
            var pending = profile.BeginLaunch("mage", "priest", seed, _ => { });
            int rollSeed = LocalEconomy.RewardRollSeed(pending.Id, seed);
            if (wanted == -1 ? !Drops(rollSeed) : Drops(rollSeed) && Category(rollSeed) == wanted) return pending;
            profile.CancelUnstarted(pending.Id);
        }
        throw new Exception("No bonus-drop seed found for category " + wanted);
    }

    private static LocalMatchRecord FindAnyDrop(LocalProfile profile)
    {
        for (int seed = 0; seed < 30000; seed++)
        {
            var pending = profile.BeginLaunch("mage", "priest", seed, _ => { });
            if (Drops(LocalEconomy.RewardRollSeed(pending.Id, seed))) return pending;
            profile.CancelUnstarted(pending.Id);
        }
        throw new Exception("No bonus-drop seed found.");
    }

    private static string CatalogJson()
    {
        using var stream = typeof(LocalShop).Assembly.GetManifestResourceStream("SoloStone.Shop.catalog-v1.json");
        return new StreamReader(stream!).ReadToEnd();
    }

    private static LocalShop LoadShop(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return LocalShop.Load(stream, () => LocalShop.Default.Library);
    }

    // The shipped catalogue without the named cosmetic kinds (or with every hero skin marked not natively admitted).
    private static string CatalogWithout(string kind, bool skinsVerifyOnly = false, string secondKind = null)
    {
        var node = JsonNode.Parse(CatalogJson())!.AsObject();
        var entries = node["Products"]!.AsArray();
        foreach (var product in entries.Where(p => (string)p!["Kind"] == kind || (secondKind != null && (string)p!["Kind"] == secondKind)).ToList())
        {
            if (skinsVerifyOnly && (string)product!["Kind"] == kind) { product!["verify"] = true; continue; }
            entries.Remove(product!);
        }
        return node.ToJsonString();
    }

    // The shipped catalogue with exactly one purchasable card back.
    private static string CatalogSingleBack()
    {
        var node = JsonNode.Parse(CatalogJson())!.AsObject();
        var entries = node["Products"]!.AsArray();
        var backs = entries.Where(p => (string)p!["Kind"] == "CardBack").ToList();
        foreach (var back in backs.Skip(1)) entries.Remove(back!);
        return node.ToJsonString();
    }

    // Every hero skin marked not natively admitted except one earn-only portrait, and no card backs: both shop pools
    // must come up empty (earn-only is filtered from the catalogue, verify-only is not purchasable).
    private static string CatalogEarnOnlySkinOnly()
    {
        var node = JsonNode.Parse(CatalogJson())!.AsObject();
        var entries = node["Products"]!.AsArray();
        var portrait = LocalClassRewards.Portraits.First();
        foreach (var product in entries.Where(p => (string)p!["Kind"] == "CardBack").ToList()) entries.Remove(product!);
        foreach (var product in entries.Where(p => (string)p!["Kind"] == "HeroSkin").ToList())
        {
            product!["verify"] = true;
            if ((string)product["HeroSkin"]! == portrait.Honored) entries.Remove(product);
        }
        entries.Add(JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?> {
            ["Id"] = "heroskin-" + portrait.Honored, ["Kind"] = "HeroSkin", ["Price"] = 500,
            ["MinQuantity"] = 1, ["MaxQuantity"] = 1, ["Class"] = portrait.Hero, ["HeroSkin"] = portrait.Honored,
            ["Description"] = "Honored portrait", ["verify"] = false, ["NativeId"] = 0
        }, new System.Text.Json.JsonSerializerOptions { IncludeFields = true })));
        return node.ToJsonString();
    }

    internal static void Run(string root)
    {
        ShippedCatalogInvariants();
        string path = Path.Combine(root, "bonus-drops.xml");
        using (var profile = new LocalProfile(path))
        {
            // Deterministic picks: the granted item is exactly the pool entry the roll seed selects.
            var pending = FindDrop(profile, 1);
            int[] backPool = LocalShop.Default.Products.Where(p => p.Kind == "CardBack" && !p.verify
                && !profile.OwnedCardBacks.Contains(p.CardBack.Value)).Select(p => p.CardBack.Value).OrderBy(id => id).ToArray();
            int expectedBack = backPool[LocalEconomy.BonusPick(LocalEconomy.RewardRollSeed(pending.Id, pending.Seed),
                LocalEconomy.BonusCardBackPolicy, backPool.Length)];
            var receipt = profile.Settle(pending.Id, "Won", 12, false);
            Check(receipt.BonusCardBackId == expectedBack && receipt.BonusCardId == null && receipt.BonusHeroSkinId == null
                && profile.OwnsCardBack(expectedBack), "card back drop grants the deterministic pick");
            Check(LocalRewardPresentation.Summary(receipt, profile).Items.Any(item =>
                    item.Kind == LocalRewardKind.CardBack && item.CardBackId == expectedBack)
                && LocalRewardPresentation.Summary(receipt, profile).Body.Contains("Bonus drop: Card back:"),
                "card back drop is a summary item with body text");

            // The granted item persists across save/reload and a settled replay never grants twice.
            byte[] saved = File.ReadAllBytes(path);
            int backs = profile.OwnedCardBacks.Count;
            Check(profile.Settle(pending.Id, "Won", 12, false).BonusCardBackId == expectedBack
                && profile.OwnedCardBacks.Count == backs, "settled replay returns the receipt without re-granting");
            string reloadPath = path + ".reload";
            File.Copy(path, reloadPath, true);
            using (var reopened = new LocalProfile(reloadPath))
            {
                var record = reopened.History.Single(row => row.Id == pending.Id);
                Check(record.BonusCardBackId == expectedBack && reopened.OwnsCardBack(expectedBack)
                    && reopened.PendingRewardPresentation.Id == pending.Id, "bonus drop survives restart");
                Check(reopened.Settle(pending.Id, "Won", 12, false).BonusCardBackId == expectedBack
                    && reopened.OwnedCardBacks.Count == backs, "restarted replay still never re-grants");
                Check(!File.ReadAllText(reloadPath).Contains("BonusCardId>") && !File.ReadAllText(reloadPath).Contains("BonusHeroSkinId>"),
                    "other bonus fields stay absent from the receipt XML");
            }
            Check(File.ReadAllBytes(path).Take(saved.Length).SequenceEqual(saved.Take(saved.Length)), "reload kept the save");
            Check(File.ReadAllText(path).Contains("BonusCardBackId"), "dropped back is written to the receipt XML");
            NativeRewardBoundary.Reveal(profile, receipt);

            // Stabilize Core class unlocks before the card drop so the settlement pool matches eligibleBefore exactly.
            profile.CommitChange(next => {
                foreach (string hero in LocalCoreProgression.Heroes)
                {
                    var row = next.ClassXp.SingleOrDefault(x => x.Hero == hero);
                    if (row == null) next.ClassXp.Add(row = new LocalClassXp { Hero = hero });
                    row.Xp = Math.Max(row.Xp, 100000);
                }
                return 0;
            });
            pending = FindDrop(profile, 0);
            var owned = profile.StoredCollection;
            string[] eligibleBefore = IncompletePlaysets(profile);
            string expectedCard = eligibleBefore[LocalEconomy.BonusPick(LocalEconomy.RewardRollSeed(pending.Id, pending.Seed),
                LocalEconomy.BonusCardPolicy, eligibleBefore.Length)];
            var cardReceipt = profile.Settle(pending.Id, "Won", 12, false);
            Check(cardReceipt.BonusCardId == expectedCard && cardReceipt.BonusCardBackId == 0 && cardReceipt.BonusHeroSkinId == null,
                "card drop matches deterministic BonusPick over incomplete playable sets");
            int before = owned.GetValueOrDefault(expectedCard);
            Check(profile.StoredOwnedCount(expectedCard, 0) == before + 1, "card drop grants one Normal copy");
            Check(LocalRewardPresentation.Summary(cardReceipt, profile).Items.Any(item =>
                    item.Kind == LocalRewardKind.Card && item.CardId == expectedCard)
                && LocalRewardPresentation.Summary(cardReceipt, profile).Body.Contains("Bonus drop: Card:"),
                "card drop is a summary item with body text");
            Check(!LocalCoreProgression.ById.ContainsKey(expectedCard), "bonus card falls outside the Core refresh");
            var nativeNormal = profile.Collection.ToDictionary(pair => pair.Key, pair => pair.Value);
            nativeNormal[expectedCard] = before;
            int refreshCalls = 0;
            NativeRewardBoundary.Reveal(profile, cardReceipt, bonusCardId => {
                refreshCalls++;
                Check(profile.PendingRewardPresentation == null && bonusCardId == expectedCard, "refresh receives the saved card after ack");
                var grants = NativeUIProjection.MatchGrantCounts(profile.Collection, id => nativeNormal.GetValueOrDefault(id), bonusCardId);
                var deltas = NativeUIProjection.PackGrantDeltas(profile, grants, (id, premium) => nativeNormal.GetValueOrDefault(id));
                Check(deltas.Length == 1 && deltas[0].Id == expectedCard && deltas[0].Premium == 0 && deltas[0].Count == 1,
                    "ack projects the missing normal bonus copy");
                nativeNormal[expectedCard] += deltas[0].Count;
                Check(NativeUIProjection.MatchGrantCounts(profile.Collection, id => nativeNormal.GetValueOrDefault(id), bonusCardId).Count == 0,
                    "a refresh after projection adds no duplicate copy");
            });
            Check(refreshCalls == 1 && nativeNormal[expectedCard] == profile.Collection[expectedCard],
                "refresh callback ran once and projected native count matches saved count");

            // Hero skin drop: grant equips the favourite like a purchase, and the skin persists.
            pending = FindDrop(profile, 2);
            var skins = LocalShop.Default.Products.Where(p => p.Kind == "HeroSkin" && !p.verify
                && !profile.OwnedHeroSkins.Contains(p.HeroSkin)).Select(p => p.HeroSkin)
                .OrderBy(id => id, StringComparer.Ordinal).ToArray();
            string expectedSkin = skins[LocalEconomy.BonusPick(LocalEconomy.RewardRollSeed(pending.Id, pending.Seed),
                LocalEconomy.BonusHeroSkinPolicy, skins.Length)];
            var skinReceipt = profile.Settle(pending.Id, "Won", 12, false);
            Check(skinReceipt.BonusHeroSkinId == expectedSkin && profile.OwnsHeroSkin(expectedSkin)
                && profile.FavoriteHeroSkins.TryGetValue(LocalShop.Default.HeroSkinClass(expectedSkin), out var favorite)
                && favorite == expectedSkin, "hero skin drop grants and equips");
            Check(LocalRewardPresentation.Summary(skinReceipt, profile).Items.Any(item =>
                    item.Kind == LocalRewardKind.HeroSkin && item.CardId == expectedSkin)
                && LocalRewardPresentation.Summary(skinReceipt, profile).Body.Contains("Bonus drop: Hero skin:"),
                "hero skin drop is a summary item with body text");
            NativeRewardBoundary.Reveal(profile, skinReceipt);

            // Eligibility gates: a roll that would drop pays nothing on a conceded, lost, short or interrupted match.
            var gated = FindAnyDrop(profile);
            int rollSeed = LocalEconomy.RewardRollSeed(gated.Id, gated.Seed);
            Check(Drops(rollSeed), "scan found a dropping roll");
            var conceded = profile.Settle(gated.Id, "Lost", 12, true);
            Check(conceded.BonusCardId == null && conceded.BonusCardBackId == 0 && conceded.BonusHeroSkinId == null,
                "conceded loss never drops");
            profile.AcknowledgeRewardPresentation(gated.Id);
            var lost = profile.Settle(FindAnyDrop(profile).Id, "Lost", 12, false);
            Check(lost.BonusCardId == null && lost.BonusCardBackId == 0 && lost.BonusHeroSkinId == null, "loss never drops");
            profile.AcknowledgeRewardPresentation(lost.Id);
            var shortWin = profile.Settle(FindAnyDrop(profile).Id, "Won", 3, false);
            Check(shortWin.BonusCardId == null && shortWin.BonusCardBackId == 0 && shortWin.BonusHeroSkinId == null,
                "short win never drops");
            profile.AcknowledgeRewardPresentation(shortWin.Id);
            var interrupted = FindAnyDrop(profile);
            profile.MarkStarted(interrupted.Id);
            profile.RecoverInterrupted();
            var abandoned = Read(path).Matches.Single(row => row.Id == interrupted.Id);
            Check(abandoned.Result == "Abandoned" && abandoned.BonusCardId == null
                && abandoned.BonusCardBackId == 0 && abandoned.BonusHeroSkinId == null, "persisted abandonment never drops");

            var nonDrop = profile.Settle(FindDrop(profile, -1).Id, "Won", 12, false);
            Check(nonDrop.BonusCardId == null && nonDrop.BonusCardBackId == 0 && nonDrop.BonusHeroSkinId == null,
                "failed deterministic drop roll grants nothing");
            string plain = XmlOf(nonDrop);
            Check(!plain.Contains("BonusCardId") && !plain.Contains("BonusCardBackId") && !plain.Contains("BonusHeroSkinId"),
                "no-drop receipts write no bonus XML");

            foreach (int previous in new[] { 22, 23 })
            {
                string migrationPath = path + ".v" + previous;
                var legacy = Read(path);
                legacy.Version = previous;
                legacy.Collection.Single(row => row.Id == expectedCard).Count = 0;
                Write(migrationPath, legacy);
                byte[] original = File.ReadAllBytes(migrationPath);
                using (var migrated = new LocalProfile(migrationPath))
                {
                    Check(Read(migrationPath).Version == LocalProfile.SaveVersion && File.ReadAllBytes(migrationPath + $".v{previous}.bak").SequenceEqual(original),
                        $"V{previous} upgrades to the current schema with a byte-exact backup");
                    Check(migrated.PendingRewardPresentation.Id == nonDrop.Id
                        && migrated.History.Single(row => row.Id == cardReceipt.Id).BonusCardId == expectedCard
                        && migrated.StoredOwnedCount(expectedCard, 0) == 0 && migrated.Acquired[expectedCard] > 0
                        && migrated.OwnedCardBacks.Contains(expectedBack) && migrated.OwnsHeroSkin(expectedSkin),
                        "migration preserves bonus ownership, legacy receipts and pending presentation");
                }
            }

            string forgedPath = path + ".forged";
            void RejectEdit(string matchId, Action<LocalProfileData, LocalMatchRecord> edit, string message)
            {
                var data = Read(path);
                edit(data, data.Matches.Single(row => row.Id == matchId));
                Write(forgedPath, data);
                Reject(() => { using var forged = new LocalProfile(forgedPath); }, message);
            }

            const string invalidDrop = "Invalid bonus drop receipt.";
            const string invalidBack = "Invalid bonus card back provenance.";
            const string invalidSkin = "Invalid bonus hero skin provenance.";
            RejectEdit(shortWin.Id, (_, row) => row.BonusCardBackId = expectedBack, invalidDrop);
            RejectEdit(nonDrop.Id, (_, row) => row.BonusCardId = expectedCard, invalidDrop);
            RejectEdit(cardReceipt.Id, (_, row) => row.BonusHeroSkinId = expectedSkin, invalidDrop);

            const string unknownId = "UNKNOWN_BONUS_CARD";
            RejectEdit(cardReceipt.Id, (_, row) => row.BonusCardId = unknownId, invalidDrop);
            Check(LocalRewardPresentation.BonusText(new LocalMatchRecord { BonusCardId = unknownId }) == "Card: " + unknownId,
                "presentation tolerates missing card definitions");
            RejectEdit(cardReceipt.Id, (data, row) => {
                var entry = data.Collection.Single(card => card.Id == row.BonusCardId);
                entry.Count = entry.Acquired = 0;
            }, "Bonus card was never acquired.");

            RejectEdit(cardReceipt.Id, (_, row) => { row.BonusCardId = null; row.BonusCardBackId = expectedBack; }, invalidBack);
            RejectEdit(cardReceipt.Id, (_, row) => { row.BonusCardId = null; row.BonusHeroSkinId = expectedSkin; }, invalidSkin);
            int unowned = backPool.First(id => !profile.OwnedCardBacks.Contains(id));
            RejectEdit(cardReceipt.Id, (_, row) => { row.BonusCardId = null; row.BonusCardBackId = unowned; },
                "Ownership differs from purchase receipts.");
            foreach (int id in new[] { int.MaxValue, 119, LocalShop.LadderExclusiveCardBacks["Legend"],
                AchievementExclusiveCosmetics.All.First(item => item.CardBackId > 0).CardBackId })
                RejectEdit(cardReceipt.Id, (data, row) => {
                    row.BonusCardId = null; row.BonusCardBackId = id; data.OwnedCardBacks.Add(id);
                }, invalidBack);
            foreach (string id in new[] { "UNKNOWN_SKIN", LocalClassRewards.Portraits.First().Honored,
                AchievementExclusiveCosmetics.All.First(item => item.HeroSkinId != null).HeroSkinId,
                LocalShop.Default.Products.First(item => item.Kind == "HeroSkin" && item.verify).HeroSkin })
                RejectEdit(cardReceipt.Id, (data, row) => {
                    row.BonusCardId = null; row.BonusHeroSkinId = id; data.OwnedHeroSkins.Add(id);
                }, invalidSkin);

            NativeRewardBoundary.FailedReveal(profile, nonDrop);
            var bought = LocalShop.Default.Products.First(p => p.CardBack == unowned);
            profile.CommitChange(next => { next.GoldBalance = 100000; return true; });
            profile.Purchase(bought.Id, 1, profile.PurchasePrice(bought.Id), "bonus-purchased-back");
            RejectEdit(cardReceipt.Id, (_, row) => { row.BonusCardId = null; row.BonusCardBackId = unowned; }, invalidBack);
        }

        // Arena never rolls a bonus: find a dropping unstarted arena match and settle it as a win.
        string arenaPath = Path.Combine(root, "bonus-arena.xml");
        using (var profile = new LocalProfile(arenaPath))
        {
            profile.CommitChange(next => { next.GoldBalance = 100000; return true; });
            var service = new ArenaService(profile, () => true);
            ServiceOk(service.Begin("bonus"));
            ServiceOk(service.Choose(0, 0));
            for (int slot = 1, maxSlot = service.View().MaxSlot; slot <= maxSlot; slot++) ServiceOk(service.Choose(slot, 0));
            string key = ArenaRules.DeckKey(profile.ArenaRun.RunId);
            LocalMatchRecord pending = null;
            for (int seed = 0; seed < 30000 && pending == null; seed++)
            {
                var started = profile.BeginLaunch(key, "priest-deck", seed, "priest-npc", "priest-deck", 1300, null, ArenaRules.Mode, _ => { });
                if (Drops(LocalEconomy.RewardRollSeed(started.Id, seed))) pending = started;
                else profile.CancelUnstarted(started.Id);
            }
            var done = profile.Settle(pending!.Id, "Won", 9, false, null, 1300);
            Check(done.BonusCardId == null && done.BonusCardBackId == 0 && done.BonusHeroSkinId == null
                && done.Gold == 0 && done.DustReward == 0, "arena win never rolls a bonus drop");
        }

        // Pool fallback with overridden shops: an exhausted category falls to the next one that still has items.
        var shipped = LocalShop.Default;
        try
        {
            LocalShop.TestOverride = LoadShop(CatalogSingleBack());
            string onlyPath = Path.Combine(root, "bonus-fallback-back.xml");
            using (var profile = new LocalProfile(onlyPath))
            {
                var only = LocalShop.Default.Products.Single(p => p.Kind == "CardBack" && !p.verify);
                profile.CommitChange(next => { next.GoldBalance = 100000; return true; });
                profile.Purchase(only.Id, 1, profile.PurchasePrice(only.Id), "bonus-fallback-back");
                var pending = FindDrop(profile, 1);
                var skins = LocalShop.Default.Products.Where(p => p.Kind == "HeroSkin" && !p.verify
                    && !profile.OwnedHeroSkins.Contains(p.HeroSkin)).Select(p => p.HeroSkin)
                    .OrderBy(id => id, StringComparer.Ordinal).ToArray();
                string expectedSkin = skins[LocalEconomy.BonusPick(LocalEconomy.RewardRollSeed(pending.Id, pending.Seed),
                    LocalEconomy.BonusHeroSkinPolicy, skins.Length)];
                var receipt = profile.Settle(pending.Id, "Won", 12, false);
                Check(receipt.BonusCardBackId == 0 && receipt.BonusHeroSkinId == expectedSkin && profile.OwnsHeroSkin(expectedSkin),
                    "an exhausted card back pool falls back to hero skins");
            }

            // Back and skin pools empty: a back-category roll wraps around to the card pool.
            LocalShop.TestOverride = LoadShop(CatalogEarnOnlySkinOnly());
            string wrapPath = Path.Combine(root, "bonus-fallback-card.xml");
            using (var profile = new LocalProfile(wrapPath))
            {
                profile.CommitChange(next => {
                    foreach (string hero in LocalCoreProgression.Heroes)
                    {
                        var row = next.ClassXp.SingleOrDefault(x => x.Hero == hero);
                        if (row == null) next.ClassXp.Add(row = new LocalClassXp { Hero = hero });
                        row.Xp = Math.Max(row.Xp, 100000);
                    }
                    return 0;
                });
                var pending = FindDrop(profile, 1);
                string[] eligibleBefore = IncompletePlaysets(profile);
                string expectedCard = eligibleBefore[LocalEconomy.BonusPick(LocalEconomy.RewardRollSeed(pending.Id, pending.Seed),
                    LocalEconomy.BonusCardPolicy, eligibleBefore.Length)];
                var receipt = profile.Settle(pending.Id, "Won", 12, false);
                Check(receipt.BonusCardBackId == 0 && receipt.BonusHeroSkinId == null && receipt.BonusCardId == expectedCard,
                    "empty back and skin pools fall back to deterministic BonusPick over collectible cards");
            }

            // A complete playable collection can span qualities and equivalent prints.
            LocalShop.TestOverride = LoadShop(CatalogWithout("CardBack", false, "HeroSkin"));
            using (var profile = new LocalProfile(Path.Combine(root, "bonus-full-collection.xml")))
            {
                var pool = LocalCardCatalog.PackPool(LocalCardCatalog.BonusPoolVersion);
                var core = LocalCoreProgression.Unlocks.First(unlock => unlock.Id != unlock.CopyGroup
                    && LocalCoreProgression.IsAvailable(unlock.Id) && pool.Any(card => card.Id == unlock.CopyGroup));
                var legendary = pool.First(card => LocalEconomy.PlayableCap(card) == 1 && card.Id != core.CopyGroup);
                var mixed = pool.First(card => LocalEconomy.PlayableCap(card) == 2 && card.Id != core.CopyGroup);
                profile.CommitChange(next => {
                    foreach (var card in pool)
                    {
                        int normal = card.Id == core.CopyGroup || card.Id == legendary.Id ? 0
                            : card.Id == mixed.Id ? 1 : LocalEconomy.PlayableCap(card);
                        var entry = next.Collection.SingleOrDefault(row => row.Id == card.Id);
                        if (entry == null) next.Collection.Add(entry = new LocalCardCount { Id = card.Id });
                        entry.Count = normal;
                        entry.Acquired = Math.Max(entry.Acquired, normal);
                    }
                    var coreEntry = next.CoreGrants.SingleOrDefault(row => row.Id == core.Id);
                    if (coreEntry == null) next.CoreGrants.Add(coreEntry = new LocalCardCount { Id = core.Id });
                    coreEntry.Count = core.Copies;
                    LocalProfile.AddPremium(next, legendary.Id, 1, 1);
                    LocalProfile.AddPremium(next, mixed.Id, 1, 1);
                    return true;
                });
                var receipt = profile.Settle(FindDrop(profile, 0).Id, "Won", 12, false);
                Check(receipt.BonusCardId == null && receipt.BonusCardBackId == 0 && receipt.BonusHeroSkinId == null
                    && receipt.Gold > 0, "Core equivalents and mixed-quality playsets exhaust the card pool");
                Check(LocalRewardPresentation.Summary(receipt, profile).Items.All(item =>
                    item.Kind is LocalRewardKind.Gold or LocalRewardKind.Dust), "a no-drop summary has no bonus item");
            }

            LocalShop.TestOverride = shipped;
            using (var sandbox = new LocalProfile(Path.Combine(root, "bonus-sandbox.xml"), new ProfileOptions { AllCosmetics = true }))
            {
                foreach (int category in new[] { 1, 2 })
                {
                    var receipt = sandbox.Settle(FindDrop(sandbox, category).Id, "Won", 12, false);
                    Check(receipt.BonusCardBackId == 0 && receipt.BonusHeroSkinId == null,
                        "Sandbox AllCosmetics covers shop backs and skins before the roll");
                    sandbox.AcknowledgeRewardPresentation(receipt.Id);
                }
            }

            // verify-only skins and earn-only portraits are never purchasable, so they never drop: with every admitted
            // skin hidden behind verify and the only verify=false skin earn-only, a skin roll falls through to cards.
            LocalShop.TestOverride = LoadShop(CatalogEarnOnlySkinOnly());
            string earnOnlyPath = Path.Combine(root, "bonus-earn-only.xml");
            using (var profile = new LocalProfile(earnOnlyPath))
            {
                Check(LocalShop.Default.Products.All(p => p.Kind != "HeroSkin"
                    || !LocalClassRewards.IsEarnOnlySkin(p.HeroSkin)), "earn-only portraits are never listed");
                var pending = FindDrop(profile, 2);
                var receipt = profile.Settle(pending.Id, "Won", 12, false);
                Check(receipt.BonusHeroSkinId == null && receipt.BonusCardId != null,
                    "verify-only and earn-only skins never drop; the roll falls back to cards");
                Check(LocalClassRewards.Portraits.All(portrait => !receipt.BonusHeroSkinId?.Contains(portrait.Honored) ?? true),
                    "honored portrait never dropped");
            }
        }
        finally { LocalShop.TestOverride = shipped; }

        Console.WriteLine("PASS bonus post-game drops: deterministic picks, persistence, replay idempotence, gates, arena, fallback, earn-only exclusion, validation");
    }

    private static string[] IncompletePlaysets(LocalProfile profile)
    {
        var owned = profile.OwnedCards;
        return LocalCardCatalog.PackPool(LocalCardCatalog.BonusPoolVersion).Where(card => owned
            .Where(row => LocalCardCatalog.CopyGroup(row.Id) == LocalCardCatalog.CopyGroup(card.Id))
            .Sum(row => row.Count) < LocalEconomy.PlayableCap(card))
            .Select(card => card.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
    }

    private static void ServiceOk(ArenaView view) => Check(view.Error == null, view.Error ?? "Arena service step failed.");

    private static void ShippedCatalogInvariants()
    {
        var products = LocalShop.Default.Products;
        Check(LocalShop.HistoricalBonusBacks.ToHashSet().SetEquals(products
                .Where(p => p.Kind == "CardBack" && !p.verify).Select(p => p.CardBack.Value))
            && LocalShop.HistoricalBonusSkins.ToHashSet(StringComparer.Ordinal).SetEquals(products
                .Where(p => p.Kind == "HeroSkin" && !p.verify).Select(p => p.HeroSkin)), "historical pool matches the shipped eligible cosmetics");
        Check(products.Where(p => p.Kind == "HeroSkin").All(p => !LocalClassRewards.IsEarnOnlySkin(p.HeroSkin)
            && !AchievementExclusiveCosmetics.ContainsHeroSkin(p.HeroSkin)), "shipped skins exclude earn-only and achievement items");
        Check(products.Where(p => p.Kind == "CardBack").All(p => !AchievementExclusiveCosmetics.ContainsCardBack(p.CardBack.Value)
            && !LocalShop.LadderExclusiveCardBacks.Values.Contains(p.CardBack.Value)), "shipped backs exclude achievement and ladder items");
        Check(LocalEconomy.BonusCardWeight + LocalEconomy.BonusCardBackWeight < 100
            && LocalEconomy.BonusDropChance > 0 && LocalEconomy.BonusDropChance < 100, "bonus weights are sane");
    }

    private static LocalProfileData Read(string path)
    {
        using var stream = File.OpenRead(path);
        return (LocalProfileData)new XmlSerializer(typeof(LocalProfileData)).Deserialize(stream)!;
    }

    private static void Write(string path, LocalProfileData data)
    {
        using var stream = File.Create(path);
        new XmlSerializer(typeof(LocalProfileData)).Serialize(stream, data);
    }

    private static string XmlOf(LocalMatchRecord match)
    {
        using var output = new StringWriter();
        new XmlSerializer(typeof(LocalMatchRecord)).Serialize(output, match);
        return output.ToString();
    }
}
