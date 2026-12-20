using System;
using System.Collections.Generic;
using System.Linq;

// What the next boss fight needs, read from a run between fights.
public sealed class RunEncounter
{
    public RunBoss Boss;
    public int Round, PlayerHealth, BossStartingMana;
    public string Class, Hero, ChapterId;
    public IReadOnlyList<string> Deck, Passives;
    public IReadOnlyList<string> PlayerBoard = Array.Empty<string>();
}

// The rules of a run: pure transitions over RunState, driven by an admitted RunDefinition. Only admitted content is ever
// offered or fought. Every random choice draws from StableSeed over (run seed, step, purpose), so the same seed and the
// same choices give the same run.
public sealed class RunEngine
{
    private const long BossDraw = 0x424F5353, OfferDraw = 0x4F464652, BundleDraw = 0x42554E44;

    public RunDefinition Definition { get; private set; }
    public RunAdmission Admission { get; private set; }
    private readonly Action<string> report;
    // Developer builds only: a run starts before its content is complete, and a round without an admitted boss fights any
    // admitted boss. A full-catalog run can preview its final boss while that encounter is still under development.
    // Public builds never set it; there a run waits until every round and offer can be filled.
    public bool AllowIncomplete { get; private set; }

    public RunEngine(RunAdmission admission, bool allowIncomplete = false, Action<string> report = null)
    {
        Admission = admission ?? throw new ArgumentNullException(nameof(admission));
        this.report = report;
        Definition = admission.Definition;
        AllowIncomplete = allowIncomplete;
    }

    // The Round 1 boss a new run with this seed will face (identical to Start(cls, hero, seed).NextBoss), so the run screen
    // can preview the actual first opponent and its Health before the player picks a class.
    public string PreviewFirstBoss(long seed, string cls = null)
    {
        Definition.RequireEnabled();
        if (!Admission.IsReady && !AllowIncomplete) throw new InvalidOperationException(Definition.Id + " is not ready: " + string.Join("; ", Admission.Problems()));
        return PickBoss(new RunState { Definition = Definition.Id, DefinitionVersion = Definition.Version, Class = cls, Seed = seed },
            preview: true);
    }

    public RunState Start(string cls, string hero, long seed, IReadOnlyList<string> unlockedTreasures = null, string chapterId = null)
    {
        Definition.RequireEnabled();
        if (!Admission.IsReady && !AllowIncomplete) throw new InvalidOperationException(Definition.Id + " is not ready: " + string.Join("; ", Admission.Problems()));
        Definition.ScenarioFor(chapterId);
        RunClassStart start = Definition.ClassStart(cls) ?? throw new ArgumentException(Definition.Id + " has no class " + cls);
        string resolvedHero = start.Hero ?? hero;
        if (string.IsNullOrEmpty(resolvedHero)) throw new ArgumentException("A run needs a hero card.");
        var state = new RunState {
            Definition = Definition.Id, DefinitionVersion = Definition.Version, ChapterId = chapterId, Class = cls, Hero = resolvedHero, Seed = seed,
            Status = RunStatus.Active, Deck = start.Deck.ToList(),
            UnlockedTreasures = unlockedTreasures?.ToList() ?? new List<string>(),
        };
        state.NextBoss = PickBoss(state);
        state.BossesFought.Add(state.NextBoss);
        return state;
    }

    // The player's Health for the next fight; an ended run keeps the Health of its last fight (a won run's final boss).
    public int PlayerHealth(RunState state) =>
        Definition.BaseHealth + Definition.HealthPerWin * Math.Min(state.BossesDefeated, Definition.Rounds.Count - 1);

    // The Health the next fight starts with once Start of Game has run (a doubling treasure applies), for the run screen.
    public int FightStartHealth(RunState state) =>
        PlayerHealth(state) << state.Passives.Count(Definition.DoubleStartingHealth.Contains);

