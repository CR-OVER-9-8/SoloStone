using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineZone = SabberStoneCore.Enums.Zone;

internal static partial class Program
{
    private static void HandZonePositionHistory()
    {
        var (match, capture) = AnimationMatch();
        var game = match.Game;
        var owner = game.Player1;

        // Fill 2 cards in hand (slots 1 and 2) and summon a minion on board slot 2.
        Generic.DrawCard(owner, Cards.FromId("CS2_231"));
        Generic.DrawCard(owner, Cards.FromId("CS2_231"));
        var left = (Minion)EngineEntity.FromCard(owner, Cards.FromId("CS2_231"));
        var returning = (Minion)EngineEntity.FromCard(owner, Cards.FromId("CS2_182"));
        Generic.SummonBlock(game, left, -1, null);
        Generic.SummonBlock(game, returning, -1, null);
        FlushFieldHistory(match);

        // Return the board slot-2 minion to hand slot 2 (same slot number -> engine omits ZONE_POSITION).
        int cursor = capture.Packets.Count;
        Generic.ReturnToHandBlock(owner, returning);
        FlushFieldHistory(match);
        var rows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToList();
        int moveIdx = rows.FindIndex(e => e.HasTagChange && e.TagChange.Entity == returning.Id
            && e.TagChange.Tag == (int)GameTag.ZONE && e.TagChange.Value == (int)EngineZone.HAND);
        Check(moveIdx >= 0, "Hand return emitted ZONE=HAND transition");
        Check(rows.Skip(moveIdx + 1).Any(e => e.HasTagChange && e.TagChange.Entity == returning.Id
            && e.TagChange.Tag == (int)GameTag.ZONE_POSITION && e.TagChange.Value > 0),
            "Wire layer emits explicit ZONE_POSITION when a card enters HAND keeping its slot number");

        if (System.IO.File.Exists(ClientTestInputs.CardDatabase))
            capture.SerializeAll();
        Console.WriteLine("PASS hand zone position wire emission: same-slot return carries explicit ZONE_POSITION");
    }
}
