using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using static Core2026Proof;

internal static class ZombieChowImpactProof
{
    [GroupProof("zombie-chow-impact")]
    internal static void Run()
    {
        var game = QuestLifecycleProof.Fixture();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            var hero = owner.Opponent.Hero;
            hero.Damage = 7;
            var chow = Summon(owner, "FP1_001");
            int cursor = game.PowerHistory.Full.Count;
            Kill(game, chow);
            var targets = game.PowerHistory.Full.Skip(cursor).OfType<PowerHistoryMetaData>()
                .Where(row => row.Type == MetaDataType.TARGET).ToArray();
            Core2026Proof.Check(hero.Damage == 2 && targets.Length == 1 && targets[0].Data == chow.Id
                && targets[0].Info.SequenceEqual(new[] { hero.Id }),
                "Zombie Chow Deathrattle explicitly targets only the enemy hero");
        }
        Console.WriteLine("PASS Zombie Chow Deathrattle impact target, both seats");
    }
}
