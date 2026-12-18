using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class WildWhizbangWorkshopProof
{
    private static Game NewWildGame(int seed = 17)
    {
        var g = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = 1,
            SkipMulligan = true,
            History = true,
            Logging = false,
            FormatType = FormatType.FT_WILD
        });
        g.StartGame();
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;
        g.Player2.BaseMana = 10;
        g.Player2.UsedMana = 0;
        return g;
    }

    internal static void Run()
    {
        TestDominoEffect();
        TestFlyOffTheShelves();
        TestJungleGym();
        TestWorkshopMishap();
        TestFrostLichCrossStitch();
        TestWheelOfDeath();
        Console.WriteLine("PASS Wild Whizbang Workshop: MIS_027, TOY_714, TOY_359, TOY_640, TOY_377, TOY_529");
    }

    private static void TestDominoEffect()
    {
        var g = NewWildGame();
        var opp = g.Player2;
        var m1 = Summon(opp, "CS2_182");
        var m2 = Summon(opp, "CS2_182");
        var m3 = Summon(opp, "CS2_182");
        Play(g, g.Player1, "MIS_027", m1);
        Core2026Proof.Check(m1.Damage == 2 && m2.Damage == 3 && m3.Damage == 4,
            $"Domino Effect deals 2/3/4 across board (got {m1.Damage}/{m2.Damage}/{m3.Damage})");
    }

    private static void TestFlyOffTheShelves()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var opp = g.Player2;
        Add(p, "EX1_284");
        Add(p, "EX1_284");
        var e1 = Summon(opp, "CS2_182");
        var e2 = Summon(opp, "CS2_182");
        Play(g, p, "TOY_714");
        Core2026Proof.Check(e1.Damage == 3 && e2.Damage == 3,
            $"Fly Off the Shelves deals 1 + 2 dragons = 3 damage to enemy minions (got {e1.Damage}/{e2.Damage})");
    }

    private static void TestJungleGym()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var opp = g.Player2;
        Summon(p, "CS2_120");
        Summon(p, "CS2_120");
        var gym = Play(g, p, "TOY_359");
        int beforeOppHp = opp.Hero.Health;
        Core2026Proof.Check(LocationRules.Activate(p, gym), "Jungle Gym activates cleanly");
        int dmgDealt = beforeOppHp - opp.Hero.Health;
        Core2026Proof.Check(dmgDealt == 3, $"Jungle Gym deals 1 + 2 beasts = 3 total damage (got {dmgDealt})");
    }

    private static void TestWorkshopMishap()
    {
        // Outcast (rightmost card in hand) heals hero for main + neighbor excess damage.
        var g1 = NewWildGame();
        var p1 = g1.Player1;
        p1.Hero.Damage = 15;
        Add(p1, "CS2_231");
        var mishapOutcast = Add(p1, "TOY_640");
        var left = Summon(g1.Player2, "CS2_182");
        var mid = Summon(g1.Player2, "CS2_120"); // 2/3 -> 5 dmg deals 2 excess
        var right = Summon(g1.Player2, "CS2_182");
        PlayEntity(g1, p1, mishapOutcast, mid);
        Core2026Proof.Check(mid.Zone == g1.Player2.GraveyardZone && left.Damage == 2 && right.Damage == 2,
            $"Workshop Mishap kills 3-HP target and deals 2 excess to neighbors (left={left.Damage}, right={right.Damage})");
        Core2026Proof.Check(p1.Hero.Damage == 6,
            $"Workshop Mishap Outcast heals for 5 + 2 + 2 = 9 (hero damage={p1.Hero.Damage})");

        // Non-Outcast (sandwiched in hand) deals same damage without Lifesteal.
        var g2 = NewWildGame();
        var p2 = g2.Player1;
        p2.Hero.Damage = 15;
        Add(p2, "CS2_231");
        var mishapMid = Add(p2, "TOY_640");
        Add(p2, "CS2_231");
        var mid2 = Summon(g2.Player2, "CS2_120");
        PlayEntity(g2, p2, mishapMid, mid2);
        Core2026Proof.Check(p2.Hero.Damage == 15,
            $"Non-Outcast Workshop Mishap does not heal (hero damage={p2.Hero.Damage})");
    }

    private static void TestFrostLichCrossStitch()
    {
        var g = NewWildGame();
        var p = g.Player1;
        var target3 = Summon(g.Player2, "CS2_120");
        Play(g, p, "TOY_377", target3);
        Core2026Proof.Check(target3.Zone == g.Player2.GraveyardZone && p.BoardZone.Count(m => m.Card.Id == "CS2_033") == 1,
            "Frost Lich Cross-Stitch summons a Water Elemental on kill");

        var survivor = Summon(g.Player2, "CS2_182");
        Play(g, p, "TOY_377", survivor);
        Core2026Proof.Check(survivor.Damage == 3 && p.BoardZone.Count(m => m.Card.Id == "CS2_033") == 1,
            "Frost Lich Cross-Stitch does not summon when target survives");
    }

    private static void TestWheelOfDeath()
    {
        var g = NewWildGame();
        var p = g.Player1;
        Add(p, "CS2_231");
        p.DeckZone.Add(Entity.FromCard(p, Cards.FromId("CS2_231")));
        p.DeckZone.Add(Entity.FromCard(p, Cards.FromId("CS2_182")));
        for (int i = 0; i < 10; i++)
            g.Player2.DeckZone.Add(Entity.FromCard(g.Player2, Cards.FromId("CS2_231")));
        Play(g, p, "TOY_529");
        Core2026Proof.Check(p.DeckZone.IsEmpty, "Wheel of DEATH!!! destroys friendly deck");

        for (int turn = 1; turn <= 4; turn++)
        {
            End(g); // end P1 turn (triggers countdown)
            Core2026Proof.Check(g.Player2.Hero.Health > 0 && !g.Player2.Hero.ToBeDestroyed,
                $"Enemy hero survives after friendly turn {turn}");
            End(g); // end P2 turn
        }

        End(g); // end 5th P1 turn -> destroys enemy hero
        Core2026Proof.Check(g.Player2.Hero.ToBeDestroyed || g.State == State.COMPLETE,
            "Wheel of DEATH!!! destroys enemy hero on the 5th friendly turn end");
    }
}
