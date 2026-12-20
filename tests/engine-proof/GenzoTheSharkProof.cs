using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

// #546: Genzo, the Shark (CFM_808) — "Whenever this attacks, both players draw until they have 3 cards."
// Both sides' hand sizes sweep 0-4: below three fills to exactly three, at or above three draws nothing.
internal static class GenzoTheSharkProof
{
    private static void Check(bool value, string message) => Core2026Proof.Check(value, "genzo: " + message);

    [GroupProof("genzo-the-shark-draw")]
    internal static void Run()
    {
        foreach (int humanCards in new[] { 0, 1, 2, 3, 4 })
        foreach (int bossCards in new[] { 0, 1, 2, 3, 4 })
        {
            var game = new Game(new GameConfig {
                RandomSeed = 5, StartPlayer = 1, Shuffle = false, SkipMulligan = true, SkipCoin = true, History = true, Logging = false,
                Player1HeroClass = CardClass.ROGUE, Player2HeroClass = CardClass.ROGUE,
                Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_120"), 30).ToList() });
            game.StartGame();
            var human = game.Player1; var boss = game.Player2;

            var genzo = (Minion)Play(game, human, "CFM_808");
            End(game); End(game);
            SetHand(human, humanCards); SetHand(boss, bossCards);
            int humanDeck = human.DeckZone.Count, bossDeck = boss.DeckZone.Count;

            Attack(game, genzo, boss.Hero);

            Check(human.HandZone.Count == Target(humanCards) && boss.HandZone.Count == Target(bossCards),
                $"genzo: hands end at 3-or-held (human {human.HandZone.Count}, boss {boss.HandZone.Count})");
            Check(human.DeckZone.Count == humanDeck - Drawn(humanCards) && boss.DeckZone.Count == bossDeck - Drawn(bossCards),
                $"genzo: decks shrink by exactly the draws");
            Check(boss.Hero.Damage == 5, "genzo: the attack still lands");
        }
        Console.WriteLine("PASS genzo-the-shark-draw: 25 hand-size pairs, real attack, both decks");
    }

    private static void SetHand(Controller player, int count)
    {
        while (player.HandZone.Count > count) player.HandZone.Remove(player.HandZone.Last());
        while (player.HandZone.Count < count) Core2026Proof.Add(player, "CS2_182");
    }

    private static int Target(int size) => size < 3 ? 3 : size;
    private static int Drawn(int size) => size < 3 ? 3 - size : 0;
}
