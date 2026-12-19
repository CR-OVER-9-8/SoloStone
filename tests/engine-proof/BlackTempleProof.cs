using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class BlackTempleProof
{
    internal static void Run()
    {
        BtReviewProof.Run();
        SpellDamageAndWaves();
        CounteredBuff();
        LurkerDormantGap();
        BtDhPaladinProof.Run();
        BtDruidProof.Run();
        BtHunterProof.Run();
        BtMageProof.Run();
        BtPriestProof.Run();
        BtRogueProof.Run();
        BtShamanProof.Run();
        BtWarlockProof.Run();
        BtWarriorProof.Run();
        BtNeutralProofA.Run();
        BtNeutralProofB.Run();
        BtPrimesProof.Run();
        BtLegendariesProofA.Run();
        BtLegendariesProofB.Run();
        Console.WriteLine("PASS Black Temple & DHI Wild Wave 7 proofs");
    }

    private static void SpellDamageAndWaves()
    {
        foreach (var (id, damage) in new[] {
            ("BT_291", 6), ("BT_100", 4), ("BT_110", 9), ("BT_134", 4),
            ("BT_205", 4), ("BT_233", 3), ("BT_199", 4), ("BT_514", 4) })
        {
            var game = NewGame(CardClass.MAGE);
            var kobold = Summon(game.Player1, "CS2_142");
            kobold.Health = 12;
            var target = Summon(game.Player2, "CS2_182");
            target.Health = 12;
            Play(game, AddToHand(game.Player1, id), id == "BT_514" ? null : target);
            Check(target.Damage == damage, id + " scales with Spell Damage");
            if (id == "BT_199") Check(kobold.Damage == 4, "Felbolt scales both hits");
        }

        foreach (bool first in new[] { true, false })
        {
            var game = NewGame(CardClass.MAGE);
            if (first) Summon(game.Player2, "BT_733");
            var target = Summon(game.Player2, "CS2_182");
            target.Health = 12;
            if (!first) Summon(game.Player2, "BT_733");
            Play(game, AddToHand(game.Player1, "CS2_032"));
            Check(target.Damage == 10, "Flamestrike doubles across the entire wave in either order");
        }

        var waves = NewGame(CardClass.DEMONHUNTER);
        Summon(waves.Player2, "BT_733").Health = 2;
        var survivor = Summon(waves.Player2, "CS2_182");
        Play(waves, AddToHand(waves.Player1, "BT_514"));
        Check(survivor.Damage == 3, "Immolation Aura recalculates after the Artificer dies");
    }

    private static void CounteredBuff()
    {
        var game = NewGame(CardClass.PALADIN);
        var p = game.Player1;
        var secret = (Spell)Entity.FromCard(p.Opponent, Cards.FromId("EX1_287"));
        p.Opponent.SecretZone.Add(secret);
        secret.Power.Trigger.Activate(secret);
        Play(game, AddToHand(p, "BT_025"), Summon(p, "CS2_182"));
        Check(!p.Opponent.SecretZone.Any() && !game.HistoryFacts.Query.PlayerCastsThisTurn(p.Id).Any(),
            "Counterspell prevented the only spell");
        Play(game, AddToHand(p, "BT_334"));
        Check(!p.HandZone.Any(c => c.Card.Id == "BT_025"), "Liadrin skips countered buffs");
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        var torrent = AddToHand(p, "BT_110");
        game.DeathProcessingAndAuraUpdate();
        Check(torrent.Cost == 4, "countered spell does not discount Torrent");
    }

    private static void LurkerDormantGap()
    {
        var game = NewGame(CardClass.SHAMAN);
        var victim = Summon(game.Player2, "CS2_120");
        Summon(game.Player2, "BT_004")[GameTag.DORMANT] = 1;
        var distant = Summon(game.Player2, "CS2_182");
        Play(game, AddToHand(game.Player1, "BT_230"), victim);
        Check(victim.Zone.Type == Zone.GRAVEYARD && distant.Damage == 0, "Lurker stops at a Dormant slot");
    }

    internal static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "BlackTemple: " + message);

    internal static Game NewGame(CardClass heroClass, int seed = 31, List<Card> deck = null, List<Card> opponentDeck = null,
        bool history = true)
    {
        var game = new Game(new GameConfig {
            RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Logging = false, History = history, FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            Player1HeroClass = heroClass, Player2HeroClass = CardClass.MAGE,
            Player1Deck = deck ?? Deck("CS2_182"),
            Player2Deck = opponentDeck ?? Deck("CS2_182")
        });
        game.StartGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            foreach (var opening in owner.HandZone.ToArray())
            {
                owner.HandZone.Remove(opening);
                owner.SetasideZone.Add(opening);
            }
            owner.BaseMana = 10;
        }
        return game;
    }

    internal static List<Card> Deck(string filler, params string[] specialCards) =>
        specialCards.Concat(Enumerable.Repeat(filler, Math.Max(0, 30 - specialCards.Length))).Select(Cards.FromId).ToList();

    internal static IPlayable AddToHand(Controller player, string cardId) =>
        Entity.FromCard(player, Cards.FromId(cardId), zone: player.HandZone);

    internal static Minion Summon(Controller player, string cardId) =>
        (Minion)Entity.FromCard(player, Cards.FromId(cardId), zone: player.BoardZone);

    internal static void Play(Game game, IPlayable card, ICharacter target = null, int? chooseOneIndex = null)
    {
        var task = card.Controller.Options().FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.PLAY_CARD
            && t.Source?.Id == card.Id
            && (target == null ? t.Target == null : t.Target?.Id == target.Id)
            && (!chooseOneIndex.HasValue || t.ChooseOne == chooseOneIndex.Value));
        Check(task != null && game.Process(task), "legal play of " + card.Card.Id);
    }

    internal static void SameState(Game original, Game copy, string label)
    {
        Check(Canonical.State(original) == Canonical.State(copy), label + " canonical state");
        Check(original.Random.CaptureState().Equals(copy.Random.CaptureState()), label + " RNG");
    }

    internal static void VerifyCloneAndSnapshot(Game game, string label, Action<Game> advance = null)
    {
        var snapshot = game.SaveSnapshot();
        var restored = Game.LoadSnapshotWithPools(snapshot, game.OfflinePools);
        Check(snapshot.SequenceEqual(restored.SaveSnapshot()), label + " snapshot byte round trip");
        var clone = game.CloneExact(history: true);
        SameState(game, clone, label + " clone");
        SameState(game, restored, label + " restore");
        if (advance == null) return;
        foreach (var branch in new[] { game, clone, restored }) advance(branch);
        SameState(game, clone, label + " advanced clone");
        SameState(game, restored, label + " advanced restore");
    }

    internal static void Case(string id, CardClass heroClass, Action<Game, Controller, IPlayable> scenario)
    {
        var card = Cards.FromId(id);
        Check(card != null && card.Implemented, id + " must be implemented");
        for (int seed = 1; seed <= 3; seed++)
        {
            var game = NewGame(heroClass, seed);
            var staged = AddToHand(game.Player1, id);
            scenario(game, game.Player1, staged);
            VerifyCloneAndSnapshot(game, $"{id} seed={seed}");
        }
    }
}
