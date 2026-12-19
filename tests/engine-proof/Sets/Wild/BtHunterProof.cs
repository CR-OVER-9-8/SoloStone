using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the Ashes of Outland (BT) Hunter module, plus edge proofs for the
/// mechanics that only show up across turns or board states: the Nagrand Slam Clefthoof volley (including the
/// board-space branch), the Pack Tactics secret answer, the Imprisoned Felmaw awakening attack, the Mok'Nathal
/// Lion's copied Deathrattle and the Scavenger's Ingenuity Beast draw. Registered through <c>BlackTempleCards</c>;
/// the orchestrator wires <c>BtHunterProof.Run</c> into <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtHunterProof
{
    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.Slots.OfType<Minion>().Count(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        HunterCases();
        NagrandSlamSummonsAndAttacks();
        PackTacticsSecretSummonsPackmateOnAttack();
        ImprisonedFelmawAwakensAndAttacks();
        MokNathalLionCopiesDeathrattleAndTriggersIt();
        ScavengersIngenuityDrawsNothingWithoutBeasts();
        Console.WriteLine("PASS Black Temple Hunter Wild Wave 7");
    }

    private static void HunterCases()
    {
        // Nagrand Slam — four Clefthoofs land; the forced volley is proven in the edge section.
        Case("BT_163", CardClass.HUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_163t") == 4, "Nagrand Slam summons four Clefthoofs");
        });

        // Augmented Porcupine — with no enemy minions the whole Deathrattle lands on the enemy hero.
        Case("BT_201", CardClass.HUNTER, (game, p, staged) => {
            Play(game, staged);
            var porcupine = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_201");
            int attack = porcupine.AttackDamage;
            Core2026Proof.Kill(game, porcupine);
            Check(game.Player2.Hero.Health == 30 - attack, "Augmented Porcupine splits its Attack among the enemies");
        });

        // Helboar — the only hand Beast takes the +1/+1.
        Case("BT_202", CardClass.HUNTER, (game, p, staged) => {
            var boar = (Minion)AddToHand(p, "CS2_171");
            int atk = boar.AttackDamage, hp = boar.Health;
            Play(game, staged);
            var helboar = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_202");
            Core2026Proof.Kill(game, helboar);
            Check(boar.AttackDamage == atk + 1 && boar.Health == hp + 1, "Helboar's Deathrattle gives a hand Beast +1/+1");
        });

        // Pack Tactics — the secret settles into the secret slot; the attack answer is proven in the edge section.
        Case("BT_203", CardClass.HUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(p.SecretZone.Single().Card.Id == "BT_203", "Pack Tactics settles as a secret");
        });

        // Scrap Shot — 3 damage to the target and the only hand Beast gets +3/+3.
        Case("BT_205", CardClass.HUNTER, (game, p, staged) => {
            var boar = (Minion)AddToHand(p, "CS2_171");
            var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
            enemy.Health = 10;
            int atk = boar.AttackDamage, hp = boar.Health;
            Play(game, staged, enemy);
            Check(enemy.Damage == 3, "Scrap Shot deals 3 damage to its target");
            Check(boar.AttackDamage == atk + 3 && boar.Health == hp + 3, "Scrap Shot gives a hand Beast +3/+3");
        });

        // Imprisoned Felmaw — Dormant sleeper; the awakening attack is proven in the edge section.
        Case("BT_211", CardClass.HUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_211").IsDormant,
                "Imprisoned Felmaw enters dormant");
        });

        // Mok'Nathal Lion — Rush body and the copied Deathrattle flag; the trigger is proven in the edge section.
        Case("BT_212", CardClass.HUNTER, (game, p, staged) => {
            var hoarder = Core2026Proof.Summon(p, "EX1_096");
            Play(game, staged, hoarder);
            var lion = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_212");
            Check(lion.IsRush, "Mok'Nathal Lion lands with Rush");
            Check(lion.HasDeathrattle, "Mok'Nathal Lion copies the friendly Deathrattle");
        });

        // Scavenger's Ingenuity — one seeded Beast is the random draw and takes the +3/+3.
        Case("BT_213", CardClass.HUNTER, (game, p, staged) => {
            Entity.FromCard(p, Cards.FromId("CS2_171"), zone: p.DeckZone);
            Play(game, staged);
            var boar = p.HandZone.OfType<Minion>().Single(m => m.Card.Id == "CS2_171");
            Check(boar.AttackDamage == 4 && boar.Health == 4, "Scavenger's Ingenuity draws a Beast and gives it +3/+3");
        });
    }

    // The four Clefthoofs each swing at a random living enemy (only the hero is available here), and a crowded
    // board summons only as many Clefthoofs as there is room for.
    private static void NagrandSlamSummonsAndAttacks()
    {
        var game = NewGame(CardClass.HUNTER, 53);
        var p = game.Player1;
        Play(game, AddToHand(p, "BT_163"));
        Check(CountOnBoard(p, "BT_163t") == 4, "Nagrand Slam summons four Clefthoofs");
        Check(game.Player2.Hero.Health == 18, "every Clefthoof attacks a random enemy");

        var crowded = NewGame(CardClass.HUNTER, 61);
        var q = crowded.Player1;
        for (int i = 0; i < 5; i++) Core2026Proof.Summon(q, "CS2_182");
        Play(crowded, AddToHand(q, "BT_163"));
        Check(CountOnBoard(q, "BT_163t") == 2, "Nagrand Slam fills only the empty slots");
        Check(crowded.Player2.Hero.Health == 24, "only the summoned Clefthoofs attack");
    }

    // On the opponent's turn an enemy minion attacks a friendly Yeti: the secret answers with a 3/3 copy and
    // leaves the secret slot.
    private static void PackTacticsSecretSummonsPackmateOnAttack()
    {
        var game = NewGame(CardClass.HUNTER, 67);
        var p = game.Player1;
        var defender = Core2026Proof.Summon(p, "CS2_182");
        Play(game, AddToHand(p, "BT_203"));
        Core2026Proof.End(game);
        var attacker = Core2026Proof.Summon(game.Player2, "CS2_182");
        Core2026Proof.Attack(game, attacker, defender);
        var yetis = p.BoardZone.Slots.OfType<Minion>().Where(m => m.Card.Id == "CS2_182").ToArray();
        Check(yetis.Length == 2, "Pack Tactics summons a copy of the attacked minion");
        var packmate = yetis.Single(m => m.Id != defender.Id);
        Check(packmate.AttackDamage == 3 && packmate.Health == 3, "the Packmate copy is a 3/3");
        Check(!p.SecretZone.Any(s => s.Card.Id == "BT_203"), "the secret reveals itself and leaves the secret slot");
    }

    // The Felmaw sleeps two turns, then its awakening forces one random enemy attack (the hero only here).
    private static void ImprisonedFelmawAwakensAndAttacks()
    {
        var game = NewGame(CardClass.HUNTER, 71);
        var p = game.Player1;
        var felmaw = Core2026Proof.Summon(p, "BT_211");
        Check(felmaw.IsDormant, "Imprisoned Felmaw sleeps for 2 turns");
        DormantRules.Accelerate(felmaw, 2);
        Check(!felmaw.IsDormant, "the Felmaw awakens after 2 turns");
        Check(game.Player2.Hero.Health == 25, "the awakened Felmaw attacks a random enemy");
    }

    // The Lion copies Loot Hoarder's Deathrattle and the copy draws a card when the Lion dies.
    private static void MokNathalLionCopiesDeathrattleAndTriggersIt()
    {
        var game = NewGame(CardClass.HUNTER, 73);
        var p = game.Player1;
        var hoarder = Core2026Proof.Summon(p, "EX1_096");
        Play(game, AddToHand(p, "BT_212"), hoarder);
        var lion = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_212");
        Check(lion.HasDeathrattle, "the Lion carries the copied Deathrattle");
        int hand = p.HandZone.Count;
        Core2026Proof.Kill(game, lion);
        Check(p.HandZone.Count == hand + 1, "the copied Deathrattle draws a card when the Lion dies");
    }

    // A Beast-less deck draws nothing: the spell resolves and fizzles safely.
    private static void ScavengersIngenuityDrawsNothingWithoutBeasts()
    {
        var game = NewGame(CardClass.HUNTER, 83);
        var p = game.Player1;
        int deckBefore = p.DeckZone.Count;
        Play(game, AddToHand(p, "BT_213"));
        Check(p.DeckZone.Count == deckBefore && !p.HandZone.Any(),
            "Scavenger's Ingenuity draws nothing from a Beast-less deck");
    }
}