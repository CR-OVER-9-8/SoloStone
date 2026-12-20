using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the Ashes of Outland (BT) Neutral module A, plus edge proofs for
/// the mechanics that only show up across turns or board states: Replicat-o-tron's end-of-turn neighbor
/// copy (an exact copy of the buffed, wounded Tron — stats, damage and enchantments — with no chain
/// trigger on the same turn end), the two Bonechewers stacking +2 Attack on every hit they take,
/// Burrowing Scorpid gaining Stealth only on a lethal hit, Terrorguard Escapee capping its Huntresses at
/// a full enemy board, Rustsworn Cultist arming the other friendly minions with the Demon Deathrattle,
/// and Imprisoned Vilefiend waking with its card-data Rush. Registered through <c>BtNeutralCardsA</c>
/// (wired into <c>BlackTempleCards</c> as phases land); the orchestrator wires
/// <c>BtNeutralProofA.Run</c> into <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtNeutralProofA
{
    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.CountInteractable(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        NeutralCases();
        ReplicatOTronCopiesItselfIntoANeighborWithoutChaining();
        BonechewersStackAttackOnEveryHit();
        BurrowingScorpidHidesOnlyOnALethalHit();
        TerrorguardEscapeeCapsHuntressesAtAFullEnemyBoard();
        RustswornCultistArmsOtherMinionsWithADemonDeathrattle();
        ImprisonedVilefiendAwakensWithRush();
        Console.WriteLine("PASS Black Temple Neutral A Wild Wave 7");
    }

    private static void NeutralCases()
    {
        // Rustsworn Initiate — the 2/2 lands and its Deathrattle leaves the Impcaster token behind.
        Case("BT_008", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_008"));
            Check(CountOnBoard(p, "BT_008t") == 1, "Rustsworn Initiate summons an Impcaster");
        });

        // Felfin Navigator — the other friendly Murloc takes +1/+1; a non-Murloc and the Navigator
        // itself stay untouched.
        Case("BT_010", CardClass.WARRIOR, (game, p, staged) => {
            var murloc = Core2026Proof.Summon(p, "CS2_168");
            var yeti = Core2026Proof.Summon(p, "CS2_182");
            Play(game, staged);
            var navigator = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_010");
            Check(murloc.AttackDamage == murloc.Card.ATK + 1 && murloc.Health == murloc.Card.Health + 1,
                "Felfin Navigator buffs the other Murloc +1/+1");
            Check(navigator.AttackDamage == navigator.Card.ATK && navigator.Health == navigator.Card.Health,
                "the Navigator never buffs itself");
            Check(yeti.AttackDamage == yeti.Card.ATK && yeti.Health == yeti.Card.Health,
                "a non-Murloc stays unbuffed");
        });

        // Scrapyard Colossus — Taunt from the card data; the Deathrattle leaves a Taunt 7/7 behind.
        Case("BT_155", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            var colossus = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_155");
            Check(colossus.HasTaunt, "Scrapyard Colossus has Taunt");
            Core2026Proof.Kill(game, colossus);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_155t").HasTaunt,
                "the Deathrattle leaves a Taunt Felcracked Colossus");
        });

        // Imprisoned Vilefiend — enters dormant; the Rush and the awakening are proven in the edge section.
        Case("BT_156", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_156").IsDormant,
                "Imprisoned Vilefiend enters dormant");
        });

        // Terrorguard Escapee — three Huntresses land for the opponent; the full-board cap is proven below.
        Case("BT_159", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(game.Player2, "BT_159t") == 3, "three Huntresses land for the opponent");
            Check(CountOnBoard(p, "BT_159") == 1 && CountOnBoard(p, "BT_159t") == 0,
                "the Escapee lands alone on your own board");
        });

        // Rustsworn Cultist — the other friendly minions take the Demon Deathrattle and the Cultist
        // leaves itself unarmed; the summon is proven in the edge section.
        Case("BT_160", CardClass.WARRIOR, (game, p, staged) => {
            var left = Core2026Proof.Summon(p, "CS2_182");
            var right = Core2026Proof.Summon(p, "CS2_182");
            Play(game, staged);
            Check(left.AppliedEnchantments?.Any(e => e.Card.Id == "BT_160e") == true &&
                  right.AppliedEnchantments?.Any(e => e.Card.Id == "BT_160e") == true,
                "Rustsworn Cultist arms the other friendly minions");
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_160")
                      .AppliedEnchantments?.Any(e => e.Card.Id == "BT_160e") != true,
                "the Cultist leaves itself unarmed");
        });

        // Replicat-o-tron — the body lands; the end-of-turn copy is proven in the edge section.
        Case("BT_190", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_190") == 1, "Replicat-o-tron lands");
        });

        // Frozen Shadoweaver — an enemy target takes the Freeze; with no target available the optional
        // Battlecry simply stays quiet.
        Case("BT_714", CardClass.WARRIOR, (game, p, staged) => {
            var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
            Play(game, staged, enemy);
            Check(enemy.IsFrozen, "Frozen Shadoweaver freezes an enemy");
        });

        // Bonechewer Brawler — Taunt from the card data; the damage trigger is proven below.
        Case("BT_715", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_715").HasTaunt,
                "Bonechewer Brawler has Taunt");
        });

        // Bonechewer Vanguard — Taunt from the card data; the damage trigger is proven below.
        Case("BT_716", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_716").HasTaunt,
                "Bonechewer Vanguard has Taunt");
        });

        // Burrowing Scorpid — 2 damage to a surviving target leaves the Scorpid visible; the lethal-hit
        // Stealth is proven in the edge section.
        Case("BT_717", CardClass.WARRIOR, (game, p, staged) => {
            var target = Core2026Proof.Summon(game.Player2, "CS2_182");
            target.Health = 30;
            Play(game, staged, target);
            Check(target.Damage == 2, "Burrowing Scorpid deals 2 damage");
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_717")[GameTag.STEALTH] == 0,
                "a surviving target leaves the Scorpid visible");
        });

        // Ruststeed Raider — Taunt and Rush from the card data plus the one-turn +4 Attack Battlecry.
        Case("BT_720", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            var raider = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_720");
            Check(raider.HasTaunt && raider.IsRush, "Ruststeed Raider has Taunt and Rush");
            Check(raider.AttackDamage == raider.Card.ATK + 4, "Ruststeed Raider gains +4 Attack this turn");
        });
    }

    // Replicat-o-tron: at the end of the turn one random adjacent neighbor becomes an exact copy of the
    // buffed, wounded Tron — stats, damage and enchantments all ride along — and the fresh copy never
    // transforms again on the same turn end (exactly one Yeti is left beside the two Trons).
    private static void ReplicatOTronCopiesItselfIntoANeighborWithoutChaining()
    {
        var game = NewGame(CardClass.WARRIOR, 137);
        var p = game.Player1;
        var tron = Core2026Proof.Summon(p, "BT_190");
        var left = Core2026Proof.Summon(p, "CS2_182");
        var right = Core2026Proof.Summon(p, "CS2_182");
        Generic.AddEnchantmentBlock(game, Cards.FromId("BT_715e"), tron, tron);
        tron.TakeDamage(tron, 1);
        Check(tron.AttackDamage == tron.Card.ATK + 2 && tron.Damage == 1,
            "the Tron is buffed and wounded before the turn ends");

        Check(game.Process(EndTurnTask.Any(p)), "the turn ends");

        var trons = p.BoardZone.Slots.OfType<Minion>().Where(m => m.Card.Id == "BT_190").ToArray();
        Check(trons.Length == 2, "exactly one neighbor becomes a second Replicat-o-tron (no chain trigger)");
        Check(p.BoardZone.Slots.OfType<Minion>().Count(m => m.Card.Id == "CS2_182") == 1,
            "the other neighbor stays a Yeti");
        var copy = trons.Single(m => m != tron);
        Check(copy.AttackDamage == tron.AttackDamage && copy.Health == tron.Health && copy.Damage == tron.Damage,
            "the copy matches the Tron's buffed stats and damage");
        Check(copy.AppliedEnchantments?.Any(e => e.Card.Id == "BT_715e") == true,
            "the copy carries the Tron's enchantment");
    }

    // The Bonechewers stack +2 Attack on every hit they take; the enchantment lands on the damaged body
    // itself and the wounds stay on the board.
    private static void BonechewersStackAttackOnEveryHit()
    {
        var game = NewGame(CardClass.WARRIOR, 149);
        var p = game.Player1;
        var brawler = Core2026Proof.Summon(p, "BT_715");
        var vanguard = Core2026Proof.Summon(p, "BT_716");
        brawler.Health = 10;

        brawler.TakeDamage(brawler, 1);
        Check(brawler.AttackDamage == brawler.Card.ATK + 2, "the Brawler gains +2 Attack when damaged");
        brawler.TakeDamage(brawler, 1);
        Check(brawler.AttackDamage == brawler.Card.ATK + 4, "the Brawler stacks +2 Attack per damage event");

        vanguard.TakeDamage(vanguard, 2);
        Check(vanguard.AttackDamage == vanguard.Card.ATK + 2, "the Vanguard gains +2 Attack when damaged");
        Check(brawler.Health == 8 && vanguard.Health == vanguard.Card.Health - 2,
            "both bodies keep their wounds");
    }

    // Burrowing Scorpid: the 2 damage hides the Scorpid only when it kills its target — a surviving
    // target leaves it visible.
    private static void BurrowingScorpidHidesOnlyOnALethalHit()
    {
        var game = NewGame(CardClass.WARRIOR, 155);
        var p = game.Player1;
        var weak = Core2026Proof.Summon(game.Player2, "CS2_182");
        weak.Health = 1;
        Play(game, AddToHand(p, "BT_717"), weak);
        var scorpid = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_717");
        Check(weak.IsDead, "the 2 damage kills the 1-Health target");
        Check(scorpid[GameTag.STEALTH] == 1, "the Scorpid gains Stealth when the target dies");

        var survives = NewGame(CardClass.WARRIOR, 157);
        var s = survives.Player1;
        var sturdy = Core2026Proof.Summon(survives.Player2, "CS2_182");
        sturdy.Health = 30;
        Play(survives, AddToHand(s, "BT_717"), sturdy);
        var visible = s.BoardZone.Interactable.Single(m => m.Card.Id == "BT_717");
        Check(sturdy.Damage == 2 && !sturdy.IsDead, "the 2 damage leaves the sturdy target alive");
        Check(visible[GameTag.STEALTH] == 0, "the Scorpid stays visible when the target survives");
    }

    // Terrorguard Escapee: the three Huntresses respect the opponent's board — with five enemies already
    // down only two fit, and the game keeps running.
    private static void TerrorguardEscapeeCapsHuntressesAtAFullEnemyBoard()
    {
        var game = NewGame(CardClass.WARRIOR, 161);
        var p = game.Player1;
        for (int i = 0; i < 5; i++)
            Core2026Proof.Summon(game.Player2, "CS2_182");
        Play(game, AddToHand(p, "BT_159"));
        Check(CountOnBoard(game.Player2, "BT_159t") == 2, "only two Huntresses fit on the crowded enemy board");
        Check(game.Player2.BoardZone.CountInteractable() == 7, "the enemy board caps at seven minions");
        Check(game.State == State.RUNNING, "the game keeps running after the capped summon");
    }

    // Rustsworn Cultist: the Demon Deathrattle it grants actually fires — a killed armed minion leaves a
    // 1/1 Rusted Devil behind.
    private static void RustswornCultistArmsOtherMinionsWithADemonDeathrattle()
    {
        var game = NewGame(CardClass.WARRIOR, 165);
        var p = game.Player1;
        var armed = Core2026Proof.Summon(p, "CS2_182");
        Play(game, AddToHand(p, "BT_160"));
        var cultist = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_160");
        Check(armed.AppliedEnchantments?.Any(e => e.Card.Id == "BT_160e") == true,
            "the Yeti takes the Demon Deathrattle");
        Check(cultist.AppliedEnchantments?.Any(e => e.Card.Id == "BT_160e") != true,
            "the Cultist leaves itself unarmed");
        Core2026Proof.Kill(game, armed);
        Check(CountOnBoard(p, "BT_160t") == 1, "the armed Yeti summons a 1/1 Demon on death");
    }

    // The Vilefiend sleeps two turns, then wakes with its printed Rush from the card data.
    private static void ImprisonedVilefiendAwakensWithRush()
    {
        var game = NewGame(CardClass.WARRIOR, 173);
        var p = game.Player1;
        var vilefiend = Core2026Proof.Summon(p, "BT_156");
        Check(vilefiend.IsDormant, "Imprisoned Vilefiend sleeps for 2 turns");
        DormantRules.Accelerate(vilefiend, 2);
        Check(!vilefiend.IsDormant, "the Vilefiend awakens after 2 turns");
        Check(vilefiend.IsRush, "the awakened Vilefiend has Rush from the card data");
    }
}