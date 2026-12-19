// SoloStone Help popup: copy and test-control ids. Pure text (no Unity), so test-control checks it on the Mac.
// Lists features available in the public build.
internal static class NativeHelpText
{
    // Community invite. Invite codes can change: edit only this line (the popup text and Join Discord both read it).
    internal const string DiscordInvite = "discord.gg/e45QgKHmC2";
    internal const string DiscordUrl = "https://" + DiscordInvite;

    internal const string PopupId = "LOCAL_SOLOSTONE_HELP";
    internal const string HomeId = "home.help", DiscordId = "help.discord", CloseId = "help.close";
    internal const string ButtonLabel = "Help", Header = "ABOUT SOLOSTONE", DiscordLabel = "JOIN DISCORD", CloseLabel = "OK";

    // AlertPopup grows with its text: keep it short enough to fit at 1280x720 without scrolling (test-control checks a budget).
    internal const string FreeNotice =
        "SoloStone is a free, community-driven project (github.com/KeyStarr/SoloStone).\n" +
        "It will never cost money or ask for payment — if someone sold this to you, you were scammed and should ask for a refund.";
    internal static readonly string Body = string.Format(BodyFormat, DiscordInvite);
    internal const string BodyFormat =
        FreeNotice + "\n\n" +
        "<b>Constructed</b> Ranked and Casual in Standard, Wild and Classic.\n" +
        "<b>Arena</b> Regular, Classic and Underground.\n" +
        "<b>Solo Adventures</b> Dungeon Run and The Witchwood's Monster Hunt.\n" +
        "<b>Couch Co-op</b> Nefarian Rises! Tavern Brawl for two on one PC.\n" +
        "<b>Collection</b> Feats, gold Shop packs and decks, and dust crafting.\n" +
        "<b>Options</b> Deck Tracker, Phone UI. Try unlocks in Sandbox.\n\n" +
        "Offline mod, not affiliated with Blizzard. Requires your Hearthstone client.\n" +
        "Discord: {0}\n\n" +
        "Have fun. Live life.";

    // Only lane 0 (the owner's own game) opens a browser. Test lanes 1-3 share the owner's desktop, where a browser would
    // pop over the full-screen game: they log the URL instead (dry run). An unknown lane is treated as a test lane.
    internal static bool OpensBrowser(int lane) => lane == 0;

    // Confirm is JOIN DISCORD, cancel is OK (also Escape). Other popups keep their own ids (null here).
    internal static string DialogButtonId(string popupId, string button) =>
        popupId != PopupId ? null : button == "confirm" ? DiscordId : button == "cancel" ? CloseId : null;

    internal static bool IsDialogButtonId(string id) => id == DiscordId || id == CloseId;
}
