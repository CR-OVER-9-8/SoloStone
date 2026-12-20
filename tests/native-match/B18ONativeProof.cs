using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEnchantment = SabberStoneCore.Model.Entities.Enchantment;

internal static partial class Program
{
    [GroupProof("native-b18-o-native", ProofKind.Native)]
    private static void B18ONative()
    {
        var tick=typeof(NativeMatch).GetMethod("TickTurnTimer",BindingFlags.Instance|BindingFlags.NonPublic,null,new[]{typeof(long)},null);
        Check(tick!=null,"real native deadline polling absent");
        var g=new SabberStoneCore.Model.Game(new GameConfig { RandomSeed=17,StartPlayer=1,Shuffle=false,SkipMulligan=true,
            History=true,Logging=false,Player1Deck=Enumerable.Repeat(Cards.FromId("CS3_035"),30).ToList(),
            Player2Deck=Enumerable.Repeat(Cards.FromId("CS3_035"),30).ToList() });g.StartGame();
        var capture=new Capture();var match=new NativeMatch(capture.Send) { NativeHumanInputReady = () => true };
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match,g);
        FlushHistory(match);g.PowerHistory.Last.Clear();
        int turn=g.Turn;
        tick.Invoke(match,new object[]{0L});tick.Invoke(match,new object[]{14999L});
        Check(g.Turn==turn,"deadline cannot end early");
        tick.Invoke(match,new object[]{15000L});
        Check(g.Turn>turn,"deadline really ends turn");
        Check(NativeHistory(capture).Any(row=>row.HasTagChange && row.TagChange.Tag==7 && row.TagChange.Value==15),"retail TIMEOUT player tag projected");
        capture.SerializeAll();
        Unpinned_IllusionPrivacyAndEmotes();
        OpposingIllusionCopyStaysPrivate();
        RepeatedIllusionBattlecriesShowEachDesignation();
        IllusionChoicesFollowHotSeat();
        IllusionChoicesSurviveRewindReplaySilence();
        OpponentPrepareShowsManaSpent();
        Unpinned_TimeoutChoice();
        Unpinned_DelayedNativeTurn();
    }
    private static void Unpinned_DelayedNativeTurn()
    {
        var g = NativeTailGame(true);
        var capture = new Capture(); var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, g);
        bool queueDrained = false, busy = true, synchronized = false;
        Func<bool> ready = () => queueDrained && !busy && synchronized;
        match.NativeHumanInputReady = ready;
        Check(g.Process(EndTurnTask.Any(g.Player1)), "delayed fixture enters bot turn");
        typeof(NativeMatch).GetMethod("DriveUntilHumanInput", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
        Check(g.CurrentPlayer == g.Player1 && capture.Packets.Any(p => p.Id == 19), "bot turn publishes queued animation history before returning human input");
        int turn = g.Turn;
        long start = (long)(System.Diagnostics.Stopwatch.GetTimestamp() * (1000.0 / System.Diagnostics.Stopwatch.Frequency));
        match.TickTurnTimer(start + 30000);
        Check(g.Turn == turn, "30 seconds of queued bot/start animations cannot expire the human turn");
        queueDrained = true;
        match.TickTurnTimer(start + 40000);
        Check(g.Turn == turn, "drained queue still waits for client busy state");
        busy = false;
        match.TickTurnTimer(start + 50000);
        Check(g.Turn == turn, "idle client still waits for synchronized turn and options");
        synchronized = true;
        match.TickTurnTimer(start + 60000);
        match.TickTurnTimer(start + 74999);
        Check(g.Turn == turn, "full 15 seconds begin only at native readiness");
        busy = true;
        match.TickTurnTimer(start + 80000);
        Check(g.Turn == turn, "expired clock cannot fire while client animates");
        busy = false;
        match.TickTurnTimer(start + 80001);
        Check(g.Turn > turn, "ready client expires without refreshing the started deadline");
    }

    private static SabberStoneCore.Model.Game NativeTailGame(bool timed=false)
    {
        var deck=Enumerable.Repeat(Cards.FromId("CS2_182"),30).ToList();if(timed)deck[0]=Cards.FromId("CS3_035");
        var g=new SabberStoneCore.Model.Game(new GameConfig {RandomSeed=17,StartPlayer=1,Shuffle=false,SkipMulligan=true,
            History=true,Logging=false,Player1Deck=deck,Player2Deck=deck.ToList()});g.StartGame();return g;
    }
    private static void Unpinned_IllusionPrivacyAndEmotes()
    {
        foreach(bool enemy in new[]{false,true})
        {
            var g=NativeTailGame();if(enemy)Check(g.Process(EndTurnTask.Any(g.CurrentPlayer)),"opponent turn");
            var p=g.CurrentPlayer;p.BaseMana=10;
            var capture=new Capture();var match=new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match,g);
            FlushHistory(match);g.PowerHistory.Last.Clear();capture.Packets.Clear();
            var source=Generic.DrawCard(p,Cards.FromId("EDR_780"));
            if (enemy)
            {
                Check(g.Process(PlayCardTask.Any(p, source)), "opponent Illusionist play");
                FlushHistory(match);
            }
            else
            {
                FlushHistory(match);
                g.PowerHistory.Last.Clear();
                typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
                var options = capture.Last<AllOptions>(14);
                int index = options.Options.FindIndex(o => o.MainOption?.Id == source.Id);
                match.SendOption(options.Id, index, 0, -1, 1);
            }
            g.PowerHistory.Last.Clear();
            var payloadIds=g.IdEntityDic.Values.Where(PayloadRules.IsStored).Select(e=>e.Id).ToHashSet();
            foreach(var row in NativeHistory(capture))
            {
                foreach(var e in new[]{row.FullEntity,row.ShowEntity,row.ChangeEntity}.Where(e=>e!=null))
                {
                    Check(e.Tags.All(t=>!NativeTailRules.IsInternalTag((GameTag)t.Name) && !PayloadRules.IsInternalTag((GameTag)t.Name)),"private illusion/flag tags filtered");
                    if(payloadIds.Contains(e.Entity))Check(string.IsNullOrEmpty(e.Name) && HasOnlyHiddenTags(e.Tags),"neither player sees designated payload identity");
                }
                if(row.HasTagChange)Check(!NativeTailRules.IsInternalTag((GameTag)row.TagChange.Tag) && !PayloadRules.IsInternalTag((GameTag)row.TagChange.Tag),"private deltas filtered");
            }
            var actors=NativeHistory(capture).Where(r=>r.ShowEntity?.Name=="EDR_780e1").Select(r=>r.ShowEntity).ToArray();
            Check(actors.Select(a=>a.Entity).Distinct().Count()==2 && actors.All(a=>!a.Tags.Any(t=>t.Name==2 && t.Value!=0)),"both public actors equally ambiguous: "+string.Join(",",actors.Select(a=>a.Entity+":"+string.Join("/",a.Tags.Select(t=>t.Name+"="+t.Value)))));
            var choices = IllusionChoices(capture).Where(choice => choice.Value != 0).ToArray();
            if (enemy) Check(choices.Length == 0, "opponent Illusionist emits no nonzero HIDDEN_CHOICE");
            else
            {
                foreach (var actor in actors)
                {
                    var host = ((EngineEnchantment)g.IdEntityDic[actor.Entity]).Target;
                    int designation = PayloadRules.Entries(host, NativeTailRules.IllusionKey).Single()[PayloadRules.Value];
                    Check(choices.Where(choice => choice.Entity == actor.Entity).Select(choice => choice.Value)
                            .SequenceEqual(new[] { designation == 1 ? 62722 : 62723 }),
                        "friendly Illusionist enchantment receives its owner's choice");
                }
                Check(choices.Select(choice => choice.Value).OrderBy(value => value).SequenceEqual(new[] { 62722, 62723 }),
                    "friendly Illusionist exposes one illusion and one real copy");
            }
            // A copied hidden stored card shuffled to the opponent deck must not be exposed by the new facility.
            capture.Packets.Clear();
            var stored=PayloadRules.Entries(source,NativeTailRules.IllusionKey).Single();
            var hidden=Generic.Copy(p,source,stored,SabberStoneCore.Enums.Zone.DECK);FlushHistory(match);g.PowerHistory.Last.Clear();
            Check(NativeHistory(capture).SelectMany(r=>new[]{r.FullEntity,r.ShowEntity,r.ChangeEntity}).Where(e=>e!=null && e.Entity==hidden.Id)
                .All(e=>string.IsNullOrEmpty(e.Name) && HasOnlyHiddenTags(e.Tags)),"generated-to-deck identity remains hidden");
            match.NativeHumanSorrySupported = () => true;
            match.NativeNpcSorrySupported = () => true;
            match.PresentationSettings.Emotes = true;
            PegasusGame.UserUI emote = null;
            match.NativeNpcUserUI = packet => { emote = packet; return true; };
            Check(!match.ReceiveNativeEmote((int)EmoteType.SORRY)
                && !match.SendNpcPresentation(new NpcPresentationEvent(g.Player2.PlayerId, "Sorry")), "native Sorry rejected before unlock");
            var guard=(Minion)SabberStoneCore.Model.Entities.Entity.FromCard(p,Cards.FromId("JAIL_703"));Generic.SummonBlock(g,guard,-1,null);guard.Destroy();g.DeathProcessingAndAuraUpdate();
            FlushHistory(match);g.PowerHistory.Last.Clear();
            Check(match.AvailableEmotes(p.Id).Contains(NativeMatch.OfflineEmote.Sorry) && !match.AvailableEmotes(p.Id).Contains(NativeMatch.OfflineEmote.Wow),"semantic menu replaces only Wow");
            Check(match.AvailableEmotes(p.Opponent.Id).Contains(NativeMatch.OfflineEmote.Wow),"other controller menu unchanged");
            Check(match.NativeSorryTransportAvailable, "native Sorry available on supported hero with bound slot");
            if (enemy)
            {
                Check(!match.ReceiveNativeEmote((int)EmoteType.SORRY), "human cannot use NPC unlock");
                Check(match.SendNpcPresentation(new NpcPresentationEvent(g.Player2.PlayerId, "Wow"))
                    && emote?.Emote == (int)EmoteType.SORRY, "NPC Wow slot sends Sorry");
                match.NativeNpcSorrySupported = () => false;
                Check(match.SendNpcPresentation(new NpcPresentationEvent(g.Player2.PlayerId, "Wow"))
                    && emote?.Emote == (int)EmoteType.WOW, "hero without a Sorry line retains Wow");
            }
            else Check(match.ReceiveNativeEmote((int)EmoteType.SORRY) && !match.ReceiveNativeEmote((int)EmoteType.SORRY),
                "native human Sorry enabled with rate limit");
            g.State = State.COMPLETE;
            Check(!NativeMatch.SorryUnlocked(p) && match.AvailableEmotes(p.Id).Contains(NativeMatch.OfflineEmote.Wow)
                && !match.AvailableEmotes(p.Id).Contains(NativeMatch.OfflineEmote.Sorry), "completed staged game removes Guard's emote substitution");
            match.NativeNpcSorrySupported = () => true;
            Check(!match.SendNpcPresentation(new NpcPresentationEvent(g.Player2.PlayerId, "Sorry")), "completed game cannot send Guard Sorry");
            g.State = State.RUNNING;
            match.EmotesSquelched=true;Check(!match.TryEmote(p.Opponent.Id,NativeMatch.OfflineEmote.Greetings),"squelch retained");
            capture.SerializeAll();
        }
    }

    private static IEnumerable<(int Entity, int Value)> IllusionChoices(Capture capture)
    {
        const int hiddenChoice = (int)GameTag.HIDDEN_CHOICE;
        var history = NativeHistory(capture);
        return history.SelectMany(row => new[] { row.FullEntity, row.ShowEntity, row.ChangeEntity }
                .Where(entity => entity != null)
                .SelectMany(entity => entity.Tags.Where(tag => tag.Name == hiddenChoice)
                    .Select(tag => (Entity: entity.Entity, tag.Value))))
            .Concat(history.Where(row => row.HasTagChange && row.TagChange.Tag == hiddenChoice)
                .Select(row => (row.TagChange.Entity, row.TagChange.Value)));
    }

    private static void OpposingIllusionCopyStaysPrivate()
    {
        var g = NativeTailGame();
        var capture = new Capture();
        var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, g);
        var human = g.Player1;
        var opponent = g.Player2;
        Check(g.Process(EndTurnTask.Any(human)), "opponent turn for Illusionist");
        opponent.BaseMana = 10;
        var source = Generic.DrawCard(opponent, Cards.FromId("EDR_780"));
        Check(g.Process(PlayCardTask.Any(opponent, source)) && g.Process(EndTurnTask.Any(opponent)),
            "opponent plays Illusionist and returns turn to human");
        human.BaseMana = 10;
        var faceless = (Minion)Generic.DrawCard(human, Cards.FromId("EX1_564"));
        FlushHistory(match);
        g.PowerHistory.Last.Clear();
        capture.Packets.Clear();

        Check(g.Process(PlayCardTask.MinionTarget(human, faceless, (Minion)source)), "human copies opponent Illusionist");
        var copied = g.IdEntityDic[faceless.Id];
        var actor = copied.AppliedEnchantments.Single(e => e.Card.Id == "EDR_780e1");
        Check(actor.Controller == human
            && PayloadRules.Entries(copied, NativeTailRules.IllusionKey).Single()[PayloadRules.OriginPlayer] == opponent.PlayerId,
            "friendly copy kept the opponent's designation");
        FlushHistory(match);
        Check(NativeHistory(capture).Any(row => row.ShowEntity?.Entity == actor.Id && row.ShowEntity.Name == "EDR_780e1"),
            "copied enchantment appears on the wire");
        Check(IllusionChoices(capture).All(choice => choice.Value == 0),
            "copying an opposing Illusionist emits no nonzero HIDDEN_CHOICE");
        capture.SerializeAll();
    }

    private static void RepeatedIllusionBattlecriesShowEachDesignation()
    {
        var g = NativeTailGame();
        var capture = new Capture();
        var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, g);
        var owner = g.Player1;
        owner.BaseMana = 10;
        owner.ExtraBattlecry = true;
        var source = Generic.DrawCard(owner, Cards.FromId("EDR_780"));
        Check(g.Process(PlayCardTask.Any(owner, source)), "Illusionist resolves two Battlecries");
        FlushHistory(match);
        var choices = IllusionChoices(capture).Where(choice => choice.Value != 0).ToLookup(choice => choice.Entity, choice => choice.Value);
        Check(owner.BoardZone.Count == 3 && choices.Count == 5,
            "double Battlecry creates three bodies with five designation enchantments");
        bool differentDesignationsOnOneBody = false;
        foreach (var body in owner.BoardZone)
        {
            var actors = body.AppliedEnchantments.Where(e => e.Card.Id == "EDR_780e1").OrderBy(e => e.Id).ToArray();
            var designations = PayloadRules.Entries(body, NativeTailRules.IllusionKey)
                .OrderBy(e => e.Id).Select(e => e[PayloadRules.Value] == 1 ? 62722 : 62723).ToArray();
            differentDesignationsOnOneBody |= designations.Distinct().Count() > 1;
            Check(actors.SelectMany(actor => choices[actor.Id]).SequenceEqual(designations)
                && actors.All(actor => choices[actor.Id].Count() == 1), "each enchantment shows its own pair's designation");
        }
        Check(differentDesignationsOnOneBody, "fixture exercises two different designations on a single body");
        capture.SerializeAll();
    }

    private static void IllusionChoicesFollowHotSeat()
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "mage", "mage", 42) {
            DebugScenario = DebugScenario.Parse("hotSeat=1\nhumanSeat=first"), StartingPlayer = 1 };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var g = match.Game;
        var owner = g.Player1;
        owner.BaseMana = 10;
        var source = Generic.DrawCard(owner, Cards.FromId("EDR_780"));
        Check(g.Process(PlayCardTask.Any(owner, source)), "first hot-seat player casts Illusionist");
        FlushHistory(match);
        g.PowerHistory.Last.Clear();
        var expected = IllusionChoices(capture).Where(choice => choice.Value != 0).ToHashSet();
        Check(expected.Select(choice => choice.Value).OrderBy(value => value).SequenceEqual(new[] { 62722, 62723 }),
            "first seat saw both designations before handover");

        capture.Packets.RemoveAll(packet => packet.Id == 19);
        SendEndTurn(match, capture);
        var opposingChoices = IllusionChoices(capture).ToArray();
        Check(match.LocalSeat == 2 && NativeHistory(capture).Any(row => row.HasResetGame)
            && opposingChoices.All(choice => choice.Value == 0)
            && expected.All(choice => opposingChoices.Contains((choice.Entity, 0))), "handover clears both choices for the opposing seat");

        capture.Packets.RemoveAll(packet => packet.Id == 19);
        SendEndTurn(match, capture);
        Check(match.LocalSeat == 1
            && NativeHistory(capture).Any(row => row.HasResetGame)
            && expected.SetEquals(IllusionChoices(capture).Where(choice => choice.Value != 0)),
            "handover restores both designations for the returning owner");
        capture.SerializeAll();
    }

    private static void IllusionChoicesSurviveRewindReplaySilence()
    {
        var g = NativeTailGame();
        var capture = new Capture();
        var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, g);
        FlushHistory(match);
        g.PowerHistory.Last.Clear();

        var human = g.Player1;
        human.BaseMana = 10;
        var source = Generic.DrawCard(human, Cards.FromId("EDR_780"));
        Check(g.Process(PlayCardTask.Any(human, source)), "human plays Illusionist before Rewind");
        FlushHistory(match);
        var expected = IllusionChoices(capture).Where(choice => choice.Value != 0).Distinct().ToArray();
        Check(expected.Select(choice => choice.Value).OrderBy(value => value).SequenceEqual(new[] { 62722, 62723 }),
            "human sees both Illusionist choices before Rewind");
        var humanBodies = human.BoardZone.Select(minion => minion.Id).ToArray();

        Check(g.Process(EndTurnTask.Any(human)), "opponent turn for Rewind");
        FlushHistory(match);
        var opponent = g.Player2;
        opponent.BaseMana = 10;
        var opposingSource = Generic.DrawCard(opponent, Cards.FromId("EDR_780"));
        Check(g.Process(PlayCardTask.Any(opponent, opposingSource)), "opponent plays Illusionist before Rewind");
        var opposingActors = opponent.BoardZone.SelectMany(minion => minion.AppliedEnchantments)
            .Where(actor => actor.Card.Id == "EDR_780e1").Select(actor => actor.Id).ToArray();
        Check(opposingActors.Length == 2, "opponent has two Illusionist choices to keep private");
        FlushHistory(match);
        g.PowerHistory.Last.Clear();

        var cease = Generic.DrawCard(opponent, Cards.FromId("TIME_433"));
        Check(g.Process(PlayCardTask.Any(opponent, cease)) && g.Rewind?.RewindEntityId > 0,
            "Cease to Exist opens Rewind choice");
        FlushHistory(match);
        capture.Packets.Clear();

        Check(g.Process(ChooseTask.Pick(opponent, g.Rewind.RewindEntityId)), "opponent rewinds Cease to Exist");
        Check(humanBodies.Count(id => g.IdEntityDic[id] is Minion { IsSilenced: true } minion
            && minion.Zone == g.Player1.GraveyardZone) == 1, "replay silences and destroys an Illusionist before history is sent");
        FlushHistory(match);

        var history = NativeHistory(capture);
        int start = history.FindIndex(row => row.HasPowerStart && (int)row.PowerStart.Type == (int)BlockType.GAME_RESET);
        Check(start >= 0 && start + 1 < history.Count && history[start + 1].HasResetGame
            && history[start + 1].ResetGame.SourceIsRewind,
            "Rewind emits GAME_RESET");
        int end = history.FindIndex(start + 1, row => row.HasPowerStart || row.HasPowerEnd);
        Check(end >= 0 && history[end].HasPowerEnd, "GAME_RESET closes before replay blocks");
        var resetRows = history.Skip(start + 1).Take(end - start - 1).ToArray();
        const int hiddenChoice = (int)GameTag.HIDDEN_CHOICE;
        var resetChoices = resetRows.Where(row => row.FullEntity?.Name == "EDR_780e1")
            .SelectMany(row => row.FullEntity.Tags.Where(tag => tag.Name == hiddenChoice)
                .Select(tag => (Entity: row.FullEntity.Entity, tag.Value)));
        var expectedReset = expected.Concat(opposingActors.Select(id => (Entity: id, Value: 0)));
        Check(resetChoices.OrderBy(choice => choice.Entity).SequenceEqual(expectedReset.OrderBy(choice => choice.Entity)),
            "GAME_RESET snapshots preserve both human choices and clear both opposing choices");
        Check(!resetRows.Any(row => row.HasTagChange && row.TagChange.Tag == hiddenChoice
            && row.TagChange.Value != 0 && opposingActors.Contains(row.TagChange.Entity)),
            "GAME_RESET emits no nonzero opposing HIDDEN_CHOICE delta");
        capture.SerializeAll();
    }

    private static void OpponentPrepareShowsManaSpent()
    {
        var g = NativeTailGame();
        var capture = new Capture();
        var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, g);
        Check(g.Process(EndTurnTask.Any(g.Player1)), "opponent turn for Prepare");
        var opponent = g.Player2;
        opponent.BaseMana = 3;
        opponent.TemporaryMana = 2;
        var card = Generic.DrawCard(opponent, Cards.FromId("CS2_187"));
        PrepareRules.Grant(card);
        FlushHistory(match);
        g.PowerHistory.Last.Clear();
        capture.Packets.Clear();

        Check(card.Cost == 5 && g.Process(PrepareCardTask.Any(opponent, card)), "opponent prepares a five-cost card");
        Check(opponent.TemporaryMana == 0 && opponent.UsedMana == 2, "Prepare pays four mana across both pools");
        FlushHistory(match);
        var rows = NativeHistory(capture).ToArray();
        int start = Array.FindIndex(rows, row => row.HasPowerStart && (int)row.PowerStart.Type == (int)BlockType.DECK_ACTION
            && row.PowerStart.Source == card.Id);
        Check(start >= 0 && rows.Skip(start + 1).TakeWhile(row => !row.HasPowerEnd).Any(row => row.HasTagChange
            && row.TagChange.Entity == card.Id && row.TagChange.Tag == (int)GameTag.PREPARE_REVEALED && row.TagChange.Value == 4),
            "hidden opponent Prepare reports four mana inside its DECK_ACTION");
        Check(rows.SelectMany(row => new[] { row.FullEntity, row.ShowEntity, row.ChangeEntity }).All(entity =>
            entity == null || entity.Entity != card.Id || string.IsNullOrEmpty(entity.Name)), "Prepare keeps the opponent card hidden");
        capture.SerializeAll();
    }

    private static void Unpinned_TimeoutChoice()
    {
        var g=NativeTailGame(true);var p=g.Player1;p.BaseMana=10;
        var capture=new Capture();var match=new NativeMatch(capture.Send) { NativeHumanInputReady = () => true };
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match,g);FlushHistory(match);g.PowerHistory.Last.Clear();
        match.TickTurnTimer(0);int turn=g.Turn;
        var discover=Generic.DrawCard(p,Cards.FromId("MEND_307"));Check(g.Process(PlayCardTask.Any(p,discover)),"mandatory Discover before deadline");
        Check(g.GetPendingDecisions().Any(),"real pending choice fixture");FlushHistory(match);g.PowerHistory.Last.Clear();
        typeof(NativeMatch).GetMethod("SendHumanChoice", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
        int published = capture.Last<EntityChoices>(17).Id;
        match.TickTurnTimer(15000);
        Check(capture.Last<EntitiesChosen>(13).ChooseEntities.Id == published, "timeout acknowledges the published choice ID");
        Check(g.Turn>turn && !g.Resolution.HasSuspendedEffect && p.Choice==null,"expiry answers choice and cannot stall");
        var ordinary=NativeTailGame();match=new NativeMatch(capture.Send);typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match,ordinary);
        int untimed=ordinary.Turn;match.TickTurnTimer(long.MaxValue-1);Check(ordinary.Turn==untimed,"ordinary matches remain untimed");
    }

}
