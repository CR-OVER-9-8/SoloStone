using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    [GroupProof("dec20-card-rules-batch2-native", ProofKind.Native)]
    private static void Dec20CardRulesBatch2History()
    {
        foreach (bool bot in new[] { false, true })
        {
            foreach (int nurses in new[] { 1, 2 })
            {
                var (surgeryMatch, surgeryCapture) = AnimationMatch(bot);
                var player = surgeryMatch.Game.CurrentPlayer;
                var hourglass = (Minion)EngineEntity.FromCard(player.Opponent, Cards.FromId("TIME_050"), zone: player.Opponent.BoardZone);
                while (player.BoardZone.FreeSpace > nurses)
                    EngineEntity.FromCard(player, Cards.FromId("CS2_182"), zone: player.BoardZone);
                var surgery = EngineEntity.FromCard(player, Cards.FromId("JAIL_454"), zone: player.HandZone);
                int start = SendDec20Batch2Play(surgeryMatch, surgeryCapture, surgery, hourglass, 0, bot);
                var tags = History(surgeryCapture, start).Where(row => row.HasTagChange && row.TagChange.Entity == hourglass.Id)
                    .Select(row => row.TagChange).ToArray();
                int expectedAttack = nurses == 1 ? 6 : 1;
                int expectedHealth = nurses == 1 ? 4 : 6;
                Check(hourglass.AttackDamage == expectedAttack && hourglass.Health == expectedHealth
                    && tags.LastOrDefault(tag => tag.Tag == (int)GameTag.ATK)?.Value == expectedAttack
                    && tags.LastOrDefault(tag => tag.Tag == (int)GameTag.HEALTH)?.Value == expectedHealth,
                    $"Surgery publishes Hourglass stats after {nurses} forced attack(s), opponent={bot}");
            }

            var (match, capture) = AnimationMatch(bot);
            var owner = match.Game.CurrentPlayer;
            var left = EngineEntity.FromCard(owner, Cards.FromId("CS2_182"), zone: owner.BoardZone);
            var right = EngineEntity.FromCard(owner, Cards.FromId("CS2_182"), zone: owner.BoardZone);
            var husk = EngineEntity.FromCard(owner, Cards.FromId("EDR_810"), zone: owner.HandZone);
            SendDec20Batch2Play(match, capture, husk, null, 2, bot);
            var board = owner.BoardZone.ToArray();
            Check(board.Length == 5 && board[0] == left && board[1].Card.Id == "EDR_810t" &&
                board[2] == husk && board[3].Card.Id == "EDR_810t" && board[4] == right,
                "Husk summons one Leech on each side");
            var rows = History(capture, 0);
            var slots = board.Select(m => ReplayNativeEntityTags(rows, m.Id)
                .GetValueOrDefault((int)GameTag.ZONE_POSITION)).ToArray();
            Check(slots.SequenceEqual(new[] { 1, 2, 3, 4, 5 }),
                $"Husk native slots match the board (opponent={bot}, slots={string.Join(",", slots)})");

            (match, capture) = AnimationMatch(bot);
            owner = match.Game.CurrentPlayer;
            EngineEntity.FromCard(owner, Cards.FromId("EDR_849"), zone: owner.BoardZone);
            var recipient = EngineEntity.FromCard(owner, Cards.FromId("CS2_182"), zone: owner.HandZone);
            int startOfPlay = SendDec20Batch2Play(match, capture, recipient, null, 2, bot);
            var grant = recipient.AppliedEnchantments.Single();
            var shown = History(capture, startOfPlay).Where(row => row.HasShowEntity && row.ShowEntity.Entity == grant.Id).ToArray();
            Check(shown.Length > 0 && shown.All(row => SnapshotTag(row, GameTag.ENCHANTMENT_INVISIBLE) == 1),
                "Raptor keyword actor is hidden from the client tooltip");
        }
        System.Console.WriteLine("PASS Dec 20 card history: Hourglass Attack, Husk slots, hidden Raptor actor, R7 on both seats");
    }

    private static int SendDec20Batch2Play(NativeMatch match, Capture capture, IPlayable source, ICharacter target, int slot, bool bot)
    {
        FlushFieldHistory(match);
        int cursor = capture.Packets.Count;
        if (bot)
            InvokeProcess(match, PlayCardTask.Any(source.Controller, source, target, zonePosition: slot - 1));
        else
        {
            typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
            var options = capture.Last<AllOptions>(14);
            int index = options.Options.FindIndex(option => option.MainOption?.Id == source.Id);
            Check(index >= 0, source.Card.Id + " native play option offered");
            match.SendOption(options.Id, index, target?.Id ?? 0, -1, slot);
        }
        FlushFieldHistory(match);
        var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(packet => packet.List))
            .Where(fault => fault.Rule == "R7").ToArray();
        Check(faults.Length == 0, source.Card.Id + " R7 " + string.Join(", ", faults.Select(fault => fault.ToString())));
        return cursor;
    }
}
