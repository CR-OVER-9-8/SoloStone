using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Hearthstone.UI;
using FormatType = PegasusShared.FormatType;
using MiniJSON;
using UnityEngine;

// #615. Cash in the ranked format selected in the Deck Picker. The native rewards list can
// highlight a different ladder's best rank, so it must never determine which season is reset.
// The chest button shares the popup's render pass and sits beside its own OK, renamed Close.
internal static class NativeCashInRank
{
    private static ManualLogSource log;
    private const string ChestLabel = "Cash in & Reset";
    internal const string ChestObject = "SoloStoneRankedChestCashInButton", ChestId = "cashin.chest";
    private const string PopupId = "LOCAL_SOLOSTONE_CASH_IN_RANK";
    private const string ConfirmLabel = "CASH IN";
    private const string ConfirmId = "cashin.confirm", CancelId = "cashin.cancel";

    internal static UIBButton ChestButton => chestButton != null && chestButton.gameObject.activeInHierarchy ? chestButton : null;

    private static readonly FieldInfo RewardListWidgetField = AccessTools.Field(typeof(RankedPlayDisplay), "m_rankedRewardListWidget");
    private static readonly FieldInfo IsShowingRewardsListField = AccessTools.Field(typeof(RankedPlayDisplay), "m_isShowingRewardsList");
    private static readonly MethodInfo HideRewardsList = AccessTools.Method(typeof(RankedPlayDisplay), "HideRankedRewardsList");
    internal static readonly MethodInfo UpdateRewardList = AccessTools.Method(typeof(RankedPlayDisplay), "UpdateRankedRewardList");
    internal static readonly MethodInfo TournamentUpdateTourneyPage = AccessTools.Method(typeof(TournamentDisplay), "UpdateTourneyPage");

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "UpdateRewardsContainerWidget")
                ?? throw new MissingMethodException("RankedPlayDisplay", "UpdateRewardsContainerWidget"),
            prefix: new HarmonyMethod(typeof(NativeCashInRank), nameof(BeforeChestBinding)));
        harmony.Patch(AccessTools.Method(typeof(RankedRewardList), "Initialize")
                ?? throw new MissingMethodException("RankedRewardList", "Initialize"),
            prefix: new HarmonyMethod(typeof(NativeCashInRank), nameof(BeforeList)),
            postfix: new HarmonyMethod(typeof(NativeCashInRank), nameof(AfterList)));
        // The popup plank is placed only after the client's own show coroutine has finished: ShowPopup, Show(),
        // TriggerEvent("SHOW") and the 0.25 s settle must all have run, so the popup is registered with its PopupRoot
        // and its bounds are final before anything is measured or mounted into its render pass.
        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "ShowRankedRewardList")
                ?? throw new MissingMethodException("RankedPlayDisplay", "ShowRankedRewardList"),
            postfix: new HarmonyMethod(typeof(NativeCashInRank), nameof(AfterShowRewardList)));
        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "UpdateRankedRewardList")
                ?? throw new MissingMethodException("RankedPlayDisplay", "UpdateRankedRewardList"),
            postfix: new HarmonyMethod(typeof(NativeCashInRank), nameof(AfterRewardListUpdated)));
        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "HideRankedRewardsList")
                ?? throw new MissingMethodException("RankedPlayDisplay", "HideRankedRewardsList"),
            prefix: new HarmonyMethod(typeof(NativeCashInRank), nameof(BeforeRewardListHidden)),
            postfix: new HarmonyMethod(typeof(NativeCashInRank), nameof(AfterRewardListHidden)));
        harmony.Patch(AccessTools.Method(typeof(RankedPlayDisplay), "DestroyRankedRewardsList")
                ?? throw new MissingMethodException("RankedPlayDisplay", "DestroyRankedRewardsList"),
            prefix: new HarmonyMethod(typeof(NativeCashInRank), nameof(BeforeRewardListDestroyed)));
    }

    // Only a stable, playable ranked selection can supply a target. Casual also uses the
    // Standard deck format, so check the play mode separately. Never substitute another ladder.
    internal static string SelectedFormat()
    {
        var scene = SceneMgr.Get();
        if (scene == null || scene.IsTransitioning() || scene.GetMode() != SceneMgr.Mode.TOURNAMENT
            || NativeUIProjection.PickerSwitchActive || NativeUIProjection.CasualPlayMode) return null;
        switch (NativeUIProbe.LocalDeckFormat)
        {
            case PegasusShared.FormatType.FT_CLASSIC: return NativeFormatLock.ClassicPlayAvailable ? LocalProfile.ClassicFormat : null;
            case PegasusShared.FormatType.FT_WILD: return NativeFormatLock.WildPlayAvailable ? LocalProfile.WildFormat : null;
            case PegasusShared.FormatType.FT_STANDARD: return LocalProfile.StandardFormat;
            default: return null;
        }
    }

    private static readonly FieldInfo ChestModel = AccessTools.Field(typeof(RankedPlayDisplay), "m_rankedChestDataModel");

    // The closed picker chest otherwise counts wins from every ladder. During a mode switch
    // use the format of the model being bound, even if the picker has not settled yet.
    private static void BeforeChestBinding(RankedPlayDisplay __instance)
    {
        try
        {
            var profile = NativeUIProbe.RewardProfile;
            if (profile == null || !(ChestModel.GetValue(__instance) is Hearthstone.DataModels.RankedPlayDataModel model)) return;
            switch (model.FormatType)
            {
                case FormatType.FT_CLASSIC: model.HasEarnedCardBack = profile.EarnedSeasonBack(LocalProfile.ClassicFormat); break;
                case FormatType.FT_WILD: model.HasEarnedCardBack = profile.EarnedSeasonBack(LocalProfile.WildFormat); break;
                case FormatType.FT_STANDARD: model.HasEarnedCardBack = profile.EarnedSeasonBack(LocalProfile.StandardFormat); break;
            }
        }
        catch (Exception error) { log?.LogWarning("CASH_IN chest: " + error.Message); }
    }

    // A private translator keeps the client's best-of-all-formats choice and summed wins local to
    // this list. The native list reads the season id from Standard even for Wild and Classic.
    private static FormatType MedalFormat(string format) => format == LocalProfile.ClassicFormat ? FormatType.FT_CLASSIC
        : format == LocalProfile.WildFormat ? FormatType.FT_WILD : FormatType.FT_STANDARD;

    private static TranslatedMedalInfo CurrentMedal(string format) =>
        RankMgr.Get().GetLocalPlayerMedalInfo().GetCurrentMedal(MedalFormat(format));

    private static int BackSeason(LocalProfile profile, string format)
    {
        // Cycle through supported seasonal cosmetics, preferring one the player can still unlock.
        var seasons = GameDbf.CardBack.GetRecords().Where(row => row.Source == Assets.CardBack.Source.SEASON
            && row.Data1 > 0 && LocalShop.HistoricalBonusBacks.Contains(row.ID)).OrderBy(row => row.Data1).ToList();
        if (seasons.Count == 0) return 0;
        int offset = (profile.LadderSeason(format) - 1) % seasons.Count;
        return (int)(seasons.Skip(offset).Concat(seasons.Take(offset)).FirstOrDefault(row => !profile.OwnsCardBack(row.ID))
            ?? seasons[offset]).Data1;
    }

    internal static int EarnedBack(LocalProfile profile, string format)
    {
        if (!profile.EarnedSeasonBack(format)) return 0;
        int id = RankMgr.Get().GetRankedCardBackIdForSeasonId(BackSeason(profile, format));
        return profile.OwnsCardBack(id) ? 0 : id;
    }

    private static void BeforeList(ref MedalInfoTranslator __0, out string __state)
    {
        __state = null;
        try
        {
            var profile = NativeUIProbe.RewardProfile;
            string format = SelectedFormat();
            if (profile == null || format == null || __0 == null) return;
            var selected = __0.GetCurrentMedal(MedalFormat(format));
            if (selected == null || !selected.IsValid()) return;
            var local = MedalInfoTranslator.CreateMedalInfoForLeagueId(selected.leagueId, selected.starLevel, selected.legendIndex);
            var medal = local.GetCurrentMedal(selected.format);
            medal.earnedStars = selected.earnedStars;
            medal.bestStarLevel = selected.bestStarLevel;
            medal.seasonGames = selected.seasonGames;
            medal.seasonWins = selected.seasonWins;
            // With no games the native list uses its Standard entry. Keep the selected
            // medal art on that entry too, without fabricating a game after a reset.
            var standard = local.GetCurrentMedal(FormatType.FT_STANDARD);
            if (selected.seasonGames == 0) standard.format = selected.format;
            standard.seasonId = BackSeason(profile, format);
            __0 = local;
            __state = format;
        }
        catch (Exception error) { log?.LogWarning("CASH_IN list: " + error.Message); }
    }

    private static readonly FieldInfo BoosterRewards = AccessTools.Field(typeof(RankedRewardList), "m_boosterRewards");

    private static void AfterList(RankedRewardList __instance, string __state)
    {
        if (__state == null) return;
        try
        {
            var pack = new Hearthstone.DataModels.PackDataModel {
                Type = (BoosterDbId)FairPackRules.NativeBoosterId(LocalProfile.SeasonChestPackType(__state)), Quantity = 1
            };
            foreach (var booster in (List<Widget>)BoosterRewards.GetValue(__instance)) booster.BindDataModel(pack);
        }
        catch (Exception error) { log?.LogWarning("CASH_IN pack art: " + error.Message); }
    }

    // Keep the same save and ladder through layout, the native hide animation and confirmation.
    internal static bool StillSelected(LocalProfile profile, string format) =>
        profile != null && profile == NativeUIProbe.RewardProfile && format != null && format == SelectedFormat();

    private static void Confirm(LocalProfile profile, string format)
    {
        try
        {
            if (!StillSelected(profile, format)) return;
            // Fail closed: show the exact block reason (pending match, run fight, Bronze 10, unsettled ladder)
            // instead of letting the cash-in throw.
            string blocked = profile.CashInBlockReason(format);
            if (blocked != null)
            {
                DialogManager.Get()?.ShowUniquePopup(new AlertPopup.PopupInfo {
                    m_id = PopupId + "_BLOCKED", m_headerText = LocalUiText.Get(ChestId, ChestLabel),
                    m_text = LocalUiText.Get("cashin.blocked-body", blocked),
                    m_showAlertIcon = false, m_responseDisplay = AlertPopup.ResponseDisplay.OK,
                    m_okText = LocalUiText.Get("cashin.ok", NativeStrings.Get("GLOBAL_OKAY", "OK")), m_keyboardEscIsCancel = true
                });
                return;
            }
            int season = profile.LadderSeason(format);
            string rank = profile.LadderRank(format);
            var chest = profile.SeasonCashInPreview(format).Chest;
            if (!MatchesList(CurrentMedal(format), chest))
            {
                log?.LogWarning("CASH_IN unsupported ranked reward list");
                Notice("The installed ranked rewards have changed. Your season was not reset.");
                return;
            }
            int back = EarnedBack(profile, format);
            string body = "Season " + season + " — " + rank + "\n\n" + ChestText(chest, format, back)
                + (back == 0 && profile.EarnedSeasonBack(format) ? " (Season card back already owned)" : "")
                + "\n\nYour " + format + " rank resets to Bronze 10 and Season " + (season + 1) + " starts.";
            DialogManager.Get()?.ShowUniquePopup(new AlertPopup.PopupInfo {
                m_id = PopupId, m_headerText = LocalUiText.Get(ChestId, ChestLabel), m_text = LocalUiText.Get("cashin.body", body),
                m_showAlertIcon = false, m_responseDisplay = AlertPopup.ResponseDisplay.CONFIRM_CANCEL,
                m_confirmText = LocalUiText.Get(ConfirmId, ConfirmLabel),
                m_cancelText = LocalUiText.Get(CancelId, NativeStrings.Get("GLOBAL_CANCEL", "Cancel")), m_keyboardEscIsCancel = true,
                m_responseCallback = (response, data) => {
                    if (response == AlertPopup.Response.CONFIRM
                        && StillSelected(profile, format) && profile.LadderSeason(format) == season && profile.LadderRank(format) == rank
                        && EarnedBack(profile, format) == back) CashIn(profile, format);
                }
            });
        }
        catch (Exception error) { log?.LogWarning("CASH_IN confirm unavailable: " + error.Message); }
    }

    private static string ChestText(LadderRules.SeasonChest chest, string format, int back)
    {
        var items = new List<string>();
        if (chest.Packs > 0) items.Add(chest.Packs + " " + format + (chest.Packs == 1 ? " pack" : " packs"));
        if (chest.Rares > 0) items.Add(chest.Rares + (chest.Rares == 1 ? " Rare card" : " Rare cards"));
        if (chest.Epics > 0) items.Add(chest.Epics + " Epic card");
        if (back > 0) items.Add("Season card back");
        return items.Count == 0 ? "No rewards earned yet." : string.Join(", ", items);
    }

    // Native bags are increments, while the list shows the cumulative reward at the
    // selected medal. Refuse an unknown client schedule before touching a save.
    private static bool MatchesList(TranslatedMedalInfo medal, LadderRules.SeasonChest chest)
    {
        if (medal == null || !medal.IsValid() || medal.seasonGames == 0 || chest == null) return false;
        int packs = 0, rares = 0, epics = 0;
        foreach (var row in medal.LeagueConfig.Ranks.Where(r => r.RewardBagId != 0 && r.StarLevel <= medal.starLevel))
        {
            var bag = new List<RewardData>();
            RewardUtils.AddRewardDataStubForBag(row.RewardBagId, medal.seasonId, ref bag);
            if (bag.Count == 0) return false;
            foreach (var item in bag)
            {
                if (item is BoosterPackRewardData pack) packs += pack.Count;
                else if (item is RandomCardRewardData card && card.Premium == TAG_PREMIUM.NORMAL)
                {
                    if (card.Rarity == TAG_RARITY.RARE) rares += card.Count;
                    else if (card.Rarity == TAG_RARITY.EPIC) epics += card.Count;
                    else return false;
                }
                else return false;
            }
        }
        return packs == chest.Packs && rares == chest.Rares && epics == chest.Epics;
    }

    private static void Notice(string text) => DialogManager.Get()?.ShowUniquePopup(new AlertPopup.PopupInfo {
        m_id = PopupId + "_NOTICE", m_headerText = LocalUiText.Get(ChestId, ChestLabel), m_text = text,
        m_showAlertIcon = false, m_responseDisplay = AlertPopup.ResponseDisplay.OK,
        m_okText = NativeStrings.Get("GLOBAL_OKAY", "OK"), m_keyboardEscIsCancel = true
    });

    private static void CashIn(LocalProfile profile, string format)
    {
        if (!StillSelected(profile, format)) return;
        LocalSeasonCashIn receipt;
        try
        {
            receipt = profile.CashInRank(format, EarnedBack(profile, format));
        }
        catch (Exception error) { log?.LogWarning("CASH_IN not saved: " + error.Message); return; }

        try { NativeUIProbe.RefreshSeasonCashIn(receipt); }
        catch (Exception error) { log?.LogWarning("CASH_IN projection: " + error.Message); }
        log?.LogInfo("CASH_IN season=" + receipt.Season + " format=" + receipt.Format + " rank=" + receipt.RankLabel
            + " cards=" + receipt.Cards.Count + " back=" + receipt.CardBackId + " packs=" + receipt.PackCount + "x" + receipt.PackType);
        if (receipt.PackCount == 0 && receipt.Cards.Count == 0 && receipt.CardBackId == 0) return;
        TournamentDisplay.Get().StartCoroutine(PresentWhenReady(profile, receipt));
    }

    private static IEnumerator PresentWhenReady(LocalProfile profile, LocalSeasonCashIn receipt)
    {
        // The confirmation still counts as a showing dialog inside its own response callback.
        // Wait for dismissal so that the chest owns the next click.
        float deadline = Time.realtimeSinceStartup + 5f;
        do
        {
            yield return null;
            if (!StillSelected(profile, receipt.Format)) yield break;
        }
        while (PopupDisplayManager.Get()?.IsShowing == true && Time.realtimeSinceStartup < deadline);
        try { Present(receipt); }
        catch (Exception error)
        {
            log?.LogWarning("CASH_IN display: " + error.Message);
            Notice("Rewards saved: " + ChestText(LadderRules.SeasonCashInReward(receipt.Stars), receipt.Format, receipt.CardBackId));
        }
    }

    private static Transform activeChest;
    internal static bool ShowingSeasonBoxes => activeChest != null && RewardBoxesDisplay.Get() != null
        && activeChest.GetComponentInChildren<ChestRewardDisplay>(true) != null;

    // Use the client's play-mode chest anchor. Its own summon, open, paged reward boxes
    // and dismissal animations run without a network notice or a second grant.
    private static void Present(LocalSeasonCashIn receipt)
    {
        var items = new List<RewardData>();
        if (receipt.CardBackId > 0) items.Add(new CardBackRewardData(receipt.CardBackId));
        if (receipt.PackCount > 0)
        {
            int booster = FairPackRules.NativeBoosterId(receipt.PackType);
            if (!NativeRewardUI.BoosterActorAvailable(booster))
                throw new InvalidOperationException("Native booster reward actor is unavailable.");
            items.Add(new BoosterPackRewardData(booster, receipt.PackCount));
        }
        foreach (string id in receipt.Cards) items.Add(NativeClientApi.CardReward(id, TAG_PREMIUM.NORMAL, 1));
        var manager = PopupDisplayManager.Get();
        if (manager?.RewardPopups == null || manager.IsShowing || RewardBoxesDisplay.Get() != null)
            throw new InvalidOperationException("Native rewards unavailable: manager=" + (manager?.RewardPopups != null)
                + " busy=" + manager?.IsShowing + " boxes=" + (RewardBoxesDisplay.Get() != null));
        var anchor = AccessTools.Method(typeof(RewardPopups), "GetChestRewardBoneForScene")
            .Invoke(manager.RewardPopups, new object[] { null }) as Transform;
        if (anchor == null) throw new InvalidOperationException("Native chest anchor unavailable.");
        activeChest = anchor;
        RewardUtils.ShowQuestChestReward(receipt.Format + " — " + receipt.RankLabel,
            "Season " + (receipt.Season - 1) + " rewards", items, anchor, () => {
                activeChest = null;
                log?.LogInfo("CASH_IN dismissed " + receipt.Format);
            });
    }

    // ---- the Ranked Rewards chest popup (Deck Picker, SceneMgr.Mode.TOURNAMENT) ----------------------------------------------------------------------------------------

    private const string CloseTag = "GLOBAL_BUTTON_CLOSE";   // the client's own Close string, in the client's own localization
    private const string OkWord = "OK", CloseWord = "Close";   // their English, for the client's string table to translate
    private const float ProbeLimit = 5f;   // the most the plank's plate is widened to find the width that shows its label unshrunk

    private static UIBButton chestButton;            // the cash-in plank, on OK's left while the popup is shown and this save can cash in
    private static RankedPlayDisplay chestDisplay;
    private static Clickable okButton;                // the popup's own OK: renamed Close, moved right while the plank is shown
    private static Vector3 okHome, okPlaced;         // OK's local position as the client left it, and as the row moved it
    private static Rect placedOk;                    // OK's hit rect in screen pixels as the row left it
    private static Component okText;                // OK's label while it reads Close, and the text it showed before
    private static string okOwn, okWritten;
    private static int watch;                        // the watcher of the latest show; an older one retires

    // Harmony callbacks (fail-closed): shown/updated lay the row out; hide/destroy remove it. Any fault in Place removes the
    // plank and puts OK back, and shows nothing — a broken cash-in button must never break the popup itself.
    private static void AfterShowRewardList(RankedPlayDisplay __instance, ref IEnumerator __result)
    { if (__result != null) __result = WrapShowRewardList(__instance, __result); }
    private static IEnumerator WrapShowRewardList(RankedPlayDisplay display, IEnumerator original)
    {
        var profile = NativeUIProbe.RewardProfile;
        string format = SelectedFormat();
        // Reopening reuses a cached RankedRewardList widget (OnMedalChanged never calls UpdateRankedRewardList),
        // so refresh it from the current medal before showing. On first open m_rankedRewardList is still null
        // and UpdateRankedRewardList is a safe no-op.
        try { UpdateRewardList?.Invoke(display, null); }
        catch (Exception error) { log?.LogWarning("CASH_IN chest list refresh failed: " + error.Message); }
        // Let the client's own show coroutine run to completion first (ShowPopup, Show, "SHOW", the settle), then watch
        // and lay the row out; reopening reuses the cached widget through the same coroutine, so this covers every open.
        while (original.MoveNext()) yield return original.Current;
        if (IsShowingRewardsList(display) && StillSelected(profile, format) && profile.CanCashInRank(format))
            display.StartCoroutine(WatchRewardList(display, ++watch, profile, format));
    }
    private static void AfterRewardListUpdated(RankedPlayDisplay __instance)
    {
        // The watcher is the only code that places a row. A refresh can change the label or eligibility.
        if (IsShowingRewardsList(__instance) && chestButton != null) chestButton.gameObject.SetActive(false);
    }
    // Prefix, so neither a stale plank nor a moved OK is seen for one frame next to the dismissing popup.
    private static void BeforeRewardListHidden(RankedPlayDisplay __instance) { ++watch; RestoreOk(); if (chestButton != null) chestButton.gameObject.SetActive(false); }
    private static void AfterRewardListHidden(RankedPlayDisplay __instance) => DestroyChest();
    private static void BeforeRewardListDestroyed(RankedPlayDisplay __instance) { ++watch; DestroyChest(); }

    private static bool IsShowingRewardsList(RankedPlayDisplay display) =>
        display != null && IsShowingRewardsListField != null && (bool)IsShowingRewardsListField.GetValue(display);

    private static void DestroyChest()
    {
        RestoreOk();
        if (chestButton != null) try { UnityEngine.Object.Destroy(chestButton.gameObject); } catch { }
        chestButton = null; chestDisplay = null;
    }

    // Fail closed, and say why: the plank goes, OK goes back, and the log names the reason (the watcher tries a few
    // times, so a popup that cannot show the row logs the same reason each time).
    private static bool Refuse(string why)
    {
        DestroyChest();
        log?.LogInfo("CASH_IN chest row not shown: " + why);
        return false;
    }

    // Put OK back as the client had it: its label shows the client's own text again (unless the client has bound the
    // label to something else since), and it returns to its place — only while it is still where the row put it; a
    // position of the client's own stays.
    private static void RestoreLabel()
    {
        if (okText != null)
        {
            try
            {
                if (string.Equals(ProfileFormKit.TextOf(okText), okWritten, StringComparison.Ordinal))
                { ProfileFormKit.SetText(okText, okOwn); ProfileFormKit.UpdateNow(okText); }
            }
            catch { }
        }
        okText = null; okOwn = null; okWritten = null;
    }

    private static void RestoreOk()
    {
        RestoreLabel();
        if (okButton == null) return;
        try { if (Near(okButton.transform.localPosition, okPlaced)) okButton.transform.localPosition = okHome; } catch { }
        okButton = null; placedOk = Rect.zero;
    }

    // Sample at 10 Hz. A hidden plank needs placement even if the native button returns to its old position.
    // Wait for two steady samples. Changing positions cannot bypass the cooldown after a failed layout.
    internal sealed class RowWatch
    {
        private int steady, attempts, failures, cooldown;

        internal bool Due(bool steadySample, bool visible, bool sameAttempt)
        {
            steady = steadySample ? Math.Min(steady + 1, 2) : 0;
            if (cooldown > 0) cooldown--;
            if (visible || steady < 2 || cooldown > 0) return false;
            if (!sameAttempt) attempts = 0;
            return attempts < 3;
        }

        internal void Completed(bool placed)
        {
            if (placed) { attempts = failures = cooldown = 0; return; }
            attempts++;
            failures = Math.Min(3, failures + 1);
            cooldown = 10 << (failures - 1);
        }
    }

    private static IEnumerator WatchRewardList(RankedPlayDisplay display, int generation, LocalProfile profile, string format)
    {
        Rect seen = Rect.zero, tried = Rect.zero;
        Vector3 seenLocal = Vector3.zero, triedLocal = Vector3.zero;
        Clickable seenButton = null, triedButton = null;
        var layout = new RowWatch();
        while (true)
        {
            yield return new WaitForSecondsRealtime(0.1f);
            // Read everything again after the wait: the popup may have closed, been destroyed or opened anew meanwhile,
            // and a watcher of an earlier show has nothing more to do.
            if (generation != watch || display == null || !IsShowingRewardsList(display)) yield break;
            if (!StillSelected(profile, format)) { DestroyChest(); yield break; }
            var widget = RewardListWidgetField?.GetValue(display) as WidgetInstance;
            if (widget == null || !widget.gameObject.activeInHierarchy) { if (okButton != null || chestButton != null) DestroyChest(); continue; }
            Clickable ok = OkButton(widget.gameObject, out Component label);
            if (ok == null) { if (okButton != null || chestButton != null) DestroyChest(); seenButton = null; continue; }
            if (chestButton != null && okButton != ok) DestroyChest();
            Rect now = OkRect(ok);
            Vector3 local = ok.transform.localPosition;
            bool same = ok == seenButton && SameFrame(now, seen) && Near(local, seenLocal);
            seen = now; seenLocal = local; seenButton = ok;
            bool moved = okButton == ok && (!SameFrame(now, placedOk) || !Near(local, okPlaced));
            if (moved && chestButton != null) chestButton.gameObject.SetActive(false);
            bool visible = chestButton != null && chestButton.gameObject.activeSelf;
            bool sameAttempt = triedButton == ok && SameFrame(now, tried) && Near(local, triedLocal);
            if (!layout.Due(same, visible, sameAttempt) || label == null || now.width <= 0 || now.height <= 0) continue;
            tried = now; triedLocal = local; triedButton = ok;
            layout.Completed(Place(display, profile, format));
        }
    }

    // The words the popup's OK label can read: the string's tag (UberText keeps the tag when it looks the string up
    // itself), the client's word for it in the client's locale, the English word, or the Close RenameOk gives it.
    private static readonly string[] OkTags = { "GLOBAL_BUTTON_OK", "GLOBAL_BUTTON_OKAY", "GLOBAL_OKAY", "GLUE_RANKED_REWARD_POPUP_OK" };
    private static bool ReadsOk(string value)
    {
        if (string.Equals(value, OkWord, StringComparison.OrdinalIgnoreCase) || string.Equals(value, CloseTag, StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, CloseLabel(), StringComparison.OrdinalIgnoreCase)) return true;
        foreach (string tag in OkTags) if (string.Equals(value, tag, StringComparison.OrdinalIgnoreCase) || string.Equals(value, NativeStrings.Get(tag, OkWord), StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // The popup's own OK: the framed button of the widget (a Clickable with a UIBButton: the widget framework builds each
    // clickable's PegUIElement at runtime as DontSave, so neither FindObjectsOfType nor the test control's `ui` and
    // `buttons` snapshots list it — it is walked from the widget). When the popup has more than one, the one whose label
    // reads OK tells them apart. Null while the popup shows none yet, or two that both read OK.
    private static Clickable OkButton(GameObject popup, out Component label)
    {
        Clickable found = null, only = null;
        Component foundLabel = null, onlyLabel = null;
        int framed = 0;
        foreach (Clickable clickable in popup.GetComponentsInChildren<Clickable>(false))
        {
            if (!clickable.TryGetComponent(out UIBButton _)) continue;
            framed++;
            Component text = null;
            if (ProfileFormKit.TextType != null)
                foreach (Component one in clickable.GetComponentsInChildren(ProfileFormKit.TextType, false)) { text = one; break; }
            if (text != null && ReadsOk(ProfileFormKit.TextOf(text)?.Trim()))
            {
                if (found != null && found != clickable) { label = null; return null; }
                found = clickable; foundLabel = text;
            }
            else if (only == null) { only = clickable; onlyLabel = text; }
        }
        label = found != null ? foundLabel : onlyLabel;   // the sole framed button keeps its label, whatever it reads
        return found ?? (framed == 1 ? only : null);
    }

    private static readonly PropertyInfo TextLookup = AccessTools.Property(ProfileFormKit.TextType, "GameStringLookup");
    private static string CloseLabel() => NativeStrings.Get(CloseTag, CloseWord);
    // The text that makes OK read Close: the client's own string, as this label shows strings — its tag where the label
    // looks tags up itself (its localization stays the client's), the resolved word otherwise.
    private static string CloseText(Component label) =>
        TextLookup != null && TextLookup.GetValue(label, null) is bool lookup && lookup ? CloseTag : CloseLabel();
    // The word a label shows: its text, resolved by the client's string table where the label looks tags up itself. A
    // label that is given this draws the same word without looking anything up.
    internal static string ShownWord(string text, bool lookup, Func<string, string, string> resolve) =>
        lookup && !string.IsNullOrEmpty(text) ? resolve(text, text) : text;

    private static string ShownText(Component label) => ShownWord(ProfileFormKit.TextOf(label),
        TextLookup != null && TextLookup.GetValue(label, null) is bool lookup && lookup, NativeStrings.Get);

    private static void RenameOk(Component label)
    {
        if (!ReferenceEquals(okText, label)) RestoreLabel();
        string shown = ProfileFormKit.TextOf(label), close = CloseText(label);
        if (string.Equals(shown, close, StringComparison.Ordinal)) return;
        // A new binding on the same component supersedes the earlier one.
        okText = label; okOwn = shown; okWritten = close;
        ProfileFormKit.SetText(label, close);
        ProfileFormKit.UpdateNow(label);
    }

    // OK's hit rect in screen pixels (what a click lands on, and steady under the pointer, unlike a hover highlight), or
    // its drawn plate while it has no collider. Zero while nothing is drawn.
    private static Rect OkRect(Clickable ok)
    {
        Camera camera = NativeUiTree.CameraOf(ok.gameObject);
        if (camera == null) return Rect.zero;
        var pass = NativeUiTree.PhoneRenderPassOf(ok.gameObject);
        Rect hit = HitRect(ok.transform, camera, pass);
        return hit.width > 0 && hit.height > 0 ? hit : ArtRect(ok.transform, camera, pass);
    }

    // The plate a button shows: every renderer under it but the letters and effects.
    private static Rect ArtRect(Transform root, Camera camera, CameraOverridePass pass)
    {
        Rect rect = Rect.zero;
        bool any = false;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(false))
        {
            if (!renderer.enabled || DeckLayout.IsEffect(renderer) || ProfileFormKit.InText(renderer.transform)) continue;
            Rect one = DeckLayout.Project(renderer.bounds, camera, pass: pass);
            if (one.width <= 0 && one.height <= 0) continue;
            rect = any ? Union(rect, one) : one;
            any = true;
        }
        return rect;
    }

    private static Rect HitRect(Transform root, Camera camera, CameraOverridePass pass)
    {
        Rect rect = Rect.zero;
        bool any = false;
        foreach (Collider collider in root.GetComponentsInChildren<Collider>(false))
        {
            if (!collider.enabled) continue;
            Rect one = DeckLayout.ColliderRect(collider, camera, pass);
            if (one.width <= 0 && one.height <= 0) continue;
            rect = any ? Union(rect, one) : one;
            any = true;
        }
        return rect;
    }

    private static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin),
        Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

    internal static Rect MovedBounds(Rect art, Rect hit, Rect moved)
    {
        if (hit.width <= 0 || hit.height <= 0) return moved;
        hit.x += moved.x - art.x;
        hit.y += moved.y - art.y;
        return Union(moved, hit);
    }

    // The letters a label draws, and the box UberText lays them out in, in screen pixels (zero while nothing is drawn).
    private static Rect Drawn(Component text, Camera camera, CameraOverridePass pass)
    {
        Bounds? drawn = ProfileFormKit.RenderedBounds(text, true);
        return drawn.HasValue ? DeckLayout.Project(drawn.Value, camera, pass: pass) : Rect.zero;
    }
    private static Rect LayoutBox(Component text, Camera camera, CameraOverridePass pass)
    {
        Bounds? box = ProfileFormKit.RectBounds(text);
        return box.HasValue ? DeckLayout.Project(box.Value, camera, pass: pass) : Rect.zero;
    }

    private static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-8f;
    // A rect for the log: x, y, width and height in screen pixels.
    private static string Numbers(Rect rect) => "(" + rect.x.ToString("0.#", CultureInfo.InvariantCulture) + "," + rect.y.ToString("0.#", CultureInfo.InvariantCulture)
        + "," + rect.width.ToString("0.#", CultureInfo.InvariantCulture) + "," + rect.height.ToString("0.#", CultureInfo.InvariantCulture) + ")";
    private static DeckRect Slot(Rect rect) => new DeckRect(rect.x, rect.y, rect.width, rect.height);

    // The row: the cash-in plank on OK's left, a fifth of OK's height between the plates, the pair centred on the spot OK
    // has to itself. Pure, so it is unit-tested in native-bindings-logic.
    internal static void ChestRow(Rect ok, Vector2 plank, out Rect cash, out Rect okMoved)
    {
        float gap = ok.height / 5f, left = ok.center.x - (plank.x + gap + ok.width) / 2f, y = ok.center.y;
        cash = Rect.MinMaxRect(left, y - plank.y / 2f, left + plank.x, y + plank.y / 2f);
        okMoved = Rect.MinMaxRect(left + plank.x + gap, y - ok.height / 2f, left + plank.x + gap + ok.width, y + ok.height / 2f);
    }

    // How far the whole row has to come up from OK's line so that both plates stay on the screen with `safe` pixels under
    // them (0 when OK already sits high enough). Pure, so it is unit-tested in native-bindings-logic.
    internal static float ChestRowLift(Rect ok, Vector2 plank, float safe = 12f) =>
        Mathf.Max(0f, safe - Mathf.Min(ok.yMin, ok.center.y - plank.y / 2f));

    // Whether the row may be shown: both plates inside the popup's frame (a fifth of OK's height to spare on the
    // sides, on the frame's top and bottom line to within half a pixel) and on the screen, and neither over another
    // control of the popup. Pure, so it is unit-tested in native-bindings-logic.
    internal static bool ChestRowFits(Rect cash, Rect ok, Rect frame, Vector2 screen, Rect[] others)
    {
        const float eps = 0.5f;
        float pad = ok.height / 5f;
        if (Overlaps(cash, ok) || frame.width <= 0 || cash.xMin < frame.xMin + pad || ok.xMax > frame.xMax - pad) return false;
        foreach (Rect plate in new[] { cash, ok })
            if (plate.xMin < -eps || plate.yMin < -eps || plate.xMax > screen.x + eps || plate.yMax > screen.y + eps
                || plate.yMin < frame.yMin - eps || plate.yMax > frame.yMax + eps) return false;
        foreach (Rect other in others) if (Overlaps(cash, other) || Overlaps(ok, other)) return false;
        return true;
    }

    // The width scale at which the kit's label box (linear: `box` wide at the native width, `probeBox` at `probe`) holds a
    // label `glyphs` wide with 3% to spare; never below the native width nor above the probe. Pure, so it is unit-tested
    // in native-bindings-logic.
    internal static float ChestWidthScale(float box, float probeBox, float glyphs, float probe) =>
        Mathf.Clamp(1f + (glyphs * 1.03f - box) / Mathf.Max(1e-3f, (probeBox - box) / (probe - 1f)), 1f, probe);

    // Whether two measured frames are the same to within half a pixel. Pure, so it is unit-tested in native-bindings-logic.
    internal static bool SameFrame(Rect a, Rect b) => Math.Abs(a.x - b.x) < 0.5f && Math.Abs(a.y - b.y) < 0.5f
        && Math.Abs(a.width - b.width) < 0.5f && Math.Abs(a.height - b.height) < 0.5f;

    internal static bool Overlaps(Rect a, Rect b) =>
        !(a.xMax <= b.xMin || a.xMin >= b.xMax || a.yMax <= b.yMin || a.yMin >= b.yMax);

    // The plank's place in OK's row needs two numbers, both measured on the clone where the kit last fitted it (a
    // template-sized clone under the popup is 2 px wide, far too small to measure): the uniform scale at which its letters
    // are OK's size — the word OK shows, drawn on the plank's label too, so the drawn heights compare directly — and the
    // plate width that shows the label unshrunk at the plank's own size. OK's word is given to the plank resolved, never as
    // the tag OK's label looks up itself: the plank's label draws a tag literally, shrunk to fit, and would measure half
    // OK's letter height (live: a plank 1.95 times OK's size). Leaves the plank showing `text` at that width and returns the
    // scale as a multiple of the plank's base scale. Throws when the plank is not a 3-slice plate or its label cannot be
    // shown at full size.
    private static float RowScale(Component okLabel, UIBButton plank, string text)
    {
        Component label = NativeButtonKit.LabelOf(plank);
        Camera view = NativeUiTree.CameraOf(plank.gameObject);
        float fitted = NativeButtonKit.PhonePlankScale(plank);
        if (label == null || view == null || fitted <= 0) throw new InvalidOperationException(ChestObject + " is not placed to be measured");
        var pass = NativeUiTree.PhoneRenderPassOf(plank.gameObject);
        // Probe each word independently. A long translation of Close can shrink even when the action fits.
        float Measure(string word)
        {
            if (!NativeButtonKit.FitOrThrow(plank, word).Sliced)
                throw new InvalidOperationException(ChestObject + " chest plank is not 3-sliced");
            float box = LayoutBox(label, view, pass).width;
            float glyphs = Drawn(label, view, pass).width;
            for (float probe = 2f; probe <= ProbeLimit; probe++)
            {
                NativeButtonKit.FitOrThrow(plank, word, probe);
                float width = Drawn(label, view, pass).width;
                bool settled = glyphs > 0 && width > 0 && Math.Abs(width - glyphs) <= glyphs * .005f;
                glyphs = width;
                if (!settled) continue;
                float probeBox = LayoutBox(label, view, pass).width;
                NativeButtonKit.FitOrThrow(plank, word, ChestWidthScale(box, probeBox, glyphs, probe));
                Rect drawn = Drawn(label, view, pass);
                if (drawn.width < glyphs * .985f || drawn.height <= 0)
                    throw new InvalidOperationException(ChestObject + " label does not fit at full size");
                return drawn.height;
            }
            throw new InvalidOperationException(ChestObject + " label is too long for the plate");
        }
        float okHeight = Drawn(okLabel, view, pass).height;
        if (okHeight <= 0) throw new InvalidOperationException(ChestObject + " letters are not drawn");
        float ownHeight = Measure(ShownText(okLabel));
        Measure(text);
        return fitted * okHeight / ownHeight;
    }

    // Lay the row out (again): the plank on OK's left at OK's letter size, the pair centred on the spot OK has to itself, OK
    // moved into its place on the right; true while the plank is shown. Fails closed: a refusal or any fault removes the
    // plank and puts OK back.
    private static bool Place(RankedPlayDisplay display, LocalProfile profile, string format)
    {
        UIBButton clone = null;
        try
        {
            if (display == null) return false;
            if (!IsShowingRewardsList(display)) { DestroyChest(); return false; }
            var widget = RewardListWidgetField?.GetValue(display) as WidgetInstance;
            if (widget == null || !widget.gameObject.activeInHierarchy || !profile.CanCashInRank(format)) { DestroyChest(); return false; }
            Transform popup = widget.transform;
            // ShowPopup must have registered the popup with its root before we mount anything into its render pass.
            if (popup.GetComponentInParent<PopupRoot>() == null) return Refuse("the popup is not registered yet");
            Transform parent = NativeButtonKit.UniformParent(popup);   // same camera as the RankedRewardList, uniform scale only
            Camera camera = parent == null ? null : NativeUiTree.CameraOf(popup.gameObject);
            if (parent == null || camera == null) return Refuse("no camera or uniform parent for the plank");
            var pass = NativeUiTree.PhoneRenderPassOf(popup.gameObject);
            Clickable ok = OkButton(popup.gameObject, out Component okLabel);
            if (ok == null || okLabel == null) return Refuse("the popup's OK is not found");
            if (okButton != null && okButton != ok) DestroyChest();
            Rect okNow = ArtRect(ok.transform, camera, pass);
            if (okNow.width <= 0 || okNow.height <= 0) { DestroyChest(); return false; }
            Rect okHit = HitRect(ok.transform, camera, pass);
            RenameOk(okLabel);
            // OK's own place is wherever the client last left it. A position of its own after the row moved it means the
            // client laid it out again, and that is its place now.
            Vector3 local = ok.transform.localPosition;
            if (okButton != ok || !Near(local, okPlaced)) okHome = local;
            okButton = ok;
            // The spot OK has to itself, whichever way the popup has moved since the row was laid out.
            Vector3 here = NativeUiTree.ProjectPoint(ok.transform.position, camera, pass);
            Vector3 home = NativeUiTree.ProjectPoint(ok.transform.parent.TransformPoint(okHome), camera, pass);
            var okAlone = new Rect(okNow.x + home.x - here.x, okNow.y + home.y - here.y, okNow.width, okNow.height);
            if (chestButton != null && chestButton.transform.parent != parent)
            {
                try { UnityEngine.Object.Destroy(chestButton.gameObject); } catch { }
                chestButton = null;
            }
            if (chestButton == null)
            {
                clone = NativeButtonKit.CloneTextPlank(parent);
                clone.name = ChestObject;
                clone.ClearEventListeners();
                clone.BubbleUpEvent = "";
                // Mount into the popup's render pass (and match its layer recursively), so PopupRoot.ApplyPopupRendering
                // draws the clone on both desktop and Phone.
                NativeUiTree.MountInRenderPass(clone.gameObject, widget);
                chestButton = clone;
            }
            chestButton.gameObject.SetActive(true);
            string text = LocalUiText.Get(ChestId, ChestLabel);
            // The popup's parent chain is uniform but far smaller than the menu the plank was cloned from (live: 0.2 lossy
            // scale under a camera that draws about 10 px per unit, so a template-sized clone was 2 px wide). The kit places
            // the plank at the popup's depth through its render pass, on desktop and Phone alike: fitted into a slot half as
            // large again as OK, and at OK's own depth: the tray's frame and click blocker pass behind OK, and the plank
            // has to draw and take clicks over them exactly as OK does. The kit measures a plank's width in the units of
            // the scale it is fitted at, so the plank is brought to that size before its first fit, never after.
            var room = new Rect(okAlone.center.x - okAlone.width * .75f, okAlone.center.y - okAlone.height * .75f, okAlone.width * 1.5f, okAlone.height * 1.5f);
            if (!NativeButtonKit.PlacePhonePlank(chestButton, camera, ok.transform, Slot(room), text)) return Refuse("the kit cannot fit the plank beside OK");
            // Fail closed: a clone that is not a 3-slice plate is not a button we can vouch for.
            if (!NativeButtonKit.FitOrThrow(chestButton, text).Sliced)
                throw new InvalidOperationException(ChestObject + " chest plank is not 3-sliced");
            chestButton.SetEnabled(true);
            chestButton.ClearEventListeners();
            chestButton.AddEventListener(UIEventType.RELEASE, _ => Click(profile, format));
            // A size its letters can be measured at: OK's letter size, and the plate width the label needs there.
            float scale = RowScale(okLabel, chestButton, text);
            // The row's line is OK's own, unless a plate would run off the bottom of the screen there (the Phone popup on a
            // 16:9 screen lays its OK across the bottom edge): then the whole row comes up by what is missing. The plank's
            // size at the measured scale follows from its size where the kit fitted it: both grow with the scale.
            Rect fitted = NativeButtonKit.PlankBounds(chestButton, camera, pass);
            float grown = scale / NativeButtonKit.PhonePlankScale(chestButton);
            var line = new Rect(okAlone.x, okAlone.y + ChestRowLift(okAlone, new Vector2(fitted.width * grown, fitted.height * grown)), okAlone.width, okAlone.height);
            if (!NativeButtonKit.PlacePhonePlank(chestButton, camera, ok.transform, Slot(line), text, scale)) return Refuse("the kit cannot place the plank at OK's size");
            Rect art = NativeButtonKit.PlankBounds(chestButton, camera, pass);
            ChestRow(line, new Vector2(art.width, art.height), out Rect cash, out Rect okMoved);
            Rect frame = PopupVisibleRect(popup.gameObject, chestButton.transform, camera, pass);
            Rect[] others = Others(popup.gameObject, ok, camera, pass).Select(control => control.Rect).Where(other => other.width > 0 && other.height > 0).ToArray();
            // Both plates inside the popup and on the screen, over no other control — or nothing at all.
            Rect occupied = MovedBounds(okNow, okHit, okMoved);
            if (!ChestRowFits(cash, occupied, frame, new Vector2(Screen.width, Screen.height), others))
                return Refuse("the row does not fit inside the popup: plank " + Numbers(cash) + " OK " + Numbers(occupied) + " popup " + Numbers(frame)
                    + " over " + string.Join(" ", others.Select(Numbers)) + ")");
            if (!NativeButtonKit.PlacePhonePlank(chestButton, camera, ok.transform, Slot(cash), text, scale)) return Refuse("the kit cannot place the plank in its slot");
            NativeUiTree.MoveOnScreen(ok.transform, camera, pass, okNow.center, okMoved.center);
            okPlaced = ok.transform.localPosition;
            placedOk = OkRect(ok);
            chestDisplay = display;
            return true;
        }
        catch (Exception error)
        {
            if (clone != null) UnityEngine.Object.Destroy(clone.gameObject);
            if (chestButton != null) try { UnityEngine.Object.Destroy(chestButton.gameObject); } catch { }
            RestoreOk();
            log?.LogWarning("CASH_IN chest button unavailable: " + error.Message + Strips(chestButton, clone));
            chestButton = null;
            return false;
        }
    }

    // The mesh strips of a plank that failed its fit (every mesh filter, shown or not), for the first live look at a
    // refusal. Test builds only: a release build reports the bare message.
    private static string Strips(UIBButton first, UIBButton second)
    {
#if SOLOSTONE_RELEASE
        return "";
#else
        var report = new System.Text.StringBuilder();
        foreach (UIBButton button in new[] { first, second })
        {
            if (button == null) continue;
            Camera view = NativeUiTree.CameraOf(button.gameObject);
            report.Append(" [").Append(button.name);
            foreach (MeshFilter filter in button.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) { report.Append(' ').Append(NativeButtonKit.PathOf(button.transform, filter.transform)).Append(":no mesh"); continue; }
                Vector3 size = filter.sharedMesh.bounds.size, scale = filter.transform.lossyScale;
                report.Append(' ').Append(NativeButtonKit.PathOf(button.transform, filter.transform)).Append(filter.gameObject.activeInHierarchy ? "" : "(hidden)")
                    .Append(" size=").Append(size.ToString()).Append(" lossy=").Append(scale.ToString())
                    .Append(" center=").Append(filter.transform.TransformPoint(filter.sharedMesh.bounds.center).ToString());
            }
            report.Append(" view=").Append(view != null ? view.transform.right.ToString() : "none").Append(']');
        }
        return report.ToString();
#endif
    }

    private static void Click(LocalProfile profile, string format)
    {
        try
        {
            RankedPlayDisplay display = chestDisplay;
            var widget = display == null ? null : RewardListWidgetField?.GetValue(display) as WidgetInstance;
            if (ChestButton == null || display == null || widget == null) return;
            if (!StillSelected(profile, format)) { DestroyChest(); return; }
            DestroyChest();
            // Close the chest popup through its own hide transition (which fires HideRankedRewardsList), wait for it
            // to settle, then open the confirm for exactly the format the popup showed.
            display.StartCoroutine(HideAndConfirm(display, widget, profile, format));
        }
        catch (Exception error) { log?.LogWarning("CASH_IN chest click failed: " + error.Message); }
    }

    private static IEnumerator HideAndConfirm(RankedPlayDisplay display, WidgetInstance widget, LocalProfile profile, string format)
    {
        try { widget.TriggerEvent("HIDE"); }
        catch (Exception error) { log?.LogWarning("CASH_IN chest hide failed: " + error.Message); }
        float waited = 0f;
        while (waited < 0.6f && display != null
            && (IsShowingRewardsList(display) || (widget != null && widget.IsChangingStates)))
        {
            yield return null;
            waited += Time.unscaledDeltaTime;
        }
        try
        {
            if (display != null && IsShowingRewardsList(display))
            {
                widget?.Hide();
                HideRewardsList?.Invoke(display, null);
            }
        }
        catch (Exception error) { log?.LogWarning("CASH_IN chest hide failed: " + error.Message); }
        Confirm(profile, format);
    }

    // Every other control of the popup by its hit rect — the scroll track among them — with its path: OK's own, the
    // plank's and those under a scrollable (the reward rows scroll there, under the tray's bottom band exactly as they do
    // under OK itself) are left out.
    private static IEnumerable<(string Path, Rect Rect)> Others(GameObject popup, Clickable ok, Camera camera, CameraOverridePass pass) =>
        popup.GetComponentsInChildren<PegUIElement>(false)
            .Where(control => !control.transform.IsChildOf(ok.transform) && (chestButton == null || !control.transform.IsChildOf(chestButton.transform))
                && control.GetComponentInParent<UIBScrollable>() == null)
            .Select(control => (NativeButtonKit.PathOf(popup.transform, control.transform), HitRect(control.transform, camera, pass)));

    // The popup as the player sees it: every drawn part of the popup widget except our own cloned plank, particle effects
    // and the scrolling reward rows, plus each scroll viewport, which is where those rows show. The rows are the client's
    // UIBScrollable scroll object and run on far past the frame, so measuring them would report a popup that covers the
    // screen.
    private static Rect PopupVisibleRect(GameObject popup, Transform exclude, Camera camera, CameraOverridePass pass)
    {
        Rect rect = Rect.zero;
        bool any = false;
        void Add(Rect one) { rect = any ? Union(rect, one) : one; any = true; }
        Transform[] scrolling = popup.GetComponentsInChildren<UIBScrollable>(false).Select(scroll => scroll.ScrollObject).Where(root => root != null)
            .Select(root => root.transform).ToArray();
        // Each scroll viewport is the box collider under the client's UIBScrollable (read as a collider, not through the
        // field the lab-only patches bind, so no player is held to a lab row).
        foreach (BoxCollider viewport in popup.GetComponentsInChildren<UIBScrollable>(false).SelectMany(scroll => scroll.GetComponentsInChildren<BoxCollider>(false)))
            Add(DeckLayout.Project(viewport.bounds, camera, pass: pass));
        foreach (Renderer renderer in popup.GetComponentsInChildren<Renderer>(false))
        {
            if (!renderer.enabled || DeckLayout.IsEffect(renderer)) continue;
            if (exclude != null && renderer.transform.IsChildOf(exclude)) continue;
            if (scrolling.Any(root => renderer.transform.IsChildOf(root))) continue;
            Add(DeckLayout.Project(renderer.bounds, camera, pass: pass));
        }
        return rect;
    }

