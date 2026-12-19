using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the Ashes of Outland (BT) Warrior module, plus edge proofs for the
/// mechanics that only show up across cards or board states: Bladestorm's repeat-until-death pulses (and
/// their clean stops on an empty or Immune board), the Imprisoned Gan'arg awakening that equips a Fiery War
/// Axe, the Corsair Cache weapon draw with its +1/+1, the Bloodboil Brute per-damaged-minion discount, the
/// Bonechewer Raider's damaged-minion battlecry gate and the Scrap Golem's Attack-as-Armor deathrattle.
/// Registered through <c>BlackTempleCards</c>; the orchestrator wires <c>BtWarriorProof.Run</c> into
/// <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtWarriorProof
{
    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.Slots.OfType<Minion>().Count(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        WarriorCases();
        BladestormRepeatsUntilAMinionDies();
        BladestormStopsCleanlyOnAnEmptyBoard();
        BladestormStopsCleanlyOnAnImmuneBoard();
        ImprisonedGanargAwakensAndEquipsAFieryWarAxe();
        CorsairCacheDrawsAWeaponAndBuffsIt();
        BloodboilBruteDiscountsPerDamagedMinionOnBothBoards();
        BonechewerRaiderBuffsOnlyWithADamagedMinion();
        ScrapGolemArmorsWithItsBuffedAttack();
        Console.WriteLine("PASS Black Temple Warrior Wild Wave 7");
    }

    private static void WarriorCases()
    {
        // Bladestorm — the first pulse kills the 1-Health body and the loop stops there.
        Case("BT_117", CardClass.WARRIOR, (game, p, staged) => {
            var weak = Core2026Proof.Summon(game.Player2, "CS2_182");
            weak.Health = 1;
            var sturdy = Core2026Proof.Summon(p, "CS2_182");
            sturdy.Health = 30;
            Play(game, staged);
            Check(CountOnBoard(game.Player2, "CS2_182") == 0, "Bladestorm kills the 1-Health minion");
            Check(sturdy.Damage == 1 && !sturdy.IsDead, "Bladestorm stops after the first death");
        });

        // Warmaul Challenger — the body lands; the shared CORE battle-to-the-death is proven by the CORE suite.
        Case("BT_120", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_120") == 1, "Warmaul Challenger lands");
        });

        // Imprisoned Gan'arg — the Dormant sleeper; the awakening equip is proven in the edge section.
        Case("BT_121", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_121").IsDormant,
                "Imprisoned Gan'arg enters dormant");
        });

        // Corsair Cache — the staged deck Weapon is drawn and takes the +1/+1.
        Case("BT_124", CardClass.WARRIOR, (game, p, staged) => {
            Entity.FromCard(p, Cards.FromId("CS2_106"), zone: p.DeckZone);
            Play(game, staged);
            var weapon = p.HandZone.OfType<Weapon>().Single();
            Check(weapon.Card.Id == "CS2_106" &&
                  weapon.AttackDamage == Cards.FromId("CS2_106").ATK + 1 &&
                  weapon.Durability == Cards.FromId("CS2_106").Tags[GameTag.DURABILITY] + 1,
                "Corsair Cache draws the Weapon and gives it +1/+1");
        });

        // Bloodboil Brute — Rush from the card data; the cost discount is proven in the edge section.
        Case("BT_138", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            var brute = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_138");
            Check(brute.IsRush, "Bloodboil Brute lands with Rush");
        });

        // Bonechewer Raider — the unbuffed body on an empty board; the battlecry gate is proven in the
        // edge section.
        Case("BT_140", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            var raider = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_140");
            Check(raider.AppliedEnchantments?.Any(e => e.Card.Id == "BT_140e") != true,
                "Bonechewer Raider stays unbuffed on an empty board");
        });

        // Sword and Board — 2 damage to the target and 2 Armor for the hero.
        Case("BT_233", CardClass.WARRIOR, (game, p, staged) => {
            var target = Core2026Proof.Summon(game.Player2, "CS2_182");
            target.Health = 30;
            Play(game, staged, target);
            Check(target.Damage == 2, "Sword and Board deals 2 to its target");
            Check(p.Hero.Armor == 2, "Sword and Board gains 2 Armor");
        });

        // Scrap Golem — Taunt from the card data; the Armor deathrattle is proven in the edge section.
        Case("BT_249", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            var golem = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_249");
            Check(golem[GameTag.TAUNT] == 1, "Scrap Golem lands with Taunt");
        });
    }

    // Two pulses land before the 2-Health minion dies: the first pulse spares everyone, the second kills.
    private static void BladestormRepeatsUntilAMinionDies()
    {
        var game = NewGame(CardClass.WARRIOR, 83);
        var p = game.Player1;
        var weak = Core2026Proof.Summon(game.Player2, "CS2_182");
        weak.Health = 2;
        var sturdy = Core2026Proof.Summon(p, "CS2_182");
        sturdy.Health = 4;
        Play(game, AddToHand(p, "BT_117"));
        Check(CountOnBoard(game.Player2, "CS2_182") == 0, "the second pulse kills the 2-Health minion");
        Check(sturdy.Damage == 2 && !sturdy.IsDead, "both pulses land before the death stops the loop");
    }

    // An empty board runs zero pulses and leaves the game untouched.
    private static void BladestormStopsCleanlyOnAnEmptyBoard()
    {
        var game = NewGame(CardClass.WARRIOR, 89);
        var p = game.Player1;
        Play(game, AddToHand(p, "BT_117"));
        Check(!p.BoardZone.AnyInteractable() && !game.Player2.BoardZone.AnyInteractable(),
            "Bladestorm on an empty board leaves both boards empty");
        Check(game.State == State.RUNNING, "the game keeps running after the empty-board Bladestorm");
    }

    // An Immune board takes no damage from any pulse and stops cleanly at the safety cap.
    private static void BladestormStopsCleanlyOnAnImmuneBoard()
    {
        var game = NewGame(CardClass.WARRIOR, 97);
        var p = game.Player1;
        var friendly = Core2026Proof.Summon(p, "CS2_182");
        friendly.Health = 30;
        friendly[GameTag.IMMUNE] = 1;
        var foe = Core2026Proof.Summon(game.Player2, "CS2_182");
        foe.Health = 30;
        foe[GameTag.IMMUNE] = 1;
        Play(game, AddToHand(p, "BT_117"));
        Check(friendly.Damage == 0 && foe.Damage == 0, "Immune minions take no damage from Bladestorm");
        Check(!friendly.IsDead && !foe.IsDead, "the Immune board survives every pulse");
        Check(game.State == State.RUNNING, "the Immune board stops cleanly at the safety cap");
    }

    // The Gan'arg sleeps two turns, then wakes and equips the 3/2 Fiery War Axe.
    private static void ImprisonedGanargAwakensAndEquipsAFieryWarAxe()
    {
        var game = NewGame(CardClass.WARRIOR, 101);
        var p = game.Player1;
        var ganarg = Core2026Proof.Summon(p, "BT_121");
        Check(ganarg.IsDormant, "Imprisoned Gan'arg sleeps for 2 turns");
        Check(p.Hero.Weapon == null, "no weapon before the awakening");
        DormantRules.Accelerate(ganarg, 2);
        Check(!ganarg.IsDormant, "the Gan'arg awakens after 2 turns");
        Check(p.Hero.Weapon != null && p.Hero.Weapon.Card.Id == "CS2_106",
            "the awakened Gan'arg equips the 3/2 Fiery War Axe");
    }

    // The Cache draws the deck's only Weapon into hand and the drawn axe takes the +1/+1.
    private static void CorsairCacheDrawsAWeaponAndBuffsIt()
    {
        var game = NewGame(CardClass.WARRIOR, 103);
        var p = game.Player1;
        Entity.FromCard(p, Cards.FromId("CS2_106"), zone: p.DeckZone);
        Play(game, AddToHand(p, "BT_124"));
        var weapon = p.HandZone.OfType<Weapon>().Single();
        Check(weapon.Card.Id == "CS2_106", "Corsair Cache draws the deck's only Weapon");
        Check(weapon.AttackDamage == Cards.FromId("CS2_106").ATK + 1, "the drawn Weapon takes +1 Attack");
        Check(weapon.Durability == Cards.FromId("CS2_106").Tags[GameTag.DURABILITY] + 1, "the drawn Weapon takes +1 Durability");
        Check(weapon.AppliedEnchantments?.Any(e => e.Card.Id == "BT_124e") == true,
            "the drawn Weapon carries the +1/+1");
    }

    // The Brute keeps its printed price on a clean board and loses 1 per damaged minion on either board.
    private static void BloodboilBruteDiscountsPerDamagedMinionOnBothBoards()
    {
        int printed = Cards.FromId("BT_138").Cost;

        var quiet = NewGame(CardClass.WARRIOR, 107).Player1;
        Check(AddToHand(quiet, "BT_138").Cost == printed,
            "Bloodboil Brute keeps its printed Cost with no damaged minions");

        var crowded = NewGame(CardClass.WARRIOR, 109).Player1;
        var hurt = Core2026Proof.Summon(crowded, "CS2_182");
        hurt.TakeDamage(hurt, 1);
        var hurtFoe = Core2026Proof.Summon(crowded.Opponent, "CS2_182");
        hurtFoe.TakeDamage(hurtFoe, 1);
        Core2026Proof.Summon(crowded, "CS2_182");
        Check(AddToHand(crowded, "BT_138").Cost == Math.Max(0, printed - 2),
            "Bloodboil Brute discounts 1 per damaged minion on both boards");
    }

    // The Raider's Battlecry stays silent on a clean board and fires with +1/+1 and Rush once a minion is
    // damaged.
    private static void BonechewerRaiderBuffsOnlyWithADamagedMinion()
    {
        var quiet = NewGame(CardClass.WARRIOR, 113);
        var q = quiet.Player1;
        Play(quiet, AddToHand(q, "BT_140"));
        var plain = q.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_140");
        Check(plain.AppliedEnchantments?.Any(e => e.Card.Id == "BT_140e") != true,
            "Bonechewer Raider stays unbuffed with no damaged minion");
        Check(plain.AttackDamage == Cards.FromId("BT_140").ATK && !plain.IsRush,
            "the unbuffed Raider keeps its printed stats and no Rush");

        var game = NewGame(CardClass.WARRIOR, 127);
        var p = game.Player1;
        var hurt = Core2026Proof.Summon(p, "CS2_182");
        hurt.TakeDamage(hurt, 1);
        Play(game, AddToHand(p, "BT_140"));
        var raider = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_140");
        Check(raider.AppliedEnchantments?.Any(e => e.Card.Id == "BT_140e") == true,
            "the damaged minion wakes the Raider's Battlecry");
        Check(raider.AttackDamage == Cards.FromId("BT_140").ATK + 1 &&
              raider.Health == Cards.FromId("BT_140").Health + 1,
            "the Raider takes +1/+1");
        Check(raider.IsRush, "the Raider gains Rush");
    }

    // The golem's Deathrattle arms its owner with the golem's (buffed) Attack.
    private static void ScrapGolemArmorsWithItsBuffedAttack()
    {
        var game = NewGame(CardClass.WARRIOR, 131);
        var p = game.Player1;
        var golem = Core2026Proof.Summon(p, "BT_249");
        golem.AttackDamage += 2;
        int attack = golem.AttackDamage;
        Core2026Proof.Kill(game, golem);
        Check(p.Hero.Armor == attack, "the Deathrattle armors the owner with the golem's Attack");
    }
}