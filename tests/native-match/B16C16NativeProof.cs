using System;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
internal static partial class Program
{
    [GroupProof("b16-c16-native", ProofKind.Native)]
    private static void B16C16Native()
    {
        var g=DrawFixture(); Check(g.Process(EndTurnTask.Any(g.Player1)),"opponent turn");
        var p=g.Player2;
        var capture=new Capture(); var match=new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match,g);
        void Flush()
        {
            typeof(NativeMatch).GetMethod("SendHistory",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(match,new object[]{g.PowerHistory.Last});
            g.PowerHistory.Last.Clear();
        }
        Flush();
        var shokk=Generic.DrawCard(p,Cards.FromId("TLC_830t")); Flush();
        p.BaseMana=10;p.UsedMana=0;
        Check(g.Process(PlayCardTask.Any(p,shokk)),"opponent Shokk play"); Flush();
        int choices=0;
        while(p.Choice!=null)
        {
            choices++;
            var offers=p.Choice.Choices.ToArray();
            foreach(int offer in offers) AssertHiddenDraw(capture,offer,"Shokk opponent Discover");
            var decision=g.GetPendingDecisions().Single();
            Check(g.TryAnswer(new DecisionAnswer(decision.Id,decision.ControllerId,new[]{offers[0]}),out var error),error);
            Flush(); AssertHiddenDraw(capture,offers[0],"Shokk generated hand");
        }
        Check(choices==3 && p.Options().Count>0,"Shokk completes three decisions without stall");
        SabberStoneCore.Model.Entities.Enchantment.GetInstance(p,p.Hero,p,Cards.FromId("JAIL_509e"));
        while(!p.HandZone.IsFull) Generic.DrawCard(p,Cards.FromId("CS2_182"));
        var retained=EngineEntity.FromCard(p,Cards.FromId("CS2_029"),zone:p.DeckZone);
        Generic.Draw(p,retained); Flush();
        AssertHiddenDraw(capture,retained.Id,"Godfrey retained overdraw");
        p.SetasideZone.Add(p.HandZone.Remove(p.HandZone[0])); Flush();
        Check(retained.Zone==p.HandZone && retained.Cost==3,"Godfrey return");
        AssertHiddenDraw(capture,retained.Id,"Godfrey returned hand");
        Check(DrawRows(capture).Where(r=>r.HasTagChange).All(r=>!PayloadRules.IsInternalTag((GameTag)r.TagChange.Tag)),"private payload tags filtered");
        capture.SerializeAll();
        Console.WriteLine("PASS C16 opponent Discover/generated hand/backlog privacy and decision completion");
    }

    [GroupProof("food-chain-native", ProofKind.Native)]
    private static void FoodChainNative()
    {
        foreach (bool bot in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(bot);
            var owner = match.Game.CurrentPlayer;
            var quest = QuestNativeProof.Play(match.Game, owner, "TLC_830");
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            foreach (int attack in new[] { 3, 7, 3 })
            {
                var beast = QuestNativeProof.Add(owner, "CS2_172");
                beast[GameTag.ATK] = attack;
                FlushFieldHistory(match);
                var option = owner.Options().First(task => task.PlayerTaskType == PlayerTaskType.PLAY_CARD && task.Source?.Id == beast.Id);
                InvokeProcess(match, option);
                FlushFieldHistory(match);
            }
            var flags = new[] { GameTag.TAG_SCRIPT_DATA_NUM_1, GameTag.TAG_SCRIPT_DATA_NUM_2,
                GameTag.TAG_SCRIPT_DATA_NUM_3, GameTag.TAG_SCRIPT_DATA_NUM_4 };
            var progress = History(capture, cursor).Where(row => row.HasTagChange && row.TagChange.Entity == quest.Id)
                .Select(row => row.TagChange).ToArray();
            Check(progress.Where(tag => flags.Contains((GameTag)tag.Tag)).Select(tag => (tag.Tag, tag.Value))
                .SequenceEqual(new[] { ((int)flags[1], 1), ((int)flags[3], 1) })
                && progress.Where(tag => tag.Tag == (int)GameTag.QUEST_PROGRESS).Select(tag => tag.Value).SequenceEqual(new[] { 1, 2 }),
                "Food Chain publishes precisely the completed rows and total for either seat");
            CheckPlayAdmission(capture, "Food Chain");
            capture.SerializeAll();
            match.StopNpc();
        }
        Console.WriteLine("PASS Food Chain individual progress flags, both seats");
    }
}
