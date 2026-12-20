using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class EmerissHandBuffProof
{
    [GroupProof("emeriss-hand-buff")]
    internal static void Run()
    {
        var game = QuestLifecycleProof.Fixture();
        var player = game.Player1;

        var first = (Minion)Add(player, "CS2_231");
        var second = (Minion)Add(player, "CS2_182");
        Add(player, "CS2_029");
        int start = game.PowerHistory.Full.Count;
        Play(game, player, "GIL_128");
        var buffs = game.PowerHistory.Full.Skip(start).OfType<PowerHistorySubSpellStart>().ToArray();
        Core2026Proof.Check(first.AttackDamage == 2 && first.Health == 2 && second.AttackDamage == 8 && second.Health == 10
            && buffs.Length == 1 && buffs[0].Targets.SequenceEqual(new[] { first.Id, second.Id }),
            "Emeriss doubles both minions in one hand-buff scope");

        Console.WriteLine("PASS Emeriss grouped hand buff");
    }
}