    public RunEncounter NextEncounter(RunState state)
    {
        RequireBetweenFights(state);
        if (state.Offer != null) throw new InvalidOperationException("Choose the pending reward before the next fight.");
        RunBoss boss = Definition.Boss(state.NextBoss);
        if (boss == null || !Admission.Bosses.Contains(boss.Id)
            || IsFullCatalogFinal(state) && !boss.Rounds.Contains(state.Round))
            throw new InvalidOperationException(Definition.Name + ": the Round " + state.Round + " encounter is not available in this build.");
        if (boss.MirrorsPlayerDeck)
            boss = new RunBoss {
                Id = boss.Id, Family = boss.Family, Hero = boss.Hero, HeroPower = boss.HeroPower, Source = boss.Source,
                Rounds = boss.Rounds, Weight = boss.Weight, Classes = boss.Classes, MirrorsPlayerDeck = true,
                StartingWeapon = boss.StartingWeapon, TreasureDrop = boss.TreasureDrop,
                Deck = state.Deck.ToList(), Board = boss.Board, PlayerHand = boss.PlayerHand,
            };
        return new RunEncounter {
            Boss = boss, Round = state.Round, PlayerHealth = PlayerHealth(state),
            BossStartingMana = Definition.Round(state.Round).BossStartingMana,
            Class = state.Class, Hero = state.Hero, ChapterId = state.ChapterId, Deck = state.Deck.ToList(), Passives = state.Passives.ToList(),
            PlayerBoard = Definition.ClassStart(state.Class)?.StartingBoard ?? Array.Empty<string>(),
        };
    }

