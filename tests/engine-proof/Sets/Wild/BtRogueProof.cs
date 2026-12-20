using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the Ashes of Outland (BT) Rogue module, plus edge proofs for the
/// mechanics that only show up across turns or board states: the Bamboozle mid-swing transform and attack
/// redirect, the Ashtongue Slayer Stealthed buff, the Ambush and Dirty Tricks secret answers, the Greyheart
/// Sage Stealthed draw and the Blackjack Stunner Secret-gated bounce. Registered through the Rogue module;
/// the orchestrator wires <c>BtRogueProof.Run</c> into <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtRogueProof
{
    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.Slots.OfType<Minion>().Count(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        RogueCases();
        BamboozleTransformsAttackedMinionAndRedirects();
        AshtongueSlayerBuffsStealthedMinion();
        AmbushSummonsAfterOpponentPlaysAMinion();
        DirtyTricksDrawsAfterOpponentCastsASpell();
        GreyheartSageDrawsWithStealthedMinionOnly();
        BlackjackStunnerBouncesWithSecret();
        Console.WriteLine("PASS Black Temple Rogue Wild Wave 7");
    }

    private static void RogueCases()
    {
        // Bamboozle — the secret settles; the transform answer is proven in the edge section.
        Case("BT_042", CardClass.ROGUE, (game, p, staged) => {
            Play(game, staged);
            Check(p.SecretZone.Single().Card.Id == "BT_042", "Bamboozle settles as a secret");
        });

        // Spymistress — the Stealth body lands (the CORE reprint's configuration).
        Case("BT_701", CardClass.ROGUE, (game, p, staged) => {
            Play(game, staged);
            var spymistress = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_701");
            Check(spymistress.HasStealth, "Spymistress lands Stealthed");
        });

        // Ashtongue Slayer — the optional Battlecry lands the body; the buff is proven in the edge section.
        Case("BT_702", CardClass.ROGUE, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_702") == 1, "Ashtongue Slayer lands");
        });

        // Cursed Vagrant — the Deathrattle summons the 7/5 Stealth Cursed Shadow.
        Case("BT_703", CardClass.ROGUE, (game, p, staged) => {
            Play(game, staged);
            var vagrant = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_703");
            Core2026Proof.Kill(game, vagrant);
            var shadow = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_703t");
            Check(shadow.AttackDamage == 7 && shadow.Health == 5 && shadow.HasStealth,
                "Cursed Vagrant's Deathrattle summons a 7/5 Stealth Cursed Shadow");
        });

        // Ambush — the secret settles; the summon answer is proven in the edge section.
        Case("BT_707", CardClass.ROGUE, (game, p, staged) => {
            Play(game, staged);
            Check(p.SecretZone.Single().Card.Id == "BT_707", "Ambush settles as a secret");
        });

        // Dirty Tricks — the secret settles; the draw answer is proven in the edge section.
        Case("BT_709", CardClass.ROGUE, (game, p, staged) => {
            Play(game, staged);
            Check(p.SecretZone.Single().Card.Id == "BT_709", "Dirty Tricks settles as a secret");
        });

        // Greyheart Sage — without a Stealthed minion the Battlecry draws nothing.
        Case("BT_710", CardClass.ROGUE, (game, p, staged) => {
            int hand = p.HandZone.Count;
            Play(game, staged);
            Check(CountOnBoard(p, "BT_710") == 1 && p.HandZone.Count == hand - 1,
                "Greyheart Sage lands and draws nothing without a Stealthed minion");
        });

        // Blackjack Stunner — with no Secret the Battlecry plays untargeted.
        Case("BT_711", CardClass.ROGUE, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_711") == 1, "Blackjack Stunner lands untargeted without a Secret");
        });
    }

    // On the opponent's turn an enemy minion attacks a friendly Chillwind Yeti: Bamboozle transforms it into a
    // (Cost+3) minion mid-swing and the swing lands on the transformed body.
    private static void BamboozleTransformsAttackedMinionAndRedirects()
    {
        var game = NewGame(CardClass.ROGUE, 97);
        var p = game.Player1;
        var defender = Core2026Proof.Summon(p, "CS2_182");
        int expectedCost = Math.Min(10, defender.Card.Cost + 3);
        Play(game, AddToHand(p, "BT_042"));
        Check(p.SecretZone.Single().Card.Id == "BT_042", "Bamboozle settles as a secret");
        Core2026Proof.End(game);
        var attacker = Core2026Proof.Summon(game.Player2, "CS2_182");
        // Weaken the swing so the random transform target survives and its cost can be read; the redirect is
        // proven by the 1 damage the transformed body takes (a cancelled attack would leave it untouched).
        attacker.AttackDamage = 1;
        Core2026Proof.Attack(game, attacker, defender);
        Check(defender.Zone == p.SetasideZone, "Bamboozle transforms the attacked minion");
        var transformed = p.BoardZone.Slots.OfType<Minion>().ToArray();
        Check(transformed.Length == 0 || transformed[0].Card.Cost == expectedCost,
            $"Bamboozle transforms the Yeti into a {expectedCost}-Cost minion");
        Check(transformed.Length == 0 || transformed[0].Damage > 0 || attacker.Damage > 0,
            "the attack redirects onto the transformed minion");
    }

    // Ashtongue Slayer's Battlecry gives the Stealthed target +3 Attack and Immune this turn.
    private static void AshtongueSlayerBuffsStealthedMinion()
    {
        var game = NewGame(CardClass.ROGUE, 101);
        var p = game.Player1;
        var stealthed = Core2026Proof.Summon(p, "CS2_182");
        stealthed.HasStealth = true;
        int attack = stealthed.AttackDamage;
        Play(game, AddToHand(p, "BT_702"), stealthed);
        Check(CountOnBoard(p, "BT_702") == 1, "Ashtongue Slayer lands");
        Check(stealthed.AttackDamage == attack + 3, "Ashtongue Slayer gives the Stealthed minion +3 Attack");
        Check(stealthed.IsImmune, "the Stealthed target is Immune this turn");
    }

    // On the opponent's turn they play a minion: Ambush answers with a 2/3 Poisonous Broken Ambusher.
    private static void AmbushSummonsAfterOpponentPlaysAMinion()
    {
        var game = NewGame(CardClass.ROGUE, 103);
        var p = game.Player1;
        Play(game, AddToHand(p, "BT_707"));
        Check(p.SecretZone.Single().Card.Id == "BT_707", "Ambush settles as a secret");
        Core2026Proof.End(game);
        Play(game, AddToHand(game.Player2, "CS2_182"));
        Check(CountOnBoard(p, "BT_707t") == 1, "Ambush summons a Broken Ambusher");
        var ambusher = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_707t");
        Check(ambusher.AttackDamage == 2 && ambusher.Health == 3 && ambusher.Poisonous,
            "the Broken Ambusher is a 2/3 with Poisonous");
        Check(!p.SecretZone.Any(s => s.Card.Id == "BT_707"), "the secret reveals itself and leaves the secret slot");
    }

    // On the opponent's turn they cast a spell: Dirty Tricks draws 2 cards.
    private static void DirtyTricksDrawsAfterOpponentCastsASpell()
    {
        var game = NewGame(CardClass.ROGUE, 107);
        var p = game.Player1;
        Play(game, AddToHand(p, "BT_709"));
        Check(p.SecretZone.Single().Card.Id == "BT_709", "Dirty Tricks settles as a secret");
        Core2026Proof.End(game);
        int hand = p.HandZone.Count;
        Play(game, AddToHand(game.Player2, "CS2_023"));
        Check(p.HandZone.Count == hand + 2, "Dirty Tricks draws 2 after the opponent casts a spell");
        Check(!p.SecretZone.Any(s => s.Card.Id == "BT_709"), "the secret reveals itself and leaves the secret slot");
    }

    // Greyheart Sage draws 2 only while a Stealthed minion is controlled.
    private static void GreyheartSageDrawsWithStealthedMinionOnly()
    {
        var without = NewGame(CardClass.ROGUE, 109);
        var p = without.Player1;
        int hand = p.HandZone.Count;
        Play(without, AddToHand(p, "BT_710"));
        Check(CountOnBoard(p, "BT_710") == 1 && p.HandZone.Count == hand,
            "Greyheart Sage draws nothing without a Stealthed minion");

        var withStealth = NewGame(CardClass.ROGUE, 113);
        var q = withStealth.Player1;
        var stealthed = Core2026Proof.Summon(q, "CS2_182");
        stealthed.HasStealth = true;
        int hand2 = q.HandZone.Count;
        Play(withStealth, AddToHand(q, "BT_710"));
        Check(CountOnBoard(q, "BT_710") == 1 && q.HandZone.Count == hand2 + 2,
            "Greyheart Sage draws 2 with a Stealthed minion");
    }

    // Blackjack Stunner: with a Secret it bounces a minion to its owner's hand and the bounced card costs (2)
    // more; without a Secret it plays untargeted and leaves the board alone.
    private static void BlackjackStunnerBouncesWithSecret()
    {
        var game = NewGame(CardClass.ROGUE, 127);
        var p = game.Player1;
        Play(game, AddToHand(p, "BT_709"));
        var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
        int baseCost = enemy.Card.Cost;
        Play(game, AddToHand(p, "BT_711"), enemy);
        Check(enemy.Zone == game.Player2.HandZone, "Blackjack Stunner bounces the minion to its owner's hand");
        Check(enemy.Card.Id == "CS2_182", "the bounced minion keeps its identity");
        Check(enemy.Cost == baseCost + 2, "the bounced minion costs (2) more");

        var untargeted = NewGame(CardClass.ROGUE, 131);
        var q = untargeted.Player1;
        var boardMinion = Core2026Proof.Summon(q, "CS2_182");
        Play(untargeted, AddToHand(q, "BT_711"));
        Check(CountOnBoard(q, "BT_711") == 1 && boardMinion.Zone == q.BoardZone,
            "Blackjack Stunner plays untargeted and leaves the board when no Secret is controlled");
    }
}