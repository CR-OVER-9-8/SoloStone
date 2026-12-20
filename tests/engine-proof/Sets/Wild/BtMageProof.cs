using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the Ashes of Outland (BT) Mage module, plus edge proofs for the
/// mechanics that only show up across turns or deck contents: the dormant awakening blast, the deathrattle
/// spell draw, the deck-dependent Discover keep-all, the Secret-play Discover trigger and the conditional
/// 5-Cost summon. Registered through <c>BlackTempleCards</c>; the orchestrator wires <c>BtMageProof.Run</c>
/// into <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtMageProof
{
    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.CountInteractable(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        MageCases();
        ImprisonedObserverAwakensAndBlasts();
        StarscryerDrawsRandomSpellFromMixedDeck();
        FontOfPowerKeepsOneWithMinionsKeepsAllWithout();
        ApexisSmugglerDiscoversAfterPlayingASecret();
        ApexisBlastSummonsOnlyWhenDeckHasNoMinions();
        Console.WriteLine("PASS Black Temple Mage Wild Wave 7");
    }

    private static void MageCases()
    {
        // Imprisoned Observer — dormant sleeper; the awakening blast is proven in the edge section.
        Case("BT_004", CardClass.MAGE, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_004").IsDormant,
                "Imprisoned Observer enters dormant");
        });

        // Starscryer — the deathrattle draw is proven in the edge section; here only the body lands.
        Case("BT_014", CardClass.MAGE, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_014") == 1, "Starscryer lands");
        });

        // Font of Power — the default proof deck is all minions, so the Discover opens as a choice.
        Case("BT_021", CardClass.MAGE, (game, p, staged) => {
            Play(game, staged);
            Check(p.Choice != null && p.Choice.Choices.Count == 3 &&
                p.Choice.Choices.All(id => game.IdEntityDic[id].Card.Type == CardType.MINION &&
                    SabberStoneCore.Actions.CardClassRules.IsClassCard(game.IdEntityDic[id].Card, CardClass.MAGE)),
                "Font of Power offers three Mage minions");
            Check(game.Process(ChooseTask.Pick(p, p.Choice.Choices[0])), "the Font of Power choice resolves");
            Check(p.HandZone.Any(c => c.Card.Type == CardType.MINION && SabberStoneCore.Actions.CardClassRules.IsClassCard(c.Card, CardClass.MAGE)),
                "the chosen Mage minion joins the hand");
        });

        // Apexis Smuggler — the body lands; the Secret trigger is proven in the edge section.
        Case("BT_022", CardClass.MAGE, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_022") == 1, "Apexis Smuggler lands");
        });

        // Deep Freeze — freeze an enemy and summon two Water Elementals (reuses the Core implementation).
        Case("BT_072", CardClass.MAGE, (game, p, staged) => {
            var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
            Play(game, staged, enemy);
            Check(enemy.IsFrozen, "Deep Freeze freezes its target");
            Check(CountOnBoard(p, "CS2_033") == 2, "Deep Freeze summons two Water Elementals");
        });

        // Apexis Blast — 5 damage to the target; the deck-conditional summon is proven in the edge section.
        Case("BT_291", CardClass.MAGE, (game, p, staged) => {
            var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
            enemy.Health = 10;
            Play(game, staged, enemy);
            Check(enemy.Damage == 5, "Apexis Blast deals 5 to its target");
            Check(!p.BoardZone.AnyInteractable(m => m.Card.Cost == 5),
                "Apexis Blast does not summon while the deck has minions");
        });
    }

    // The Observer sleeps two turns, then blasts every enemy minion for 2.
    private static void ImprisonedObserverAwakensAndBlasts()
    {
        var game = NewGame(CardClass.MAGE, 43);
        var p = game.Player1;
        var observer = Core2026Proof.Summon(p, "BT_004");
        Check(observer.IsDormant, "Imprisoned Observer sleeps for 2 turns");
        var first = Core2026Proof.Summon(game.Player2, "CS2_182");
        var second = Core2026Proof.Summon(game.Player2, "CS2_182");
        first.Health = second.Health = 10;
        DormantRules.Accelerate(observer, 2);
        Check(!observer.IsDormant, "the Observer awakens after 2 turns");
        Check(first.Damage == 2 && second.Damage == 2,
            "the awakened Observer deals 2 to all enemy minions");
    }

    // The deathrattle draws one of the two spells from a mixed deck; the Yetis stay behind.
    private static void StarscryerDrawsRandomSpellFromMixedDeck()
    {
        var game = NewGame(CardClass.MAGE, 47);
        var p = game.Player1;
        foreach (var id in new[] { "EX1_169", "CS2_013", "CS2_182", "CS2_182" })
            Entity.FromCard(p, Cards.FromId(id), zone: p.DeckZone);
        var starscryer = Core2026Proof.Summon(p, "BT_014");
        Core2026Proof.Kill(game, starscryer);
        Check(p.HandZone.Count(c => c.Card.Id == "EX1_169" || c.Card.Id == "CS2_013") == 1,
            "Starscryer's deathrattle draws one of the deck's spells");
        Check(!p.HandZone.Any(c => c.Card.Type == CardType.MINION),
            "the drawn card is a spell, not a minion");
    }

    // With minions in the deck the Discover is a choice of one; with none, all three Mage minions are kept.
    private static void FontOfPowerKeepsOneWithMinionsKeepsAllWithout()
    {
        var withMinions = NewGame(CardClass.MAGE, 53);
        var p = withMinions.Player1;
        Play(withMinions, AddToHand(p, "BT_021"));
        Check(p.Choice != null && p.Choice.Choices.Count == 3,
            "Font of Power with minions in the deck offers a choice of three");
        Check(withMinions.Process(ChooseTask.Pick(p, p.Choice.Choices[0])) &&
            p.HandZone.Count(c => c.Card.Type == CardType.MINION) == 1,
            "keeping one adds exactly one Mage minion");

        var empty = NewGame(CardClass.MAGE, 59, deck: Deck("EX1_169"));
        var q = empty.Player1;
        Play(empty, AddToHand(q, "BT_021"));
        Check(q.Choice == null, "Font of Power with no minions in the deck skips the choice");
        Check(q.HandZone.Count(c => c.Card.Type == CardType.MINION && SabberStoneCore.Actions.CardClassRules.IsClassCard(c.Card, CardClass.MAGE)) == 3,
            "Font of Power with no minions in the deck keeps all three Mage minions");
    }

    // Playing a friendly Secret fires the Discover; playing any other card does not.
    private static void ApexisSmugglerDiscoversAfterPlayingASecret()
    {
        var game = NewGame(CardClass.MAGE, 61);
        var p = game.Player1;
        Play(game, AddToHand(p, "BT_022"));
        Play(game, AddToHand(p, "EX1_287"));
        Check(p.Choice != null && p.Choice.Choices.Count == 3 &&
            p.Choice.Choices.All(id => game.IdEntityDic[id].Card.Type == CardType.SPELL),
            "Apexis Smuggler discovers a spell after a Secret is played");
        Check(game.Process(ChooseTask.Pick(p, p.Choice.Choices[0])) &&
            p.HandZone.Any(c => c.Card.Type == CardType.SPELL),
            "the discovered spell joins the hand");

        var quiet = NewGame(CardClass.MAGE, 67);
        var q = quiet.Player1;
        Play(quiet, AddToHand(q, "BT_022"));
        Play(quiet, AddToHand(q, "EX1_169"));
        Check(q.Choice == null, "Apexis Smuggler stays quiet after a non-Secret card");
    }

    // The blast deals 5 either way; the 5-Cost recruit only arrives when the deck holds no minions.
    private static void ApexisBlastSummonsOnlyWhenDeckHasNoMinions()
    {
        var withMinions = NewGame(CardClass.MAGE, 71);
        var p = withMinions.Player1;
        var enemy = Core2026Proof.Summon(withMinions.Player2, "CS2_182");
        enemy.Health = 10;
        Play(withMinions, AddToHand(p, "BT_291"), enemy);
        Check(enemy.Damage == 5, "Apexis Blast deals 5 with minions in the deck");
        Check(!p.BoardZone.AnyInteractable(m => m.Card.Cost == 5),
            "no 5-Cost summon with minions in the deck");

        var empty = NewGame(CardClass.MAGE, 73, deck: Deck("EX1_169"));
        var q = empty.Player1;
        var victim = Core2026Proof.Summon(empty.Player2, "CS2_182");
        victim.Health = 10;
        Play(empty, AddToHand(q, "BT_291"), victim);
        Check(victim.Damage == 5, "Apexis Blast deals 5 with no minions in the deck");
        Check(q.BoardZone.CountInteractable(m => m.Card.Cost == 5) == 1,
            "a random 5-Cost minion joins the board when the deck has no minions");
    }
}