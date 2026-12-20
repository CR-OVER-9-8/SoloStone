using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Logging;
using HarmonyLib;
using Hearthstone.UI;
using PegasusShared;
using PegasusUtil;
using UnityEngine;

// Transport only. The service owns entry, drafting, settlement and durable rewards.
internal static partial class NativeArena
{
    internal static long DeckId => DeckIdFor(Read());
    private static long DeckIdFor(ArenaView view)
    {
        if (string.IsNullOrEmpty(view.RunId)) return 0;
        using (var hash = SHA256.Create())
            return Math.Max(1, BitConverter.ToInt64(hash.ComputeHash(Encoding.UTF8.GetBytes(view.RunId)), 0) & long.MaxValue);
    }
    // The client uses MaxSlot + 1 for a completed draft, and zero for the hero choice.
    private static int NativeSlot(ArenaView view) => view.HeroCardId == null ? 0
        : view.Phase == ArenaPhase.Drafting ? view.Slot : view.Slot + 1;
    private sealed class Reply
    {
        internal int Id, Frame;
        internal float Born;
        internal bool Consumed;
        internal string Accessor;
        internal object Payload;
        internal IArenaService Service;
        internal bool Display, Mutating;
    }
    private static readonly Queue<Reply> replies = new Queue<Reply>();
    private static readonly List<int> lastReplies = new List<int>();
    private static Reply delivering;
    private static ManualLogSource log;
    private static DraftManager loggedIn;
    // Packet ids come from the client's own enums so a client update cannot silently desync them.
    private const int SessionResponseId = (int)ArenaSessionResponse.PacketID.ID, BeginId = (int)DraftBeginning.PacketID.ID,
        RetiredId = (int)DraftRetired.PacketID.ID, ContentsId = (int)DraftChoicesAndContents.PacketID.ID,
        ChosenId = (int)DraftChosen.PacketID.ID, ErrorId = (int)DraftError.PacketID.ID, AckId = (int)DraftRewardsAcked.PacketID.ID,
        PremiumsId = (int)DraftRemovePremiumsResponse.PacketID.ID, SaveId = (int)SaveArenaDeckResponse.PacketID.ID,
        RatingId = (int)ArenaRatingInfoResponse.PacketID.ID;
    private const float ReplyTimeoutSeconds = 30f;
    // lastError is sticky until a mutation succeeds; errorSeq counts every Fail so a driver can tell its own failure from an old one.
    // Informational notices (Disclaimer, no store, match not started) go to lastNotice and never touch the error state.
    private static string lastError, lastNotice;
    private static int errorSeq;
    private static bool mutationPending, startingMatch, disabled, homePatched, reloadingDraft;
    // The Home Arena button is offered only when its prefix is installed and Arena is not disabled (else retail's online path runs).
    internal static bool HomeEntryAvailable => homePatched && !disabled;
    // Leaving DRAFT drops replies queued for that screen: a later visit is filled from the saved run, never from a stale reply.
    internal static void LeftDraft() { while (replies.Count > 0) { if (replies.Dequeue().Mutating) mutationPending = false; } }
    // Set when the DRAFT scene never finished loading (NativeArenaLoad): entry is refused for the session, but every offline
    // patch stays active so the scene that is being left never reaches retail code.
    private static string loadFailure;
    // The match's own record says whether it is an Arena match (NativeArenaMatch.OwnsArenaMatch): no flag to set or forget.
    internal static bool MatchActive => OwnsArenaMatch();
    // Offline = every Arena patch is armed (the offline UI is active), also after Arena disabled itself: a DRAFT scene that is still
    // open must never fall through to retail code (SpendTicket, matchmaking, MakeDraftChoice, store). Live = Arena actually works.
    private static bool Offline => NativeUIProbe.Active;
    private static bool Live => NativeUIProbe.Active && !disabled;
    private static bool Inert(bool popup = true) { Notice("Arena is unavailable in this session.", popup); return false; }
    private static bool EntryBlocked => disabled || loadFailure != null;
    // A failure anywhere in Arena disables Arena only. Every patch is gated on Offline, so the rest of the game is untouched.
    internal static void Disable(string reason, Exception error = null)
    {
        if (disabled) return;
        disabled = true;
        log?.LogError("NATIVE_ARENA disabled: " + reason + (error == null ? "" : " " + error.GetBaseException().Message));
        // A DRAFT scene open right now would keep showing Arena that no longer answers: leave it through the client's own navigation.
        try { if (InDraft) log?.LogError("NATIVE_ARENA_DISABLED " + (NativeUIProbe.LeaveStuckScene(SceneMgr.Mode.DRAFT, SceneMgr.Mode.HUB) ?? "returning to HUB")); }
        catch (Exception) { }
    }
    internal static void Unavailable() => Notice("Arena is unavailable in this session.");
    private static bool InDraft => Offline && SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.DRAFT;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        // Home entries first: if a later patch fails, Disable runs and these already refuse instead of reaching retail's reconnect flow.
        Patch(harmony, typeof(Box), "OnArenaButtonPressed", nameof(HomeButton));
        Patch(harmony, typeof(Hub), "HandleAreanaButtonPressed", nameof(HomeArena));
        homePatched = true;
        foreach (var pair in new[] {
            ("SendArenaSessionRequest", nameof(SessionRequest)), ("RequestDraftChoicesAndContents", nameof(ContentsRequest)),
            ("DraftBegin", nameof(BeginRequest)), ("MakeDraftChoice", nameof(ChoiceRequest)),
            ("DraftRetire", nameof(RetireRequest)), ("AckDraftRewards", nameof(AckRequest)),
            ("DraftRequestDisablePremiums", nameof(PremiumsRequest)), ("RequestArenaRatingInfo", nameof(RatingRequest)),
            ("SaveArenaDeck", nameof(SaveRequest)), ("RedraftBegin", nameof(RedraftRequest)),
            ("GetArenaSessionResponse", nameof(SessionReply)), ("GetDraftChoicesAndContents", nameof(ContentsReply)),
            ("GetBeginDraft", nameof(BeginReply)), ("GetDraftChosen", nameof(ChoiceReply)),
            ("GetRetiredDraft", nameof(RetireReply)), ("GetRewardsAckDraftID", nameof(AckReply)),
            ("GetDraftRemovePremiumsResponse", nameof(PremiumsReply)), ("GetArenaRatingInfoResponse", nameof(RatingReply)),
            ("GetSaveArenaDeckResponse", nameof(SaveReply)), ("GetDraftError", nameof(ErrorReply)) })
            Patch(harmony, typeof(Network), pair.Item1, pair.Item2);
        Patch(harmony, typeof(ArenaLandingPageManager), "Awake", nameof(BeforeScene));
        harmony.Patch(Required(typeof(ArenaLandingPageManager), "Awake"), postfix: new HarmonyMethod(typeof(NativeArena), nameof(LandingModels)));
        Patch(harmony, typeof(DraftDisplay), "Awake", nameof(BeforeScene));
        Patch(harmony, typeof(DraftDisplay), "Unload", nameof(DetachDraftScene));
        Patch(harmony, typeof(DraftDisplay), "OnDestroy", nameof(DetachDraftDisplay));
        Patch(harmony, typeof(ArenaLandingPageManager), "OnDestroy", nameof(DetachLanding));
        Patch(harmony, typeof(DraftDisplay), "OnMovedToLanding", nameof(BackFromDraftWidget));
        Patch(harmony, typeof(ArenaLandingPageManager), "BackButtonPress", nameof(BackFromLandingWidget));
        Patch(harmony, typeof(ArenaLandingPageManager), "OnNavigateBack", nameof(BackFromLandingHandler));
        Patch(harmony, typeof(DraftDisplay), "ExitDraftScene", nameof(BeforeExitDraftScene));
        Patch(harmony, typeof(ArenaLandingPageManager), "ExitDraftScene", nameof(BeforeExitDraftScene));
        Patch(harmony, typeof(ArenaLandingPageManager), "SpendTicket", nameof(Enter));
        Patch(harmony, typeof(Clickable), "SetVisualState", nameof(SwitchModeVisualState), typeof(Clickable.VisualState));
        Patch(harmony, typeof(ArenaLandingPageManager), "ToggleUndergroundState", nameof(Underground));
        Patch(harmony, typeof(ArenaLandingPageManager), "ShowArenaDisclaimer", nameof(Disclaimer));
        Patch(harmony, typeof(ArenaLandingPageManager), "CheckForFTUXPopup", nameof(NoFtue));
        Patch(harmony, typeof(ArenaLandingPageManager), "UpdateArenaRatingValues", nameof(LandingRatings));
        Patch(harmony, typeof(ArenaLandingPageManager), "StartMatchmaking", nameof(FindGame));
        Patch(harmony, typeof(DraftManager), "FindGame", nameof(FindGame));
        Patch(harmony, typeof(DraftDisplay), "PlayButtonPress", nameof(PlayButtonPress));
        Patch(harmony, typeof(DraftDisplay), "OnEditDeckButtonReleased", nameof(ConfirmDeckEdit));
        Patch(harmony, typeof(DraftManager), "SetUndergroundState", nameof(NormalMode));
        Patch(harmony, typeof(DraftManager), "IsRedraftOnLossEnabled", nameof(RedraftEnabled));
        Patch(harmony, typeof(DraftManager), "PromptToDisablePremium", nameof(BeforePremiumPrompt));
        Patch(harmony, typeof(DraftManager), "OnDraftRemovePremiumsResponse", nameof(RemoveEditingPremiums));
        Patch(harmony, typeof(BnetBar), "HandleEscapeKey", nameof(BeforeArenaMenuEscape));
        foreach (var slot in new[] { "m_currentSlot", "m_currentUndergroundSlot" })
            if (AccessTools.Field(typeof(DraftManager), slot)?.FieldType != typeof(int))
                throw new MissingFieldException(typeof(DraftManager).FullName, slot);
        harmony.Patch(Required(typeof(DraftManager), "AddCardAndPackageCardsToDeck", new[] { typeof(CollectionDeck), typeof(Network.CardChoice) }),
            postfix: new HarmonyMethod(typeof(NativeArena), nameof(CountPackageAsOnePick)));
        Patch(harmony, typeof(DraftManager), "GetDraftPremium", nameof(DraftPremium), typeof(string), typeof(int), typeof(int));
        Patch(harmony, typeof(DraftManager), "HasAlreadySeenPhaseMessage", nameof(PhaseSeen));
        Patch(harmony, typeof(CollectionManager), "GetHeroPremium", nameof(DraftHeroPremium), typeof(TAG_CLASS));
        Patch(harmony, typeof(DraftManager), "GetNumTicketsOwned", nameof(Tickets));
        harmony.Patch(Required(typeof(CollectionDeck), "SendChanges"),
            prefix: new HarmonyMethod(typeof(NativeArena), nameof(ArenaDeckChanges)) { priority = Priority.First });
        Patch(harmony, typeof(DraftManager), "GetMaxWins", nameof(MaxWins), typeof(bool));
        Patch(harmony, typeof(DraftManager), "GetMaxWins", nameof(MaxWins), Type.EmptyTypes);
        Patch(harmony, typeof(DraftManager), "GetMaxLosses", nameof(MaxLosses), typeof(bool));
        Patch(harmony, typeof(DraftManager), "GetMaxLosses", nameof(MaxLosses), Type.EmptyTypes);
        Patch(harmony, typeof(ArenaModeToggleButton), "DetermineStartingState", nameof(ToggleStartingState));
        InstallRetailGuards(harmony);
        // These calls have no offline backend. Keep the scope to this scene and our Arena match.
        Patch(harmony, typeof(BnetPresenceMgr), "SetGameFieldBlob", nameof(NoPresence));
        Patch(harmony, typeof(PresenceMgr), "SetStatus", nameof(NoPresence));
        Patch(harmony, typeof(PresenceMgr), "SetPrevStatus", nameof(NoPresence));
        Patch(harmony, typeof(AchieveManager), "IsReady", nameof(AchievementsReady));
        Patch(harmony, typeof(TavernTicketDisplay), "OpenTavernTicketProductPage", nameof(NoStore));
        harmony.Patch(Required(typeof(DraftManager), "OnLoggedIn"), postfix: new HarmonyMethod(typeof(NativeArena), nameof(LoggedIn)));
        harmony.Patch(Required(typeof(GameMgr), "GetPostGameSceneMode"), postfix: new HarmonyMethod(typeof(NativeArena), nameof(ReturnToDraft)));
        InstallLoadWatch(harmony);
    }

    private static MethodInfo Required(Type owner, string name, Type[] args = null) =>
        AccessTools.Method(owner, name, args) ?? throw new MissingMethodException(owner.FullName, name);
    private static void Patch(Harmony harmony, Type owner, string name, string prefix, params Type[] args) =>
        harmony.Patch(Required(owner, name, args.Length == 0 && name != "GetMaxWins" && name != "GetMaxLosses" ? null : args), prefix: new HarmonyMethod(typeof(NativeArena), prefix));

    // Called from the home bootstrap: never throws. A missing DraftManager is not an error here (it is not waited for);
    // entering Arena bootstraps again and disables Arena if it is still missing.
    internal static void TryBootstrap()
    {
        try { if (disabled || DraftManager.Get() == null) return; Bootstrap(); }
        catch (Exception error) { Disable("bootstrap failed", error); }
    }
    internal static void Bootstrap()
    {
        var manager = DraftManager.Get() ?? throw new InvalidOperationException("DraftManager service missing.");
        if (!ReferenceEquals(loggedIn, manager)) manager.OnLoggedIn();
        SeedSession(manager);
    }
    private static void LoggedIn(DraftManager __instance) { loggedIn = __instance; }
    // False when Arena cannot open: the caller must not navigate (a native notice is already shown).
    internal static bool PrepareScene()
    {
        if (EntryBlocked) { Unavailable(); return false; }
        try { Bootstrap(); }
        catch (Exception error) { Disable("scene bootstrap failed", error); Unavailable(); return false; }
        return true;
    }
    private static void BeforeScene()
    {
        if (!Offline) return;
        try {
            if (reloadingDraft)
            {
                reloadingDraft = false;
                var manager = DraftManager.Get();
                manager.SetUndergroundState(IsUnderground);
                // Regular and Classic share the client's normal deck cache. DRAFT startup requests fresh contents.
                Required(typeof(DraftManager), "ClearDeckInfo").Invoke(manager, null);
                AccessTools.Field(typeof(DraftManager), "m_inRewards").SetValue(manager, false);
            }
            Bootstrap();
        }
        catch (Exception error) { Disable("scene bootstrap failed", error); }
    }

    private static void SeedSession(DraftManager manager)
    {
        manager.SetUndergroundState(Read().Mode == ArenaMode.Underground);
        manager.OnArenaSessionResponsePacket(BuildSession(Read()));
    }
    private static ArenaView Read() => ArenaServiceRegistry.Current?.View() ?? new ArenaView { EntryCost = 150 };
    private static IArenaService Service() => ArenaServiceRegistry.Current ?? throw new InvalidOperationException("Arena service unavailable.");
    private static bool HomeButton(Box __instance)
    {
        if (!NativeUIProbe.Active) return true;
        if (EntryBlocked) { Unavailable(); return false; }
        if (!NativeRewardUI.BlocksHome && !NativeAchievements.Active && !NativeProfileSelector.BlocksHome)
            __instance.FireButtonPressEvent(Box.ButtonType.ARENA);
        return false;
    }
    private static bool HomeArena()
    {
        if (!NativeUIProbe.Active) return true;
        if (EntryBlocked) { Unavailable(); return false; }
        NativeUIProbe.Navigate(SceneMgr.Mode.DRAFT);
        return false;
    }

    internal static void Update()
    {
        if (!Live) return;
        try { UpdatePresentation(); }
        catch (Exception error) { Disable("presentation failed", error); return; }
        int count = replies.Count;
        for (int i = 0; i < count; i++)
        {
            Reply reply = replies.Dequeue();
            if (!ReferenceEquals(reply.Service, ArenaServiceRegistry.Current)) { if (reply.Mutating) mutationPending = false; continue; }
            if (reply.Frame >= Time.frameCount || reply.Display && DraftDisplay.Get() == null)
            {
                if (Time.realtimeSinceStartup - reply.Born < ReplyTimeoutSeconds) replies.Enqueue(reply);
                else { if (reply.Mutating) mutationPending = false; Fail("Arena screen did not register its reply handlers.", InDraft); }
                continue;
            }
            try
            {
                delivering = reply;
                if (reply.Id == ContentsId)
                    Options.Get().SetBool(Option.HAS_DISABLED_PREMIUMS_THIS_DRAFT, Read().PremiumsDisabled);
                Network.Get().FakeHandleType(reply.Id);
                // Retail marks every save as a premium opt-out. The active offline run owns that flag.
                if (reply.Id == SaveId || reply.Id == PremiumsId)
                    Options.Get().SetBool(Option.HAS_DISABLED_PREMIUMS_THIS_DRAFT, Read().PremiumsDisabled);
                // FakeHandleType reports success even with no handler; a handler that took the reply read its accessor.
                if (!reply.Consumed) log.LogWarning("NATIVE_ARENA reply=" + reply.Id + " was not read by any handler");
                lastReplies.Add(reply.Id);
                if (lastReplies.Count > 20) lastReplies.RemoveAt(0);
                log.LogInfo("NATIVE_ARENA reply=" + reply.Id + " phase=" + Read().Phase);
            }
            catch (Exception error) { Fail("Arena display failed: " + error.GetBaseException().Message); }
            finally { delivering = null; if (reply.Mutating) mutationPending = false; }
        }
    }
    private static void Queue(int id, string accessor, object payload, bool display = true, bool completesMutation = false)
    {
        replies.Enqueue(new Reply { Id = id, Accessor = accessor, Payload = payload, Frame = Time.frameCount, Born = Time.realtimeSinceStartup,
            Service = ArenaServiceRegistry.Current, Display = display,
            Mutating = mutationPending && (completesMutation || id == BeginId || id == ChosenId || id == RetiredId || id == AckId || id == PremiumsId) });
    }
    private static bool Result<T>(string accessor, ref T result)
    {
        if (!Offline || delivering?.Accessor != accessor) return true;
        result = (T)delivering.Payload;
        delivering.Consumed = true;
        return false;
    }
    private static bool SessionReply(ref ArenaSessionResponse __result) => Result("GetArenaSessionResponse", ref __result);
    private static bool ContentsReply(ref Network.DraftChoicesAndContents __result) => Result("GetDraftChoicesAndContents", ref __result);
    private static bool BeginReply(ref Network.BeginDraft __result) => Result("GetBeginDraft", ref __result);
    private static bool ChoiceReply(ref Network.DraftChosen __result) => Result("GetDraftChosen", ref __result);
    private static bool RetireReply(ref Network.DraftRetired __result) => Result("GetRetiredDraft", ref __result);
    private static bool AckReply(ref long __result) => Result("GetRewardsAckDraftID", ref __result);
    private static bool PremiumsReply(ref Network.DraftChoicesAndContents __result) => Result("GetDraftRemovePremiumsResponse", ref __result);
    private static bool RatingReply(ref ArenaRatingInfoResponse __result) => Result("GetArenaRatingInfoResponse", ref __result);
    private static bool SaveReply(ref SaveArenaDeckResponse __result) => Result("GetSaveArenaDeckResponse", ref __result);
    private static bool ErrorReply(ref DraftError __result) => Result("GetDraftError", ref __result);

    // Informational: explains a feature that is not there. Never an error.
    private static void Notice(string message, bool popup = true)
    {
        lastNotice = message;
        Show(message, popup);
    }
    // A failed action: sticky error plus a sequence number.
    private static void Fail(string message, bool popup = true)
    {
        lastError = message; errorSeq++;
        Show(message, popup);
    }
    private static void Show(string message, bool popup)
    {
        log?.LogWarning("NATIVE_ARENA " + message);
        if (popup) DialogManager.Get()?.ShowPopup(new AlertPopup.PopupInfo { m_id = "solostone.arena.notice", m_headerText = "Arena",
            m_text = message, m_responseDisplay = AlertPopup.ResponseDisplay.OK });
    }
    private static void Refuse(string message)
    {
        Fail(message);
        // DE_NO_LICENSE only logs a warning in DraftManager.OnError; every other code logs an error or changes the screen.
        Queue(ErrorId, "GetDraftError", new DraftError { ErrorCode_ = DraftError.ErrorCode.DE_NO_LICENSE });
        QueueContents(Read());
    }
    private static ArenaView Mutate(Func<IArenaService, ArenaView> action, bool refreshOnError = true)
    {
        if (mutationPending) return null;
        try
        {
            ArenaView view = action(Service());
            if (view == null || !string.IsNullOrEmpty(view.Error))
            {
                string message = view?.Error ?? "Arena returned no state.";
                if (refreshOnError) Refuse(message); else Fail(message);
                return null;
            }
            lastError = null;
            mutationPending = true;
            return view;
        }
        catch (Exception error)
        {
            if (refreshOnError) Refuse(error.GetBaseException().Message); else Fail(error.GetBaseException().Message);
            return null;
        }
    }
    private static bool SessionRequest()
    {
        if (!Offline) return true;
        if (disabled) return Inert(false);
        Queue(SessionResponseId, "GetArenaSessionResponse", BuildSession(Read()), false);
        return false;
    }
    private static void QueueContents(ArenaView view, bool completesMutation = false)
    {
        if (view.Phase == ArenaPhase.None)
            Queue(ErrorId, "GetDraftError", new DraftError { ErrorCode_ = DraftError.ErrorCode.DE_NOT_IN_DRAFT });
        else Queue(ContentsId, "GetDraftChoicesAndContents", BuildContents(view), completesMutation: completesMutation);
    }
    private static bool ContentsRequest(bool __0)
    {
        if (!Offline) return true;
        if (disabled) return Inert(false);
        if (__0 != IsUnderground) { Notice(UndergroundNotice); return false; }
        QueueContents(Read());
        return false;
    }
    private static ArenaView BeginRun()
    {
        var before = Read();
        if (mutationPending) return null;
        if (before.Phase != ArenaPhase.None) { Refuse("Finish the current Arena run first."); return null; }
        ArenaView view = Mutate(service => service.Begin(Guid.NewGuid().ToString("N")));
        if (view == null) return null;
        var begin = new Network.BeginDraft { DeckID = DeckIdFor(view), Wins = view.Wins, MaxSlot = view.MaxSlot,
            SlotType = DraftSlotType.DRAFT_SLOT_HERO, UniqueSlotTypesForDraft = SlotTypes(), Session = BuildRunSession(view) };
        begin.Heroes.AddRange(view.HeroOffers.Select(HeroCard));
        Queue(BeginId, "GetBeginDraft", begin);
        return view;
    }
    private static bool BeginRequest(bool __0)
    {
        if (!Offline) return true;
        if (disabled) return Inert();
        if (__0 != IsUnderground) Notice(UndergroundNotice); else BeginRun();
        return false;
    }
    private static bool Enter(ArenaLandingPageManager __instance)
    {
        if (!Offline) return true;
        if (disabled) return Inert();
        if (BeginRun() != null)
        {
            __instance.GetWidget().TriggerEvent("MOVETO_DRAFTING");
            __instance.GetWidget().TriggerEvent("DRAFTING");
        }
        return false;
    }
    private static bool ChoiceRequest(long __0, int __1, int __2, int __3, bool __4, bool __5, List<int> __6)
    {
        if (!Offline) return true;
        if (disabled) return Inert();
        if (mutationPending) return false;
        ArenaView before = Read();
        var offers = before.Phase == ArenaPhase.ChoosingHero ? before.HeroOffers : before.Offers;
        bool redraft = before.Phase == ArenaPhase.Redrafting;
        if (__0 != (redraft ? ReserveDeckId(DeckId) : DeckId) || __4 != redraft || __5 != IsUnderground
            || __1 != (redraft ? NativeRedraftSlot(before) : NativeSlot(before)) || __2 < 1 || __2 > offers.Count)
        { Refuse("Arena choice is stale. Try the current offers."); return false; }
        var chosen = Choice(before, offers[__2 - 1], __2 - 1);
        ArenaView view = Mutate(service => redraft ? ((IArenaRedraft)service).Redraft(before.RedraftSlot, __2 - 1)
            : service.Choose(before.Slot, __2 - 1));
        if (view != null)
        {
            if (before.Phase == ArenaPhase.Drafting)
            {
                int first = before.Deck.Count;
                chosen.CardDef.Premium = (TAG_PREMIUM)PremiumAt(view.DeckPremiums, first);
                for (int i = 0; i < chosen.PackageCardDefs.Count; i++)
                    chosen.PackageCardDefs[i].Premium = (TAG_PREMIUM)PremiumAt(view.DeckPremiums, first + i + 1);
            }
            else if (redraft)
                chosen.CardDef.Premium = (TAG_PREMIUM)view.CurrentRedraftPremiums.Last();
            Queue(ChosenId, "GetDraftChosen", new Network.DraftChosen {
                ChosenCard = chosen, SlotType = SlotType(view), NextChoices = Choices(view) });
        }
        return false;
    }
    // After adding the cards, retail OnChosen advances by the entire package size.
    // Offset its counter before that advance so our package occupies one pick.
    private static void CountPackageAsOnePick(Network.CardChoice __1, ref int ___m_currentSlot, ref int ___m_currentUndergroundSlot)
    {
        if (Live && delivering?.Payload is Network.DraftChosen chosen && ReferenceEquals(chosen.ChosenCard, __1)) {
            if (IsUnderground) ___m_currentUndergroundSlot -= __1.PackageCardDefs.Count;
            else ___m_currentSlot -= __1.PackageCardDefs.Count;
        }
    }
    private static bool RetireRequest(long __0, int __1, int __2, bool __3)
    {
        if (!Offline) return true;
        if (disabled) return Inert();
        if (__0 != DeckId || __3 != IsUnderground) { Refuse("Arena run is stale."); return false; }
        ArenaView view = Mutate(service => service.Retire());
        if (view != null) Queue(RetiredId, "GetRetiredDraft", new Network.DraftRetired { Deck = DeckId, IsUnderground = IsUnderground, Chest = Chest(view.Reward) });
        return false;
    }
    private static bool AckRequest(long __0, int __1, bool __2)
    {
        if (!Offline) return true;
        if (disabled) return Inert();
        if (__0 != DeckId || __2 != IsUnderground) { Refuse("Arena reward is stale."); return false; }
        ArenaView before = Read();
        ArenaView view = Mutate(service => service.AcknowledgeReward(before.RunId));
        if (view != null) Queue(AckId, "GetRewardsAckDraftID", DeckIdFor(before), false);
        return false;
    }
    // The phone tray can prompt on the same release that DraftDisplay uses to remove a card.
    private static bool BeforePremiumPrompt() => !InDraft || Read().Phase != ArenaPhase.Editing;

    private static bool BeforeArenaMenuEscape(ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal) return false;
        if (!NativeArenaMenu.IsOpen) return true;
        NativeArenaMenu.Close();
        __result = true;
        return false;
    }

    private static bool PremiumsRequest()
    {
        if (!Offline) return true;
        if (disabled) return Inert(false);
        var view = Mutate(service => service.DisablePremiums(), refreshOnError: false);
        if (view != null)
        {
            // In 37.0 only the contents reply rebuilds both Underground decks and refreshes choices.
            if (view.Phase == ArenaPhase.Redrafting) QueueContents(view, completesMutation: true);
            else Queue(PremiumsId, "GetDraftRemovePremiumsResponse", BuildContents(view));
        }
        return false;
    }
    private static bool RatingRequest()
    {
        if (!Offline) return true;
        if (disabled) return Inert(false);
        var view = Read();
        Queue(RatingId, "GetArenaRatingInfoResponse", new ArenaRatingInfoResponse { PlayerInfo = new ArenaPlayerInfo {
            Rating = view.Mode == ArenaMode.Regular ? (int)Math.Round(view.Rating ?? 0) : 0,
            UndergroundRating = IsUnderground ? (int)Math.Round(view.Rating ?? 0) : 0,
            NormalWins = IsUnderground ? 0 : view.Wins, NormalLosses = IsUnderground ? 0 : view.Losses,
            UndergroundWins = IsUnderground ? view.Wins : 0, UndergroundLosses = IsUnderground ? view.Losses : 0,
            NormalMaxWins = view.MaxWins, NormalMaxLosses = view.MaxLosses,
            UndergroundMaxWins = view.MaxWins, UndergroundMaxLosses = view.MaxLosses } }, false);
        return false;
    }
    private static bool ArenaDeckChanges(CollectionDeck __instance, CollectionDeck.ChangeSource __0)
    {
        if (!Offline || __instance.Type != DeckType.DRAFT_DECK) return true;
        if (disabled) return Inert(false);
        // Arena autosaves never enter the constructed editor, its ownership validation, or the login-gated sender.
        if (__0 == CollectionDeck.ChangeSource.Arena && __instance.ID == DeckId && !mutationPending) {
            var view = Read();
            if (CanEditDeck(view))
            {
                var cards = NativeUIProbe.DeckEntries(__instance);
                if (cards.Count == 30) SaveEdit(view, cards);
            }
            else QueueSavedDeck(view);
        }
        return false;
    }

    // Retail advances to MIDRUN in the same click. Persist the full editor deck before letting that click proceed.
    private static bool ConfirmDeckEdit(int ___m_deckCount, int ___m_maxDeckCount)
    {
        if (!Offline || !IsUnderground || Read().Phase != ArenaPhase.Editing) return true;
        if (disabled || mutationPending) return false;
        if (___m_deckCount != ___m_maxDeckCount) return true; // Retail offers to revert the incomplete edit.
        var deck = DraftManager.Get()?.GetDraftDeck();
        if (deck == null || deck.ID != DeckId) { Fail("Arena deck is stale."); return false; }
        var cards = NativeUIProbe.DeckEntries(deck);
        return SaveEdit(Read(), cards);
    }

    private static bool CanEditDeck(ArenaView view) => view.Mode == ArenaMode.Underground
        && (view.Phase == ArenaPhase.Editing || view.Phase == ArenaPhase.Ready && view.Reserve.Count > 0);

    private static bool SaveRequest(long __0, List<Network.CardUserData> __1, long __2, int __3, RuneType[] __4, bool __5)
    {
        if (!Offline) return true;
        if (disabled) return Inert(false);
        if (mutationPending) return false;
        var view = Read();
        if (__0 != DeckIdFor(view) || __5 != (view.Mode == ArenaMode.Underground)) { Refuse("Arena deck is stale."); return false; }
        if (CanEditDeck(view)) {
            if (__1 == null) { Fail("Missing Arena deck changes."); return false; }
            var known = view.Deck.Concat(view.Reserve).Distinct().ToLookup(id => GameUtils.TranslateCardIdToDbId(id));
            var counts = DeckRows(view.Deck, view.DeckPremiums).ToDictionary(group => group.Key, group => group.Count());
            var changed = new HashSet<(string Id, int Premium)>();
            foreach (var row in __1) {
                if (row == null || row.DbId <= 0 || row.Count < 0 || row.Count > 30 || (int)row.Premium < 0 || (int)row.Premium > 3
                    || known[row.DbId].Count() != 1)
                { Fail("Invalid Arena deck card."); return false; }
                var key = (known[row.DbId].Single(), (int)row.Premium);
                if (!changed.Add(key)) { Fail("Duplicate Arena deck change."); return false; }
                counts[key] = row.Count;
            }
            if (counts.Values.Sum() != 30) { Fail("Choose 30 cards from this run's draft pool."); return false; }
            SaveEdit(view, counts.SelectMany(row => Enumerable.Range(0, row.Value)
                .Select(_ => new LocalDeckCard { Id = row.Key.Id, Premium = row.Key.Premium })).ToList());
        }
        else QueueSavedDeck(view);
        return false;
    }

    private static bool SaveEdit(ArenaView before, List<LocalDeckCard> cards)
    {
        // An open redraft tray can still submit premium rows after the run has switched to Normal.
        // The service validates the picks against the current draft pool and assigns their current premiums.
        var view = Mutate(service => ((IArenaRedraft)service).SaveDeck(cards.Select(card => card.Id).ToList(),
            before.PremiumsDisabled ? null : cards.Select(card => card.Premium).ToList()), refreshOnError: false);
        if (view?.Phase != ArenaPhase.Ready || view.RunId != before.RunId)
        {
            if (view != null) { mutationPending = false; Fail("Arena deck did not save."); }
            return false;
        }
        QueueSavedDeck(view, completesEdit: true);
        return true;
    }

    private static void QueueSavedDeck(ArenaView view, bool completesEdit = false)
    {
        var deck = new PegasusUtil.DeckContents { DeckId = DeckIdFor(view) };
        foreach (var group in DeckRows(view.Deck, view.DeckPremiums))
            deck.Cards.Add(new DeckCardData { Def = new PegasusShared.CardDef { Asset = GameUtils.TranslateCardIdToDbId(group.Key.Id), Premium = group.Key.Premium }, Qty = group.Count() });
        Queue(SaveId, "GetSaveArenaDeckResponse", new SaveArenaDeckResponse { Decks = deck }, completesMutation: completesEdit);
    }

    private static bool RedraftRequest(bool __0 = false)
    {
        if (!Offline) return true;
        if (disabled) return Inert();
        if (!__0 || !IsUnderground || !(Service() is IArenaRedraft)) { Refuse("No redraft is due."); return false; }
        var view = Mutate(service => ((IArenaRedraft)service).BeginRedraft());
        if (view != null) QueueContents(view, completesMutation: true);
        return false;
    }

    private static bool RedraftEnabled(ref bool __result)
    {
        if (!Offline) return true;
        __result = IsUnderground;
        return false;
    }

    // The real Play button starts a redraft by requesting contents. It does not send RedraftBegin.
    // Keep its UI transition, but commit the first offer before the client's contents request.
    private static bool PlayButtonPress()
    {
        if (!Live || !IsUnderground) return FindGame();
        var phase = Read().Phase;
        if (phase == ArenaPhase.Redrafting) return true;
        if (phase != ArenaPhase.RedraftPending) return FindGame();
        if (mutationPending || !(Service() is IArenaRedraft redraft)) return false;
        var view = redraft.BeginRedraft();
        if (view.Error != null) { Refuse(view.Error); return false; }
        return true;
    }

    private static bool FindGame()
    {
        if (!Offline) return true;
        if (disabled) return Inert();
        if (startingMatch || mutationPending || DraftDisplay.Get()?.IsRewardsFlowPending == true) return false;
        startingMatch = true;
        try
        {
            if (!Service().StartMatch(out string error)) Notice(error ?? "Arena match could not start.");
        }
        catch (Exception error) { Fail(error.GetBaseException().Message); }
        finally { startingMatch = false; }
        return false;
    }
    // Keep GT_VS_AI transport/presentation. Only post-game routing changes; retail's OnGameOver must not count a second result.
    internal static SceneMgr.Mode NavigationTarget(SceneMgr.Mode mode) => Live && MatchActive && mode == SceneMgr.Mode.TOURNAMENT ? SceneMgr.Mode.DRAFT : mode;
    private static void ReturnToDraft(ref SceneMgr.Mode __result) { if (Live && MatchActive && !EntryBlocked) __result = SceneMgr.Mode.DRAFT; }
    private static bool SwitchModeVisualState(Clickable __instance, Clickable.VisualState __0)
    {
        if ((__0 != Clickable.VisualState.Clicked && __0 != Clickable.VisualState.Released) || !InDraft) return true;

        // Awake selects the desktop or phone instance. Find its Clickable the same way SetModeToggleButtonEnabled does.
        var landing = ArenaLandingPageManager.Get();
        if (landing == null) return true;
        var toggle = (WidgetInstance)AccessTools.Field(typeof(ArenaLandingPageManager), "m_modeToggleButtonWidget").GetValue(landing);
        if (toggle == null || toggle.GetComponentInChildren<Clickable>() != __instance) return true;

        // Clickable still tracks press, drag and release-all. Skip the visual states that drive the retail flip.
        if (__0 == Clickable.VisualState.Released && __instance.isActiveAndEnabled && __instance.Active)
        {
            if (disabled) return Inert();
            var profile = LocalLadder.Profile;
            if (profile != null) NativeArenaMenu.Open(profile);
        }
        return false;
    }
    private static bool Underground() => !Offline;

    private static Navigation.NavigateBackHandler ArenaBack(object owner) =>
        (Navigation.NavigateBackHandler)Delegate.CreateDelegate(typeof(Navigation.NavigateBackHandler), owner, "OnNavigateBack");

    private static bool BackFromDraftWidget(DraftDisplay __instance)
    {
        if (!InDraft) return true;
        // MOVETO_LANDING is the widget Back route. Reuse 37.0's hero cancel and native HUB exit.
        if (!SceneMgr.Get().IsModeRequested(SceneMgr.Mode.HUB)) ArenaBack(__instance)();
        return false;
    }

    private static bool BackFromLandingWidget()
    {
        if (!InDraft) return true;
        // EXIT_ARENA already dispatches through Navigation. Drop the second, unconditional retail exit.
        if (!SceneMgr.Get().IsModeRequested(SceneMgr.Mode.HUB)) Navigation.GoBack();
        return false;
    }

    private static bool BackFromLandingHandler(ref bool __result)
    {
        if (!InDraft) return true;
        var display = DraftDisplay.Get();
        if (display == null) return true;
        // Either Start can push last. Keep hero-zoom cancellation even if the landing handler is on top.
        __result = ArenaBack(display)();
        return false;
    }

    private static void BeforeExitDraftScene()
    {
        if (!InDraft) return;
        DetachArenaBack(DraftDisplay.Get(), ArenaLandingPageManager.Get());
        NativeArenaMenu.Close();
    }

    private static void DetachArenaBack(DraftDisplay display, ArenaLandingPageManager landing)
    {
        // RemoveHandler removes every occurrence of the delegate, including duplicates below the top.
        if (!ReferenceEquals(display, null)) Navigation.RemoveHandler(ArenaBack(display));
        if (!ReferenceEquals(landing, null)) Navigation.RemoveHandler(ArenaBack(landing));
    }

    private static void DetachDraftScene(DraftDisplay __instance)
    {
        if (!Offline) return;
        DetachDraftDisplay(__instance);
        DetachLanding(ArenaLandingPageManager.Get());
    }

    private static void DetachDraftDisplay(DraftDisplay __instance)
    {
        if (!Offline) return;
        DetachArenaBack(__instance, null);
        SceneMgr.UnregisterScenePreUnloadEventFromInstance((SceneMgr.ScenePreUnloadCallback)
            Delegate.CreateDelegate(typeof(SceneMgr.ScenePreUnloadCallback), __instance, "OnScenePreUnload"));
    }

    private static void DetachLanding(ArenaLandingPageManager __instance)
    {
        if (Offline) DetachArenaBack(null, __instance);
    }

    internal static void SelectMode(LocalProfile profile, ArenaMode mode)
    {
        NativeArenaMenu.Close();
        bool inDraft = InDraft;
        if (inDraft)
        {
            var current = ArenaServiceRegistry.Current?.View().Mode;
            if ((current == ArenaMode.Legacy ? ArenaMode.Regular : current)
                == (mode == ArenaMode.Legacy ? ArenaMode.Regular : mode)) return;
            if (EntryBlocked || !NativeUIProbe.SceneSettled) return;
        }

        ArenaServiceRegistry.Current = NativeArenaMenu.ServiceFor(profile, mode);
        if (inDraft)
        {
            DetachArenaBack(DraftDisplay.Get(), ArenaLandingPageManager.Get());
            LeftDraft();
            ResetDraftLoadWatch();
            reloadingDraft = true;
            SceneMgr.Get().ReloadMode();
        }
        else NativeUIProbe.Navigate(SceneMgr.Mode.DRAFT);
    }
    private static bool Disclaimer() { if (!Offline) return true; if (disabled) return Inert(); Notice(RulesText(Read())); return false; }
    private static bool IsUnderground => Read().Mode == ArenaMode.Underground;
    internal const string UndergroundNotice = "Return Home and choose your Arena mode there.";
    // The "?" button: our own rules, not retail's first-visit slides (5 wins, other players).
    internal static string RulesText(ArenaView view) =>
        (view.Mode == ArenaMode.Underground ? "Underground rating " + Math.Round(view.Rating ?? 0)
            + ". After each non-final loss, draft five more cards and choose 30 for your next game. "
            : view.Mode == ArenaMode.Classic ? "Classic Arena uses the original nine classes and awards Classic packs. "
            : view.Rating.HasValue ? view.Mode + " Arena rating " + Math.Round(view.Rating.Value) + ". " : "")
        + "Draft a deck of 30 cards, then play NPC opponents who drafted decks of their own. "
        + "Your run ends at " + view.MaxWins + " wins or " + view.MaxLosses + " losses. "
        + "Entry costs " + view.EntryCost + " gold. Rewards grow with every win. "
        + "You can retire at any time and keep the reward you have earned so far.";
    internal static string GoldCostText(int cost) => cost + " Gold";
    private static void NormalMode(ref bool __0) { if (Offline) __0 = IsUnderground; }
    // The phase header still shows; only the one-time phase popup (first visit) is treated as already seen, like the tutorial slides.
    private static bool PhaseSeen(ref bool __result) { if (!Offline) return true; __result = true; return false; }
    private static bool DraftPremium(string __0, ref TAG_PREMIUM __result)
    {
        if (!Offline) return true;
        __result = BaseHeroes.Contains(__0) ? DisplayHeroPremium(__0, DisplayHero(__0)) : DraftCardPremium(Read(), __0);
        return false;
    }
    private static TAG_PREMIUM DraftCardPremium(ArenaView view, string id)
    {
        int offer = view.Offers.IndexOf(id);
        if (offer >= 0) return (TAG_PREMIUM)PremiumAt(view.OfferPremiums, offer);
        for (int i = 0; i < view.OfferPackages.Count; i++)
        {
            int companion = view.OfferPackages[i].IndexOf(id);
            if (companion >= 0) return (TAG_PREMIUM)PremiumAt(PackagePremiums(view, i), companion);
        }
        // A lookup by id alone can describe the most recent copy. Deck packets carry the premium of every copy.
        int redraft = view.CurrentRedraft.LastIndexOf(id);
        return redraft >= 0 ? (TAG_PREMIUM)PremiumAt(view.CurrentRedraftPremiums, redraft)
            : (TAG_PREMIUM)PremiumAt(view.DeckPremiums, view.Deck.LastIndexOf(id));
    }
    // The draft display and landing page also query hero premium by class.
    private static bool DraftHeroPremium(TAG_CLASS __0, ref TAG_PREMIUM __result)
    {
        if (!InDraft) return true;
        __result = ClassHeroPremium(__0);
        return false;
    }
    private static bool Tickets(ref int __result) { if (!InDraft) return true; __result = 1; return false; }
    private static bool MaxWins(ref int __result) { if (!Offline) return true; __result = Read().MaxWins; return false; }
    private static bool MaxLosses(ref int __result) { if (!Offline) return true; __result = Read().MaxLosses; return false; }
    private static bool NoPresence() => !Offline || !InDraft && !MatchActive;
    private static bool AchievementsReady(ref bool __result) { if (!InDraft) return true; __result = true; return false; }
    private static bool NoStore() { if (!InDraft) return true; Notice("Entry costs " + Read().EntryCost + " gold. Use the play button."); return false; }
    private static bool ToggleStartingState(ArenaModeToggleButton __instance, ref bool ___m_undergroundUnlocked)
    {
        if (!Offline) return true;
        ___m_undergroundUnlocked = Read().UndergroundUnlocked;
        __instance.GetComponent<Hearthstone.UI.Widget>()?.TriggerEvent(___m_undergroundUnlocked ? "START_DEFAULT" : "START_LOCKED");
        return false;
    }

    internal static ArenaSessionResponse BuildSession(ArenaView view) => new ArenaSessionResponse {
        ErrorCode = ErrorCode.ERROR_OK, CurrentSeason = Season(view),
        Session = view.Mode == ArenaMode.Underground ? EmptySession(view, false) : BuildRunSession(view),
        UndergroundSession = view.Mode == ArenaMode.Underground ? BuildRunSession(view) : EmptySession(view, true) };
    private static ArenaSession EmptySession(ArenaView view, bool underground) =>
        new ArenaSession { State = ArenaSessionState.NO_RUN, IsActive = false, IsUnderground = underground, Info = Season(view) };
    // Retail's season carries the reward levels the landing rewards list and chest icons bind to (ArenaLandingPageManager
    // .PopulateArenaRewardsDataModel). Use one level per win count from the selected mode.
    private static ArenaSeasonInfo Season(ArenaView view)
    {
        var season = new ArenaSeasonInfo { CurrentSeasonDisplayId = 1, IsDualClass = false,
            Season = new ArenaSeasonSpec { GameContentSeason = new GameContentSeasonSpec { SeasonId = 1, EndSecondsFromNow = uint.MaxValue } } };
        var levels = view.Mode == ArenaMode.Underground ? season.UndergroundRewards : season.NormalRewards;
        foreach (var reward in view.RewardTable) levels.Add(RewardLevel(reward, view));
        return season;
    }
    private static ArenaRewardLevel RewardLevel(ArenaReward reward, ArenaView view)
    {
        // A run ends at MaxWins (any losses below the cap) or at MaxLosses: one row per win count, as the run can end there.
        var level = new ArenaRewardLevel { Wins = reward.Wins, Losses = reward.Wins == view.MaxWins ? view.MaxLosses - 1 : view.MaxLosses };
        if (reward.Gold > 0) level.Rewards.Add(Currency(ArenaRewardCurrencyType.GOLD, reward.Gold));
        if (reward.Dust > 0) level.Rewards.Add(Currency(ArenaRewardCurrencyType.DUST, reward.Dust));
        foreach (var pack in reward.PackTypes.GroupBy(type => type))
        {
            var slot = new ArenaRewardSlot();
            slot.SpecificBoosterRewards.Add(new ArenaRewardSpecificBoosterSlot { BoosterType = FairPackRules.NativeBoosterId(pack.Key),
                MinBoosterCount = pack.Count(), MaxBoosterCount = pack.Count() });
            level.Rewards.Add(slot);
        }
        return level;
    }
    private static ArenaRewardSlot Currency(ArenaRewardCurrencyType type, int amount)
    {
        var slot = new ArenaRewardSlot();
        slot.CurrencyRewards.Add(new ArenaRewardCurrencySlot { CurrencyType = type, MinAmount = amount, MaxAmount = amount });
        return slot;
    }
    private static ArenaSession BuildRunSession(ArenaView view) => new ArenaSession { Wins = view.Wins, Losses = view.Losses,
        IsActive = view.Phase != ArenaPhase.None, IsInRewards = view.Phase == ArenaPhase.RewardPending, IsUnderground = view.Mode == ArenaMode.Underground,
        State = view.Phase == ArenaPhase.RedraftPending ? ArenaSessionState.MIDRUN_REDRAFT_PENDING
            : view.Phase == ArenaPhase.Redrafting ? ArenaSessionState.REDRAFTING : view.Phase == ArenaPhase.Editing ? ArenaSessionState.EDITING_DECK
            : view.Phase == ArenaPhase.None ? ArenaSessionState.NO_RUN : view.Phase == ArenaPhase.Ready ? ArenaSessionState.MIDRUN
            : view.Phase == ArenaPhase.RewardPending ? ArenaSessionState.REWARDS : ArenaSessionState.DRAFTING, Info = Season(view) };
    private static DraftSlotType SlotType(ArenaView view) => view.Phase == ArenaPhase.ChoosingHero ? DraftSlotType.DRAFT_SLOT_HERO : DraftSlotType.DRAFT_SLOT_CARD;
    private static List<DraftSlotType> SlotTypes() => new List<DraftSlotType> { DraftSlotType.DRAFT_SLOT_HERO, DraftSlotType.DRAFT_SLOT_CARD };
    private static int PremiumAt(List<int> premiums, int index) => index >= 0 && premiums != null && index < premiums.Count ? premiums[index] : 0;
    private static List<int> PackagePremiums(ArenaView view, int index) =>
        index < view.OfferPackagePremiums.Count ? view.OfferPackagePremiums[index] : null;
    private static NetCache.CardDefinition Card(string id, int premium) =>
        new NetCache.CardDefinition { Name = id ?? string.Empty, Premium = (TAG_PREMIUM)premium };
    private static NetCache.CardDefinition HeroCard(string id)
    {
        string displayHero = DisplayHero(id);
        return new NetCache.CardDefinition { Name = displayHero, Premium = DisplayHeroPremium(id, displayHero) };
    }
    private static Network.CardChoice Choice(ArenaView view, string id, int index)
    {
        var choice = new Network.CardChoice {
            CardDef = view.Phase == ArenaPhase.ChoosingHero ? HeroCard(id) : Card(id, PremiumAt(view.OfferPremiums, index)) };
        if (view.Phase == ArenaPhase.Drafting && index < view.OfferPackages.Count)
        {
            var premiums = PackagePremiums(view, index);
            choice.PackageCardDefs.AddRange(view.OfferPackages[index].Select((card, i) => Card(card, PremiumAt(premiums, i))));
        }
        return choice;
    }
    private static List<Network.CardChoice> Choices(ArenaView view) =>
        (view.Phase == ArenaPhase.ChoosingHero ? view.HeroOffers : view.Offers).Select((id, i) => Choice(view, id, i)).ToList();
    // The redraft display adds one to both the current and last slot. The service numbers picks 1–5.
    private static int NativeRedraftSlot(ArenaView view) => view.Phase == ArenaPhase.Redrafting ? view.RedraftSlot - 1 : -1;
    private static long ReserveDeckId(long id) => id == long.MaxValue ? 1 : id + 1;
    // One row per (card, premium), first-seen order: the client AddCards each into its draft deck slots. A premium list that
    // is missing or short (a stub view, a run from before premiums) reads as Normal for the copies it does not cover.
    private static IEnumerable<IGrouping<(string Id, int Premium), (string Id, int Premium)>> DeckRows(List<string> cards, List<int> premiums) =>
        cards.Select((id, index) => (id, PremiumAt(premiums, index))).GroupBy(row => row);
    internal static Network.DraftChoicesAndContents BuildContents(ArenaView view)
    {
        var contents = new Network.DraftChoicesAndContents { Slot = NativeSlot(view), MaxSlot = view.MaxSlot,
            IsUnderground = view.Mode == ArenaMode.Underground,
            RedraftSlot = NativeRedraftSlot(view),
            MaxRedraftSlot = view.Mode == ArenaMode.Underground ? ArenaView.ExtraPicks - 1 : 0,
            MaxWins = view.MaxWins, MaxLosses = view.MaxLosses, Wins = view.Wins, Losses = view.Losses,
            SlotType = SlotType(view), Session = BuildRunSession(view), Chest = Chest(view.Reward) };
        contents.DeckInfo.Deck = DeckIdFor(view);
        if (view.Mode == ArenaMode.Underground) {
            contents.RedraftDeckInfo.Deck = contents.RedraftDeckId = ReserveDeckId(contents.DeckInfo.Deck);
            // The editor appends this packet to the playable deck and has only five discard slots.
            // Replaying the previous discards here would strand the second edit at 35/30.
            foreach (var group in DeckRows(view.CurrentRedraft, view.CurrentRedraftPremiums))
                contents.RedraftDeckInfo.Cards.Add(new Network.CardUserData {
                    DbId = GameUtils.TranslateCardIdToDbId(group.Key.Id), Count = group.Count(), Premium = (TAG_PREMIUM)group.Key.Premium });
        }
        string displayHero = DisplayHero(view.HeroCardId);
        contents.Hero.Name = displayHero;
        contents.Hero.Premium = DisplayHeroPremium(view.HeroCardId, displayHero);
        string heroPower = string.IsNullOrEmpty(displayHero) ? string.Empty : GameUtils.GetHeroPowerCardIdFromHero(displayHero);
        if (string.IsNullOrEmpty(heroPower) && !string.IsNullOrEmpty(view.HeroCardId) && displayHero != view.HeroCardId)
            heroPower = GameUtils.GetHeroPowerCardIdFromHero(view.HeroCardId);
        contents.HeroPower.Name = heroPower ?? string.Empty;
        contents.HeroPower.Premium = string.IsNullOrEmpty(heroPower) ? TAG_PREMIUM.NORMAL : contents.Hero.Premium;
        contents.Choices.AddRange(Choices(view));
        contents.UniqueSlotTypesForDraft.AddRange(SlotTypes());
        foreach (var group in DeckRows(view.Deck, view.DeckPremiums)) contents.DeckInfo.Cards.Add(new Network.CardUserData {
            DbId = GameUtils.TranslateCardIdToDbId(group.Key.Id), Count = group.Count(), Premium = (TAG_PREMIUM)group.Key.Premium });
        return contents;
    }
    private static Network.RewardChest Chest(ArenaReward reward)
    {
        if (reward == null) return null;
        var chest = new Network.RewardChest();
        if (reward.Gold > 0) chest.Rewards.Add(new GoldRewardData(reward.Gold));
        if (reward.Dust > 0) chest.Rewards.Add(new ArcaneDustRewardData(reward.Dust));
        foreach (var pack in reward.PackTypes.GroupBy(type => type)) chest.Rewards.Add(new BoosterPackRewardData(FairPackRules.NativeBoosterId(pack.Key), pack.Count()));
        return chest;
    }
}
