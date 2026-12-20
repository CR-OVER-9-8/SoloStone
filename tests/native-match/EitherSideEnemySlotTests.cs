extern alias TransportFixtures;
using System;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static partial class PoweredUpGlowTests
{
    [GroupProof("either-side-enemy-slot-native", ProofKind.Native)]
    private static void EitherSideSlots()
    {
        var ids = Cards.All.Where(card => card.Implemented && EitherSideRules.Supports(card)).Select(card => card.Id).ToArray();
        Check(ids.Contains("JAIL_455") && ids.Length >= 5, "either-side cards found: " + string.Join(",", ids));
        foreach (string id in ids)
            foreach (bool opposing in new[] { false, true })
            {
                foreach (int slot in new[] { 1, 2, 4 }) PlayAtSlot(id, opposing, slot);
                PlayAtSlot(id, opposing, slot: 1, secondHandSlot: true);
                RejectPastEnd(id, opposing);
            }
        foreach (var (opposing, slot, expected) in new[] { (false, 1, 1), (true, 1, 1), (true, 5, 4) })
        {
            // Older engines advertise one option with two board sub-options.
            var (f, card, destination, options, index) = StageSlot("JAIL_442", opposing);
            options.PowerOptionList.RemoveAll(o => o.MainOption?.EntityId == card.Id && o.MainOption.PowerKeyword != 0);
            index = options.PowerOptionList.FindIndex(o => o.MainOption?.EntityId == card.Id);
            foreach (var branch in card.ChooseOnePlayables)
                options.PowerOptionList[index].SubOptions.Add(new PowerSubOption { EntityId = branch.Id });
            f.Match.SendOption(options.Index, index, 0, opposing ? 1 : 0, slot);
            Check(card.Controller == destination && card.Zone == destination.BoardZone && destination.BoardZone.Slots.ElementAt(expected - 1) == card,
                "legacy board sub-option places the card in the chosen slot");
        }
        Console.WriteLine("PASS either-side exact native slots and drop prediction: " + ids.Length + " cards");
    }

    private static (Fixture Fixture, IPlayable Card, Controller Destination, PowerAllOptions Options, int Index)
        StageSlot(string id, bool opposing, bool secondHandSlot = false)
    {
        var f = new Fixture();
        var destination = opposing ? f.Player.Opponent : f.Player;
        f.Summon("CS2_182", destination);
        SabberStoneCore.Model.Entities.Entity.FromCard(destination, Cards.FromId("JAIL_511"), zone: destination.BoardZone);
        f.Summon("CS2_182", destination);
        for (int i = 0; i < 5; i++) f.Summon("CS2_182", destination.Opponent);
        if (secondHandSlot) f.Draw("CS2_182");
        var card = f.Draw(id); f.Flush();
        Check(card[GameTag.ZONE_POSITION] == (secondHandSlot ? 2 : 1), id + ": starting hand position");
        typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(f.Match, null);
        var options = (PowerAllOptions)typeof(NativeMatch).GetField("humanOptions", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(f.Match);
        int keyword = opposing ? EitherSideRules.OpposingPowerKeyword : 0;
        int index = options.PowerOptionList.FindIndex(o => o.MainOption?.EntityId == card.Id && o.MainOption.PowerKeyword == keyword);
        Check(index >= 0 && options.PowerOptionList[index].SubOptions.Count == 0, id + ": board option offered without sub-options");
        return (f, card, destination, options, index);
    }

    private static void PlayAtSlot(string id, bool opposing, int slot, bool secondHandSlot = false)
    {
        var (f, card, destination, options, index) = StageSlot(id, opposing, secondHandSlot);
        string scenario = $"{id} player={destination.PlayerId} slot={slot} hand={card[GameTag.ZONE_POSITION]}";
        var before = destination.BoardZone.Slots.ToList();
        int sent = f.Packets.Count;
        f.Match.SendOption(options.Index, index, 0, -1, slot);
        Check(card.Controller == destination && card.Zone == destination.BoardZone, scenario + ": played on selected board");
        Placed(destination.BoardZone, before, card, slot - 1, scenario);
        var firstTaskList = f.Packets.Skip(sent).SelectMany(packet => packet.List)
            .SkipWhile(row => !row.HasPowerStart || (int)row.PowerStart.Type != (int)BlockType.PLAY
                || row.PowerStart.Source != card.Id)
            .Skip(1)
            .TakeWhile(row => !row.HasPowerStart && !row.HasPowerEnd && !row.HasSubSpellStart
                && !(row.HasMetaData && (int)row.MetaData.Type == 21))
            .ToList();
        int enters = firstTaskList.FindIndex(row => row.HasTagChange && row.TagChange.Entity == card.Id
            && row.TagChange.Tag == (int)GameTag.ZONE && row.TagChange.Value == (int)SabberStoneCore.Enums.Zone.PLAY);
        Check(enters >= 0, scenario + ": card enters PLAY in first client task list");
        Check(!opposing || firstTaskList.Any(row => row.HasTagChange && row.TagChange.Entity == card.Id
            && row.TagChange.Tag == (int)GameTag.CONTROLLER && row.TagChange.Value == destination.PlayerId),
            scenario + ": card changes controller in first client task list");
        var nextMove = firstTaskList.Skip(enters + 1).FirstOrDefault(row =>
            row.HasHideEntity
            || row.HasTagChange && row.TagChange.Tag is (int)GameTag.ZONE or (int)GameTag.CONTROLLER or (int)GameTag.ZONE_POSITION
            || (row.FullEntity ?? row.ShowEntity ?? row.ChangeEntity)?.Tags.Any(tag =>
                tag.Name is (int)GameTag.ZONE or (int)GameTag.CONTROLLER or (int)GameTag.ZONE_POSITION) == true);
        Check(nextMove != null && nextMove.HasTagChange && nextMove.TagChange.Entity == card.Id
            && nextMove.TagChange.Tag == (int)GameTag.ZONE_POSITION && nextMove.TagChange.Value == slot,
            scenario + ": card gets its drop position before any other move in first client task list");

        ClientFollows(f, sent, card, slot, destination.PlayerId, scenario);
        var faults = NativeAdmission.ValidatePackets(f.Packets.Select(packet => packet.List)).Where(fault => fault.Rule == "R7").ToArray();
        Check(faults.Length == 0, scenario + ": " + string.Join("; ", faults.AsEnumerable()));
    }

    private static void RejectPastEnd(string id, bool opposing)
    {
        var (f, card, destination, options, index) = StageSlot(id, opposing);
        int slot = destination.BoardZone.SlotCount + 2;
        bool refused = false;
        try { f.Match.SendOption(options.Index, index, 0, -1, slot); }
        catch (ArgumentException error) when (error.Message.StartsWith("Selected board placement is no longer legal", StringComparison.Ordinal))
        { refused = true; }
        Check(refused && card.Zone == f.Player.HandZone && f.Player.UsedMana == 0,
            $"{id} player={destination.PlayerId} slot={slot}: past end refused before payment");
    }

    // Disguised Executioner then destroys a random neighbour, so check the order of the survivors around the card:
    // the cards that were left of the expected slot are still left of it, the others right of it.
    private static void Placed(SabberStoneCore.Model.Zones.BoardZone board, System.Collections.Generic.List<IPlayable> before,
        IPlayable card, int expected, string scenario)
    {
        var after = board.Slots.ToList(); int at = after.IndexOf(card);
        Check(at >= 0 && at <= expected, scenario + $": slot {expected}, got {at}");
        for (int i = 0; i < before.Count; i++)
        {
            int j = after.IndexOf(before[i]);
            if (j >= 0) Check(i < expected == j < at, scenario + $": slot {expected}, got {at} of [{string.Join(",", after.Select(e => e.Card.Id))}]");
        }
    }

    private static void ClientFollows(Fixture f, int sent, IPlayable card, int slot, int side, string scenario)
    {
        var view = TransportFixtures::TransportInvariants.BoardActorInvariant.DroppedCard(f.Packets.Take(sent), card.Id, slot, side,
            f.Packets.Skip(sent));
        int[] Board(Controller side) => side.BoardZone.Slots.Select(e => e.Id).ToArray();
        string boards = $"client [{string.Join(",", view.Board1)}] [{string.Join(",", view.Board2)}], engine [{string.Join(",", Board(f.Player))}] [{string.Join(",", Board(f.Player.Opponent))}]";
        Check(view.Resolved, scenario + ": the client pairs its drop prediction with the play; " + boards);
        Check(view.Zone == (int)SabberStoneCore.Enums.Zone.PLAY && view.Controller == card.Controller.PlayerId,
            scenario + $": the client shows the card on the board of player {card.Controller.PlayerId}, not {view.Controller}; " + boards);
        Check(view.Board1.SequenceEqual(Board(f.Player)) && view.Board2.SequenceEqual(Board(f.Player.Opponent)),
            scenario + ": the client's boards match the engine's; " + boards);
    }
}
