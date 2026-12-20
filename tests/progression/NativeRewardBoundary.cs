using System.Reflection;

// The generated half runs retail-facing production callbacks. Here Unity objects, reward data and dialogs stand in
// for the client. The profile, receipt summary, saved acknowledgement and collection-delta logic are real.
internal static partial class NativeRewardBoundary
{
    internal static void Reveal(LocalProfile profile, LocalMatchRecord match, Action<string> refresh = null)
    {
        Start(profile, match, refresh);
        if (match.BonusCardBackId != 0)
        {
            var back = new CardBackRewardData(match.BonusCardBackId);
            Check(rewards.Any(reward => SameReward(back, reward)) && !SameReward(back, new CardBackRewardData(0)),
                "native card back comparison checks the saved back ID");
        }
        else
        {
            var card = new CardRewardData(match.BonusCardId ?? match.BonusHeroSkinId, TAG_PREMIUM.NORMAL, 1);
            Check(rewards.Any(reward => SameReward(card, reward))
                && !SameReward(card, card with { CardID = "OTHER_CARD" })
                && !SameReward(card, card with { Premium = TAG_PREMIUM.GOLDEN })
                && !SameReward(card, card with { Count = 2 }),
                "native card comparison checks the saved card or skin ID, quality and count");
        }
        var owner = display;
        int token = generation;
        var actors = rewards.Select(_ => new GameObject()).ToArray();

        for (int i = 0; i < rewards.Count; i++)
        {
            ObserveRewardActor(owner, rewards[i], i, ref actors[i]);
            ObserveRewardOpened(owner, i, ref actors);
        }
        ObserveRewardDoneReady(owner);
        Check(phase == LocalRewardPhase.DoneReady && !detailsPopup && DialogManager.Get().Current == null,
            "all reward types reach native Done without fallback");
        Check(profile.PendingRewardPresentation?.Id == match.Id, "reveal leaves the saved receipt pending");
        bool handled = false;
        var season = RewardBoxesDisplay.Current = new RewardBoxesDisplay();
        var foreign = new RewardBoxesDisplay();
        NativeCashInRank.ShowingSeasonBoxes = true;
        Check(BeforeRewardNavigateBack(foreign, ref handled) && !foreign.Fading, "unrelated reward navigation passes through");
        Check(BeforeRewardNavigateBack(season, ref handled) && season.Fading && phase == LocalRewardPhase.DoneReady,
            "Escape on season Done starts its own fade without touching the match receipt");
        NativeCashInRank.ShowingSeasonBoxes = false;
        RewardBoxesDisplay.Current = null;
        Check(BeforeRewardNavigateBack(owner, ref handled) && phase == LocalRewardPhase.Closing,
            "native Done starts closing the reward display");
        CompleteAfterFade(match.Id, token, owner);
        CompleteAfterFade(match.Id, token, owner);
        Check(ackState == "committed" && profile.PendingRewardPresentation == null
            && routes == 1 && owner.gameObject.Destroyed, "native fade acknowledges and routes exactly once");
    }

    internal static void FailedReveal(LocalProfile profile, LocalMatchRecord match)
    {
        Start(profile, match, null);
        var owner = display;
        GameObject missingActor = null;
        ObserveRewardActor(owner, rewards[0], 0, ref missingActor);
        var popup = DialogManager.Get().Current;
        int token = generation;
        Fallback("Native Done appeared before every requested reward opened.");
        Check(popup != null && popup == DialogManager.Get().Current && token == generation && owner.gameObject.Destroyed,
            "a repeated fallback keeps the original popup and callback generation");
        popup.m_responseCallback(AlertPopup.Response.CANCEL, null);
        Check(profile.PendingRewardPresentation == null && routes == 1, "original fallback callback still acknowledges and routes");
    }

    private static void Start(LocalProfile profile, LocalMatchRecord match, Action<string> refresh)
    {
        NativeUIProbe.RewardProfile = profile;
        refreshOwnership = refresh ?? (_ => { });
        var summary = LocalRewardPresentation.Summary(match, profile);
        rewards = RewardItems(summary, match.RewardVersion);
        display = new RewardBoxesDisplay();
        matchId = match.Id;
        summaryBody = summary.Body;
        generation++;
        phase = LocalRewardPhase.Revealing;
        ackState = "pending";
        fallbackPopup = detailsPopup = false;
        createdMask = openedMask = routes = 0;
        DialogManager.Get().Current = null;
        NativeResultsUI.Complete = false;
    }

    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    private static RewardBoxesDisplay display;
    private static List<RewardData> rewards;
    private static LocalRewardPhase phase;
    private static string matchId, summaryBody, ackState, ackRetryReason, fallbackReason, prefabState, placementFacts, actorFacts = "none";
    private static int generation, createdMask, openedMask, routes;
    private static float doneReadyAt;
    private static bool detailsPopup, fallbackPopup;
    private static Camera placedCamera;
    private static readonly Log log = new();
    private static readonly object rematchButton = null;
    private static Action<string> refreshOwnership;

