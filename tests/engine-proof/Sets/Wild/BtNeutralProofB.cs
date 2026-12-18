using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the Ashes of Outland (BT) Neutral module B, plus edge proofs for
/// the mechanics that only show up across turns, boards or the shared damage pipeline: Blistering Rot's
/// end-of-turn stat-copying summon (the fresh Rot matches the buffed, wounded source), Soulbound
/// Ashtongue mirroring its wounds onto its owner's hero, Waste Warden splashing through every minion
/// that shares the target's printed type on both boards while skipping typeless ones, Overconfident
/// Orc's Restless full-Health +2 Attack aura, Infectious Sporeling transforming its living victims
/// into plain Sporelings, and Mo'arg Artificer doubling spell damage on minions (4x with two, the
/// hero untouched). Registered through <c>BtNeutralCardsB</c> (wired into <c>BlackTempleCards</c> as
/// phases land); the orchestrator wires <c>BtNeutralProofB.Run</c> into <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtNeutralProofB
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
        BlisteringRotSummonsARotMatchingTheBuffedStats();
        SoulboundAshtongueMirrorsItsWoundsOntoItsHero();
        WasteWardenSplashesThroughTheTargetTypeOnBothBoards();
        OverconfidentOrcOnlyHasItsBonusAttackAtFullHealth();
        InfectiousSporelingTransformsItsSurvivingVictim();
        MoargArtificerDoublesSpellDamageOnMinions();
        Console.WriteLine("PASS Black Temple Neutral B Wild Wave 7");
    }

    private static void NeutralCases()
    {
        // Blistering Rot — the 1/2 lands; the end-of-turn stat copy is proven in the edge section.
        Case("BT_721", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_721") == 1, "Blistering Rot lands");
        });

        // Guardian Augmerchant — the target takes 1 damage and keeps Divine Shield.
        Case("BT_722", CardClass.WARRIOR, (game, p, staged) => {
            var target = Core2026Proof.Summon(game.Player2, "CS2_182");
            target.Health = 30;
            Play(game, staged, target);
            Check(target.Damage == 1, "Guardian Augmerchant deals 1 damage");
            Check(target.HasDivineShield, "the surviving target gains Divine Shield");
        });

        // Rocket Augmerchant — the target takes 1 damage and gains Rush.
        Case("BT_723", CardClass.WARRIOR, (game, p, staged) => {
            var target = Core2026Proof.Summon(game.Player2, "CS2_182");
            target.Health = 30;
            Play(game, staged, target);
            Check(target.Damage == 1, "Rocket Augmerchant deals 1 damage");
            Check(target.IsRush, "the surviving target gains Rush");
        });

        // Ethereal Augmerchant — the target takes 1 damage and takes Spell Damage +1.
        Case("BT_724", CardClass.WARRIOR, (game, p, staged) => {
            var target = Core2026Proof.Summon(game.Player2, "CS2_182");
            target.Health = 30;
            Play(game, staged, target);
            Check(target.Damage == 1, "Ethereal Augmerchant deals 1 damage");
            Check(target.AppliedEnchantments?.Any(e => e.Card.Id == "BT_724e") == true,
                "the surviving target gains Spell Damage +1");
        });

        // Dragonmaw Sky Stalker — the 5/6 lands and its Deathrattle leaves the 3/4 Dragonrider behind.
        Case("BT_726", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_726"));
            var rider = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_726t");
            Check(rider.AttackDamage == 3 && rider.Health == 4, "the Deathrattle leaves a 3/4 Dragonrider");
        });

        // Soulbound Ashtongue — the 1/4 lands; the damage mirror is proven in the edge section.
        Case("BT_727", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_727") == 1, "Soulbound Ashtongue lands");
        });

        // Disguised Wanderer — the 3/3 lands and its Deathrattle leaves the 9/1 Inquisitor behind.
        Case("BT_728", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_728"));
            var inquisitor = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_728t");
            Check(inquisitor.AttackDamage == 9 && inquisitor.Health == 1, "the Deathrattle leaves a 9/1 Inquisitor");
        });

        // Waste Warden — the 3/3 lands and the target takes 3; the tribe splash is proven below.
        Case("BT_729", CardClass.WARRIOR, (game, p, staged) => {
            var target = Core2026Proof.Summon(game.Player2, "CS2_182");
            target.Health = 30;
            Play(game, staged, target);
            Check(target.Damage == 3, "Waste Warden deals 3 damage to the target");
        });

        // Overconfident Orc — Taunt from the card data plus the full-Health +2 Attack.
        Case("BT_730", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            var orc = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_730");
            Check(orc.HasTaunt, "Overconfident Orc has Taunt");
            Check(orc.AttackDamage == orc.Card.ATK + 2, "the Orc has +2 Attack at full Health");
        });

        // Infectious Sporeling — the 1/2 lands; the transform is proven in the edge section.
        Case("BT_731", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_731") == 1, "Infectious Sporeling lands");
        });

        // Scavenging Shivarra — the 6 damage splits across the other minions; the total is fixed.
        Case("BT_732", CardClass.WARRIOR, (game, p, staged) => {
            var left = Core2026Proof.Summon(p, "CS2_182");
            var right = Core2026Proof.Summon(game.Player2, "CS2_182");
            left.Health = 30;
            right.Health = 30;
            Play(game, staged);
            Check(left.Damage + right.Damage == 6, "the 6 damage splits among the other minions");
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_732").Damage == 0,
                "the Shivarra itself is not hit");
        });

        // Mo'arg Artificer — the 2/4 lands; the spell-damage doubling is proven in the edge section.
        Case("BT_733", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_733") == 1, "Mo'arg Artificer lands");
        });

        // Supreme Abyssal — the 12/12 lands and cannot attack heroes.
        Case("BT_734", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            var abyssal = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_734");
            Check(abyssal.CantAttackHeroes, "Supreme Abyssal cannot attack heroes");
        });
    }

    // Blistering Rot: at the end of the turn a fresh Rot copies the buffed, wounded stats of the
    // source — the current Attack onto Attack, the current Health onto both Health and MaxHealth.
    private static void BlisteringRotSummonsARotMatchingTheBuffedStats()
    {
        var game = NewGame(CardClass.WARRIOR, 137);
        var p = game.Player1;
        var rot = Core2026Proof.Summon(p, "BT_721");
        Generic.AddEnchantmentBlock(game, Cards.FromId("BT_715e"), rot, rot);
        rot.TakeDamage(rot, 1);
        Check(rot.AttackDamage == rot.Card.ATK + 2 && rot.Health == rot.Card.Health - 1,
            "the Rot is buffed and wounded before the turn ends");

        Check(game.Process(EndTurnTask.Any(p)), "the turn ends");

        var token = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_721t");
        Check(token.AttackDamage == rot.AttackDamage, "the summoned Rot copies the buffed Attack");
        Check(token.Health == rot.Health && token.BaseHealth == rot.Health,
            "the summoned Rot copies the current Health as both Health and MaxHealth");
    }

    // Soulbound Ashtongue: the wounds it takes ride along to its owner's hero, one mirror per hit.
    private static void SoulboundAshtongueMirrorsItsWoundsOntoItsHero()
    {
        var game = NewGame(CardClass.WARRIOR, 141);
        var p = game.Player1;
        var ashtongue = Core2026Proof.Summon(p, "BT_727");
        int heroHealth = p.Hero.Health;
        ashtongue.TakeDamage(ashtongue, 2);
        Check(ashtongue.Damage == 2, "the Ashtongue keeps its wounds");
        Check(p.Hero.Health == heroHealth - 2, "the hero mirrors the damage the Ashtongue took");
    }

    // Waste Warden: 3 damage to the target and to every other interactable minion on either board
    // that shares the target's printed type; the typeless Yetis and the typeless Warden are skipped.
    private static void WasteWardenSplashesThroughTheTargetTypeOnBothBoards()
    {
        var game = NewGame(CardClass.WARRIOR, 143);
        var p = game.Player1;
        var enemy = game.Player2;
        var enemyDemon = Core2026Proof.Summon(enemy, "BT_732");
        var friendlyDemon = Core2026Proof.Summon(p, "BT_732");
        var enemyYeti = Core2026Proof.Summon(enemy, "CS2_182");
        var friendlyYeti = Core2026Proof.Summon(p, "CS2_182");
        foreach (var minion in new[] { enemyDemon, friendlyDemon, enemyYeti, friendlyYeti })
            minion.Health = 30;

        Play(game, AddToHand(p, "BT_729"), enemyDemon);

        Check(enemyDemon.Damage == 3, "the target takes 3 damage");
        Check(friendlyDemon.Damage == 3, "the friendly Demon of the same type takes 3 damage");
        Check(enemyYeti.Damage == 0 && friendlyYeti.Damage == 0, "the typeless Yetis are skipped");
    }

    // Overconfident Orc: the Restless self-aura holds +2 Attack only while undamaged — one wound
    // drops it back to the printed Attack.
    private static void OverconfidentOrcOnlyHasItsBonusAttackAtFullHealth()
    {
        var game = NewGame(CardClass.WARRIOR, 145);
        var p = game.Player1;
        Play(game, AddToHand(p, "BT_730"));
        var orc = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_730");
        Check(orc.HasTaunt, "Overconfident Orc has Taunt from the card data");
        Check(orc.AttackDamage == orc.Card.ATK + 2, "the Orc has +2 Attack at full Health");
        orc.TakeDamage(orc, 1);
        game.DeathProcessingAndAuraUpdate();
        Check(orc.AttackDamage == orc.Card.ATK, "the Orc drops to its printed Attack when damaged");
    }

    // Infectious Sporeling: a minion that survives the Sporeling's hit is replaced by a plain
    // Sporeling in the same board slot; the fresh body carries no wounds.
    private static void InfectiousSporelingTransformsItsSurvivingVictim()
    {
        var game = NewGame(CardClass.WARRIOR, 147);
        var p = game.Player1;
        var sporeling = Core2026Proof.Summon(p, "BT_731");
        var victim = Core2026Proof.Summon(game.Player2, "CS2_182");
        victim.TakeDamage(sporeling, 1);
        Check(victim.Damage == 1 && !victim.IsDead, "the victim survives the Sporeling's hit");
        var transformed = game.Player2.BoardZone.Interactable.Single(m => m.Card.Id == "BT_731");
        Check(!ReferenceEquals(transformed, victim), "the victim was replaced by a fresh Infectious Sporeling");
        Check(transformed.AttackDamage == transformed.Card.ATK && transformed.Health == transformed.Card.Health,
            "the fresh Sporeling is a plain 1/2");
    }

    // Mo'arg Artificer: the shared spell-damage pipeline doubles spell damage on minions — once per
    // interactable Mo'arg on either board (two stack to 4x) — while the hero keeps the printed amount.
    private static void MoargArtificerDoublesSpellDamageOnMinions()
    {
        var game = NewGame(CardClass.MAGE, 149);
        var p = game.Player1;
        Core2026Proof.Summon(p, "BT_733");
        var yeti = Core2026Proof.Summon(game.Player2, "CS2_182");
        yeti.Health = 30;
        p.BaseMana = 10;
        p.UsedMana = 0;
        Play(game, AddToHand(p, "CS2_029"), yeti);
        Check(yeti.Damage == 12, "one Mo'arg Artificer doubles the Fireball to 12");

        Core2026Proof.Summon(p, "BT_733");
        var yeti2 = Core2026Proof.Summon(game.Player2, "CS2_182");
        yeti2.Health = 30;
        p.BaseMana = 10;
        p.UsedMana = 0;
        Play(game, AddToHand(p, "CS2_029"), yeti2);
        Check(yeti2.Damage == 24, "two Mo'arg Artificers stack the Fireball to 24");

        p.BaseMana = 10;
        p.UsedMana = 0;
        Play(game, AddToHand(p, "CS2_029"), game.Player2.Hero);
        Check(game.Player2.Hero.Health == 24, "the hero takes the undoubled Fireball");
    }
}