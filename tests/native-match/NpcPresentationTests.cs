using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PegasusGame;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class NpcPresentationTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception("NpcPresentation: " + message); }
    public static void Run()
    {
        AnimationSettle();
        ReviewRegressions();
        PacketMapping();
        HiddenPublicBoundary();
        NativeTriggers();
        foreach (var profile in NpcCatalog.All)
        {
            IdentityAndPackets(profile);
            ConcessionHistoryAndSettlement(profile);
            UnsafeDecisionsCannotConcede(profile);
        }
        RealBoardAndExhaustedConcessions();
        TiltPersonalityCatalog();
        TiltConcessionHistoryAndSettlement();
        PendingConcessionInterrupts();
        EarnedWellPlayed();
        NativeSquelchAndName();
        NpcWorldPresentationTests.Run();
        NpcMemoryTests.Run();
        Console.WriteLine("PASS NPC presentation, identity, concession history and exactly-once rewards (all three profiles)");
    }
    internal static void AnimationSettle()
    {
        foreach (var trigger in new[] { NpcReaction.OwnBigTurn, NpcReaction.HumanBigTurn,
            NpcReaction.HumanMisplay, NpcReaction.ReplyToHumanEmote, NpcReaction.BotLethalFound })
        {
            double now = 0;
            var original = NpcCatalog.All[2]; var personality = original.Personality;
            var profile = new NpcProfile(original.Id, 1, original.DisplayName, original.DeckId, original.HeroSkin, 0,
                new Personality(personality.PreTurnMinSeconds, personality.PreTurnMaxSeconds,
                    personality.ActionMinSeconds, personality.ActionMaxSeconds,
                    new EmoteProfile(6, 0, new EmoteRule(trigger, "Thanks", 1, 2)),
                    personality.ReplyBlendBeta, personality.ConcessionWillingness, personality.ConcedeFromTurn),
                original.Budget, original.PlanId);
            var events = new List<double>();
            var presentation = new NpcPresentation(profile, new NpcPresentationSettings { Emotes = true },
                "settle", 2, () => now, () => false, e => { events.Add(now); return true; });
            presentation.Queue(trigger, 1);
            now = 3000; presentation.Tick(false, false);
            now = 3100; presentation.Tick(true, false);
            Check(events.Count == 0, trigger + " fired on first idle frame after animation");
            now = 3600; presentation.Tick(true, false);
            Check(events.Count == 0, trigger + " skipped natural beat");
            // A second animation interrupts the beat; require continuous idle again.
            now = 3650; presentation.Tick(false, false);
            now = 3700; presentation.Tick(true, false);
            now = 4299; presentation.Tick(true, false);
            Check(events.Count == 0, trigger + " did not restart beat after busy frame");
            for (; now <= 4901 && events.Count == 0; now++) presentation.Tick(true, false);
            Check(events.Count == 1 && events[0] >= 4300 && events[0] <= 4900,
                trigger + " reaction outside 0.6-1.2 seconds after settled animation");
            Check(presentation.WaitingForReaction, "next action can overlap emitted reaction");
            now += 1201;
            Check(!presentation.WaitingForReaction, "reaction blocks next action indefinitely");
            presentation.Queue(trigger, 2);
            presentation.Tick(true, true); now += 1300; presentation.Tick(true, true);
            Check(events.Count == (trigger == NpcReaction.ReplyToHumanEmote ? 2 : 1),
                "stale move reaction crossed human turn boundary");
        }
        var packets = new List<object>(); var ui = new List<UserUI>();
        var match = Match(NpcCatalog.All[2], packets, ui, true);
        double clock = 0; match.NpcClock = () => clock;
        Probe(match, NpcReaction.OwnBigTurn);
        match.SendChoices(packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1).Id, new List<int>());
        EndHuman(match, packets);
        var pending = (NpcPresentation)typeof(NativeMatch).GetField("npcPresentation",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(match);
        pending.Queue(NpcReaction.OwnBigTurn, 12);
        match.NativeNpcIdle = () => false;
        clock = 16000; match.TickNpc();
        Check(!pending.WaitingForReaction && !ui.Any(p => p.HasEmote), "stale reaction blocked busy client indefinitely");
        pending.Queue(NpcReaction.OwnBigTurn, 13);
        var bot = match.Game.Player2;
        var offer = EngineEntity.FromCard(bot, SabberStoneCore.Model.Cards.FromId("CS2_231"), zone: bot.SetasideZone);
        bot.Choice = new SabberStoneCore.Model.Choice(bot) { ChoiceType = ChoiceType.GENERAL,
            ChoiceAction = SabberStoneCore.Model.ChoiceAction.HAND, Choices = new List<int> { offer.Id }, SourceId = bot.Hero.Id };
        match.TickNpc();
        Check(!pending.WaitingForReaction && !ui.Any(p => p.HasEmote), "reaction blocked pending bot choice");
        match.StopNpc();
        Console.WriteLine("PASS NPC reactions: continuous queue idle, randomized beat, busy reset, action spacing, stale expiry and choice interruption");
    }
    private static NativeMatch DeadMatch(NpcProfile profile, List<object> packets, List<UserUI> userUi)
    {
        var match = Match(profile, packets, userUi, false);
        match.SendChoices(packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1).Id, new List<int>());
        match.Game.Process(EndTurnTask.Any(match.Game.Player1));
        match.Game.Turn = profile.Personality.ConcedeFromTurn;
        foreach (var card in match.Game.Player2.BoardZone.ToArray()) { match.Game.Player2.BoardZone.Remove(card); match.Game.Player2.SetasideZone.Add(card); }
        foreach (var card in match.Game.Player1.BoardZone.ToArray()) { match.Game.Player1.BoardZone.Remove(card); match.Game.Player1.SetasideZone.Add(card); }
        match.Game.Player2.Hero.Damage = match.Game.Player2.Hero.BaseHealth - 4;
        SabberStoneCore.Model.Entities.Entity.FromCard(match.Game.Player1, SabberStoneCore.Model.Cards.FromId("CS2_182"), zone: match.Game.Player1.BoardZone);
        match.MatchId = Enumerable.Range(0, 1000).Select(i => "native-concede-" + i).First(id =>
            MatchRecorder.PersonalityRoll(profile.Version, id, match.NpcPublicEventIndex, "concede") < profile.Personality.ConcessionWillingness);
        Check(NpcConcession.ProvesPublicBoardLethal(match.Game, 2), profile.Id + " dead fixture not proven");
        return match;
    }
    private static GoldenDecision End(NativeMatch match, string kind = "search", string stop = "Exhausted", string reason = null) =>
        new GoldenDecision(BotAction.From(EndTurnTask.Any(match.Game.Player2)), 0, 1, 1, stop, reason, null, kind);
    private static void UnsafeDecisionsCannotConcede(NpcProfile profile)
    {
        foreach (string cause in new[] { "timeout", "fallback", "clock-cut", "turn-nodes",
            "search-fallback-why", "validation-fallback", "fast-finish" })
        {
            var match = DeadMatch(profile, new List<object>(), new List<UserUI>());
            var decision = cause == "search-fallback-why" || cause == "validation-fallback" || cause == "fast-finish"
                ? End(match, "search", "Nodes", null)
                : End(match, cause == "clock-cut" || cause == "turn-nodes" ? "search" : cause,
                    cause == "clock-cut" ? "Clock" : "Forced", cause == "turn-nodes" ? cause : null);
            if (cause == "search-fallback-why") decision.SearchInfo.FallbackWhy = "first-legal:Nodes:no-planner";
            if (cause == "validation-fallback") decision.SearchInfo.ValidationFallback = true;
            if (cause == "fast-finish") decision.SearchInfo.FastFinish = "none";
            match.ActNpc(decision);
            match.TickNpc();
            Check(!match.OpponentConceded && match.Game.State != State.COMPLETE && match.Game.CurrentPlayer == match.Game.Player1,
                "unsafe decision conceded: " + cause);
            match.StopNpc();
        }
    }
    private static void PendingConcessionInterrupts()
    {
        var packets = new List<object>();
        var match = DeadMatch(NpcCatalog.All[0], packets, new List<UserUI>());
        match.ActNpc(End(match));
        var human = match.Game.Player1;
        var offer = SabberStoneCore.Model.Entities.Entity.FromCard(human, SabberStoneCore.Model.Cards.FromId("CS2_231"), zone: human.SetasideZone);
        human.Choice = new SabberStoneCore.Model.Choice(human) { ChoiceType = ChoiceType.GENERAL, ChoiceAction = SabberStoneCore.Model.ChoiceAction.HAND,
            Choices = new List<int> { offer.Id }, SourceId = human.Hero.Id };
        int cursor = packets.Count;
        match.TickNpc();
        Check(packets.Skip(cursor).OfType<EntityChoices>().Any(p => p.PlayerId == 1), "pending concession stranded human choice");
        // The forged offer never reached the wire, so the native prompt carries its display proxy.
        var stranded = packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1);
        match.SendChoices(stranded.Id, new List<int> { stranded.Entities[0] });
        Check(match.NpcRunner?.Active == true && !match.OpponentConceded, "pending choice did not resume NPC");
        match.StopNpc();

        packets.Clear(); match = DeadMatch(NpcCatalog.All[0], packets, new List<UserUI>());
        match.ActNpc(End(match)); match.Game.Process(EndTurnTask.Any(match.Game.Player2));
        cursor = packets.Count; match.TickNpc();
        Check(packets.Skip(cursor).OfType<AllOptions>().Any() && !match.OpponentConceded,
            "pending concession stranded changed player");
    }
    private static void EarnedWellPlayed()
    {
        var packets = new List<object>(); var ui = new List<UserUI>();
        var match = Match(NpcCatalog.All[0], packets, ui, true);
        match.NativeNpcStartingTaunt = () => true;
        double now = 0; match.NpcClock = () => now;
        match.SendChoices(packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1).Id, new List<int>());
        match.Game.Player2.Hero.Damage = match.Game.Player2.Hero.BaseHealth - 4;
        SabberStoneCore.Model.Entities.Entity.FromCard(match.Game.Player1, SabberStoneCore.Model.Cards.FromId("CS2_182"), zone: match.Game.Player1.BoardZone);
        var options = packets.OfType<AllOptions>().Last();
        match.SendOption(options.Id, options.Options.FindIndex(o => o.Type_ == PegasusGame.Option.Type.END_TURN), 0, -1, 0);
        match.TickNpc(); now = 1201; match.TickNpc();
        Check(ui.Any(p => p.HasEmote && p.Emote == (int)EmoteType.WELL_PLAYED), "public lethal did not earn Well Played");
        match.StopNpc();
    }

    private static void PacketMapping()
    {
        var ui = new List<UserUI>();
        var match = Match(NpcCatalog.All[0], new List<object>(), ui, true);
        var values = new Dictionary<string, int> { { "Greetings", (int)EmoteType.GREETINGS },
            { "WellPlayed", (int)EmoteType.WELL_PLAYED }, { "Thanks", (int)EmoteType.THANKS },
            { "Wow", 33 }, { "Oops", (int)EmoteType.OOPS },
            { "Threaten", (int)EmoteType.THREATEN } };
        foreach (var pair in values)
        {
            Check(match.SendNpcPresentation(new NpcPresentationEvent(2, pair.Key)), "missing packet mapping " + pair.Key);
            Check(ui.Last().PlayerId == 2 && ui.Last().HasEmote && ui.Last().Emote == pair.Value, "wrong pinned mapping " + pair.Key);
            using (var bytes = new MemoryStream()) ui.Last().Serialize(bytes);
        }
        Check(NpcCatalog.All.SelectMany(p => p.Personality.Emotes.Rules).All(r => values.ContainsKey(r.Emote)), "profile has unmapped emote");
        // #575: the NPC's own Sorry sends through the pinned mapping once the player unlocked the emote.
        match.Game.Player2[SabberStoneCore.Actions.NativeTailRules.SorryEnabled] = 1;
        match.NativeNpcSorrySupported = () => true;
        Check(match.SendNpcPresentation(new NpcPresentationEvent(2, "Sorry")) && ui.Last().Emote == (int)EmoteType.SORRY,
            "NPC Sorry packet mapping");
        match.NativeNpcSorrySupported = null;
        Check(!match.SendNpcPresentation(new NpcPresentationEvent(2, "Sorry")) && ui.Last().Emote == (int)EmoteType.SORRY,
            "locked Sorry never sends");
        int count = ui.Count;
        Check(!match.SendNpcPresentation(new NpcPresentationEvent(2, "invalid")) && ui.Count == count, "invalid emote sent");
        Console.WriteLine("PASS pinned emote values " + string.Join(",", values.Select(p => p.Key + "=" + p.Value)));
        match.StopNpc();
    }
    private static void ReviewRegressions()
    {
        var failures = new List<string>();
        foreach (Action test in new Action[] { NativeEmoteReplies, PresentationInputSafety, ProvenLethalPresentation, ConcedeDropsOrdinaryReactions })
        {
            try { test(); Console.WriteLine("PASS " + test.Method.Name); }
            catch (Exception error) { failures.Add(test.Method.Name + ": " + error.GetBaseException().Message); }
        }
        Check(failures.Count == 0, string.Join("; ", failures));
    }
    private static void NativeEmoteReplies()
    {
        // Exercise the numeric native-send boundary, including the non-ordinal WOW value.
        foreach (var pair in new Dictionary<int, string> { { 1, "Greetings" }, { 2, "WellPlayed" }, { 3, "Oops" },
            { 4, "Threaten" }, { 5, "Thanks" }, { 33, "Wow" }, { 6, "Sorry" }, { 7, null }, { -1, null } })
        {
            double now = 0;
            var packets = new List<object>(); var ui = new List<UserUI>();
            var match = Match(NpcCatalog.All[2], packets, ui, true);
            match.NpcClock = () => now;
            Probe(match, NpcReaction.ReplyToHumanEmote, pair.Value);
            match.SendChoices(packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1).Id, new List<int>());
            if (pair.Key == 6)
            {
                match.Game.Player1[SabberStoneCore.Actions.NativeTailRules.SorryEnabled] = 1;
                match.NativeHumanSorrySupported = () => true;
            }
            Check(match.ReceiveNativeEmote(pair.Key) == (pair.Value != null), "native send acceptance mismatch " + pair.Key);
            match.TickNpc(); now = 1201; match.TickNpc();
            Check(ui.Count(p => p.HasEmote) == (pair.Value == null ? 0 : 1), "native send mapping/reply missing: " + pair.Key);
            int count = ui.Count;
            Check(!match.ReceiveNativeEmote(pair.Key), "native send bypassed rate limit");
            now = 16000; match.TickNpc();
            Check(ui.Count == count, "native send bypassed human emote throttle");
            match.StopNpc();
        }
    }
    private static void PresentationInputSafety()
    {
        foreach (string interaction in new[] { "held card", "targeting", "sub-option", "choice" })
        {
            double now = 0; bool clear = true;
            var packets = new List<object>(); var ui = new List<UserUI>();
            var match = Match(NpcCatalog.All[2], packets, ui, true);
            match.NpcClock = () => now;
            Probe(match, NpcReaction.MatchStart);
            match.NativePresentationInputReady = () => clear;
            match.NativeHumanInputReady = () => true; // Native OPTION input remains enabled mid-drag.
            match.SendChoices(packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1).Id, new List<int>());
            // Prime the delayed greeting while idle, then begin interaction before it is due.
            match.TickNpc(); clear = false; now = 1000; match.TickNpc();
            Check(!ui.Any(p => p.HasEmote), "greeting interrupted " + interaction);
            clear = true; match.TickNpc();
            Check(!ui.Any(p => p.HasEmote), "greeting skipped fresh beat after " + interaction);
            now += 1201; match.TickNpc();
            Check(ui.Count(p => p.HasEmote) == 1, "deferred greeting lost after " + interaction);
            match.StopNpc();
        }
    }
    private static void ProvenLethalPresentation()
    {
        foreach (string kind in new[] { "spell", "battlecry", "multi-action" })
        {
            double now = 0;
            var packets = new List<object>(); var ui = new List<UserUI>();
            var match = Match(NpcCatalog.All[2], packets, ui, true);
            match.NpcClock = () => now;
            Probe(match, NpcReaction.BotLethalFound);
            match.SendChoices(packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1).Id, new List<int>());
            EndHuman(match, packets);
            var human = match.Game.Player1; var bot = match.Game.Player2;
            foreach (var card in bot.HandZone.ToArray()) { bot.HandZone.Remove(card); bot.SetasideZone.Add(card); }
            bot.BaseMana = 10; bot.UsedMana = 0;
            human.Hero.Damage = human.Hero.BaseHealth - (kind == "battlecry" ? 1 : kind == "multi-action" ? 12 : 6);
            string cardId = kind == "battlecry" ? "CS2_189" : "CS2_029"; // Elven Archer / Fireball.
            var first = EngineEntity.FromCard(bot, SabberStoneCore.Model.Cards.FromId(cardId), zone: bot.HandZone);
            if (kind == "multi-action") EngineEntity.FromCard(bot, SabberStoneCore.Model.Cards.FromId(cardId), zone: bot.HandZone);
            int health = human.Hero.Health; bool afterFirstAction = false;
            match.NativeNpcUserUI = packet => {
                ui.Add(packet);
                if (packet.HasEmote) afterFirstAction = human.Hero.Health < health && !bot.HandZone.Contains(first);
                return true;
            };
            for (int i = 0; i < 10000 && match.Game.State != State.COMPLETE && match.Game.CurrentPlayer == bot; i++)
            { now += 100; match.TickNpc(); }
            Check(match.Game.State == State.COMPLETE, "solver fixture did not finish " + kind + " lethal");
            Check(kind == "multi-action" ? afterFirstAction && ui.Count(p => p.HasEmote) == 1 : !ui.Any(p => p.HasEmote),
                "proven " + kind + " lethal reacted before resolving or after game end");
            match.StopNpc();
        }
    }
    private static void ConcedeDropsOrdinaryReactions()
    {
        foreach (bool botConcedes in new[] { false, true })
        foreach (bool farewell in new[] { false, true })
        {
            double now = 0;
            var packets = new List<object>(); var ui = new List<UserUI>();
            var match = botConcedes ? DeadMatch(NpcCatalog.All[0], packets, ui) : Match(NpcCatalog.All[2], packets, ui, true);
            match.PresentationSettings.Emotes = true; match.NpcClock = () => now;
            var original = NpcCatalog.All[2]; var p = original.Personality;
            var profile = new NpcProfile(original.Id, 1, original.DisplayName, original.DeckId, original.HeroSkin, 0,
                new Personality(0, 0, 0, 0, new EmoteProfile(6, 0,
                    new EmoteRule(NpcReaction.MatchStart, "Greetings", 1),
                    new EmoteRule(NpcReaction.ReplyToHumanEmote, "Thanks", 1),
                    new EmoteRule(NpcReaction.Concession, "WellPlayed", farewell ? 1 : 0)),
                    p.ReplyBlendBeta, p.ConcessionWillingness, p.ConcedeFromTurn), original.Budget, original.PlanId);
            var presentation = new NpcPresentation(profile, match.PresentationSettings, "farewell", 2,
                () => now, () => false, match.SendNpcPresentation);
            typeof(NativeMatch).GetField("npcPresentation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(match, presentation);
            presentation.Queue(NpcReaction.MatchStart, 0);
            presentation.Tick(true, false); // Start the greeting's idle delay.
            presentation.Queue(NpcReaction.ReplyToHumanEmote, 1, "Greetings");
            now = 1000;
            if (botConcedes) { match.ActNpc(End(match)); match.TickNpc(); }
            else match.Concede();
            now = 2000; match.TickNpc();
            Check(ui.Where(packet => packet.HasEmote).Select(packet => packet.Emote)
                .SequenceEqual(farewell ? new[] { 2 } : new int[0]), "concede flushed ordinary reactions (bot=" + botConcedes + ", farewell=" + farewell + ")");
            match.StopNpc();
        }
    }
    private static void HiddenPublicBoundary()
    {
        var packets = new List<object>();
        var match = Match(NpcCatalog.All[2], packets, new List<UserUI>(), false);
        match.SendChoices(packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1).Id, new List<int>());
        match.Game.Player1.BaseMana = 6;
        EngineEntity.FromCard(match.Game.Player2, SabberStoneCore.Model.Cards.FromId("CS2_182"), zone: match.Game.Player2.BoardZone);
        var capture = typeof(NativeMatch).GetMethod("NpcPublicPosition", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var before = (NpcPublicPosition)capture.Invoke(match, null);
        foreach (var card in match.Game.Player1.HandZone.Concat(match.Game.Player1.DeckZone).ToArray())
            card.Card = SabberStoneCore.Model.Cards.FromId("CS2_231");
        var after = (NpcPublicPosition)capture.Invoke(match, null);
        Check(before.Value == after.Value && before.Mana == after.Mana && before.HandCount == after.HandCount
            && before.Own.Count == after.Own.Count && before.Enemy.Count == after.Enemy.Count, "hidden cards influenced public snapshot");
        var profile = NpcCatalog.All[2];
        var runs = new List<string>[2];
        for (int run = 0; run < 2; run++)
        {
            double now = 0;
            var emitted = runs[run] = new List<string>();
            var presentation = new NpcPresentation(profile, new NpcPresentationSettings { Emotes = true }, "hidden", 2,
                () => now, () => false, e => { emitted.Add(e.Emote); return true; });
            foreach (string kind in new NpcPublicTurn().Observe(8, NpcPublicAction.EndTurn, run == 0 ? before : after, run == 0 ? before : after))
                presentation.Queue(NpcReaction.HumanMisplay, 3, kind);
            presentation.Tick(true, false); now = 1201; presentation.Tick(true, false);
        }
        Check(runs[0].Count == 1 && runs[0].SequenceEqual(runs[1]), "hidden permutation changed emotes");
        match.StopNpc();
    }
    private static void ProcessPublic(NativeMatch match, PlayerTask task) =>
        typeof(NativeMatch).GetMethod("Process", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(match, new object[] { task });
    private static void Probe(NativeMatch match, NpcReaction trigger, string humanEmote = null)
    {
        var original = NpcCatalog.All[2];
        var p = original.Personality;
        var profile = new NpcProfile(original.Id, 1, original.DisplayName, original.DeckId, original.HeroSkin, 0,
            new Personality(p.PreTurnMinSeconds, p.PreTurnMaxSeconds, p.ActionMinSeconds, p.ActionMaxSeconds,
                new EmoteProfile(6, 15, new EmoteRule(trigger, "Thanks", 1, humanEmote: humanEmote)), p.ReplyBlendBeta, p.ConcessionWillingness, p.ConcedeFromTurn),
            original.Budget, original.PlanId);
        typeof(NativeMatch).GetField("npcPresentation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .SetValue(match, new NpcPresentation(profile, match.PresentationSettings, "native-probe", 2,
                () => match.NpcClock(), () => match.EmotesSquelched, match.SendNpcPresentation));
    }
    // A forced NPC action must be one of the legal options (minion plays carry their board position); an unresolvable
    // action silently takes NpcFallback, which then tests fallback policy instead of the presentation trigger.
    private static PlayerTask LegalPlay(SabberStoneCore.Model.Entities.Controller bot, IPlayable source, ICharacter target = null) =>
        bot.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == source.Id && t.Target?.Id == target?.Id);
    private static void EndHuman(NativeMatch match, List<object> packets)
    {
        var options = packets.OfType<AllOptions>().Last();
        match.SendOption(options.Id, options.Options.FindIndex(o => o.Type_ == PegasusGame.Option.Type.END_TURN), 0, -1, 0);
    }
    private static void NativeTriggers()
    {
        foreach (string scenario in new[] { "BadTrade", "IdleMana", "SelfHarm", "HumanBigTurn", "OwnBigTurn", "Reply", "Lethal", "Concession", "DoubledBattlecry" })
        {
            double now = 0; bool idle = true;
            var packets = new List<object>(); var ui = new List<UserUI>();
            var match = Match(NpcCatalog.All[2], packets, ui, true);
            match.NpcClock = () => now; match.NativeNpcIdle = () => idle;
            var trigger = scenario == "Reply" ? NpcReaction.ReplyToHumanEmote : scenario == "Concession" ? NpcReaction.Concession
                : scenario == "Lethal" ? NpcReaction.BotLethalFound : scenario == "HumanBigTurn" ? NpcReaction.HumanBigTurn
                : scenario == "OwnBigTurn" || scenario == "DoubledBattlecry" ? NpcReaction.OwnBigTurn : NpcReaction.HumanMisplay;
            Probe(match, trigger);
            match.SendChoices(packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1).Id, new List<int>());
            var human = match.Game.Player1; var bot = match.Game.Player2;
            if (scenario == "Reply")
            {
                Check(match.TryEmote(human.Id, NativeMatch.OfflineEmote.WellPlayed), "human emote rejected");
            }
            else if (scenario == "Concession") match.Concede();
            else
            {
                if (scenario == "BadTrade")
                {
                    var source = (Minion)EngineEntity.FromCard(human, SabberStoneCore.Model.Cards.FromId("CS2_231"), zone: human.BoardZone);
                    source.IsExhausted = false;
                    var target = (Minion)EngineEntity.FromCard(bot, SabberStoneCore.Model.Cards.FromId("CS2_182"), zone: bot.BoardZone);
                    ProcessPublic(match, MinionAttackTask.Any(human, source, target));
                }
                if (scenario == "IdleMana")
                {
                    human.BaseMana = 6; human.UsedMana = 0;
                    EngineEntity.FromCard(bot, SabberStoneCore.Model.Cards.FromId("CS2_182"), zone: bot.BoardZone);
                }
                if (scenario == "SelfHarm")
                {
                    human.BaseMana = 10; human.UsedMana = 0;
                    EngineEntity.FromCard(human, SabberStoneCore.Model.Cards.FromId("CS2_182"), zone: human.BoardZone);
                    EngineEntity.FromCard(human, SabberStoneCore.Model.Cards.FromId("CS2_182"), zone: human.BoardZone);
                    var spell = EngineEntity.FromCard(human, SabberStoneCore.Model.Cards.FromId("EX1_312"), zone: human.HandZone);
                    ProcessPublic(match, PlayCardTask.Any(human, spell));
                }
                if (scenario == "HumanBigTurn")
                    EngineEntity.FromCard(human, SabberStoneCore.Model.Cards.FromId("CS2_182"), zone: human.BoardZone);
                EndHuman(match, packets);
                if (scenario == "OwnBigTurn")
                {
                    bot.BaseMana = 10; bot.UsedMana = 0;
                    var minion = EngineEntity.FromCard(bot, SabberStoneCore.Model.Cards.FromId("CS2_182"), zone: bot.HandZone);
                    match.ActNpc(new GoldenDecision(BotAction.From(LegalPlay(bot, minion)), 0, 0, 0, "Forced", null, null));
                }
                if (scenario == "DoubledBattlecry")
                {
                    bot.BaseMana = 10; bot.UsedMana = 0;
                    // The fifth minion is a 1/1 Battlecry: below the normal eight-point swing threshold.
                    for (int i = 0; i < 4; i++)
                    {
                        var wisp = EngineEntity.FromCard(bot, SabberStoneCore.Model.Cards.FromId("CS2_231"), zone: bot.HandZone);
                        ProcessPublic(match, PlayCardTask.Any(bot, wisp));
                    }
                    var position = (NpcPublicPosition)typeof(NativeMatch).GetMethod("NpcPublicPosition",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
                    typeof(NativeMatch).GetField("npcTurnStartValue", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                        .SetValue(match, position.Value);
                    var caller = EngineEntity.FromCard(bot, SabberStoneCore.Model.Cards.FromId("CS2_189"), zone: bot.HandZone);
                    match.ActNpc(new GoldenDecision(BotAction.From(LegalPlay(bot, caller, human.Hero)), 0, 0, 0, "Forced", null, null));
                }
                if (scenario == "Lethal")
                {
                    human.Hero.Damage = human.Hero.BaseHealth - 4;
                    var attacker = (Minion)EngineEntity.FromCard(bot, SabberStoneCore.Model.Cards.FromId("CS2_182"), zone: bot.BoardZone);
                    attacker.IsExhausted = false;
                    match.ActNpc(new GoldenDecision(BotAction.From(MinionAttackTask.Any(bot, attacker, human.Hero)), 0, 0, 0, "Forced", null, null));
                    Check(match.Game.State == State.COMPLETE && !ui.Any(p => p.HasEmote), "final attack emitted an unresolved reaction");
                }
            }
            if (scenario != "Lethal" && scenario != "Concession")
            {
                Check(!ui.Any(p => p.HasEmote), scenario + " reacted before settle delay");
                now = 601; idle = false; match.TickNpc();
                Check(!ui.Any(p => p.HasEmote), scenario + " reacted during native action");
                idle = true;
                if (scenario == "Reply")
                {
                    match.NativeHumanInputReady = () => false; match.TickNpc();
                    Check(!ui.Any(p => p.HasEmote), "reply interrupted human input");
                    match.NativeHumanInputReady = () => true;
                }
                match.TickNpc();
                Check(!ui.Any(p => p.HasEmote), scenario + " reacted on first idle frame");
                now += 1201; match.TickNpc();
            }
            Check(ui.Count(p => p.HasEmote && p.Emote == (int)EmoteType.THANKS) == (scenario == "Lethal" ? 0 : 1), "native trigger missing " + scenario);
            match.StopNpc();
        }
    }
    // Native squelch (EnemyEmoteHandler, loaded for local matches since 2026-10-25) silences the NPC only: the human's
    // own emotes still go out. Each NPC emote is logged (LOCAL_AI) as well as recorded; the opponent name is the NPC's.
    private static void NativeSquelchAndName()
    {
        var profile = NpcCatalog.All[1];
        var packets = new List<object>(); var userUi = new List<UserUI>(); var log = new List<string>();
        var match = Match(profile, packets, userUi, true);
        bool squelched = false;
        match.NativeNpcSquelched = () => squelched; match.BotTrace = log.Add;
        Check(match.OpponentName == profile.DisplayName && match.Game.Player2.Name == profile.DisplayName, "opponent name is the NPC name");
        Check(match.SendNpcPresentation(new NpcPresentationEvent(2, "Greetings")) && userUi.Count(u => u.HasEmote) == 1,
            "unsquelched NPC emote sent");
        Check(log.Any(l => l.Contains(" emote=Greetings ")), "NPC emote logged: " + string.Join(" | ", log));
        squelched = true;
        Check(!match.SendNpcPresentation(new NpcPresentationEvent(2, "WellPlayed")) && userUi.Count(u => u.HasEmote) == 1,
            "native squelch silences the NPC");
        Check(match.SendNpcPresentation(new NpcPresentationEvent(2, overCard: 0)), "squelch does not block hover");
        Check(match.TryEmote(match.Game.Player1.Id, NativeMatch.OfflineEmote.Greetings), "native squelch must not block the human's emote");
        match.NativeNpcSquelched = () => { throw new InvalidOperationException("probe"); };
        Check(match.SendNpcPresentation(new NpcPresentationEvent(2, "Thanks")), "a failing squelch probe never blocks presentation");
        match.StopNpc();
    }
    private static NativeMatch Match(NpcProfile profile, List<object> packets, List<UserUI> userUi, bool identity,
        string matchId = "native-presentation", NpcMemory memory = null)
    {
        var deck = LocalDecks.Get(profile.DeckId);
        var match = new NativeMatch((id, packet) => packets.Add(packet), deck.Id, deck.Id, 8427) {
            MatchId = matchId, NpcMemory = memory, NativeNpcStartingTaunt = () => false,
            PresentationSettings = new NpcPresentationSettings { Emotes = identity, Hover = identity, Skin = identity,
                CardBack = identity, CardBackOverride = 321 },
            NativeNpcUserUI = packet => { userUi.Add(packet); return true; }
        };
        match.Start(); return match;
    }
    private static void IdentityAndPackets(NpcProfile profile)
    {
        foreach (bool enabled in new[] { false, true })
        {
            var packets = new List<object>(); var userUi = new List<UserUI>();
            var match = Match(profile, packets, userUi, enabled);
            var history = packets.OfType<PowerHistory>().SelectMany(p => p.List).ToArray();
            var create = history.First(p => p.HasCreateGame).CreateGame;
            Check(create.Players.Single(p => p.Id == 2).CardBack == (enabled ? 321 : 0), "bot cardback mismatch");
            Check(create.Players.Single(p => p.Id == 1).CardBack == 0, "human cardback changed");
            var heroes = history.Where(p => p.HasFullEntity).Select(p => p.FullEntity).ToArray();
            Check(heroes.Last(e => e.Entity == match.Game.Player2.Hero.Id).Name == (enabled ? profile.HeroSkin : match.Game.Player2.Hero.Card.Id), "bot skin mismatch");
            Check(heroes.Last(e => e.Entity == match.Game.Player1.Hero.Id).Name == match.Game.Player1.Hero.Card.Id, "same-class human got bot skin");
            string power = match.Game.Player2.Hero.HeroPower.Card.Id;
            bool basePower = power == SabberStoneCore.Model.Cards.FromAssetId(match.Game.Player2.Hero.Card[GameTag.HERO_POWER]).Id;
            string expectedPower = enabled && basePower ? profile.HeroSkinPower : NativeMatch.TransportCardId(power);
            Check(heroes.Last(e => e.Entity == match.Game.Player2.Hero.HeroPower.Id).Name == expectedPower,
                profile.Id + " bot hero-power skin mismatch: " + power + ", expected " + expectedPower);
            Check(heroes.Last(e => e.Entity == match.Game.Player1.Hero.HeroPower.Id).Name
                == NativeMatch.TransportCardId(match.Game.Player1.Hero.HeroPower.Card.Id), "human hero-power skin changed");
            double now = 0;
            match.NpcClock = () => { now += .1; return now; };
            match.SendChoices(packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1).Id, new List<int>());
            SabberStoneCore.Model.Entities.Entity.FromCard(match.Game.Player2, SabberStoneCore.Model.Cards.FromId("CS2_231"), zone: match.Game.Player2.HandZone);
            var options = packets.OfType<AllOptions>().Last();
            match.SendOption(options.Id, options.Options.FindIndex(o => o.Type_ == PegasusGame.Option.Type.END_TURN), 0, -1, 0);
            now += 2000; match.TickNpc(); match.TickNpc();
            Check(userUi.Count(p => p.HasMouseInfo) == (enabled ? 1 : 0), "capability switch hover mismatch");
            now += 4000; match.TickNpc();
            int hand = enabled ? userUi.Last(p => p.HasMouseInfo).MouseInfo.OverCard : 0;
            if (enabled)
            {
                Check(userUi.Any(p => p.HasEmote), "delayed match greeting missing");
                var hover = userUi.Last(p => p.HasMouseInfo);
                Check(hover.MouseInfo.OverCard == hand && hover.MouseInfo.HeldCard == 0
                    && !hover.HasEmote && userUi.All(p => p.PlayerId == 2), "hover packet leaked card or wrong seat");
                int count = packets.Count;
                match.StopNpc(); Check(userUi.Last(p => p.HasMouseInfo).MouseInfo.OverCard == 0 && packets.Count == count, "cancel failed to clear without revealing hand");
                foreach (var packet in userUi) using (var bytes = new MemoryStream()) packet.Serialize(bytes);
            }
            foreach (var packet in packets.OfType<IProtoBuf>()) using (var bytes = new MemoryStream()) packet.Serialize(bytes);
        }
    }
    private static void RealBoardAndExhaustedConcessions()
    {
        var profile = NpcCatalog.All[0];
        var packets = new List<object>();
        var match = DeadMatch(profile, packets, new List<UserUI>());
        var human = match.Game.Player1;
        var bot = match.Game.Player2;
        var yeti = human.BoardZone[0];
        var archer = EngineEntity.FromCard(human, SabberStoneCore.Model.Cards.FromId("CS2_189"), zone: human.BoardZone);
        var might = SabberStoneCore.Model.Cards.FromId("CS2_087e");
        SabberStoneCore.Actions.Generic.AddEnchantmentBlock(match.Game, might, archer, archer);
        SabberStoneCore.Actions.Generic.AddEnchantmentBlock(match.Game, might, archer, yeti);
        var taunt = (Minion)EngineEntity.FromCard(bot, SabberStoneCore.Model.Cards.FromId("CS2_179"), zone: bot.BoardZone);
        Check(taunt.HasTaunt && !NpcConcession.ProvesExhaustedLoss(match.Game, 2)
            && NpcConcession.ProvesPublicBoardLethal(match.Game, 2), "buffed real-card board failed lethal proof");
        AssertConcessionHistoryAndSettlement(profile, match, packets);

        packets.Clear();
        match = DeadMatch(profile, packets, new List<UserUI>());
        human = match.Game.Player1;
        bot = match.Game.Player2;
        human.SetasideZone.Add(human.BoardZone.Remove(human.BoardZone[0]));
        foreach (var card in bot.HandZone.ToArray())
            bot.SetasideZone.Add(bot.HandZone.Remove(card));
        foreach (var card in bot.DeckZone.ToArray())
            bot.SetasideZone.Add(bot.DeckZone.Remove(card));
        bot.Hero.Fatigue = 3;
        Check(!NpcConcession.ProvesPublicBoardLethal(match.Game, 2)
            && NpcConcession.ProvesExhaustedLoss(match.Game, 2), "fatigue-only loss failed exhausted proof");
        AssertConcessionHistoryAndSettlement(profile, match, packets);
    }

    private static void ConcessionHistoryAndSettlement(NpcProfile profile)
    {
        var packets = new List<object>(); var userUi = new List<UserUI>();
        var match = DeadMatch(profile, packets, userUi);
        AssertConcessionHistoryAndSettlement(profile, match, packets);
    }

    private static void TiltPersonalityCatalog()
    {
        NpcWorldJson.Parser = EmbeddedJson.Parse;
        var catalog = PersonalityCatalog.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "npc", "personalities-v1.json")));
        foreach (var archetype in catalog.Archetypes)
            Check(NpcConcession.TiltConcessionChance(archetype.ToPersonality(1))
                == (archetype.Id == "gambler" || archetype.Id == "showboat" ? .06 : 0), "wrong tilt chance for " + archetype.Id);
        Check(catalog.Archetypes.Select(a => a.Id).OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(
            new[] { "chaotic", "friendly", "gambler", "grinder", "pro", "professor", "showboat", "silent", "speedster", "veteran" }),
            "unexpected personality catalog");
        RunBossPilot.Create(new EncounterSpec { NpcHero = "HERO_01", NpcDeck = new[] { "CS2_182" } }, 8427, null, null, out var boss);
        Check(NpcConcession.TiltConcessionChance(boss.Personality) == 0, "run boss can tilt");
    }

    private static NativeMatch TiltMatch(string matchId, List<object> packets, List<UserUI> ui)
    {
        var match = Match(NpcCatalog.All[2], packets, ui, true, matchId, new NpcMemory(0, 1, 0, NpcLastMeeting.PlayerLost, true));
        double now = 0;
        match.NpcClock = () => now;
        match.SendChoices(packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1).Id, new List<int>());
        match.TickNpc();
        now = 1001;
        match.TickNpc();
        ui.Clear();
        now = 20000;

        var human = match.Game.Player1;
        var bot = match.Game.Player2;
        match.Game.Turn = 11;
        bot.Hero.Damage = bot.Hero.BaseHealth - 14;
        foreach (var card in bot.HandZone.Skip(1).ToArray())
            bot.SetasideZone.Add(bot.HandZone.Remove(card));
        for (int i = 0; i < 2; i++)
            EngineEntity.FromCard(human, SabberStoneCore.Model.Cards.FromId("CS2_200"), zone: human.BoardZone);
        EndHuman(match, packets);
        Check(bot.DeckZone.Count > 0 && !NpcConcession.IsClearLoss(match.Game, 2)
            && NpcConcession.IsTiltBlowout(match.Game, 2), "expected a nonlethal blowout after human swing");
        match.TickNpc();
        now += 1201;
        match.TickNpc();
        return match;
    }

    private static void TiltConcessionHistoryAndSettlement()
    {
        var profile = NpcCatalog.All[2];
        var probe = TiltMatch("tilt-index", new List<object>(), new List<UserUI>());
        int index = probe.NpcPublicEventIndex;
        probe.StopNpc();
        int wowRule = profile.Personality.Emotes.Rules.ToList().FindIndex(r => r.Trigger == NpcReaction.HumanBigTurn && r.Emote == "Wow");
        string matchId = Enumerable.Range(0, 1000).Select(i => "native-tilt-" + i).First(id =>
            MatchRecorder.PersonalityRoll(profile.Version, id, index, "tilt-concede") < .06
            && MatchRecorder.PersonalityRoll(profile.Version, id, index, "emote:HumanBigTurn:" + wowRule + ":")
                < profile.Personality.Emotes.Rules[wowRule].Chance);
        foreach (bool removePressure in new[] { false, true })
        {
            var packets = new List<object>();
            var ui = new List<UserUI>();
            var match = TiltMatch(matchId, packets, ui);
            Check(match.NpcPublicEventIndex == index && ui.Single(p => p.HasEmote).Emote == (int)EmoteType.WOW,
                "expected HumanBigTurn Wow just before the tilt cue");
            int cursor = packets.Count;
            match.ActNpc(End(match));
            Check(match.Game.State != State.COMPLETE && !match.OpponentConceded
                && ui.Where(p => p.HasEmote).Select(p => p.Emote).SequenceEqual(new[] { (int)EmoteType.WOW, (int)EmoteType.THREATEN }),
                "tilt must send Threaten before conceding, despite the recent Wow and rival farewell");
            if (removePressure)
            {
                var human = match.Game.Player1;
                human.SetasideZone.Add(human.BoardZone.Remove(human.BoardZone[0]));
            }
            match.TickNpc();
            if (removePressure)
            {
                Check(!match.OpponentConceded && match.Game.CurrentPlayer == match.Game.Player1,
                    "removed pressure did not cancel pending tilt and pass the turn");
                match.StopNpc();
            }
            else AssertConcessionOutcome(profile, match, packets, cursor);
        }
        Console.WriteLine("PASS NPC tilt cue, blowout recheck, concession history and normal win rewards");
        TiltUnsafeDecisionsCannotConcede(matchId);
        NpcFatigueDoesNotQualifyAsHumanBigTurn();
        TiltEmoteGates(matchId);
        TiltConcessionInterrupts(matchId);
    }

    private static void TiltUnsafeDecisionsCannotConcede(string matchId)
    {
        foreach (string cause in new[] { "search-fallback-why", "validation-fallback", "fast-finish" })
        {
            var packets = new List<object>();
            var ui = new List<UserUI>();
            var match = TiltMatch(matchId, packets, ui);
            var decision = End(match, "search", "Nodes", null);
            if (cause == "search-fallback-why") decision.SearchInfo.FallbackWhy = "first-legal:Nodes:no-planner";
            if (cause == "validation-fallback") decision.SearchInfo.ValidationFallback = true;
            if (cause == "fast-finish") decision.SearchInfo.FastFinish = "none";
            match.ActNpc(decision);
            match.TickNpc();
            Check(!match.OpponentConceded && match.Game.State != State.COMPLETE && match.Game.CurrentPlayer == match.Game.Player1,
                "unsafe search decision tilt-conceded: " + cause);
            match.StopNpc();
        }
    }

    private static void NpcFatigueDoesNotQualifyAsHumanBigTurn()
    {
        var profile = NpcCatalog.All[2];
        NativeMatch Setup(string id, string mode, List<object> packets, List<UserUI> ui)
        {
            var match = Match(profile, packets, ui, true, id);
            double now = 0;
            match.NpcClock = () => now;
            match.SendChoices(packets.OfType<EntityChoices>().Last(p => p.PlayerId == 1).Id, new List<int>());
            match.TickNpc();
            now = 1001;
            match.TickNpc();
            ui.Clear();
            now = 20000;

            var human = match.Game.Player1;
            var bot = match.Game.Player2;
            match.Game.Turn = 11;
            bot.Hero.Damage = bot.Hero.BaseHealth - 22;
            foreach (var card in bot.HandZone.Skip(1).ToArray())
                bot.SetasideZone.Add(bot.HandZone.Remove(card));
            for (int i = 0; i < 2; i++)
                EngineEntity.FromCard(human, SabberStoneCore.Model.Cards.FromId("CS2_200"), zone: human.BoardZone);
            if (mode == "extra-turn-slice")
            {
                // Consecutive human turns: turn 1 ends normally with a big board swing, turn 2 ends via Slice and Dice.
                human.NumTurnsLeft = 2;
                EndHuman(match, packets);
                Check(match.Game.CurrentPlayer == human, "extra turn fixture did not stay on human turn");
                ui.Clear();
            }
            else
            {
                // Establish baseline with human's existing board BEFORE the human passes without a swing.
                EndHuman(match, packets);
                match.ActNpc(End(match));
                match.TickNpc();
                ui.Clear();
            }

            // Bot takes 8 fatigue damage (22 -> 14 HP) on its own turn-start draw, whether human passed or played Slice and Dice.
            while (bot.DeckZone.Count > 0)
                bot.SetasideZone.Add(bot.DeckZone.Remove(0));
            bot.Hero.Fatigue = 7;
            if (mode != "end-turn")
            {
                human.BaseMana = 10;
                human.UsedMana = 0;
                var slice = EngineEntity.FromCard(human, SabberStoneCore.Model.Cards.FromId("JAIL_500"), zone: human.HandZone);
                ProcessPublic(match, PlayCardTask.Spell(human, slice));
                typeof(NativeMatch).GetMethod("DriveUntilHumanInput",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
            }
            else EndHuman(match, packets);
            match.TickNpc();
            now += 1201;
            match.TickNpc();
            return match;
        }

        foreach (string mode in new[] { "end-turn", "slice", "extra-turn-slice" })
        {
            var probe = Setup("fatigue-probe-" + mode, mode, new List<object>(), new List<UserUI>());
            int index = probe.NpcPublicEventIndex;
            probe.StopNpc();
            string willingId = Enumerable.Range(0, 1000).Select(i => "fatigue-tilt-" + mode + "-" + i).First(id =>
                MatchRecorder.PersonalityRoll(profile.Version, id, index, "tilt-concede") < .06);
            var packets = new List<object>();
            var ui = new List<UserUI>();
            var match = Setup(willingId, mode, packets, ui);
            Check(match.Game.CurrentPlayer == match.Game.Player2
                && match.Game.Player2.Hero.Health == 14 && NpcConcession.IsTiltBlowout(match.Game, 2),
                "fatigue fixture should drop bot to 14 HP in a blowout position (" + mode + ")");
            Check(!ui.Any(p => p.HasEmote && p.Emote == (int)EmoteType.WOW),
                "NPC turn-start fatigue falsely triggered HumanBigTurn Wow (" + mode + ")");
            match.ActNpc(End(match));
            match.TickNpc();
            Check(!match.OpponentConceded && match.Game.State != State.COMPLETE && match.Game.CurrentPlayer == match.Game.Player1,
                "NPC turn-start fatigue falsely qualified for tilt concession (" + mode + ")");
            match.StopNpc();
        }
    }

    private static NpcPresentation TiltPresentation(NativeMatch match, int budget)
    {
        var original = NpcCatalog.All[2];
        var p = original.Personality;
        var profile = new NpcProfile(original.Id, original.Version, original.DisplayName, original.DeckId, original.HeroSkin, 0,
            new Personality(0, 0, 0, 0, new EmoteProfile(budget, 0,
                new EmoteRule(NpcReaction.OwnBigTurn, "Threaten", 1),
                new EmoteRule(NpcReaction.BotDoomed, "WellPlayed", 1),
                new EmoteRule(NpcReaction.ReplyToHumanEmote, "Thanks", 1)),
                p.ReplyBlendBeta, p.ConcessionWillingness, p.ConcedeFromTurn), original.Budget, original.PlanId);
        var presentation = new NpcPresentation(profile, match.PresentationSettings, match.MatchId, 2,
            () => match.NpcClock(), () => match.EmotesSquelched, match.SendNpcPresentation);
        typeof(NativeMatch).GetField("npcPresentation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .SetValue(match, presentation);
        return presentation;
    }

    private static void TiltEmoteGates(string matchId)
    {
        foreach (string gate in new[] { "squelch", "budget", "disabled", "prior farewell" })
        {
            var packets = new List<object>();
            var ui = new List<UserUI>();
            var match = TiltMatch(matchId, packets, ui);
            var presentation = TiltPresentation(match, gate == "budget" ? 1 : 6);
            ui.Clear();
            if (gate == "budget" || gate == "prior farewell")
            {
                // Replies spend ReplyCap, not Budget (#575), so the budget gate must exhaust the spontaneous supply itself.
                var trigger = gate == "budget" ? NpcReaction.OwnBigTurn : NpcReaction.BotDoomed;
                presentation.Queue(trigger, 1, delayMilliseconds: 0);
                Check(presentation.Tick(true, false) && ui.Count(p => p.HasEmote) == 1, gate + " fixture did not emit");
                ui.Clear();
            }
            match.EmotesSquelched = gate == "squelch";
            match.PresentationSettings.Emotes = gate != "disabled";
            match.ActNpc(End(match));
            Check(match.Game.State != State.COMPLETE && !ui.Any(p => p.HasEmote), gate + " emitted a tilt cue");
            match.TickNpc();
            Check(match.Game.State == State.COMPLETE && match.OpponentConceded && !ui.Any(p => p.HasEmote),
                gate + " blocked tilt concession or emitted an unwanted cue");
            match.StopNpc();
        }
        // #575: replies spend ReplyCap and never the spontaneous budget, so a spent reply must not block the tilt cue.
        {
            var packets = new List<object>();
            var ui = new List<UserUI>();
            var match = TiltMatch(matchId, packets, ui);
            var presentation = TiltPresentation(match, 1);
            ui.Clear();
            presentation.Queue(NpcReaction.ReplyToHumanEmote, 1, delayMilliseconds: 0);
            Check(presentation.Tick(true, false) && ui.Count(p => p.HasEmote) == 1, "reply fixture did not emit");
            ui.Clear();
            match.ActNpc(End(match));
            Check(match.Game.State != State.COMPLETE && ui.Where(p => p.HasEmote).Select(p => p.Emote)
                .SequenceEqual(new[] { (int)EmoteType.THREATEN }), "a spent reply consumed the tilt cue's spontaneous budget");
            match.TickNpc();
            Check(match.Game.State == State.COMPLETE && match.OpponentConceded, "tilt concession lost after a spent reply");
            match.StopNpc();
        }
    }

    private static void TiltConcessionInterrupts(string matchId)
    {
        foreach (string interruption in new[] { "turn", "player", "choice", "pressure", "sent cue" })
        {
            var packets = new List<object>();
            var ui = new List<UserUI>();
            var match = TiltMatch(matchId, packets, ui);
            var presentation = TiltPresentation(match, 6);
            var human = match.Game.Player1;
            var bot = match.Game.Player2;
            ui.Clear();
            bool cueSent = interruption == "sent cue";
            match.NativeNpcIdle = () => cueSent;
            match.ActNpc(End(match));
            Check(presentation.WaitingForReaction && ui.Where(p => p.HasEmote).Select(p => p.Emote)
                .SequenceEqual(cueSent ? new[] { (int)EmoteType.THREATEN } : Array.Empty<int>()),
                interruption + " fixture emitted the wrong cue before interruption");
            ui.Clear();
            int cursor = packets.Count;
            switch (interruption)
            {
                case "turn":
                    match.Game.Turn += 2;
                    Check(NpcConcession.IsTiltBlowout(match.Game, 2), "later bot turn no longer qualified for tilt");
                    break;
                case "player":
                    match.Game.Process(EndTurnTask.Any(bot));
                    break;
                case "choice":
                    var offer = EngineEntity.FromCard(human, SabberStoneCore.Model.Cards.FromId("CS2_231"), zone: human.SetasideZone);
                    human.Choice = new SabberStoneCore.Model.Choice(human) { ChoiceType = ChoiceType.GENERAL,
                        ChoiceAction = SabberStoneCore.Model.ChoiceAction.HAND, Choices = new List<int> { offer.Id }, SourceId = human.Hero.Id };
                    break;
                case "pressure":
                case "sent cue":
                    human.SetasideZone.Add(human.BoardZone.Remove(human.BoardZone[0]));
                    break;
            }
            match.NativeNpcIdle = () => true;
            match.TickNpc();
            if (interruption == "choice")
            {
                var prompt = packets.Skip(cursor).OfType<EntityChoices>().Single(p => p.PlayerId == 1);
                match.SendChoices(prompt.Id, new List<int> { prompt.Entities[0] });
                Check(human.Choice == null, "tilt stranded the human choice");
            }
            if (interruption == "turn" || interruption == "choice")
                Check(match.Game.CurrentPlayer == bot && match.NpcRunner?.Active == true, interruption + " failed to resume the bot");
            else
                Check(match.Game.CurrentPlayer == human && packets.Skip(cursor).OfType<AllOptions>().Any(),
                    interruption + " failed to pass to human input");
            Check(match.Game.State != State.COMPLETE && !match.OpponentConceded && !ui.Any(p => p.HasEmote),
                interruption + " allowed a stale tilt concession or cue");

            if (cueSent)
            {
                presentation.Queue(NpcReaction.BotDoomed, match.NpcPublicEventIndex, delayMilliseconds: 0);
                Check(!presentation.Tick(true, false) && !ui.Any(p => p.HasEmote), "aborted tilt repeated a sent farewell");
                // #575: the reply gap runs from the last sent emote (the Threaten cue); step the frozen clock past it.
                double settled = match.NpcClock() + 2501;
                match.NpcClock = () => settled;
            }
            presentation.Queue(NpcReaction.ReplyToHumanEmote, match.NpcPublicEventIndex, "Greetings", delayMilliseconds: 0);
            match.TickNpc();
            Check(ui.Where(p => p.HasEmote).Select(p => p.Emote).SequenceEqual(new[] { (int)EmoteType.THANKS }),
                interruption + " suppressed ordinary reactions after cancelling tilt");
            match.StopNpc();
        }
        Console.WriteLine("PASS NPC tilt emote gates, interruption recovery and ordinary reactions");
    }

    private static void AssertConcessionHistoryAndSettlement(NpcProfile profile, NativeMatch match, List<object> packets)
    {
        int cursor = packets.Count;
        var decision = new GoldenDecision(BotAction.From(EndTurnTask.Any(match.Game.Player2)), 0, 1, 1, "Exhausted", null, null);
        match.ActNpc(decision);
        Check(match.Game.State != State.COMPLETE, "conceded before next safe frame");
        match.TickNpc();
        AssertConcessionOutcome(profile, match, packets, cursor);
    }

    private static void AssertConcessionOutcome(NpcProfile profile, NativeMatch match, List<object> packets, int cursor)
    {
        Check(match.Game.State == State.COMPLETE && match.OpponentConceded && !match.HumanConceded && !match.NpcConcededForTest,
            "An ordinary bot concession must complete without the debug marker.");
        var data = packets.Skip(cursor).OfType<PowerHistory>().SelectMany(p => p.List).ToArray();
        Check(data.Any(p => p.HasTagChange && p.TagChange.Entity == match.Game.Player2.Id
            && p.TagChange.Tag == (int)GameTag.PLAYSTATE && p.TagChange.Value == (int)PlayState.CONCEDED), "native bot CONCEDED history missing");
        Check(data.Any(p => p.HasTagChange && p.TagChange.Entity == match.Game.Player1.Id
            && p.TagChange.Tag == (int)GameTag.PLAYSTATE && p.TagChange.Value == (int)PlayState.WON), "native human WON history missing");
        Check(data.Any(p => p.HasTagChange && p.TagChange.Entity == match.Game.Id
            && p.TagChange.Tag == (int)GameTag.STATE && p.TagChange.Value == (int)State.COMPLETE), "native complete history missing");
        int settled = packets.Count; match.TickNpc(); Check(settled == packets.Count, "duplicate concession history");
        var outcome = MatchOutcome.From(match.Game, match.HumanConceded);
        string directory = Path.Combine(Path.GetTempPath(), "npc-presentation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "profile.xml");
            using (var local = new LocalProfile(path))
            {
                var record = local.Begin("mage", profile.DeckId, 8427);
                int gold = local.Gold; long dust = local.DustBalance;
                int xp = local.ClassXp[record.DeckHero]; int stars = local.Stars;
                var facts = match.RewardFacts;
                var tier = GrindTiers.Find(record.GrindTier);
                var normalWin = LocalEconomy.RewardV7("Won", outcome.Turns, false, facts,
                    LocalEconomy.RewardRollSeed(record.Id, record.Seed), tier);
                var result = local.Settle(record.Id, outcome.Result, outcome.Turns, outcome.Conceded, facts,
                    npcConceded: match.OpponentConceded);
                Check(result.Result == "Won" && !result.Conceded && result.NpcConceded == true
                    && result.Gold + result.DustReward > 0 && result.Gold == normalWin.Gold && result.DustReward == normalWin.Dust
                    && local.Gold == gold + result.Gold && local.DustBalance == dust + result.DustReward, "normal win rewards missing");
                Check(local.ClassXp[record.DeckHero] == xp + tier.ClassXp(LocalCoreProgression.Xp("Won", false))
                    && local.ClassXp[record.DeckHero] > xp && result.Ladder?.Outcome == LadderOutcome.Win.ToString()
                    && local.Stars == result.Ladder.StarsAfter && local.Stars > stars, "normal win XP or rank progress missing");
                byte[] bytes = File.ReadAllBytes(path);
                local.Settle(record.Id, outcome.Result, outcome.Turns, outcome.Conceded, facts,
                    npcConceded: match.OpponentConceded);
                Check(bytes.SequenceEqual(File.ReadAllBytes(path)) && local.Gold == gold + result.Gold && local.DustBalance == dust + result.DustReward
                    && local.History.Count == 1, "reward paid twice");
            }
        }
        finally { Directory.Delete(directory, true); }
    }
}