    private static void RetireRevealButton() { }
    private static void RetireDetailedButton() { }
    private static void ReleaseInputCamera() { }
    private static void DropDone(Button _, Camera __) { }
    private static string RevealedOffScreen(RewardBoxesDisplay _, Camera __) => null;
    private static bool RematchOffered(string _) => false;
    private static void AttachRematchButton(RewardBoxesDisplay _) { }
    private static void AttachDetailedButton(RewardBoxesDisplay _, int __, int ___) { }
    private static void ForgetNavigation(RewardBoxesDisplay _) { }
    private static void FinishRoute(string _, ArenaMode? __) => routes++;
    private static void BeginAnimation(string _) => throw new InvalidOperationException("Unexpected fallback retry.");
    private static void ShowAckRetry(string _, string reason) => throw new InvalidOperationException(reason);
    private static bool BoosterActorAvailable(int _) => true;
    private static MethodInfo Required(Type type, string name) => type.GetMethod(name);

    private sealed class Camera { }
    private sealed class Transform { internal float localScale = 1; }
    private sealed class Button { internal readonly Transform transform = new(); }
    private sealed class Log
    {
        internal void LogError(string message) => throw new InvalidOperationException(message);
        internal void LogWarning(string message) { }
    }
    private static class Time { internal static float realtimeSinceStartup => 0; }
    private sealed class GameObject
    {
        internal bool Destroyed;
        internal bool activeSelf => !Destroyed;
        internal int GetInstanceID() => GetHashCode();
    }
    private static class UnityEngine
    {
        internal static class Object { internal static void Destroy(GameObject obj) => obj.Destroyed = true; }
    }
    private static class NativeCashInRank { internal static bool ShowingSeasonBoxes; }
    private sealed class RewardBoxesDisplay
    {
        internal static RewardBoxesDisplay Current;
        internal static RewardBoxesDisplay Get() => Current;
        internal bool Fading;
        internal readonly GameObject gameObject = new();
        internal readonly Button m_DoneButton = new();
        public void FadeFullscreenEffectsOut() => Fading = true;
    }
    private static class AlertPopup
    {
        internal enum ResponseDisplay { CONFIRM_CANCEL }
        internal enum Response { CONFIRM, CANCEL }
        internal sealed class PopupInfo
        {
            internal string m_id, m_headerText, m_text, m_confirmText, m_cancelText;
            internal bool m_showAlertIcon, m_keyboardEscIsCancel;
            internal ResponseDisplay m_responseDisplay;
            internal Action<Response, object> m_responseCallback;
        }
    }
    private sealed class DialogManager
    {
        private static readonly DialogManager instance = new();
        internal AlertPopup.PopupInfo Current;
        internal static DialogManager Get() => instance;
        internal bool ShowUniquePopup(AlertPopup.PopupInfo popup) { Current = popup; return true; }
    }
    private static class NativeUIProbe
    {
        internal static LocalProfile RewardProfile;
        internal static void RefreshCoreProgression(string bonusCardId) => refreshOwnership(bonusCardId);
    }
    private static class NativeResultsUI
    {
        internal static bool Complete;
        internal const string Diagnostics = "test receipt";
        internal static void BoxesCompleted() => Complete = true;
        internal static bool TryAcknowledgeAndRoute(string id, Action ack, Action<Exception> failed, Action<ArenaMode?> route)
        {
            if (!Complete || NativeUIProbe.RewardProfile.PendingRewardPresentation?.Id != id) return false;
            try { ack(); }
            catch (Exception error) { failed(error); return true; }
            route(null);
            return true;
        }
    }
    private enum TAG_PREMIUM { NORMAL, GOLDEN }
    private abstract record RewardData
    {
        internal string RewardType => GetType().Name;
    }
    private sealed record GoldRewardData(int Amount) : RewardData;
    private sealed record ArcaneDustRewardData(int Amount) : RewardData;
    private sealed record BoosterPackRewardData(int Id, int Count) : RewardData;
    private sealed record CardRewardData(string CardID, TAG_PREMIUM Premium, int Count) : RewardData;
    private sealed record CardBackRewardData(int CardBackID) : RewardData;
    private static class NativeClientApi
    {
        internal static CardRewardData CardReward(string id, TAG_PREMIUM premium, int count) => new(id, premium, count);
    }
}
