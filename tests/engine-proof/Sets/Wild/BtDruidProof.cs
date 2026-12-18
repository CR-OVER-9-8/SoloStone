using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the Ashes of Outland (BT) Druid module, plus edge proofs for the
/// mechanics that only show up across turns or mana curves: the seven-crystal discounts, the drawn-minion
/// discard, the two empty crystals and the dormant awakening. Registered through <c>BlackTempleCards</c>;
/// the orchestrator wires <c>BtDruidProof.Run</c> into <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtDruidProof
{
    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.Slots.OfType<Minion>().Count(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        DruidCases();
        IronbarkAndBogbeamCostCurves();
        FungalFortunesKeepsSpellsDiscardsMinions();
        OvergrowthGainsTwoCrystals();
        ImprisonedSatyrAwakensAndDiscounts();
        MarshHydraRecruitsAfterAttack();
        Console.WriteLine("PASS Black Temple Druid Wild Wave 7");
    }

    private static void DruidCases()
    {
        // Imprisoned Satyr — Dormant sleeper; the awakening discount is proven in the edge section.
        Case("BT_127", CardClass.DRUID, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_127").IsDormant,
                "Imprisoned Satyr enters dormant");
        });

        // Fungal Fortunes — the proof deck is all Chillwind Yetis: every draw is a discarded minion.
        Case("BT_128", CardClass.DRUID, (game, p, staged) => {
            Play(game, staged);
            Check(!p.HandZone.Any(), "Fungal Fortunes discards every minion it draws");
        });

        // Germination — summon a copy of a friendly minion and Taunt the copy.
        Case("BT_129", CardClass.DRUID, (game, p, staged) => {
            var vessel = Core2026Proof.Summon(p, "CS2_182");
            Play(game, staged, vessel);
            var copies = p.BoardZone.Slots.OfType<Minion>().Where(m => m.Card.Id == "CS2_182").ToArray();
            Check(copies.Length == 2, "Germination summons a copy of the friendly minion");
            Check(copies.Count(m => m[GameTag.TAUNT] == 1) == 1, "the copy gains Taunt");
        });

        // Overgrowth — two empty crystals below the cap; the cap branch is proven in the edge section.
        Case("BT_130", CardClass.DRUID, (game, p, staged) => {
            p.BaseMana = 5;
            p.UsedMana = 0;
            Play(game, staged);
            Check(p.BaseMana == 7 && p.RemainingMana == 1, "Overgrowth gains two empty Mana Crystals");
        });

        // Ironbark — +1/+3 and Taunt; the cost curve is proven in the edge section.
        Case("BT_132", CardClass.DRUID, (game, p, staged) => {
            var vessel = Core2026Proof.Summon(p, "CS2_182");
            int atk = vessel.AttackDamage, hp = vessel.Health;
            Play(game, staged, vessel);
            Check(vessel.AttackDamage == atk + 1 && vessel.Health == hp + 3, "Ironbark grants +1/+3");
            Check(vessel[GameTag.TAUNT] == 1, "Ironbark grants Taunt");
        });

        // Marsh Hydra — Rush body; the post-attack recruit is proven in the edge section.
        Case("BT_133", CardClass.DRUID, (game, p, staged) => {
            Play(game, staged);
            var hydra = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_133");
            Check(hydra.IsRush, "Marsh Hydra lands with Rush");
        });

        // Bogbeam — 3 damage to a minion; the cost curve is proven in the edge section.
        Case("BT_134", CardClass.DRUID, (game, p, staged) => {
            var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
            enemy.Health = 10;
            Play(game, staged, enemy);
            Check(enemy.Damage == 3, "Bogbeam deals 3 to its target");
        });

        // Glowfly Swarm — one Glowfly per spell in hand (the spell itself has left hand by PowerTask).
        Case("BT_135", CardClass.DRUID, (game, p, staged) => {
            AddToHand(p, "EX1_169");
            AddToHand(p, "CS2_013");
            Play(game, staged);
            Check(CountOnBoard(p, "BT_135t") == 2, "Glowfly Swarm summons a Glowfly per spell in hand");
        });
    }

    // Ironbark and Bogbeam cost their printed price below seven crystals and (0) at seven or more.
    private static void IronbarkAndBogbeamCostCurves()
    {
        var six = NewGame(CardClass.DRUID, 23).Player1;
        six.BaseMana = 6;
        Check(AddToHand(six, "BT_132").Cost == 2, "Ironbark costs 2 at six Mana Crystals");
        Check(AddToHand(six, "BT_134").Cost == 3, "Bogbeam costs 3 at six Mana Crystals");

        var seven = NewGame(CardClass.DRUID, 29).Player1;
        seven.BaseMana = 7;
        Check(AddToHand(seven, "BT_132").Cost == 0, "Ironbark costs 0 at seven Mana Crystals");
        Check(AddToHand(seven, "BT_134").Cost == 0, "Bogbeam costs 0 at seven Mana Crystals");
    }

    // Draws come off the deck's end: the two drawn spells stay and the drawn minion is discarded.
    private static void FungalFortunesKeepsSpellsDiscardsMinions()
    {
        var game = NewGame(CardClass.DRUID, 31);
        var p = game.Player1;
        Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.DeckZone);
        Entity.FromCard(p, Cards.FromId("EX1_169"), zone: p.DeckZone);
        Entity.FromCard(p, Cards.FromId("CS2_013"), zone: p.DeckZone);
        Play(game, AddToHand(p, "BT_128"));
        Check(p.HandZone.Count(c => c.Card.Id == "EX1_169") == 1 && p.HandZone.Count(c => c.Card.Id == "CS2_013") == 1,
            "Fungal Fortunes keeps the spells it draws");
        Check(!p.HandZone.Any(c => c.Card.Type == CardType.MINION), "Fungal Fortunes discards the minion it draws");
    }

    // Overgrowth grants two empty crystals below the cap and Excess Mana at the ten-crystal cap.
    private static void OvergrowthGainsTwoCrystals()
    {
        var game = NewGame(CardClass.DRUID, 37);
        var p = game.Player1;
        p.BaseMana = 5;
        p.UsedMana = 0;
        Play(game, AddToHand(p, "BT_130"));
        Check(p.BaseMana == 7, "Overgrowth raises the crystal count by two");
        Check(p.RemainingMana == 1, "the gained crystals are empty this turn");

        var capped = NewGame(CardClass.DRUID, 41);
        var q = capped.Player1;
        Play(capped, AddToHand(q, "BT_130"));
        Check(q.BaseMana == 10 && q.HandZone.Any(c => c.Card.Id == "CS2_013t"),
            "Overgrowth at the cap grants Excess Mana instead of crystals");
    }

    // The Satyr sleeps two turns, then discounts the only minion in hand by (5).
    private static void ImprisonedSatyrAwakensAndDiscounts()
    {
        var game = NewGame(CardClass.DRUID, 43);
        var p = game.Player1;
        var yeti = AddToHand(p, "CS2_182");
        var satyr = Core2026Proof.Summon(p, "BT_127");
        Check(satyr.IsDormant, "Imprisoned Satyr sleeps for 2 turns");
        DormantRules.Accelerate(satyr, 2);
        Check(!satyr.IsDormant, "the Satyr awakens after 2 turns");
        Check(yeti.Cost == 0, "the awakened Satyr discounts a hand minion by 5");
    }

    // After it attacks, Marsh Hydra recruits a random 8-Cost minion card to hand.
    private static void MarshHydraRecruitsAfterAttack()
    {
        var game = NewGame(CardClass.DRUID, 47);
        var p = game.Player1;
        var hydra = Core2026Proof.Summon(p, "BT_133");
        var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
        enemy.Health = 30;
        Core2026Proof.Attack(game, hydra, enemy);
        Check(p.HandZone.Any(c => c.Card.Type == CardType.MINION && c.Cost == 8),
            "Marsh Hydra adds a random 8-Cost minion to hand");
    }
}