#if !SOLOSTONE_RELEASE
    // Test control (state.cashInChest): whether the plank is shown, the format it would cash in, and the row as laid out —
    // the popup's frame, OK's plate, hit rect and spot (where it sits when the row has not moved it), the plank's plate
    // and letters, the gap between the plates, how far the pair's centre is off OK's spot, and how the plank's letters
    // compare with OK's — so hslive can prove the row from the numbers.
    internal static JsonNode ChestState()
    {
        var node = new JsonNode { { "id", ChestId }, { "visible", ChestButton != null } };
        try
        {
            string format = SelectedFormat();
            node["wanted"] = format != null && NativeUIProbe.RewardProfile?.CanCashInRank(format) == true;
            node["screen"] = TestControlProtocol.List(new object[] { Screen.width, Screen.height });
            RankedPlayDisplay display = chestDisplay ?? UnityEngine.Object.FindObjectOfType<RankedPlayDisplay>();
            if (display == null) return node;
            node["format"] = format;
            var widget = RewardListWidgetField?.GetValue(display) as WidgetInstance;
            if (widget == null || !widget.gameObject.activeInHierarchy) return node;
            Camera camera = NativeUiTree.CameraOf(widget.gameObject);
            if (camera == null) return node;
            var pass = NativeUiTree.PhoneRenderPassOf(widget.gameObject);
            Rect frame = PopupVisibleRect(widget.gameObject, chestButton != null ? chestButton.transform : null, camera, pass);
            node["frame"] = Rect4(frame);
            var controls = new JsonList();
            foreach (var control in Others(widget.gameObject, OkButton(widget.gameObject, out _), camera, pass))
                controls.Add(new JsonNode { { "path", control.Path }, { "rect", Rect4(control.Rect) } });
            node["controls"] = controls;
            Clickable ok = OkButton(widget.gameObject, out Component label);
            if (ok == null || label == null) node["ok"] = "not found";
            else
            {
                Rect okArt = ArtRect(ok.transform, camera, pass), okHit = HitRect(ok.transform, camera, pass), okText = Drawn(label, camera, pass);
                node["okLabel"] = ProfileFormKit.TextOf(label);
                node["ok"] = Rect4(okArt); node["okHit"] = Rect4(okHit); node["okText"] = Rect4(okText);
                // OK's spot: where its plate sits when the row has not moved it.
                Vector3 here = NativeUiTree.ProjectPoint(ok.transform.position, camera, pass);
                Vector3 home = NativeUiTree.ProjectPoint(ok.transform.parent.TransformPoint(okButton == ok ? okHome : ok.transform.localPosition), camera, pass);
                float spotX = okArt.center.x + home.x - here.x;
                node["okSpotX"] = spotX;
                node["okMoved"] = okButton == ok && !Near(ok.transform.localPosition, okHome);
                if (ChestButton != null)
                {
                    Rect mine = NativeButtonKit.PlankBounds(ChestButton, camera, pass);
                    Component own = NativeButtonKit.LabelOf(ChestButton);
                    Rect letters = own != null ? Drawn(own, camera, pass) : Rect.zero;
                    node["rect"] = Rect4(mine); node["text"] = Rect4(letters);
                    node["gap"] = okArt.xMin - mine.xMax;
                    node["centreOffset"] = (okArt.xMax + mine.xMin) / 2f - spotX;   // 0: the pair is centred on OK's spot
                    node["letterRatio"] = okText.height > 0 && letters.height > 0 ? letters.height / okText.height : 0;   // 1: OK's letter size
                    node["insideFrame"] = frame.width > 0 && mine.xMin >= frame.xMin && okArt.xMax <= frame.xMax;
                    node["overlapsOk"] = Overlaps(mine, okArt);
                }
            }
        }
        catch (Exception error) { node["error"] = error.Message; }
        return node;
    }

    private static JsonList Rect4(Rect rect) => TestControlProtocol.List(new object[] { rect.x, rect.y, rect.width, rect.height });

