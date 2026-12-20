using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineZone = SabberStoneCore.Enums.Zone;

internal static partial class Program
{
    private static void HandZonePositionHistory()
    {
        SameSlotHandMoveHistory();
        GeneratedCardHandPosition();
        Console.WriteLine("PASS hand zone position wire emission: same-slot return and generated hand cards carry explicit ZONE_POSITION");
    }

    // The engine emits a ZONE_POSITION TagChange only when the stored slot value changes: a card moving from
    // board index 1 (wire slot 2) into hand index 1 (wire slot 2) without a Reset enters HAND with ZONE=HAND
    // and no ZONE_POSITION at all, so the wire layer must add it or the client sorts the actor to slot 0.
    private static void SameSlotHandMoveHistory()
    {
        var (match, capture) = AnimationMatch();
        var game = match.Game;
        var owner = game.Player1;

        while (owner.HandZone.Count > 1)
            owner.SetasideZone.Add(owner.HandZone.Remove(owner.HandZone.Last()));
        var left = (Minion)EngineEntity.FromCard(owner, Cards.FromId("CS2_231"));
        var moved = (Minion)EngineEntity.FromCard(owner, Cards.FromId("CS2_182"));
        Generic.SummonBlock(game, left, -1, null);
        Generic.SummonBlock(game, moved, -1, null);
        FlushFieldHistory(match);
        Check(moved.ZonePosition == 1, $"Fixture: board minion starts at 0-based index 1 (got {moved.ZonePosition})");

        int cursor = capture.Packets.Count;
        owner.BoardZone.Remove(moved);
        owner.HandZone.Add(moved);
        // Assert on the raw engine history BEFORE the wire packet is built: it must genuinely omit ZONE_POSITION.
        var raw = game.PowerHistory.Last.OfType<SabberStoneCore.Kettle.PowerHistoryTagChange>()
            .Where(t => t.EntityId == moved.Id).ToList();
        Check(raw.Any(t => t.Tag == GameTag.ZONE && t.Value == (int)EngineZone.HAND),
            "Raw engine history carries ZONE=HAND for the same-slot hand move [tags: " +
            string.Join(",", raw.Select(t => $"{t.Tag}={t.Value}")) + $"] (zone={moved.Zone?.Type} pos={moved.ZonePosition})");
        Check(!raw.Any(t => t.Tag == GameTag.ZONE_POSITION),
            "Raw engine history omits ZONE_POSITION for a same-slot hand move [tags: " +
            string.Join(",", raw.Select(t => $"{t.Tag}={t.Value}")) + "]");
        Check(moved.ZonePosition == 1, $"Fixture: moved card holds 0-based hand index 1 (wire slot 2), got {moved.ZonePosition}");
        FlushFieldHistory(match);
        var rows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToList();
        int moveIdx = rows.FindIndex(e => e.HasTagChange && e.TagChange.Entity == moved.Id
            && e.TagChange.Tag == (int)GameTag.ZONE && e.TagChange.Value == (int)EngineZone.HAND);
        Check(moveIdx >= 0, "Move emitted ZONE=HAND transition");
        // The position must land directly on the ZONE=HAND row, still inside the same block.
        var after = rows.Skip(moveIdx + 1).TakeWhile(e => !e.HasPowerStart && !e.HasPowerEnd).ToList();
        Check(after.Any(e => e.HasTagChange && e.TagChange.Entity == moved.Id
            && e.TagChange.Tag == (int)GameTag.ZONE_POSITION && e.TagChange.Value == 2),
            "Wire layer emits explicit ZONE_POSITION=2 right after ZONE=HAND before any block end");
        if (System.IO.File.Exists(ClientTestInputs.CardDatabase))
            capture.SerializeAll();
    }

    // Generated cards (FULL_ENTITY) enter HAND with ZONE_POSITION unset or 0; the engine assigns the slot in a later
    // TagChange of the same block. The wire layer must fold that slot into the FULL_ENTITY packet itself, and it is
    // public even on hidden opponent hand cards (IsPublicHiddenTag), so no identity leaks with it.
    private static void GeneratedCardHandPosition()
    {
        foreach (bool bot in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(botTurn: bot);
            var game = match.Game;
            var caster = bot ? game.Player2 : game.Player1;
            var slurper = EngineEntity.FromCard(caster, Cards.FromId("DAL_433"), zone: caster.HandZone);
            slurper.Cost = 0;
            FlushFieldHistory(match);
            var beforeIds = new HashSet<int>(caster.HandZone.Select(c => c.Id));
            int cursor = capture.Packets.Count;
            InvokeProcess(match, caster.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD
                && t.Source?.Id == slurper.Id));
            FlushFieldHistory(match);
            var lackey = caster.HandZone.Single(c => !beforeIds.Contains(c.Id));
            var rows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToList();
            var full = rows.FirstOrDefault(e => e.HasFullEntity && e.FullEntity.Entity == lackey.Id);
            Check(full != null, $"Generated lackey for {(bot ? "player2" : "player1")} emitted as FULL_ENTITY");
            int zone = 0, position = 0;
            foreach (var tag in full.FullEntity.Tags)
            {
                if (tag.Name == (int)GameTag.ZONE) zone = tag.Value;
                if (tag.Name == (int)GameTag.ZONE_POSITION) position = tag.Value;
            }
            Check(zone == (int)EngineZone.HAND, "Generated hand FULL_ENTITY carries ZONE=HAND");
            int expectedWireSlot = lackey.ZonePosition + 1;
            Check(position == expectedWireSlot,
                $"FULL_ENTITY ZONE_POSITION ({position}) matches 1-based wire hand slot ({expectedWireSlot})");
            if (bot)
                Check(string.IsNullOrEmpty(full.FullEntity.Name),
                    "Hidden opponent generated hand card stays anonymous with its ZONE_POSITION");
            if (System.IO.File.Exists(ClientTestInputs.CardDatabase))
                capture.SerializeAll();
        }
    }
}
