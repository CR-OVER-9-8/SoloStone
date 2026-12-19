using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the Ashes of Outland (BT) Warlock module, plus edge proofs for the
/// mechanics that only show up across cards or hand states: Hand of Gul'dan's play-or-discard draw (also
/// fired by Nightshade Matron's Battlecry), the highest-Cost discard with its random tie-break, The Dark
/// Portal's eight-card discount gate, the Imprisoned Scrap Imp awakening hand buff and the Shadow Council
/// hand replacement. Registered through <c>BlackTempleCards</c>; the orchestrator wires
/// <c>BtWarlockProof.Run</c> into <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtWarlockProof
{
    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.Slots.OfType<Minion>().Count(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        WarlockCases();
        UnstableFelboltRepeatsPastDeadTarget();
        HandOfGuldanDrawsWhenDiscardedByMatron();
        NightshadeMatronDiscardsHighestCost();
        DarkPortalDiscountsAtEightCardsInHand();
        DarkPortalStaysSilentBelowEightCards();
        ImprisonedScrapImpAwakensAndBuffsHand();
        ShadowCouncilReplacesHandWithDemons();
        Console.WriteLine("PASS Black Temple Warlock Wild Wave 7");
    }

    private static void WarlockCases()
    {
        // Unstable Felbolt — 3 damage to the enemy target and 3 to a random friendly minion (one each,
        // so the random friendly pick is the only friendly minion).
        Case("BT_199", CardClass.WARLOCK, (game, p, staged) => {
            var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
            enemy.Health = 30;
            var friendly = Core2026Proof.Summon(p, "CS2_182");
            friendly.Health = 30;
            Play(game, staged, enemy);
            Check(enemy.Damage == 3, "Unstable Felbolt deals 3 to its target");
            Check(friendly.Damage == 3, "Unstable Felbolt deals 3 to a random friendly minion");
        });

        // Hand of Gul'dan — playing it draws 3 (the discard draw is proven in the edge section).
        Case("BT_300", CardClass.WARLOCK, (game, p, staged) => {
            Play(game, staged);
            Check(p.HandZone.Count == 3 && p.HandZone.All(c => c.Card.Id == "CS2_182"),
                "Hand of Gul'dan draws 3 when played");
        });

        // Nightshade Matron — the Rush body lands (card data); the discard is proven in the edge section.
        Case("BT_301", CardClass.WARLOCK, (game, p, staged) => {
            Play(game, staged);
            var matron = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_301");
            Check(matron.IsRush, "Nightshade Matron lands with Rush");
        });

        // The Dark Portal — draws a minion from the all-Yeti deck; the discount gate is proven in the
        // edge section (the hand holds one card, so the printed price stays).
        Case("BT_302", CardClass.WARLOCK, (game, p, staged) => {
            Play(game, staged);
            var drawn = p.HandZone.Single(c => c.Card.Id == "CS2_182");
            Check(p.HandZone.Count == 1 && drawn.Cost == 4,
                "The Dark Portal draws a minion below eight cards");
        });

        // Enhanced Dreadlord — Taunt from the card data; the Deathrattle summons the Lifesteal token.
        Case("BT_304", CardClass.WARLOCK, (game, p, staged) => {
            Play(game, staged);
            var dreadlord = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_304");
            Check(dreadlord[GameTag.TAUNT] == 1, "Enhanced Dreadlord lands with Taunt");
            Core2026Proof.Kill(game, dreadlord);
            var token = p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_304t");
            Check(token[GameTag.LIFESTEAL] == 1 && token.AttackDamage == 5 && token.Health == 5,
                "the Deathrattle summons the 5/5 Lifesteal Desperate Dreadlord");
        });

        // Imprisoned Scrap Imp — the Dormant sleeper; the awakening buff is proven in the edge section.
        Case("BT_305", CardClass.WARLOCK, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_305").IsDormant,
                "Imprisoned Scrap Imp enters dormant");
        });

        // Shadow Council — the hand is replaced one-for-one with +2/+2 Demons; the pool roll is proven
        // again in the edge section with a staged hand.
        Case("BT_306", CardClass.WARLOCK, (game, p, staged) => {
            AddToHand(p, "CS2_182");
            AddToHand(p, "CS2_037");
            Play(game, staged);
            Check(p.HandZone.Count == 2, "Shadow Council replaces the hand one-for-one");
            Check(p.HandZone.All(c => c.Card.Type == CardType.MINION && c.Card.IsRace(Race.DEMON)),
                "the replacements are random Demons");
            Check(p.HandZone.All(c => c.AppliedEnchantments?.Any(e => e.Card.Id == "BT_306e") == true),
                "every Demon carries the +2/+2");
        });
    }

    // A repeated cast (a repeat supplier active) whose first hit kills the enemy target must not touch the
    // departed target again; the independent random friendly hit still resolves on every pass.
    private static void UnstableFelboltRepeatsPastDeadTarget()
    {
        var game = NewGame(CardClass.WARLOCK, 67);
        var p = game.Player1;
        var spell = AddToHand(p, "BT_199");
        var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
        enemy.BaseHealth = 3;
        var friendly = Core2026Proof.Summon(p, "CS2_182");
        friendly.Health = 30;
        spell[RepeatRules.Remaining] = 1;
        foreach (var next in new[] { game, game.CloneExact(history: true), Game.LoadSnapshot(game.SaveSnapshot()) })
        {
            var owner = next.Player1;
            Play(next, next.IdEntityDic[spell.Id], (ICharacter)next.IdEntityDic[enemy.Id]);
            Check(next.IdEntityDic[enemy.Id].Zone.Type == Zone.GRAVEYARD, "the first Felbolt hit kills the 3-Health target");
            Check(((Minion)next.IdEntityDic[friendly.Id]).Damage == 6, "the repeat keeps hitting the only friendly minion");
        }
    }

    // Hand of Gul'dan draws when discarded: the Matron's Battlecry throws it away and the discard
    // trigger draws the three cards.
    private static void HandOfGuldanDrawsWhenDiscardedByMatron()
    {
        var game = NewGame(CardClass.WARLOCK, 43);
        var p = game.Player1;
        AddToHand(p, "BT_300");
        Play(game, AddToHand(p, "BT_301"));
        Check(!p.HandZone.Any(c => c.Card.Id == "BT_300"), "Nightshade Matron discards Hand of Gul'dan");
        Check(p.HandZone.Count == 3 && p.HandZone.All(c => c.Card.Id == "CS2_182"),
            "the discarded Hand of Gul'dan draws 3");
    }

    // The Matron's Battlecry discards the highest-Cost card and keeps the cheaper ones.
    private static void NightshadeMatronDiscardsHighestCost()
    {
        var game = NewGame(CardClass.WARLOCK, 47);
        var p = game.Player1;
        var yeti = AddToHand(p, "CS2_182");
        AddToHand(p, "CS2_037");
        Play(game, AddToHand(p, "BT_301"));
        Check(CountOnBoard(p, "BT_301") == 1, "Nightshade Matron lands");
        Check(!p.HandZone.Contains(yeti), "the highest-Cost card (the Yeti) is discarded");
        Check(p.HandZone.Any(c => c.Card.Id == "CS2_037"), "the cheaper Frost Shock stays");
    }

    // The Dark Portal's discount gate: eight cards including the Portal, so the drawn minion (hand back
    // at eight after the draw) takes the (5) discount down to 0.
    private static void DarkPortalDiscountsAtEightCardsInHand()
    {
        var game = NewGame(CardClass.WARLOCK, 51);
        var p = game.Player1;
        var portal = AddToHand(p, "BT_302");
        for (int i = 0; i < 7; i++)
            AddToHand(p, "CS2_037");
        Check(p.HandZone.Count == 8, "eight cards including The Dark Portal in hand");
        Play(game, portal);
        var drawn = p.HandZone.Single(c => c.Card.Id == "CS2_182");
        Check(p.HandZone.Count == 8, "the draw keeps the hand at eight cards");
        Check(drawn.Cost == 0 && drawn.AppliedEnchantments?.Any(e => e.Card.Id == "BT_302e") == true,
            "the drawn minion is discounted by 5 at eight cards");
    }

    // Below eight cards the Portal still draws, but the minion keeps its printed price.
    private static void DarkPortalStaysSilentBelowEightCards()
    {
        var game = NewGame(CardClass.WARLOCK, 53);
        var p = game.Player1;
        Play(game, AddToHand(p, "BT_302"));
        var drawn = p.HandZone.Single(c => c.Card.Id == "CS2_182");
        Check(p.HandZone.Count == 1 && drawn.Cost == 4,
            "The Dark Portal draws without the discount below eight cards");
    }

    // The Imp sleeps two turns, then every minion card in hand takes the +2/+2 (spells stay untouched).
    private static void ImprisonedScrapImpAwakensAndBuffsHand()
    {
        var game = NewGame(CardClass.WARLOCK, 59);
        var p = game.Player1;
        var yeti = AddToHand(p, "CS2_182");
        var knight = AddToHand(p, "CS2_131");
        AddToHand(p, "CS2_037");
        var imp = Core2026Proof.Summon(p, "BT_305");
        Check(imp.IsDormant, "Imprisoned Scrap Imp sleeps for 2 turns");
        DormantRules.Accelerate(imp, 2);
        Check(!imp.IsDormant, "the Imp awakens after 2 turns");
        Check(yeti.AppliedEnchantments?.Any(e => e.Card.Id == "BT_305e") == true &&
              knight.AppliedEnchantments?.Any(e => e.Card.Id == "BT_305e") == true,
            "the awakened Imp gives every hand minion +2/+2");
        Check(!p.HandZone.Any(c => c.Card.Type == CardType.SPELL &&
              c.AppliedEnchantments?.Any(e => e.Card.Id == "BT_305e") == true),
            "spells in hand are not buffed");
    }

    // Shadow Council: the staged hand is gone and the same number of +2/+2 Demons takes its place.
    private static void ShadowCouncilReplacesHandWithDemons()
    {
        var game = NewGame(CardClass.WARLOCK, 61);
        var p = game.Player1;
        AddToHand(p, "CS2_182");
        AddToHand(p, "CS2_037");
        Play(game, AddToHand(p, "BT_306"));
        Check(p.HandZone.Count == 2, "Shadow Council replaces the hand one-for-one");
        Check(p.HandZone.All(c => c.Card.Type == CardType.MINION && c.Card.IsRace(Race.DEMON)),
            "every replacement is a Demon minion");
        Check(p.HandZone.All(c => c.AppliedEnchantments?.Any(e => e.Card.Id == "BT_306e") == true),
            "every Demon carries the +2/+2");
    }
}
