using System;
using System.Linq;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

internal static class ReportedPlaySuite
{
    internal static void Run(string scenario)
    {
        switch (scenario)
        {
            case "mana": UnusedMana(); ManaPayoffs(); break;
            case "watcher": AncientWatcher(); break;
            case "husk": Husk(); break;
            default: throw new ArgumentException("Unknown report: " + scenario);
        }
        Console.WriteLine("PASS NPC report: " + scenario);
    }

    private static PlannedTurn Search(Game game, int cap = 1926) =>
        RoundTwoSuite.Search(PassivitySuite.View(game), PassivitySuite.Plan(), RoundTwoSuite.Profile(cap: cap));

    private static void UnusedMana()
    {
        foreach (var id in new[] { "GAME_005", "EX1_145", "CORE_EX1_169", "CFM_630", "TRL_310", "RLK_042" })
        {
            var game = PassivitySuite.Fixture(2, id, "CS2_182");
            game.Player1.UsedMana = 2;
            game.Player1.Hero.HeroPower.IsExhausted = true;
            int source = game.Player1.HandZone[0].Id;
            var view = PassivitySuite.View(game);
            Program.Require(view.Actions.Any(a => a.Source == source), "fixture: legal " + id);
            foreach (int cap in new[] { 1, 1926 })
            {
                var line = Search(game, cap);
                Program.Require(line.Line.All(a => a.Source != source) && line.Candidates.All(c => c.Key.Source != source),
                    "hold unused " + id + " at cap " + cap
                    + ": " + string.Join(", ", line.Line));
            }
            Program.Require(BotDriver.BoundedFallback(view, view.Actions, () => true).Type == PlayerTaskType.END_TURN,
                "fallback holds unused " + id);
        }
    }

    private static void ManaPayoffs()
    {
        void PlaysInOrder(Game game)
        {
            int setup = game.Player1.HandZone[0].Id, payoff = game.Player1.HandZone[1].Id;
            var line = Search(game).Line.ToList();
            int used = line.FindIndex(a => a.Source == setup);
            Program.Require(used >= 0 && line.FindIndex(a => a.Source == payoff) > used,
                "setup must reach payoff: " + string.Join(", ", line));
        }
        PlaysInOrder(PassivitySuite.Fixture(3, "GAME_005", "CS2_182"));
        PlaysInOrder(PassivitySuite.Fixture(2, "TRL_310", "CS2_033"));
        var refresh = PassivitySuite.Fixture(4, "RLK_042", "CS2_182");
        refresh.Player1.UsedMana = 2;
        PlaysInOrder(refresh);
        var prep = PassivitySuite.Fixture(2, "CORE_EX1_145", "CS2_029");
        RoundTwoSuite.Body(prep, false, 6, 6, true);
        PlaysInOrder(prep);
        PlaysInOrder(PassivitySuite.Fixture(3, "GAME_005", "EX1_613"));

        var spellburst = Cards.FromId("CS2_182").Clone();
        spellburst.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_CAST) {
            TriggerSource = TriggerSource.FRIENDLY, RemoveAfterTriggered = true,
            SingleTask = new CustomTask((g, c, s, t, stack) => c.Hero.Armor += 3)
        } };
        foreach (var minion in new[] { Cards.FromId("EX1_095"), Cards.FromId("NEW1_012"), Cards.FromId("CORE_NEW1_020"), spellburst })
        {
            var game = PassivitySuite.Fixture(0, "GAME_005");
            var trigger = Entity.FromCard(game.Player1, minion, zone: game.Player1.HandZone);
            game.Player1.BaseMana = trigger.Cost;
            game.Process(game.Player1.Options().First(a => a.Source == trigger));
            int coin = game.Player1.HandZone[0].Id;
            var view = PassivitySuite.View(game);
            var cast = view.Actions.Single(a => a.Source == coin);
            Program.Require(TurnManaSetup.ImmediatePayoff(view.Facts, view.Apply(cast).Facts, view.Facts.Own.Hand.Single()),
                "preserve spell trigger from " + minion.Id);
        }
    }

    private static void AncientWatcher()
    {
        var game = PassivitySuite.Fixture(1, "EX1_238");
        var watcher = (Minion)Entity.FromCard(game.Player2, Cards.FromId("EX1_045"), zone: game.Player2.BoardZone);
        game.SummonedMinions.Clear();
        RoundTwoSuite.Body(game, true, 1, 1);
        RoundTwoSuite.Body(game, true, 1, 1);
        var view = PassivitySuite.View(game);
        Program.Require(view.Facts.Opponent.Board.Single().CantAttack, "fixture: Ancient Watcher cannot attack");
        var line = Search(game).Line;
        Program.Require(line.Count(a => a.Type == PlayerTaskType.MINION_ATTACK && a.Target == game.Player2.Hero.Id) == 2
            && line.All(a => a.Target != watcher.Id), "ignore Ancient Watcher: " + string.Join(", ", line));
        watcher[GameTag.TAUNT] = 1;
        Program.Require(Search(game).Line.Any(a => a.Target == watcher.Id), "trade when Ancient Watcher blocks face");
        var ragnaros = Entity.FromCard(game.Player2, Cards.FromId("EX1_298"), zone: game.Player2.BoardZone);
        var threat = PassivitySuite.View(game).Facts.Opponent.Board.Single(c => c.EntityId == ragnaros.Id);
        Program.Require(threat.CantAttack && !threat.PassiveCantAttack, "Ragnaros remains a threat through its end-of-turn trigger");
    }

    private static void Husk()
    {
        var game = PassivitySuite.Fixture(0, CardClass.DEATHKNIGHT, true);
        game.Player2[GameTag.CORPSES] = 20;
        game.Player2.Hero.Health = 5;
        var husk = Entity.FromCard(game.Player2, Cards.FromId("TIME_618"), zone: game.Player2.GraveyardZone);
        husk.Power.PowerTask.Process(game, game.Player2, husk, null);
        RoundTwoSuite.Body(game, true, 4, 4);
        RoundTwoSuite.Body(game, true, 1, 1);
        var view = PassivitySuite.View(game);
        var line = Search(game).Line;
        foreach (var action in line)
        {
            if (action.Type == PlayerTaskType.END_TURN) break;
            view = view.Apply(action);
        }
        Program.Require(!view.IsTerminal && view.Facts.Opponent.Hero.Health == 20,
            "pop Husk: " + string.Join(", ", line) + ", health=" + view.Facts.Opponent.Hero.Health);
        game.Player2[GameTag.CORPSES_SPENT_THIS_GAME] = 20;
        var dry = PassivitySuite.View(game);
        foreach (var action in Search(game).Line)
            if (action.Type != PlayerTaskType.END_TURN) dry = dry.Apply(action);
        Program.Require(dry.IsTerminal, "Husk with no available Corpses cannot prevent lethal");
    }
}
