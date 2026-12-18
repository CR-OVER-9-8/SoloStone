using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    private static void UldumFxHistory()
    {
        foreach (bool bot in new[] { false, true })
        {
            UldumPlayHistory(bot);
            PoweredUpGlowTests.UldumReferences(bot);
            foreach (string id in new[] { "ULD_131", "ULD_155", "ULD_433", "ULD_431", "ULD_724",
                "ULD_326", "ULD_291", "ULD_140", "ULD_711" })
            {
                var (match, capture) = AnimationMatch(bot);
                var quest = InstallHistoryQuest(match, id);
                int cursor = capture.Packets.Count;
                var owner = quest.Controller;
                if (id == "ULD_131")
                    InvokeProcess(match, owner.Options().Single(t => t.PlayerTaskType == PlayerTaskType.END_TURN));
                else if (id == "ULD_433")
                {
                    var coin = EngineEntity.FromCard(owner, Cards.FromId("GAME_005"), zone: owner.HandZone);
                    FlushFieldHistory(match);
                    InvokeProcess(match, owner.Options().First(t => t.Source == coin));
                }
                else if (id == "ULD_711")
                {
                    owner.Hero[GameTag.ATK] = 2;
                    owner.Hero.IsExhausted = false;
                    FlushFieldHistory(match);
                    InvokeProcess(match, HeroAttackTask.Any(owner, owner.Opponent.Hero));
                }
                else QuestRules.Advance(quest);
                FlushFieldHistory(match);
                var history = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToList();
                string label = $"{id} opponent={bot}";
                int complete = history.FindIndex(e => e.HasPowerStart && e.PowerStart.Source == quest.Id
                    && e.PowerStart.TriggerKeyword == (int)GameTag.QUEST && e.PowerStart.ShowInHistory);
                Check(complete > 0 && history[complete - 1].HasPowerEnd, label + " separate quest completion tile");
                int progress = history.FindIndex(e => e.HasPowerStart && e.PowerStart.Source == quest.Id
                    && (int)e.PowerStart.Type == (int)BlockType.TRIGGER && !e.PowerStart.HasTriggerKeyword);
                int finishIndex = id is "ULD_131" or "ULD_433" or "ULD_711" ? 1 : 0;
                Check(progress >= 0 && progress < complete && history[progress].PowerStart.EffectIndex == 1 - finishIndex
                    && history[complete].PowerStart.EffectIndex == finishIndex, label + " progress and reward effects");
                var reward = quest.Controller.Hero.HeroPower;
                var full = history.Skip(complete + 1).TakeWhile(e => !e.HasPowerEnd).FirstOrDefault(e => e.HasFullEntity);
                Check(full != null && full.FullEntity.Entity == reward.Id && full.FullEntity.Name == reward.Card.Id,
                    label + " visible replacement power in completion block");
            }
            foreach (var target in new[] { ("CS2_182", 4), ("CS2_231", 1) })
            {
                var (match, capture) = AnimationMatch(bot);
                var p = match.Game.CurrentPlayer;
                var victim = (Minion)EngineEntity.FromCard(p.Opponent, Cards.FromId(target.Item1));
                Generic.SummonBlock.Invoke(match.Game, victim, 0, null);
                var spell = EngineEntity.FromCard(p, Cards.FromId("ULD_134"), zone: p.HandZone);
                FlushFieldHistory(match);
                int cursor = capture.Packets.Count;
                InvokeProcess(match, p.Options().First(t => t.Source == spell && t.Target == victim));
                FlushFieldHistory(match);
                var h = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List);
                var attacks = h.Where(e => e.HasPowerStart && (int)e.PowerStart.Type == (int)BlockType.ATTACK)
                    .Select(e => e.PowerStart).ToArray();
                Check(attacks.Length == target.Item2 && attacks.All(a => a.Target == victim.Id)
                    && attacks.Select(a => a.Source).Distinct().Count() == attacks.Length,
                    $"BEEEES opponent={bot} distinct attackers stop on lethal against {target.Item1}");
            }
        }
        Console.WriteLine("PASS 135 Uldum plays and three Lackeys (R7), card text references, quest rewards and forced attacks from both seats");
    }

    private static void UldumPlayHistory(bool bot)
    {
        int count = 0;
        var printings = Cards.All.Where(c => c.Collectible && c.Id.StartsWith("ULD_", StringComparison.Ordinal));
        var lackeys = new[] { "DAL_613", "ULD_616", "DRG_052" }.Select(id => Cards.FromId(id));
        foreach (var card in printings.Concat(lackeys))
        {
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "mage", "warrior", 777) { IsWild = true,
                DebugScenario = DebugScenario.Parse("humanSeat=first\nhumanBoard=CS2_182,CS2_120\nnpcBoard=CS2_182,CS2_120") };
            match.Start();
            match.SendChoices(capture.Last<PegasusGame.EntityChoices>(17).Id, new System.Collections.Generic.List<int>());
            if (bot) InvokeProcess(match, match.Game.Player1.Options().Single(t => t.PlayerTaskType == PlayerTaskType.END_TURN));
            var owner = match.Game.CurrentPlayer;
            owner.BaseMana = 10;
            owner.Hero.Damage = 5;
            owner.BoardZone[0].Damage = 1;
            if (card.Id == "ULD_500")
                while (owner.DeckZone.Count > 1) owner.SetasideZone.Add(owner.DeckZone.Remove(0));
            if (card.Id == "ULD_236")
                owner.DeckZone.Add(EngineEntity.FromCard(owner, Cards.FromId("CS2_025")));
            if (card.Id == "ULD_727")
            {
                owner.BoardZone[0].ToBeDestroyed = true;
                match.Game.DeathProcessingAndAuraUpdate();
            }
            var source = EngineEntity.FromCard(owner, card, zone: owner.HandZone);
            if (bot && card.Id == "ULD_286")
                Generic.AddEnchantmentBlock(match.Game, Cards.FromId("CS2_009e"), source, owner.Opponent.BoardZone[0]);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            var action = owner.Options().FirstOrDefault(t => t.Source == source
                && (card.Id != "ULD_286" || t.Target == owner.Opponent.BoardZone[0]));
            string label = $"{card.Id} opponent={bot}";
            Check(action != null, label + " legal play");
            InvokeProcess(match, action);
            FlushFieldHistory(match);
            if (card.Id is "ULD_500" or "ULD_160" or "ULD_209" or "ULD_236" or "ULD_727" or "DRG_052")
            {
                Check(owner.Choice != null, label + " opens Discover");
                InvokeProcess(match, ChooseTask.Pick(owner, owner.Choice.Choices.First()));
                FlushFieldHistory(match);
                Check(owner.Choice == null && match.Game.HistoryFacts.Query.Discoveries().Count() == 1,
                    label + " completes a single Discover");
            }
            if (card.Id == "ULD_178")
            {
                for (int pick = 1; pick <= 2; pick++)
                {
                    Check(owner.Choice != null, label + " Siamat choice " + pick);
                    InvokeProcess(match, ChooseTask.Pick(owner, owner.Choice.Choices.First()));
                    FlushFieldHistory(match);
                }
                Check(owner.Choice == null, label + " Siamat completed");
            }
            Check(!NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(packet => packet.List))
                .Any(fault => fault.Rule == "R7"), label + " passes native PLAY admission rule R7");
            var h = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToArray();
            Check(h.Any(e => e.HasPowerStart && e.PowerStart.Source == source.Id
                && (int)e.PowerStart.Type == (int)BlockType.PLAY), label + " PLAY block");
            if (card.Id == "ULD_286")
            {
                var shadows = owner.DeckZone.Where(c => c.Card.Id == "ULD_286t").ToArray();
                Check(shadows.Length == 3, label + " three Shadows");
                var entries = WireHistory(capture, cursor);
                AssertBatchedShuffle(entries, shadows, owner, source.Id, BlockType.POWER, label, revealed: true);
                int display = shadows.Select(x => x[GameTag.TAG_SCRIPT_DATA_NUM_1]).Distinct().Single();
                Check(display != action.Target.Id && entries.Any(e => SnapshotEntity(e) == display
                    && SnapshotName(e) == action.Target.Card.Id), label + " public frozen name");
                foreach (var shadow in shadows)
                {
                    if (!bot)
                        Check(entries.Any(e => e.HasShowEntity && e.ShowEntity.Entity == shadow.Id
                            && TagValue(e.ShowEntity.Tags, GameTag.TAG_SCRIPT_DATA_NUM_1) == display),
                            label + " face-up Shadow references the selected minion");
                    int stored = PayloadRules.Entries(shadow, 1).Single().Id;
                    Check(!entries.Any(e => SnapshotEntity(e) == stored && !string.IsNullOrEmpty(SnapshotName(e))),
                        label + " stored summon remains private");
                }
            }
            if (bot && card.IsSecret)
                Check(!h.Any(e => e.HasShowEntity && e.ShowEntity.Name == card.Id
                    || e.HasFullEntity && e.FullEntity.Name == card.Id
                    || e.HasChangeEntity && e.ChangeEntity.Name == card.Id),
                    label + " opposing secret remains anonymous until triggered");
            else if (bot)
                Check(h.Any(e => e.HasShowEntity && e.ShowEntity.Entity == source.Id && e.ShowEntity.Name == card.Id),
                    label + " opponent reveals played card");
            if (card.Collectible) count++;
        }
        Check(count == 135, "all Uldum printings including earlier waves");
    }
}