    // deckAdditions: cards the fight added to the run deck ("Add it to your Dungeon Deck"), kept only with a win.
    // passiveRemovals: passive treasures consumed during the fight (kept removed only with a win).
    public void ResolveFight(RunState state, RunFightResult result, IReadOnlyList<string> deckAdditions = null,
        IReadOnlyList<string> passiveRemovals = null)
    {
        RequireBetweenFights(state);
        if (state.Offer != null) throw new InvalidOperationException("No fight is pending while a reward is offered.");
        switch (result)
        {
            case RunFightResult.Interrupted:
                return;
            case RunFightResult.Tied:
                // A tie is fought again against another boss of the same round, when there is one.
                state.NextBoss = PickBoss(state);
                state.BossesFought.Add(state.NextBoss);
                return;
            case RunFightResult.Lost:
                state.Status = RunStatus.Lost;
                state.LostTo = state.NextBoss;
                state.NextBoss = null;
                return;
            case RunFightResult.Won:
                string defeatedId = state.NextBoss;
                state.BossesDefeated++;
                state.Defeated.Add(defeatedId);
                if (deckAdditions != null)
                    foreach (string id in deckAdditions)
                    {
                        if (Admission.CanPlay(id)) state.Deck.Add(id);
                        else report?.Invoke("Run deck addition refused: " + id);
                    }
                if (passiveRemovals != null)
                    foreach (string id in passiveRemovals)
                        state.Passives.Remove(id);
                RunBoss defeated = Definition.Boss(defeatedId);
                if (defeated?.TreasureDrop != null && !state.UnlockedTreasures.Contains(defeated.TreasureDrop))
                    state.UnlockedTreasures.Add(defeated.TreasureDrop);
                state.NextBoss = null;
                if (state.BossesDefeated == Definition.Rounds.Count)
                {
                    state.Status = RunStatus.Won;
                    return;
                }
                // The next boss is chosen with the win, so the client has it while the rewards are chosen and reveals it after.
                state.NextBoss = PickBoss(state);
                state.BossesFought.Add(state.NextBoss);
                state.PendingRewards = Definition.Round(state.BossesDefeated).Rewards.ToList();
                Advance(state);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(result));
        }
    }

    // index is 0-based (the client's PLAYER_CHOSEN_* values are 1-based; the save-data bridge converts).
    public void Choose(RunState state, int index)
    {
        RequireBetweenFights(state);
        RunOffer offer = state.Offer ?? throw new InvalidOperationException("No reward is offered.");
        if (index < 0 || index >= offer.Options.Count) throw new ArgumentOutOfRangeException(nameof(index));
        RunOption option = offer.Options[index];
        if (offer.Kind == RunRewardKind.PassiveTreasure) state.Passives.AddRange(option.Cards);
        else
        {
            if (offer.Kind == RunRewardKind.Loot)
            {
                string bucketId = option.BucketId;
                if (bucketId == null)
                {
                    // Pending offers from older saves have the title, but no bucket ID.
                    var matches = Definition.Buckets.Where(b => b.Class == state.Class && b.Title == option.Title).Take(2).ToList();
                    if (matches.Count == 1) bucketId = matches[0].Id;
                }
                if (bucketId != null && !state.ChosenBuckets.Contains(bucketId)) state.ChosenBuckets.Add(bucketId);
            }
            state.Deck.AddRange(option.Cards);
        }
        state.Offer = null;
        Advance(state);
    }

    public void Retire(RunState state)
    {
        RequireBetweenFights(state);
        state.Status = RunStatus.Retired;
        state.Offer = null;
        state.PendingRewards.Clear();
        state.NextBoss = null;
    }

    public void MarkRunEndSeen(RunState state)
    {
        Definition.RequireEnabled();
        if (state.Status == RunStatus.Active) throw new InvalidOperationException("The run has not ended.");
        state.RunEndSeen = true;
    }

    private void RequireBetweenFights(RunState state)
    {
        Definition.RequireEnabled();
        if (state == null) throw new ArgumentNullException(nameof(state));
        if (state.Definition != Definition.Id || state.DefinitionVersion != Definition.Version)
            throw new InvalidOperationException("Run " + state.Definition + " v" + state.DefinitionVersion + " is not " + Definition.Id + " v" + Definition.Version);
        Definition.ScenarioFor(state.ChapterId);
        if (state.Status != RunStatus.Active) throw new InvalidOperationException("The run is over (" + state.Status + ").");
    }

    // Offers the next pending reward that has options; when none is left and no boss is chosen yet, picks the next boss.
    private void Advance(RunState state)
    {
        while (state.PendingRewards.Count > 0)
        {
            RunRewardKind kind = state.PendingRewards[0];
            state.PendingRewards.RemoveAt(0);
            RunOffer offer = BuildOffer(state, kind);
            if (offer.Options.Count == 0) continue;
            state.Offer = offer;
            return;
        }
        if (state.NextBoss != null) return;
        state.NextBoss = PickBoss(state);
        state.BossesFought.Add(state.NextBoss);
    }

    private RunOffer BuildOffer(RunState state, RunRewardKind kind)
    {
        var offer = new RunOffer { Kind = kind };
        Random random = Draw(state, OfferDraw);
        if (kind == RunRewardKind.Loot)
        {
            var buckets = Definition.Buckets.Where(b => b.Class == state.Class && Admission.Buckets.Contains(b.Id)).ToList();
            foreach (RunBucket bucket in TakeBuckets(buckets, state, random))
            {
                Random cards = Draw(state, BundleDraw);
                var option = new RunOption { BucketId = bucket.Id, Title = bucket.Title };
                IReadOnlyList<string> bundlePool = Admission.Pool(bucket);
                if (bucket.GuaranteedCard != null && !state.Deck.Contains(bucket.GuaranteedCard))
                {
                    option.Cards.Add(bucket.GuaranteedCard);
                    bundlePool = bundlePool.Where(id => id != bucket.GuaranteedCard).ToList();
                }
                var fresh = bucket.ClassPool ? bundlePool.Where(id => !state.Deck.Contains(id)).ToList() : null;
                if (fresh != null && fresh.Count >= RunAdmission.OfferSize)
                    // A class-pool bundle: three different cards the deck does not hold.
                    option.Cards.AddRange(Take(fresh, RunAdmission.OfferSize, cards));
                else
                    // A bundle draws with replacement: the same card can appear more than once.
                    while (option.Cards.Count < RunAdmission.OfferSize) option.Cards.Add(bundlePool[cards.Next(bundlePool.Count)]);
                offer.Options.Add(option);
            }
            return offer;
        }
        IEnumerable<string> pool = kind == RunRewardKind.PassiveTreasure
            ? Definition.PassiveTreasuresFor(state.Class).Where(t => Admission.PassiveTreasures.Contains(t) && IsTreasureUnlocked(state, t)
                && (Definition.RepeatablePassives.Contains(t) || !state.Passives.Contains(t)))
            : Definition.ActiveTreasuresFor(state.Class).Where(t => Admission.ActiveTreasures.Contains(t) && IsTreasureUnlocked(state, t) && !state.Deck.Contains(t));
        foreach (string treasure in Take(pool.ToList(), RunAdmission.OfferSize, random))
            offer.Options.Add(new RunOption { Cards = { treasure } });
        return offer;
    }

    private static List<RunBucket> TakeBuckets(List<RunBucket> buckets, RunState state, Random random)
    {
        var weights = buckets.Select(b => state.ChosenBuckets.Contains(b.Id) ? b.ChosenWeight : RunDefinition.DefaultWeight).ToList();
        if (weights.Distinct().Count() <= 1) return Take(buckets, RunAdmission.OfferSize, random);

        var picked = new List<RunBucket>();
        while (picked.Count < RunAdmission.OfferSize && buckets.Count > 0)
        {
            int roll = random.Next(weights.Sum());
            int index = 0;
            while (roll >= weights[index]) roll -= weights[index++];
            picked.Add(buckets[index]);
            buckets.RemoveAt(index);
            weights.RemoveAt(index);
        }
        return picked;
    }

    private bool IsTreasureUnlocked(RunState state, string id) =>
        !Definition.LockedTreasures.Contains(id) || state.UnlockedTreasures.Contains(id);

    // A boss of the current round whose family was not fought yet this run; if every family was, any boss of the round
    // but the one just faced (a tie in a round with one boss faces it again).
    private string PickBoss(RunState state, bool preview = false)
    {
        var round = Definition.Bosses.Where(b => b.Rounds.Contains(state.Round) && b.MatchesClass(state.Class) && Admission.Bosses.Contains(b.Id)).Select(b => b.Id).ToList();
        if (round.Count == 0 && AllowIncomplete)
            round = Definition.Bosses.Where(b => b.MatchesClass(state.Class)
                && (IsFullCatalogFinal(state) ? b.Rounds.Contains(state.Round) : Admission.Bosses.Contains(b.Id)))
                .Select(b => b.Id).ToList();
        var foughtFamilies = new HashSet<string>(state.BossesFought.Select(id => Definition.Boss(id)?.Family ?? id), StringComparer.Ordinal);
        var fresh = round.Where(id => !foughtFamilies.Contains(Definition.Boss(id).Family)).ToList();
        var candidates = fresh.Count > 0 ? fresh : round.Where(id => id != state.NextBoss).ToList();
        if (candidates.Count == 0) candidates = round;
        if (candidates.Count == 0)
        {
            if (preview) return null;
            throw new InvalidOperationException(Definition.Id + ": round " + state.Round + " has no admitted boss.");
        }
        var random = Draw(state, BossDraw);
        // Equal weights keep the plain uniform draw (the same picks as before weights existed).
        var weights = candidates.Select(id => Definition.Boss(id).Weight).ToList();
        if (weights.Distinct().Count() == 1) return candidates[random.Next(candidates.Count)];
        int roll = random.Next(weights.Sum());
        for (int i = 0; i < candidates.Count; i++)
        {
            if (roll < weights[i]) return candidates[i];
            roll -= weights[i];
        }
        return candidates[candidates.Count - 1];
    }

    private bool IsFullCatalogFinal(RunState state) => Definition.RequiresFullAdmission && state.Round == Definition.Rounds.Count;

    private static Random Draw(RunState state, long purpose) => new Random(StableSeed.Derive(state.Seed, state.Step++, purpose));

    // Up to count distinct items in a random order (partial Fisher-Yates over a copy).
    private static List<T> Take<T>(List<T> items, int count, Random random)
    {
        var copy = items.ToList();
        int take = Math.Min(count, copy.Count);
        for (int i = 0; i < take; i++)
        {
            int j = i + random.Next(copy.Count - i);
            T swap = copy[i]; copy[i] = copy[j]; copy[j] = swap;
        }
        return copy.Take(take).ToList();
    }
}
