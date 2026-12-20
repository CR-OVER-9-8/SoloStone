using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class DragonsProof
{
    internal static void Run()
    {
        GalakrondProof.Run();
        DrgWarriorProof.Run();
        DrgRogueProof.Run();
        DrgWarlockProof.Run();
        DrgShamanProof.Run();
        DrgPriestProof.Run();
        DrgDruidProof.Run();
        DrgHunterProof.Run();
        DrgMageProof.Run();
        DrgPaladinProof.Run();
        DrgNeutralProofA.Run();
        DrgNeutralProofB.Run();
        YodClassProof.Run();
        YodNeutralProof.Run();
        Console.WriteLine("PASS Descent of Dragons & Galakrond's Awakening Wild wave proofs");
    }

    internal static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "Dragons: " + message);

    internal static Game NewGame(CardClass heroClass, int seed = 31, List<Card> deck = null, List<Card> opponentDeck = null)
    {
        var game = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            Logging = false,
            History = true,
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            Player1HeroClass = heroClass,
            Player2HeroClass = CardClass.MAGE,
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

    internal static void Choose(Game game, Controller player, int index = 0)
    {
        Check(player.Choice != null, "choice prompt exists for " + player.Name);
        Check(index >= 0 && index < player.Choice.Choices.Count, $"choice index {index} in range {player.Choice.Choices.Count}");
        int chosenId = player.Choice.Choices[index];
        var pending = game.GetPendingDecisions();
        if (pending.Count > 0)
        {
            var view = pending.Single();
            Check(game.TryAnswer(new DecisionAnswer(view.Id, view.ControllerId, new[] { chosenId }), out var error),
                "choose decision option " + index + ": " + error);
            return;
        }
        Check(game.Process(ChooseTask.Pick(player, chosenId)), "choose option " + index);
    }

    internal static void SameState(Game original, Game copy, string label)
    {
        Check(Canonical.State(original) == Canonical.State(copy), label + " canonical state");
        Check(original.Random.CaptureState().Equals(copy.Random.CaptureState()), label + " RNG");
    }

    internal static void VerifyCloneAndSnapshot(Game game, string label)
    {
        var snapshot = game.SaveSnapshot();
        var restored = Game.LoadSnapshotWithPools(snapshot, game.OfflinePools);
        Check(snapshot.SequenceEqual(restored.SaveSnapshot()), label + " snapshot byte round trip");
        var clone = game.CloneExact(history: true);
        SameState(game, clone, label + " clone");
        SameState(game, restored, label + " restore");
    }

    internal static void Case(string id, CardClass heroClass, Action<Game, Controller, IPlayable> scenario,
        List<Card> deck = null, List<Card> opponentDeck = null)
    {
        var card = Cards.FromId(id);
        Check(card != null && card.Implemented, id + " must be implemented");
        for (int seed = 1; seed <= 3; seed++)
        {
            var game = NewGame(heroClass, seed, deck, opponentDeck);
            var staged = AddToHand(game.Player1, id);
            scenario(game, game.Player1, staged);
            VerifyCloneAndSnapshot(game, $"{id} seed={seed}");
        }
    }
}
