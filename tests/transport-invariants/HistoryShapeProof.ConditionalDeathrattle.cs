using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

namespace TransportInvariants;

internal static partial class HistoryShapeProof
{
    // Regression: Sylvanas's Deathrattle published no TARGET for the minion it took, so the client's ghost visited every
    // enemy minion. The TRIGGER block must name only the stolen one.
    private static void StolenMinionTarget()
    {
        var f = new Fixture();
        var sylvanas = f.Summon(f.Player, "EX1_016");
        var enemies = Enumerable.Range(0, 4).Select(_ => f.Summon(f.Player.Opponent, "CS2_200")).ToArray();
        var spell = EngineEntity.FromCard(f.Player, Cards.FromId("CS2_029"), zone: f.Player.HandZone);
        f.Ready("sylvanas-stolen-target");
        int cursor = f.Session.Packets.Count;
        f.Act(PlayCardTask.SpellTarget(f.Player, spell, sylvanas));
        var rows = f.Session.Packets.Skip(cursor).Where(p => p.Id == 19).SelectMany(p => {
            var packet = new PowerHistory();
            using var stream = new MemoryStream(Convert.FromBase64String(p.Base64));
            packet.Deserialize(stream); return packet.List;
        }).ToArray();
        var stolen = enemies.Single(e => e.Controller == f.Player);
        int start = Array.FindIndex(rows, e => e.HasPowerStart && e.PowerStart.Source == sylvanas.Id && e.PowerStart.Type == HistoryBlock.Type.TRIGGER);
        var targets = rows.Skip(start).TakeWhile(e => !e.HasPowerEnd).Where(e => e.HasMetaData && e.MetaData.Type == HistoryMeta.Type.TARGET)
            .SelectMany(e => e.MetaData.Info).ToArray();
        Check(start >= 0 && targets.Length == 1 && targets[0] == stolen.Id, "Sylvanas TRIGGER block targets only the stolen minion");
        Console.WriteLine("PASS history-shape Sylvanas stolen-minion target");
    }

    // Regression for a transport bug: Chillmaw's Deathrattle with no Dragon in hand (condition fails) was sent as an
    // empty TRIGGER block with EffectIndex 0, so the client still played its frost-breath spell and showed no damage. A
    // failed condition must carry no effect selector (EffectIndex -1, no effect card); a passed one keeps slot 0. Runs
    // both Chillmaw IDs, both seats, with and without the Dragon.
    private static void ConditionalDeathrattle()
    {
        foreach (string id in new[] { "AT_123", "CORE_AT_123" })
        foreach (bool opponent in new[] { false, true })
        foreach (bool dragon in new[] { false, true })
        {
            var f = new Fixture();
            var owner = opponent ? f.Player.Opponent : f.Player;
            var source = f.Summon(owner, id);
            var victims = new[] { f.Summon(f.Player, "CS2_200"), f.Summon(f.Player.Opponent, "CS2_200") };
            if (dragon) EngineEntity.FromCard(owner, Cards.FromId("NEW1_023"), zone: owner.HandZone);
            var spell = EngineEntity.FromCard(f.Player, Cards.FromId("CS2_029"), zone: f.Player.HandZone);
            f.Ready($"conditional-deathrattle-{id}-{opponent}-{dragon}");
            int cursor = f.Session.Packets.Count;
            f.Act(PlayCardTask.SpellTarget(f.Player, spell, source));
            var rows = f.Session.Packets.Skip(cursor).Where(p => p.Id == 19).SelectMany(p => {
                var packet = new PowerHistory();
                using var stream = new MemoryStream(Convert.FromBase64String(p.Base64));
                packet.Deserialize(stream); return packet.List;
            }).ToArray();
            var blocks = rows.Where(e => e.HasPowerStart && e.PowerStart.Source == source.Id
                && e.PowerStart.Type is HistoryBlock.Type.TRIGGER or HistoryBlock.Type.POWER).ToArray();
            Check(victims.All(v => v.Damage == (dragon ? 3 : 0)), "conditional Deathrattle damage agrees with condition");
            Check(blocks.Any(e => e.PowerStart.EffectIndex >= 0 || !string.IsNullOrEmpty(e.PowerStart.EffectCardId)) == dragon,
                "serialized failed Deathrattle has no effect spell; successful Deathrattle retains slot 0");
            f.Session.History.Finish();
            Check(f.Session.History.Findings.Count == 0, "conditional Deathrattle has no HistoryShape findings: "
                + string.Join(";", f.Session.History.Findings.Select(v => v.Rule + ": " + v.Detail)));
            HistoryShapeReport.Add(f.Session.History);
        }
        Console.WriteLine("PASS history-shape conditional Deathrattle: both Chillmaw IDs/seats, failed/successful conditions and serialized effect selectors");
    }
}
