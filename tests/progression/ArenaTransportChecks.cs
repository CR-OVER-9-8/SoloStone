namespace NativeArenaBoundary
{
using PegasusShared;
using PegasusUtil;

// The production Arena transport (plugin/arena/NativeArena.cs, extracted) driven over the REAL ArenaService and a temp LocalProfile.
// The stub-service run lives in native-bindings-logic; this one proves the contract numbering and the money/state rules end to end.
internal static partial class NativeArena
{
    internal static void DraftUnderground(LocalProfile profile, ArenaService service)
    {
        log = new ManualLogSource();
        ArenaServiceRegistry.Current = service;
        LocalLadder.Profile = profile;
        NativeUIProbe.Active = true; disabled = false;
        int regular = 0, underground = 0;
        var previous = Network.Receive;
        Network.Receive = id => {
            if (id == 246) {
                Network.BeginDraft begin = null;
                Check(!BeginReply(ref begin) && begin.MaxSlot == 27, "Underground entry");
                return;
            }
            Network.DraftChosen chosen = null;
            Check(id == 249 && !ChoiceReply(ref chosen), "Underground native pick");
            CountPackageAsOnePick(chosen.ChosenCard, ref regular, ref underground);
            underground += 1 + chosen.ChosenCard.PackageCardDefs.Count;
        };
        try {
            BeginRequest(true); Time.frameCount++; Update();
            for (int slot = 0; slot <= 27; slot++) {
                Check(underground == slot && regular == 0, "package advances only the Underground counter by one");
                ChoiceRequest(DeckId, underground, 1, 1, false, true, new List<int>());
                Time.frameCount++; Update();
            }
            Check(underground == 28 && service.View().Phase == ArenaPhase.Ready && service.View().Deck.Count == 30,
                "Underground draft completed with a package and 26 cards");
        } finally {
            Network.Receive = previous;
            LocalLadder.Profile = null;
            ArenaServiceRegistry.Current = null;
            NativeUIProbe.Active = false;
        }
    }

    internal static void CheckUndergroundTransport(LocalProfile profile, ArenaService service)
    {
        log = new ManualLogSource();
        ArenaServiceRegistry.Current = service;
        LocalLadder.Profile = profile;
        NativeUIProbe.Active = true; disabled = false;
        int saves = 0, choices = 0;
        string golden = null;
        long reserveId = 0;
        var previous = Network.Receive;
        Network.Receive = id => {
            switch (id) {
                case 248:
                    Network.DraftChoicesAndContents contents = null;
                    Check(!ContentsReply(ref contents) && contents.IsUnderground && contents.RedraftSlot == 0
                        && contents.MaxRedraftSlot == 4 && contents.Choices[0].CardDef.Premium == TAG_PREMIUM.GOLDEN,
                        "redraft display begins at 1/5 with the offered premium");
                    reserveId = contents.RedraftDeckId;
                    break;
                case 249:
                    Network.DraftChosen chosen = null;
                    Check(!ChoiceReply(ref chosen) && chosen.NextChoices.Count == (++choices == 5 ? 0 : 3), "redraft choices");
                    if (choices == 1) Check(chosen.ChosenCard.CardDef.Name == golden && chosen.ChosenCard.CardDef.Premium == TAG_PREMIUM.GOLDEN,
                        "chosen redraft card retains its premium");
                    break;
                case 716:
                    SaveArenaDeckResponse save = null;
                    Check(!SaveReply(ref save) && save.Decks.Cards.Sum(card => card.Qty) == 30, "Underground save reply");
                    if (saves == 0)
                        Check(save.Decks.Cards.Single(card => card.Def.Asset == GameUtils.TranslateCardIdToDbId(golden)
                            && card.Def.Premium == 1).Qty == 1, "save reply keeps the edited Golden copy");
                    saves++;
                    break;
                case 719:
                    ArenaRatingInfoResponse info = null;
                    Check(!RatingReply(ref info) && info.PlayerInfo.UndergroundLosses == 1
                        && info.PlayerInfo.UndergroundRating == (int)Math.Round(profile.UndergroundArenaRating), "Underground rating reply");
                    break;
                default: throw new Exception("unexpected Underground reply " + id);
            }
        };
        void Tick() { Time.frameCount++; Update(); }
        try {
            CheckUndergroundBack(ArenaPhase.RedraftPending);
            bool enabled = false;
            bool unlocked = false;
            Check(!ToggleStartingState(new ArenaModeToggleButton(), ref unlocked) && unlocked && Widget.LastEvent == "START_DEFAULT",
                "native toggle stays unlocked during redraft");
            Check(!RedraftEnabled(ref enabled) && enabled && PlayButtonPress(), "Play starts a native redraft");
            var first = service.View();
            golden = DraftRules.For(ArenaMode.Underground).Pool.First(card => card.Class == SabberStoneCore.Enums.CardClass.NEUTRAL
                && card.Rarity == SabberStoneCore.Enums.Rarity.COMMON && !first.Deck.Contains(card.Id)
                && !first.Offers.Contains(card.Id)).Id;
            profile.CommitChange(next => {
                next.PremiumCollection.Add(new LocalCardCount { Id = golden, Premium = 1, Count = 1, Acquired = 1 });
                next.UndergroundArenaRun.PendingOffers[0] = golden;
                return true;
            });
            ContentsRequest(true); Tick();
            Check(reserveId != 0 && reserveId != DeckId, "redraft deck has an independent id");
            for (int slot = 0; slot < 5; slot++) {
                ChoiceRequest(reserveId, slot, 1, 1, true, true, new List<int>()); Tick();
                if (slot == 0) CheckRedraftPremiumRefresh(profile);
            }
            var view = service.View();
            Check(choices == 5 && view.Phase == ArenaPhase.Editing && view.Reserve.Count == 5, "native editing phase");
            CheckUndergroundBack(ArenaPhase.Editing);
            int goldenDbId = GameUtils.TranslateCardIdToDbId(golden);
            Check(BuildContents(view).RedraftDeckInfo.Cards.Any(card => card.DbId == goldenDbId && card.Premium == TAG_PREMIUM.GOLDEN),
                "resumed tray has the Golden redraft copy");
            var deck = new CollectionDeck { ID = DeckId, Type = DeckType.DRAFT_DECK,
                Cards = view.Deck.Zip(view.DeckPremiums).Skip(1).Select(copy => new LocalDeckCard { Id = copy.First, Premium = copy.Second }).ToList() };
            var goldenCopy = new LocalDeckCard { Id = golden, Premium = 1 };
            deck.Cards.Add(goldenCopy);
            // Mirror the two native tile-release listeners. Only the prompt is gated by our prefix.
            int prompts = 0;
            if (BeforePremiumPrompt()) prompts++;
            Check(deck.Cards.Remove(goldenCopy), "the separate DraftDisplay listener removes the Golden copy");
            ArenaDeckChanges(deck, CollectionDeck.ChangeSource.Arena); Tick();
            Check(prompts == 0 && deck.Cards.Count == 29 && saves == 0 && service.View().Phase == ArenaPhase.Editing,
                "editing tile release removes the card without a premium prompt and keeps the partial edit local");
            NativeUIProbe.Active = false;
            Check(BeforePremiumPrompt(), "retail remains free to show the premium prompt");
            NativeUIProbe.Active = true;
            SceneMgr.CurrentMode = SceneMgr.Mode.HUB;
            Check(BeforePremiumPrompt(), "a saved edit does not suppress prompts outside DRAFT");
            SceneMgr.CurrentMode = SceneMgr.Mode.DRAFT;
            deck.Cards.Add(goldenCopy);
            CheckRemoveEditingPremiums(profile, deck);
            DraftManager.EditedDeck = deck;
            Check(ConfirmDeckEdit(29, 30) && service.View().Phase == ArenaPhase.Editing,
                "an incomplete edit leaves retail's revert prompt available");
            byte[] before = File.ReadAllBytes(profile.FilePath);
            profile.CommitFailure = point => { if (point == "replace") throw new IOException("injected deck save failure"); };
            try {
                Check(!ConfirmDeckEdit(30, 30) && lastError == "injected deck save failure", "failed write blocks the native MIDRUN transition");
                Tick();
                Check(saves == 0 && service.View().Phase == ArenaPhase.Editing
                    && before.SequenceEqual(File.ReadAllBytes(profile.FilePath)) && deck.Cards.Last().Premium == 1,
                    "failed write leaves the edit and tray ready to retry");
            } finally { profile.CommitFailure = null; }
            Check(ConfirmDeckEdit(30, 30), "native editor can finish after the write succeeds");
            ArenaDeckChanges(deck, CollectionDeck.ChangeSource.Arena); Tick();
            Check(saves == 1 && service.View().Deck.SequenceEqual(deck.Cards.Select(card => card.Id))
                && service.View().DeckPremiums.Last() == 1 && !Options.PremiumsDisabled, "swap saved each exact copy once");
            // CollectionDeck sends all four replacement counts for each changed ID. Untouched rows are absent.
            var changes = new[] { golden, view.Deck[0] }.SelectMany(id => Enumerable.Range(0, 4)
                .Select(premium => new Network.CardUserData { DbId = GameUtils.TranslateCardIdToDbId(id),
                    Premium = (TAG_PREMIUM)premium, Count = view.Deck.Zip(view.DeckPremiums).Count(copy => copy.First == id && copy.Second == premium) })).ToList();
            Check(changes.Any(row => row.DbId == goldenDbId && row.Count == 0), "delta includes zero-count deletions");
            SaveRequest(DeckId, changes, 0, 0, Array.Empty<RuneType>(), true); Tick();
            Check(saves == 2 && service.View().Phase == ArenaPhase.Ready
                && service.View().Deck.OrderBy(id => id).SequenceEqual(view.Deck.OrderBy(id => id))
                && service.View().Reserve.Zip(service.View().ReservePremiums).Contains((golden, 1)),
                "delta deletes the Golden copy and preserves cards absent from the payload");
            CheckUndergroundBack(ArenaPhase.Ready);
            Check(BeforePremiumPrompt(), "the ready deck can still prompt to remove premiums");
            RatingRequest(); Tick();
        } finally {
            DraftManager.EditedDeck = null;
            Network.Receive = previous;
            LocalLadder.Profile = null;
            ArenaServiceRegistry.Current = null;
            NativeUIProbe.Active = false;
        }
    }

    private static void CheckUndergroundBack(ArenaPhase phase)
    {
        var display = DraftDisplay.Get();
        var landing = ArenaLandingPageManager.Current = new ArenaLandingPageManager(phone: true);
        Navigation.History.AddRange(new[] { ArenaBack(landing), ArenaBack(display) });
        NativeUIProbe.Navigated = null;
        var before = Read();
        Check(before.Phase == phase && !BackFromDraftWidget(display)
            && NativeUIProbe.Navigated == SceneMgr.Mode.HUB && Navigation.History.Count == 0
            && Read().Phase == phase && Read().RunId == before.RunId,
            "phone Back leaves " + phase + " in one tap and keeps the run for resuming");
        ArenaLandingPageManager.Current = null;
        NativeUIProbe.Navigated = null;
    }

    private static void CheckRedraftPremiumRefresh(LocalProfile profile)
    {
        string path = profile.FilePath + ".premium-redraft.xml";
        File.Copy(profile.FilePath, path);
        using var fork = new LocalProfile(path, new ProfileOptions { InfiniteGold = true });
        var service = new ArenaService(fork, () => true, ArenaMode.Underground);
        var previousService = ArenaServiceRegistry.Current;
        var previousReceive = Network.Receive;
        int delivered = 0;
        try {
            ArenaServiceRegistry.Current = service;
            var before = service.View();
            Check(BeforePremiumPrompt() && before.Phase == ArenaPhase.Redrafting
                && before.CurrentRedraftPremiums.SequenceEqual(new[] { 1 }), "redrafting allows the premium prompt with a Golden reserve card");
            Network.Receive = id => {
                Network.DraftChoicesAndContents contents = null;
                Check(id == ContentsId && !ContentsReply(ref contents) && delivering.Consumed && mutationPending
                    && Options.PremiumsDisabled, "single contents reply handles the pending premium mutation");
                Check(contents.DeckInfo.Cards.Sum(card => card.Count) == 30
                    && contents.RedraftDeckInfo.Cards.Sum(card => card.Count) == 1
                    && contents.DeckInfo.Cards.Concat(contents.RedraftDeckInfo.Cards).All(card => card.Premium == TAG_PREMIUM.NORMAL)
                    && contents.Choices.Select(choice => choice.CardDef.Name).SequenceEqual(before.Offers)
                    && contents.Choices.All(choice => choice.CardDef.Premium == TAG_PREMIUM.NORMAL),
                    "contents refreshes both decks and keeps the current choices at Normal");
                delivered++;
            };
            Check(!PremiumsRequest() && replies.Count == 1 && replies.Peek().Mutating && mutationPending,
                "redraft premium opt-out queues exactly one mutating reply");
            Time.frameCount++; Update();
            Check(delivered == 1 && replies.Count == 0 && !mutationPending && service.View().PremiumsDisabled,
                "delivery clears the mutation and persists the opt-out");
            for (int slot = 2; slot <= ArenaRun.ExtraPicks; slot++) service.Redraft(slot, 0);
            var edit = service.View();
            var staleDeck = edit.Deck.Skip(1).Select(id => new LocalDeckCard { Id = id }).Append(
                new LocalDeckCard { Id = before.CurrentRedraft.Single(), Premium = 1 }).ToList();
            Network.Receive = id => {
                SaveArenaDeckResponse save = null;
                Check(id == SaveId && !SaveReply(ref save) && save.Decks.Cards.All(card => card.Def.Premium == 0),
                    "edit reply normalizes stale Golden tray copies");
            };
            Check(edit.Phase == ArenaPhase.Editing && SaveEdit(edit, staleDeck)
                && service.View().Phase == ArenaPhase.Ready && service.View().DeckPremiums.All(premium => premium == 0),
                "Underground redraft can finish after premium opt-out with a stale tray");
            Time.frameCount++; Update();
        } finally {
            Options.PremiumsDisabled = false;
            Network.Receive = previousReceive;
            ArenaServiceRegistry.Current = previousService;
        }
    }

    private static void CheckRemoveEditingPremiums(LocalProfile profile, CollectionDeck liveDeck)
    {
        string path = profile.FilePath + ".premium-edit.xml";
        File.Copy(profile.FilePath, path);
        using var fork = new LocalProfile(path, new ProfileOptions { InfiniteGold = true });
        var service = new ArenaService(fork, () => true, ArenaMode.Underground);
        var previousService = ArenaServiceRegistry.Current;
        var previousReceive = Network.Receive;
        var previousDisplay = DraftDisplay.Current;
        var deck = new CollectionDeck();
        foreach (var group in liveDeck.Cards.GroupBy(card => card.Id))
        {
            var slot = new CollectionDeckSlot { Id = group.Key };
            foreach (var premium in group.GroupBy(card => card.Premium))
                slot.SetSlotCount(premium.Count(), (TAG_PREMIUM)premium.Key);
            deck.Slots.Add(slot);
        }
        var manager = new DraftManager { RedraftDeck = new CollectionDeck(), BaseDraftDeck = new CollectionDeck() };
        var baseRedraft = new CollectionDeck();
        foreach (var copy in new[] { manager.RedraftDeck, manager.BaseDraftDeck, baseRedraft })
        {
            var slot = new CollectionDeckSlot();
            slot.SetSlotCount(1, TAG_PREMIUM.GOLDEN);
            copy.Slots.Add(slot);
        }
        var discard = new CardDataModel { Premium = TAG_PREMIUM.GOLDEN };
        var tray = new DraftPhoneDeckTray();
        var before = service.View();
        int replies = 0;
        try {
            ArenaServiceRegistry.Current = service;
            DraftManager.EditedDeck = deck;
            DraftDisplay.Current = new DraftDisplay { m_redraftCardSlotWidgets = { new Widget { Card = discard }, new Widget() },
                m_draftDeckTrays = { tray } };
            Network.Receive = id => {
                Check(id == 355 && !RemoveEditingPremiums(manager, ref baseRedraft) && delivering.Consumed,
                    "editing consumes only the premium reply");
                replies++;
            };
            PremiumsRequest(); Time.frameCount++; Update();
            var after = service.View();
            Check(replies == 1 && after.Phase == ArenaPhase.Editing && after.PremiumsDisabled && Options.PremiumsDisabled
                && after.Deck.SequenceEqual(before.Deck) && after.CurrentRedraft.SequenceEqual(before.CurrentRedraft),
                "premium change keeps saved redraft and editing phase");
            Check(tray.UpdatedDeck == deck && discard.Premium == TAG_PREMIUM.NORMAL
                && deck.Slots.ToDictionary(slot => slot.Id, slot => slot.SlotCount(TAG_PREMIUM.NORMAL))
                    .OrderBy(row => row.Key).SequenceEqual(liveDeck.Cards.GroupBy(card => card.Id)
                        .ToDictionary(group => group.Key, group => group.Count()).OrderBy(row => row.Key))
                && new[] { manager.RedraftDeck, manager.BaseDraftDeck, baseRedraft }
                    .All(copy => copy.Slots[0].SlotCount(TAG_PREMIUM.NORMAL) == 1 && copy.Slots[0].Count == 1),
                "current swaps, discard widget and revert copies keep their cards at Normal");
        } finally {
            Options.PremiumsDisabled = false;
            DraftManager.EditedDeck = null;
            DraftDisplay.Current = previousDisplay;
            Network.Receive = previousReceive;
            ArenaServiceRegistry.Current = previousService;
        }
    }

    internal static void CheckUnlockedToggle(LocalProfile profile, ArenaService service)
    {
        LocalLadder.Profile = profile;
        ArenaServiceRegistry.Current = service;
        NativeUIProbe.Active = true;
        try {
            bool unlocked = false;
            Check(!ToggleStartingState(new ArenaModeToggleButton(), ref unlocked) && unlocked && Widget.LastEvent == "START_DEFAULT",
                "native toggle starts unlocked on a fresh profile");
        } finally {
            NativeUIProbe.Active = false;
            ArenaServiceRegistry.Current = null;
            LocalLadder.Profile = null;
        }
    }

    private static void CheckRatings(LocalProfile profile, ArenaMode slot, ArenaMode mode, int? expected)
    {
        var previousService = ArenaServiceRegistry.Current;
        var previousProfile = LocalLadder.Profile;
        var previousReceive = Network.Receive;
        try {
            ArenaServiceRegistry.Current = new ArenaService(profile, () => true, slot);
            LocalLadder.Profile = profile;
            Check(Read().Mode == mode, "rating test opens " + mode);
            var landing = new ArenaLandingPageManager();
            string display = expected?.ToString() ?? "";
            Check(!LandingRatings(landing) && landing.m_arenaLandingPageDataModel.rating == display
                && landing.m_arenaNormalLandingPageDataModel.rating == display, mode + " landing rating");
            ArenaRatingInfoResponse response = null;
            Network.Receive = id => Check(id == RatingId && !RatingReply(ref response), mode + " rating reply");
            RatingRequest(); Time.frameCount++; Update();
            Check(response?.PlayerInfo.Rating == (expected ?? 0), mode + " packet rating");
        } finally {
            Network.Receive = previousReceive;
            LocalLadder.Profile = previousProfile;
            ArenaServiceRegistry.Current = previousService;
        }
    }

    private static void CheckModePicker(LocalProfile profile)
    {
        var originalService = ArenaServiceRegistry.Current;
        int reloads = SceneMgr.Reloads;
        var display = DraftDisplay.Get();
        var landing = ArenaLandingPageManager.Current = new ArenaLandingPageManager();
        try {
            landing.Desktop.Clickable.Press();
            landing.Desktop.Clickable.Release();
            Check(NativeArenaMenu.OpenedProfile == profile, "release opens the real profile's mode picker");
            SelectMode(profile, ArenaMode.Regular);
            Check(NativeArenaMenu.OpenedProfile == null && SceneMgr.Reloads == reloads
                && ReferenceEquals(ArenaServiceRegistry.Current, originalService), "same mode closes picker without reloading");

            ContentsRequest(false);
            foreach (var mode in new[] { ArenaMode.Classic, ArenaMode.Underground, ArenaMode.Regular }) {
                Navigation.History.AddRange(new[] { ArenaBack(landing), ArenaBack(display), ArenaBack(display) });
                SelectMode(profile, mode);
                Check(Read().Mode == mode && SceneMgr.Reloads == ++reloads && replies.Count == 0 && Navigation.History.Count == 0,
                    "switching to " + mode + " replaces service and reloads DRAFT with no old replies or Back handlers");
                landing = ArenaLandingPageManager.Current = new ArenaLandingPageManager();
            }

            SceneMgr.CurrentMode = SceneMgr.Mode.HUB;
            SelectMode(profile, ArenaMode.Regular);
            Check(SceneMgr.Reloads == reloads && NativeUIProbe.Navigated == SceneMgr.Mode.DRAFT,
                "Home picker still navigates to DRAFT for the same selected mode");
        } finally {
            reloadingDraft = false;
            ArenaLandingPageManager.Current = null;
            SceneMgr.CurrentMode = SceneMgr.Mode.DRAFT;
            ArenaServiceRegistry.Current = originalService;
        }
    }

    private static void CheckLandingHeadlines(ArenaView legacy, ArenaView regular)
    {
        foreach (bool phone in new[] { false, true })
        {
            var landing = new ArenaLandingPageManager(phone);
            var title = new Transform("Title", landing.transform).AddText(" The Arena ");
            var welcome = new Transform("Welcome", landing.transform).AddText(" Welcome to The Arena! ");
            var undergroundTitle = new Transform("UndergroundTitle", landing.transform).AddText("The Underground");
            var undergroundWelcome = new Transform("UndergroundWelcome", landing.transform).AddText("Welcome to The Underground!");
            var playNoRun = new Transform("PlayNoRun", landing.transform).AddText("Legacy Arena");
            var playActive = new Transform("PlayActive", landing.transform).AddText("Regular Arena");
            var toggle = new Transform("SwitchModes", (phone ? landing.Phone : landing.Desktop).transform).AddText("The Arena");

            void Rewrite(ArenaView view) => RewriteLandingHeadlines(landing, playNoRun.gameObject, playActive.gameObject, view);
            Rewrite(new ArenaView { Mode = ArenaMode.Underground });
            Check(title.Text == " The Arena " && welcome.Text == " Welcome to The Arena! ", "Underground skips headline rewrites");
            foreach (var view in new[] { new ArenaView { Mode = ArenaMode.Classic }, legacy, regular })
            {
                Rewrite(view);
                Check(title.Text == view.Mode + " Arena" && welcome.Text == "Welcome to " + view.Mode + " Arena!",
                    view.Mode + " updates the existing landing headlines on " + (phone ? "Phone" : "Desktop"));
            }
            Check(undergroundTitle.Text == "The Underground" && undergroundWelcome.Text == "Welcome to The Underground!",
                "normal Arena leaves Underground headlines alone");
            Check(playNoRun.Text == "Legacy Arena" && playActive.Text == "Regular Arena" && toggle.Text == "The Arena",
                "play and switch mode labels are excluded");
        }
    }

    private static void CheckCrowdsFavor(LocalProfile profile)
    {
        var previous = ArenaServiceRegistry.Current;
        var landing = new ArenaLandingPageManager(phone: true);
        var screenHolder = new Transform("CrowdsFavorScreenRoot", landing.transform);
        var play = new Transform("PlayButton", screenHolder);
        var screen = new List<Component> { new Component(landing.transform), play };
        var rewards = new Transform("Rewards", screenHolder);
        var topRewards = new Transform("TopRewards", rewards).AddText("Top Rewards");
        var chestGroup = new Transform("ChestGroup", rewards);
        var chest = new Transform("rewardsChest", chestGroup);
        chest.gameObject.SetActive(false);
        var rating = new Transform("Rating", screenHolder).AddText("Your Rating");
        var banner = new Transform("SpecialRewardBanner", chestGroup);
        var burst = new Transform("LightBurst", banner);
        new Transform("Label", banner).AddText("Crowd's Favor");
        var named = new Transform("Crowd_Favor_Glow", rewards);
        var shared = screenHolder.AddText("Crowd’s Favor");
        var sharedRibbon = new Transform("CrowdsFavorRibbon", rewards);
        var sharedArt = sharedRibbon.AddRenderer();
        var sharedTextNode = new Transform("Labels", sharedRibbon);
        var sharedRibbonLabel = sharedTextNode.AddText("CROWD_FAVOR");
        var otherLabel = sharedTextNode.AddText("Rewards Info");
        try {
            HideCrowdsFavor(landing, screen);
            Check(banner.gameObject.activeSelf && named.gameObject.activeSelf, "Regular leaves the banner alone");
            ArenaServiceRegistry.Current = new ArenaService(profile, () => true, ArenaMode.Underground);
            NativeUIProbe.Active = false;
            HideCrowdsFavor(landing, screen);
            Check(banner.gameObject.activeSelf, "retail keeps Crowd's Favor");
            NativeUIProbe.Active = true;
            HideCrowdsFavor(null, screen);
            HideCrowdsFavor(landing, screen);
            Check(!banner.gameObject.activeSelf && !burst.gameObject.activeInHierarchy && !named.gameObject.activeSelf,
                "offline Underground hides the text-matched ribbon and burst plus name-matched art");
            chest.gameObject.SetActive(true);
            Check(topRewards.gameObject.activeInHierarchy && chest.gameObject.activeInHierarchy && rating.gameObject.activeInHierarchy,
                "Crowd's Favor suppression preserves neighboring rewards and rating");
            Check(screenHolder.gameObject.activeInHierarchy && play.gameObject.activeInHierarchy && shared.Text == "",
                "shared Crowd's Favor label is blanked while the screen-holding ancestor stays active");
            Check(!sharedArt.enabled && sharedRibbonLabel.Text == "" && otherLabel.gameObject.activeInHierarchy && otherLabel.Text == "Rewards Info",
                "shared ribbon loses its own renderer and label while preserving the other label");
        } finally {
            NativeUIProbe.Active = true;
            ArenaServiceRegistry.Current = previous;
        }
    }

    internal static void RunRealServiceTests(string root)
    {
        log = new ManualLogSource();
        string path = Path.Combine(root, "arena-transport.xml");
        using var profile = new LocalProfile(path);
        profile.CommitChange(next => { next.GoldBalance = 1000; return true; });
        bool opponentsAvailable = false;
        var service = new ArenaService(profile, () => opponentsAvailable);
        ArenaServiceRegistry.Current = service;
        LocalLadder.Profile = profile;
        NativeUIProbe.Active = true; disabled = false;
        CheckModePicker(profile);
        CheckCrowdsFavor(profile);
        CheckRatings(profile, ArenaMode.Regular, ArenaMode.Regular, (int)Math.Round(profile.RegularArenaRating));
        CheckRatings(profile, ArenaMode.Classic, ArenaMode.Classic, null);
        string legacyPath = Path.Combine(root, "arena-transport-legacy.xml");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "profile-fixtures", "v15-arena-566bc92.xml"), legacyPath);
        using (var legacy = new LocalProfile(legacyPath)) {
            CheckRatings(legacy, ArenaMode.Regular, ArenaMode.Legacy, null);
            var legacyService = new ArenaService(legacy, () => true);
            ArenaServiceRegistry.Current = legacyService;
            int reloads = SceneMgr.Reloads;
            SelectMode(legacy, ArenaMode.Regular);
            Check(ReferenceEquals(ArenaServiceRegistry.Current, legacyService) && SceneMgr.Reloads == reloads,
                "Regular is the same picker row as an active Legacy run");
            ArenaView legacyHeadlines = legacyService.View();
            ArenaView retired = legacyService.Retire();
            ArenaView regularHeadlines = legacyService.AcknowledgeReward(retired.RunId);
            Check(legacyHeadlines.Mode == ArenaMode.Legacy && regularHeadlines.Mode == ArenaMode.Regular,
                "claiming the retired Legacy run returns to Regular");
            CheckLandingHeadlines(legacyHeadlines, regularHeadlines);
            ArenaServiceRegistry.Current = service;
        }
        var received = new List<(int Id, object Payload)>();
        Network.Receive = id => {
            object value = null;
            switch (id)
            {
                case 246: Network.BeginDraft begin = null; Check(!BeginReply(ref begin), "begin accessor"); value = begin; break;
                case 248: Network.DraftChoicesAndContents contents = null; Check(!ContentsReply(ref contents), "contents accessor"); value = contents; break;
                case 249: Network.DraftChosen chosen = null; Check(!ChoiceReply(ref chosen), "chosen accessor"); value = chosen; break;
                case 247: Network.DraftRetired retired = null; Check(!RetireReply(ref retired), "retire accessor"); value = retired; break;
                case 288: long deck = 0; Check(!AckReply(ref deck), "ack accessor"); value = deck; break;
                case 251: DraftError error = null; Check(!ErrorReply(ref error), "error accessor"); value = error; break;
                case 355: Network.DraftChoicesAndContents premiums = null; Check(!PremiumsReply(ref premiums), "premiums accessor"); value = premiums; break;
                case 716: SaveArenaDeckResponse save = null; Check(!SaveReply(ref save), "save accessor"); value = save; break;
                default: throw new Exception("unexpected reply " + id);
            }
            received.Add((id, value));
        };
        void Tick() { Time.frameCount++; Update(); }
        bool RendersAs(NetCache.CardDefinition card, TAG_PREMIUM expected)
        {
            var premium = expected == TAG_PREMIUM.NORMAL ? TAG_PREMIUM.GOLDEN : TAG_PREMIUM.NORMAL;
            return card.Premium == expected && !DraftPremium(card.Name, ref premium) && premium == expected;
        }
        // Season reward levels come from the real rules table at the save's pace (what the native rewards list shows).
        var table = service.View().RewardTable;
        var levels = BuildSession(service.View()).CurrentSeason.NormalRewards;
        Check(service.View().Mode == ArenaMode.Regular && table.Count == 6 && levels.Count == 6
            && levels[5].Losses == 1 && levels[4].Losses == 2
            && levels[5].Rewards.SelectMany(slot => slot.SpecificBoosterRewards).Single().MinBoosterCount == 3
            && levels[5].Rewards.SelectMany(slot => slot.CurrencyRewards).Single(c => c.CurrencyType == ArenaRewardCurrencyType.GOLD).MinAmount == table[5].Gold
            && table[5].Gold > 0 && table[0].Gold == 0 && table[0].PackTypes.Count == 1, "real season reward levels follow the rules table");
        void Refused(Action send, string message)
        {
            int errors = errorSeq, count = received.Count; var before = service.View();
            send(); Tick();
            Check(errorSeq == errors + 1 && lastError != null, message + ": counted as an error");
            Check(received.Skip(count).All(row => row.Id == 251 || row.Id == 248), message + ": only error/contents replies");
            var after = service.View();
            Check(after.Phase == before.Phase && after.Slot == before.Slot && after.Deck.Count == before.Deck.Count && after.GoldBalance == before.GoldBalance, message + ": state unchanged");
        }

        Refused(() => RetireRequest(0, 0, 0, false), "retire without a run");
        var original = File.ReadAllBytes(path);
        Refused(() => BeginRequest(false), "entry with no Arena opponents");
        Check(lastError == "Arena opponents are unavailable." && profile.Gold == 1000
            && File.ReadAllBytes(path).SequenceEqual(original), "unavailable opponents leave the save and wallet unchanged");
        opponentsAvailable = true;
        BeginRequest(false); Tick();
        var begin = (Network.BeginDraft)received.Last(row => row.Id == 246).Payload;
        var view = service.View();
        Check(view.Phase == ArenaPhase.ChoosingHero && view.Slot == 0 && profile.Gold == 850 && begin.DeckID == DeckId && DeckId != 0
            && begin.MaxSlot == 27 && view.MaxSlot == 27 && begin.Heroes.Select(card => card.Name).SequenceEqual(view.HeroOffers)
            && begin.Heroes.All(card => RendersAs(card, TAG_PREMIUM.NORMAL)), "begin pays once and renders unowned base heroes at Normal premium");
        int begins = received.Count(row => row.Id == 246);
        Refused(() => BeginRequest(false), "begin during a run");
        Check(profile.Gold == 850 && received.Count(row => row.Id == 246) == begins, "refused begin charges nothing");
        Refused(() => ChoiceRequest(DeckId, 5, 1, 1, false, false, new List<int>()), "stale hero slot");
        Refused(() => ChoiceRequest(DeckId, 0, 4, 1, false, false, new List<int>()), "hero index out of range");

        string hero = view.HeroOffers[1];
        ChoiceRequest(DeckId, NativeSlot(view), 2, 1, false, false, new List<int>());
        ChoiceRequest(DeckId, NativeSlot(view), 2, 1, false, false, new List<int>()); // double click while pending
        Tick();
        view = service.View();
        Check(view.Phase == ArenaPhase.Drafting && view.HeroCardId == hero && view.Slot == 1 && view.Offers.Count == 3, "hero choice maps to the service slot numbering");
        var afterHero = (Network.DraftChosen)received.Last(row => row.Id == 249).Payload;
        ContentsRequest(false); Tick();
        var firstContents = (Network.DraftChoicesAndContents)received.Last().Payload;
        Check(firstContents.Slot == 1 && firstContents.MaxSlot == 27 && view.OfferPackages.Count == 3, "current first pick and limits");
        for (int i = 0; i < view.Offers.Count; i++)
        {
            var choice = firstContents.Choices[i];
            Check(choice.CardDef.Name == view.Offers[i] && choice.PackageCardDefs.Count == 3
                && choice.PackageCardDefs.Select(card => card.Name).SequenceEqual(view.OfferPackages[i])
                && afterHero.NextChoices[i].PackageCardDefs.Select(card => card.Name).SequenceEqual(view.OfferPackages[i])
                && new[] { choice, afterHero.NextChoices[i] }.All(offer => RendersAs(offer.CardDef, TAG_PREMIUM.NORMAL)
                    && offer.PackageCardDefs.All(card => RendersAs(card, TAG_PREMIUM.NORMAL))),
                "new and resumed first-pick replies carry the ordered package at Normal premium");
        }
        var drafted = new List<string>();
        for (int i = 0; i < 27; i++)
        {
            view = service.View();
            Check(view.Phase == ArenaPhase.Drafting && view.Slot == i + 1 && NativeSlot(view) == i + 1, "slot " + (i + 1) + " numbering");
            string chosen = view.Offers[i % 3];
            var package = i == 0 ? view.OfferPackages[i % 3] : new List<string>();
            drafted.Add(chosen);
            drafted.AddRange(package);
            ChoiceRequest(DeckId, NativeSlot(view), i % 3 + 1, 1, false, false, new List<int>()); Tick();
            var reply = (Network.DraftChosen)received.Last(row => row.Id == 249).Payload;
            Check(reply.ChosenCard.CardDef.Name == chosen && reply.NextChoices.Count == (i == 26 ? 0 : 3)
                && reply.ChosenCard.PackageCardDefs.Select(card => card.Name).SequenceEqual(package)
                && reply.NextChoices.All(choice => choice.PackageCardDefs.Count == 0), "pick " + (i + 1) + " reply");
            if (i == 0)
            {
                ContentsRequest(false); Tick();
                var resumed = (Network.DraftChoicesAndContents)received.Last().Payload;
                Check(resumed.Slot == 2 && resumed.MaxSlot == 27 && resumed.DeckInfo.Cards.Sum(card => card.Count) == 4
                    && resumed.Choices.Count == 3 && resumed.Choices.All(choice => RendersAs(choice.CardDef, TAG_PREMIUM.NORMAL)),
                    "resumed draft counts the four-card package as one pick and renders ordinary offers at Normal premium");
            }
        }
        view = service.View();
        Check(view.Phase == ArenaPhase.Ready && view.Slot == 27 && view.Deck.SequenceEqual(drafted), "ready after 27 card picks");
        Refused(() => ChoiceRequest(DeckId, NativeSlot(view), 1, 1, false, false, new List<int>()), "pick after the deck is complete");
        opponentsAvailable = false;
        ContentsRequest(false); Tick();
        var ready = (Network.DraftChoicesAndContents)received.Last().Payload;
        Check(ready.Slot == 28 && ready.MaxSlot == 27 && ready.MaxWins == view.MaxWins && ready.MaxLosses == view.MaxLosses
            && ready.DeckInfo.Cards.Sum(card => card.Count) == 30 && ready.Hero.Name == hero && ready.HeroPower.Name == "POWER_" + hero
            && ready.Hero.Premium == TAG_PREMIUM.NORMAL && ready.HeroPower.Premium == TAG_PREMIUM.NORMAL,
            "ready contents use the base hero and power at Normal premium without favorites or golden ownership");

        int gold = profile.Gold;
        int completedSlot = ready.Slot;
        Refused(() => RetireRequest(DeckId + 1, completedSlot, 1, false), "retire for another run");
        RetireRequest(DeckId, completedSlot, 1, false); Tick();
        var chest = ((Network.DraftRetired)received.Last(row => row.Id == 247).Payload).Chest;
        view = service.View();
        Check(view.Phase == ArenaPhase.RewardPending && view.Reward != null && profile.Gold == gold + view.Reward.Gold
            && chest.Rewards.OfType<GoldRewardData>().Sum(row => row.Amount) == view.Reward.Gold, "retire pays once and the chest shows the paid reward");
        gold = profile.Gold; long dust = profile.DustBalance;
        RetireRequest(DeckId, completedSlot, 1, false); Tick();
        Check(profile.Gold == gold && profile.DustBalance == dust, "repeated retire cannot pay twice");
        Refused(() => BeginRequest(false), "begin while the reward is unclaimed");
        AckRequest(DeckId, completedSlot, false); Tick();
        Check(service.View().Phase == ArenaPhase.None && profile.Gold == gold && received.Last().Id == 288, "ack closes the run without paying again");
        Refused(() => AckRequest(DeckId, completedSlot, false), "ack with no run");
        Check(DeckId == 0 && profile.Gold == gold, "no run, no deck id");
        opponentsAvailable = true;
        BeginRequest(false); Tick();
        Check(service.View().Phase == ArenaPhase.ChoosingHero && profile.Gold == gold - service.View().EntryCost, "a new run can begin after the claim");

        var skinView = service.View();
        string baseHero = skinView.HeroOffers[0];
        var heroClass = (TAG_CLASS)LocalDecks.HeroClass(baseHero);
        var skinProduct = LocalShop.Default.Products.First(p => p.HeroSkin != null && p.Class == baseHero && p.HeroSkin != baseHero);
        string favoriteSkin = skinProduct.HeroSkin;
        int skinPrice = profile.PurchasePrice(skinProduct.Id);
        profile.CommitChange(next => {
            next.GoldBalance += skinPrice;
            next.PremiumCollection.Add(new LocalCardCount { Id = baseHero, Premium = 1, Count = 1, Acquired = 1 });
            return true;
        });
        Network.DraftChoicesAndContents RequestContents()
        {
            ContentsRequest(false); Tick();
            return (Network.DraftChoicesAndContents)received.Last().Payload;
        }
        void CheckPortrait(string portrait, TAG_PREMIUM expected, string scenario)
        {
            var contents = RequestContents();
            var premium = TAG_PREMIUM.NORMAL;
            Check(contents.Hero.Name == portrait && contents.HeroPower.Name == "POWER_" + portrait
                && contents.Hero.Premium == expected && contents.HeroPower.Premium == expected
                && !DraftHeroPremium(heroClass, ref premium) && premium == expected,
                scenario + ": contents and class lookup agree on the portrait and power premium");
            Check(contents.Choices.All(choice => RendersAs(choice.CardDef, TAG_PREMIUM.NORMAL)
                && choice.PackageCardDefs.All(card => RendersAs(card, TAG_PREMIUM.NORMAL))),
                scenario + ": drafted cards stay Normal");
        }

        try
        {
            var goldenOffer = RequestContents();
            Check(goldenOffer.Choices[0].CardDef.Name == baseHero && RendersAs(goldenOffer.Choices[0].CardDef, TAG_PREMIUM.GOLDEN)
                && goldenOffer.Choices.Skip(1).All(c => RendersAs(c.CardDef, TAG_PREMIUM.NORMAL))
                && goldenOffer.Hero.Premium == TAG_PREMIUM.NORMAL && goldenOffer.HeroPower.Premium == TAG_PREMIUM.NORMAL,
                "resumed hero offers render the owned base hero Golden and unowned heroes Normal");

            profile.Purchase(skinProduct.Id, 1, skinPrice, "arena-skin-test");
            profile.SetFavoriteHeroSkin(baseHero, favoriteSkin);
            var offerContents = RequestContents();
            var basePremium = TAG_PREMIUM.GOLDEN;
            Check(offerContents.Choices[0].CardDef.Name == favoriteSkin && RendersAs(offerContents.Choices[0].CardDef, TAG_PREMIUM.NORMAL)
                && !DraftPremium(baseHero, ref basePremium) && basePremium == TAG_PREMIUM.NORMAL
                && offerContents.Choices.Skip(1).Select(c => c.CardDef.Name).SequenceEqual(skinView.HeroOffers.Skip(1))
                && offerContents.Choices.Skip(1).All(c => RendersAs(c.CardDef, TAG_PREMIUM.NORMAL)),
                "favorite skin takes precedence over golden base hero for its class only");
            ChoiceRequest(DeckId, 0, 1, 1, false, false, new List<int>()); Tick();
            var pickReply = (Network.DraftChosen)received.Last().Payload;
            Check(pickReply.ChosenCard.CardDef.Name == favoriteSkin && pickReply.ChosenCard.CardDef.Premium == TAG_PREMIUM.NORMAL
                && profile.ArenaRun.Hero == baseHero, "new draft choice presents the favorite skin and stores the base hero");
            CheckPortrait(favoriteSkin, TAG_PREMIUM.NORMAL, "new draft");

            string resumePath = Path.Combine(root, "arena-transport-resumed.xml");
            File.Copy(path, resumePath);
            using var resumed = new LocalProfile(resumePath);
            LocalLadder.Profile = resumed;
            ArenaServiceRegistry.Current = new ArenaService(resumed, () => true);
            Check(resumed.ArenaRun.RunId == skinView.RunId && resumed.ArenaRun.Hero == baseHero, "XML reload resumes the same draft and class");
            CheckPortrait(favoriteSkin, TAG_PREMIUM.NORMAL, "resumed draft");

            DefLoader.MissingDefinition = favoriteSkin;
            CheckPortrait(baseHero, TAG_PREMIUM.GOLDEN, "missing favorite portrait definition");
            DefLoader.MissingDefinition = null;
            GameUtils.HeroPowerForHero = portrait => portrait == favoriteSkin ? null : "POWER_" + portrait;
            CheckPortrait(baseHero, TAG_PREMIUM.GOLDEN, "missing favorite power definition");
            GameUtils.HeroPowerForHero = null;

            resumed.SetFavoriteHeroSkin(baseHero, baseHero);
            CheckPortrait(baseHero, TAG_PREMIUM.GOLDEN, "resumed draft with base portrait selected");

            LocalLadder.Profile = profile;
            ArenaServiceRegistry.Current = service;

            void Grant(string id, int premium, int count) => profile.CommitChange(next => {
                var row = next.PremiumCollection.SingleOrDefault(entry => entry.Id == id && entry.Premium == premium);
                if (row == null) { row = new LocalCardCount { Id = id, Premium = premium }; next.PremiumCollection.Add(row); }
                row.Count = checked(row.Count + count); row.Acquired = Math.Min(2, row.Count); return true;
            });
            var packageView = service.View();
            var packageIds = new[] { packageView.Offers[0] }.Concat(packageView.OfferPackages[0]).ToArray();
            int[] packagePremiums = { 2, 1, 3, 2 }; // Diamond leader, Golden, Signature and Diamond companions.
            for (int i = 0; i < packageIds.Length; i++) Grant(packageIds[i], packagePremiums[i], 1);
            Grant(packageIds[0], 1, 1); // Diamond takes priority over an owned Golden leader.
            Grant(packageIds[2], 1, 1); // Signature takes priority over an owned Golden companion.
            bool MatchesPackage(Network.CardChoice choice, int[] premiums, bool checkLookup)
            {
                var cards = new[] { choice.CardDef }.Concat(choice.PackageCardDefs).ToArray();
                return cards.Select(card => card.Name).SequenceEqual(packageIds)
                    && cards.Select(card => (int)card.Premium).SequenceEqual(premiums)
                    && (!checkLookup || cards.Zip(premiums, (card, premium) => RendersAs(card, (TAG_PREMIUM)premium)).All(ok => ok));
            }
            packageView = service.View();
            Check(new[] { packageView.OfferPremiums[0] }.Concat(packageView.OfferPackagePremiums[0]).SequenceEqual(packagePremiums)
                && MatchesPackage(RequestContents().Choices[0], packagePremiums, true), "package offers show each owned premium");

            // Fork at Pick 1 to exercise disabled package offers and picks as well as removal from an already drafted deck.
            string disabledPath = Path.Combine(root, "arena-transport-disabled-package.xml");
            File.Copy(path, disabledPath);
            using (var disabledProfile = new LocalProfile(disabledPath))
            {
                var disabledService = new ArenaService(disabledProfile, () => true);
                ArenaServiceRegistry.Current = disabledService;
                LocalLadder.Profile = disabledProfile;
                PremiumsRequest(); Tick();
                var plainPackage = (Network.DraftChoicesAndContents)received.Last(row => row.Id == 355).Payload;
                Check(MatchesPackage(plainPackage.Choices[0], new int[4], true), "disable response shows the pending package at Normal");
                ChoiceRequest(DeckId, 1, 1, 1, false, false, new List<int>()); Tick();
                var plainPick = (Network.DraftChosen)received.Last(row => row.Id == 249).Payload;
                Check(MatchesPackage(plainPick.ChosenCard, new int[4], true)
                    && disabledService.View().DeckPremiums.SequenceEqual(new int[4]), "disabled package drafts four Normal copies");
            }
            LocalLadder.Profile = profile;
            ArenaServiceRegistry.Current = service;

            ChoiceRequest(DeckId, 1, 1, 1, false, false, new List<int>()); Tick();
            var pickedPackage = (Network.DraftChosen)received.Last(row => row.Id == 249).Payload;
            var packageRows = RequestContents().DeckInfo.Cards;
            var packagedRun = profile.ArenaRun;
            Check(MatchesPackage(pickedPackage.ChosenCard, packagePremiums, false)
                && packagedRun.Picks[0].PackageCards.SequenceEqual(packageIds.Skip(1))
                && packagedRun.Deck.SequenceEqual(packageIds) && packagedRun.DeckPremiums.SequenceEqual(packagePremiums)
                && packageRows.Select(card => (card.DbId, (int)card.Premium, card.Count)).SequenceEqual(
                    packageIds.Zip(packagePremiums, (id, premium) => (GameUtils.TranslateCardIdToDbId(id), premium, 1))),
                "chosen package, saved deck and deck tray agree on all four premiums");

            // Retest the single-card budget after the package, including a companion whose budget was spent by Pick 1.
            string Known(Func<SabberStoneCore.Model.Card, bool> where) => LocalCardCatalog.ActivePoolIds()
                .Select(id => { try { return SabberStoneCore.Model.Cards.FromId(id); } catch (KeyNotFoundException) { return null; } })
                .First(card => card != null && card.Class == SabberStoneCore.Enums.CardClass.NEUTRAL
                    && card.Rarity == SabberStoneCore.Enums.Rarity.COMMON && LocalClassRewards.IsAvailable(card.Id) && !packageIds.Contains(card.Id) && where(card)).Id;
            var used = new HashSet<string>(StringComparer.Ordinal);
            string Fresh() { string id = Known(card => !used.Contains(card.Id)); used.Add(id); return id; }
            string goldOne = Fresh(), goldFull = Fresh(), plain = Fresh();
            Grant(goldOne, 1, 1);          // one golden copy: only the first drafted copy is golden
            Grant(goldFull, 1, 2);         // golden playset: every drafted copy is golden
            void ForceOffer(string id) => profile.CommitChange(next =>
                { next.ArenaRun.PendingOffers = new List<string> { id, plain, goldFull }; return true; });
            ForceOffer(goldOne);
            ContentsRequest(false); Tick();
            var offered = (Network.DraftChoicesAndContents)received.Last(row => row.Id == 248).Payload;
            Check(offered.Choices.Select(choice => (int)choice.CardDef.Premium).SequenceEqual(new[] { 1, 0, 1 }),
                "offers carry the premium the next copy would be drafted as");
            TAG_PREMIUM asked = TAG_PREMIUM.NORMAL;
            DraftPremium(goldOne, ref asked);
            Check(asked == TAG_PREMIUM.GOLDEN, "GetDraftPremium reads the run's offer premiums");
            DraftPremium("NOT_AN_OFFER", ref asked);
            Check(asked == TAG_PREMIUM.NORMAL, "GetDraftPremium of a card not offered stays Normal");
            // Draft the same golden card twice: the deck tray and the autosave must hold one golden and one normal row.
            ForceOffer(goldOne);
            ChoiceRequest(DeckId, NativeSlot(service.View()), 1, 1, false, false, new List<int>()); Tick();
            var picked = (Network.DraftChosen)received.Last(row => row.Id == 249).Payload;
            Check(picked.ChosenCard.CardDef.Name == goldOne && picked.ChosenCard.CardDef.Premium == TAG_PREMIUM.GOLDEN,
                "the chosen card keeps the premium its offer showed");
            ForceOffer(goldOne);
            ChoiceRequest(DeckId, NativeSlot(service.View()), 1, 1, false, false, new List<int>()); Tick();
            var again = (Network.DraftChosen)received.Last(row => row.Id == 249).Payload;
            Check(again.ChosenCard.CardDef.Name == goldOne && again.ChosenCard.CardDef.Premium == TAG_PREMIUM.NORMAL,
                "the second copy of the same card drafts Normal when only one golden copy is owned");
            ContentsRequest(false); Tick();
            var deckShown = (Network.DraftChoicesAndContents)received.Last(row => row.Id == 248).Payload;
            Check(deckShown.DeckInfo.Cards.Sum(card => card.Count) == 6 && deckShown.DeckInfo.Cards.Skip(4)
                .Select(card => (card.DbId, card.Premium, card.Count)).SequenceEqual(new[] {
                    (GameUtils.TranslateCardIdToDbId(goldOne), TAG_PREMIUM.GOLDEN, 1),
                    (GameUtils.TranslateCardIdToDbId(goldOne), TAG_PREMIUM.NORMAL, 1) }),
                "deck contents group by card and premium");
            SaveRequest(DeckId, null, 0, 0, null, false); Tick();
            var autosaved = (SaveArenaDeckResponse)received.Last(row => row.Id == 716).Payload;
            Check(autosaved.Decks.Cards.Sum(card => card.Qty) == 6 && autosaved.Decks.Cards.Skip(4)
                .Select(card => (card.Def.Premium, card.Qty)).SequenceEqual(new[] { (1, 1), (0, 1) }),
                "the arena autosave answer carries per-premium rows");

            profile.CommitChange(next => {
                next.ArenaRun.PendingOffers = new List<string> { packageIds[1], plain, goldFull }; return true;
            });
            var afterPackage = RequestContents();
            Check(RendersAs(afterPackage.Choices[0].CardDef, TAG_PREMIUM.NORMAL)
                && RendersAs(afterPackage.Choices[2].CardDef, TAG_PREMIUM.GOLDEN)
                && RendersAs(pickedPackage.ChosenCard.CardDef, TAG_PREMIUM.DIAMOND),
                "package consumes companion budget and deck-only lookup uses the frozen premium");
            PremiumsRequest(); Tick();
            var removed = (Network.DraftChoicesAndContents)received.Last(row => row.Id == 355).Payload;
            Check(removed.DeckInfo.Cards.Sum(card => card.Count) == 6
                && removed.DeckInfo.Cards.All(card => card.Premium == TAG_PREMIUM.NORMAL)
                && removed.Choices.All(choice => RendersAs(choice.CardDef, TAG_PREMIUM.NORMAL))
                && DraftCardPremium(service.View(), packageIds[0]) == TAG_PREMIUM.NORMAL,
                "disabling premiums makes existing deck rows and future offers Normal");
            File.Copy(path, disabledPath, overwrite: true);
            using var reopened = new LocalProfile(disabledPath);
            var disabledRun = reopened.ArenaRun;
            Check(disabledRun.PremiumsDisabled && disabledRun.DeckPremiums.Take(4).SequenceEqual(packagePremiums)
                && ArenaService.PremiumEntries(disabledRun).All(card => card.Premium == 0),
                "disable persists and match entries read Normal while preserving pick history");
        }
        finally
        {
            DefLoader.MissingDefinition = null;
            GameUtils.HeroPowerForHero = null;
            LocalLadder.Profile = null;
            ArenaServiceRegistry.Current = null;
            NativeUIProbe.Active = false;
        }

        Console.WriteLine("PASS Arena transport over the real service: begin, hero, 27 picks with packages, 30 cards, retire, ack, refusals, hero cosmetics, owned and disabled premiums");
    }
}
}
