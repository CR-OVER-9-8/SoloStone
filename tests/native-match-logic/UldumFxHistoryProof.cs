using System;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class UldumFxHistoryProof
{
    internal static void Run()
    {
        foreach (bool active in new[] { false, true })
        foreach (int health in new[] { 1, 5, 12 })
        {
            var game = new Game(new GameConfig { StartPlayer = 1, Shuffle = false, SkipMulligan = true,
                Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.HUNTER,
                Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
                History = true, Logging = false, RandomSeed = 7, FormatType = FormatType.FT_WILD });
            game.StartGame();
            var p = game.Player1;
            p.BaseMana = 10;
            if (active) while (p.DeckZone.Count > 1) p.SetasideZone.Add(p.DeckZone.Remove(0));
            var victim = (Minion)Entity.FromCard(p.Opponent, Cards.FromId("EX1_572"), zone: p.Opponent.BoardZone);
            victim.Damage = victim.Health - health;
            var reno = Entity.FromCard(p, Cards.FromId("ULD_238"), zone: p.HandZone);
            int cursor = game.PowerHistory.Full.Count;
            if (!game.Process(PlayCardTask.Any(p, reno))) throw new Exception("Reno rejected");
            var events = game.PowerHistory.Full.Skip(cursor).ToList();
            int power = events.FindIndex(e => e is PowerHistoryBlockStart b && b.Source == reno.Id && b.BlockType == BlockType.POWER);
            var hits = events.OfType<PowerHistoryMetaData>().Where(m => m.Type == MetaDataType.DAMAGE).ToArray();
            int expected = active ? Math.Min(health, 10) : 0;
            if (hits.Length != expected || hits.Any(m => m.Data != 1 || m.Info.Single() != victim.Id))
                throw new Exception($"Reno fired {hits.Length} hits instead of {expected}");
            if (active && (power < 0 || !events.Skip(power).TakeWhile(e => e != hits[0]).OfType<PowerHistoryMetaData>()
                .Any(m => m.Type == MetaDataType.TARGET && m.Info.Contains(victim.Id))))
                throw new Exception("Reno needs a projectile target before the first hit");
        }
        Console.WriteLine("PASS Reno projectile targets, lethal stop, cap and duplicate control");
    }
}