#endif
}

internal static partial class NativeUIProbe
{
    // #608 cash in rank: the ladder reset to Bronze 10 and the chest paid packs/gold/dust. Re-publish the projected
    // medal, unopened packs, new cards and any newly earned season card back.
    // Each refresh is isolated: one failure can never suppress the others. Lives here, not in NativeShopProjection,
    // so tests/shop's standalone extraction of that file stays free of native-only dependencies.
    internal static void RefreshSeasonCashIn(LocalSeasonCashIn receipt)
    {
        NativeTestControl.AssertMainThread();
        foreach (var refresh in new Action[] { PublishBoosters, PublishMedal,
            () => {
                if (receipt.Cards.Count != 0)
                    AddNativeGrants(NativeUIProjection.ShopGrantCounts(Profile.Collection, receipt.Cards,
                        id => CollectionManager.Get().GetOwnedCount(id, TAG_PREMIUM.NORMAL)));
            },
            // The grant may also unlock a corresponding Core reprint. This refresh includes cosmetics.
            () => { if (receipt.Cards.Count != 0 || receipt.CardBackId != 0) RefreshCoreProgression(); },
            // A cash-in clears any queued rematch offer (the ladder it was matched against is gone), and the open
            // TournamentDisplay must re-read its medal so the Deck Picker's chest and any cached reward list update now.
            LocalLadder.ForgetRematchOffer,
            () => {
                var tournament = TournamentDisplay.Get();
                if (tournament != null) NativeCashInRank.TournamentUpdateTourneyPage?.Invoke(tournament, null);
                var ranked = UnityEngine.Object.FindObjectOfType<RankedPlayDisplay>();
                if (ranked != null) NativeCashInRank.UpdateRewardList?.Invoke(ranked, null);
            } })
            try { refresh(); }
            catch (Exception error) { log?.LogWarning("CASH_IN projection: " + error.Message); }
    }
}
