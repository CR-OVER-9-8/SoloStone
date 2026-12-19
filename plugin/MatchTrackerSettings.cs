using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

// Global, read every frame: all of them apply at once. Options > Tracker Options has a checkbox for each switch
// plus an Enable All / Disable All toggle (NativeMatchTrackerOptions); the keys are config only. Shared by the in-match overlays
// through MatchOverlay: the deck tracker and the opponent tracker (with its card art, deck stats and mulligan guide), the card chips,
// the secret helper, the attack counters and the turn countdown.
internal sealed class MatchTrackerSettings
{
    private readonly ConfigEntry<bool> deckTracker, attackCounter, turnCountdown, cardArt, deckStats, mulliganGuide, opponentTracker, cardChips, secretHelper, counterChips, cardHistory;
    private readonly ConfigEntry<bool>[] all;
    private readonly ConfigEntry<KeyCode> toggle, statsKey;
    // The deck tracker's size as a percentage of its default (TrackerSizing) and whether it is collapsed to its header. They are
    // saved when a drag ends or the button is clicked, not by Enable All / Disable All.
    private readonly ConfigEntry<int> panelWidth, panelHeight;
    private readonly ConfigEntry<bool> panelMinimized;
    private readonly ConfigEntry<DeckTrackerSide> panelSide;
    internal float PanelWidthShare => TrackerSizing.WidthShare(TrackerSizing.FromPercent(panelWidth.Value));
    internal float PanelHeightShare => TrackerSizing.HeightShare(TrackerSizing.FromPercent(panelHeight.Value));
    internal bool PanelMinimized { get => panelMinimized.Value; set => Save(panelMinimized, value); }
    internal bool PanelOnLeft(bool phone) => TrackerSizing.AnchorsLeft(panelSide.Value, phone);
    // The Options checkboxes write through these setters: each saves at once, and a failed save restores the previous value.
    internal bool DeckTracker { get => deckTracker.Value; set => Save(deckTracker, value); }
    internal bool AttackCounter { get => attackCounter.Value; set => Save(attackCounter, value); }
    internal bool TurnCountdown { get => turnCountdown.Value; set => Save(turnCountdown, value); }
    internal bool CardArt { get => cardArt.Value; set => Save(cardArt, value); }
    internal bool DeckStats { get => deckStats.Value; set => Save(deckStats, value); }
    internal bool MulliganGuide { get => mulliganGuide.Value; set => Save(mulliganGuide, value); }
    internal bool OpponentTracker { get => opponentTracker.Value; set => Save(opponentTracker, value); }
    internal bool CardChips { get => cardChips.Value; set => Save(cardChips, value); }
    internal bool SecretHelper { get => secretHelper.Value; set => Save(secretHelper, value); }
    internal bool CounterChips { get => counterChips.Value; set => Save(counterChips, value); }
    internal bool CardHistory { get => cardHistory.Value; set => Save(cardHistory, value); }
    // Any of the overlays that need the match's game: all but the turn countdown.
    internal bool AnyTracker => DeckTracker || AttackCounter || OpponentTracker || CardChips || SecretHelper || CounterChips || CardHistory || MulliganGuide;
    // Whether any Tracker Options toggle is on, for the Enable All / Disable All master button.
    internal bool AnyEnabled => all.Any(entry => entry.Value);
    private readonly ConfigFile file;
    internal KeyCode Toggle => toggle.Value;
    internal KeyCode StatsKey => statsKey.Value;

    internal MatchTrackerSettings(ConfigFile file)
    {
        this.file = file;
        deckTracker = file.Bind("Display", "DeckTracker", false,
            "In a match, list the cards still in your deck, from what you have seen leave it and go into it. Off by default. Also in Options > Tracker Options.");
        attackCounter = file.Bind("Display", "AttackCounter", false,
            "In a match, show beside each hero how much it can still attack for this turn, or could on its next turn. Off by default. Also in Options > Tracker Options.");
        turnCountdown = file.Bind("Display", "TurnCountdown", false,
            "In a match with the Turn Timer option on, show the time left in each turn above the End Turn button. Off by default. Also in Options > Tracker Options (Countdown).");
        toggle = file.Bind("Display", "DeckTrackerKey", KeyCode.T,
            "The key that hides and shows the deck tracker, attack counters and turn countdown during a match.");
        cardArt = file.Bind("Display", "CardArt", false,
            "Show each card's art in the deck tracker's rows. Off by default. Also in Options > Tracker Options.");
        deckStats = file.Bind("Display", "DeckStats", false,
            "Show the deck's record under the deck tracker's title, and let the stats key add each card's win rates. Off by default. Also in Options > Tracker Options.");
        mulliganGuide = file.Bind("Display", "MulliganGuide", false,
            "During the mulligan, show under each card how often you kept it and your win rate with it in your opening hand. Off by default. Also in Options > Tracker Options.");
        opponentTracker = file.Bind("Display", "OpponentTracker", false,
            "In a match, list the opponent's cards you have seen: played, summoned, revealed or discarded from their deck, and the ones they created. Off by default. Also in Options > Tracker Options.");
        cardChips = file.Bind("Display", "CardChips", false,
            "In a match, put a chip under each card in the opponent's hand: a letter for how it came (T drawn at the start of a turn, D drawn by a card, C created, R returned, K kept, M from the mulligan) and the round, red when it is Temporary. Hover a chip for more. Off by default. Also in Options > Tracker Options (Hand Chips).");
        counterChips = file.Bind("Display", "CounterChips", false,
            "In a match, put a chip on a hero power with how many times it was Imbued, and beside a quest or other counter with its progress. Off by default. Also in Options > Tracker Options.");
        cardHistory = file.Bind("Display", "CardHistory", false,
            "In a match, hovering a card that resurrects minions, recasts spells or repeats Battlecries shows the cards it would draw on, at 40% size. Off by default. Also in Options > Tracker Options.");
        secretHelper = file.Bind("Display", "SecretHelper", false,
            "In a match, while the opponent has a hidden Secret, list the Secrets their class could have beside their hero and dim the ones your plays have ruled out. Hover a name for its text. Off by default. Also in Options > Tracker Options.");
        statsKey = file.Bind("Display", "DeckStatsKey", KeyCode.S,
            "The key that shows and hides the card win rates in the deck tracker during a match.");
        panelWidth = file.Bind("Display", "DeckTrackerWidthPercent", 100,
            "The deck tracker's width as a percentage of its full width (50 to 100). During a match, drag the handle in the upper corner nearest the center of the screen.");
        panelHeight = file.Bind("Display", "DeckTrackerHeightPercent", 100,
            "The deck tracker's height as a percentage of its full height (75 to 100). During a match, drag the handle in the upper corner nearest the center of the screen. The card list scrolls when the tracker is shorter.");
        panelMinimized = file.Bind("Display", "DeckTrackerMinimized", false,
            "Collapse the deck tracker to its title bar or restore it using the button in the upper corner nearest the edge of the screen.");
        panelSide = file.Bind("Display", "DeckTrackerSide", DeckTrackerSide.Auto,
            "Auto places the deck tracker on the left in Phone UI and on the right in Desktop UI. Left and Right set an explicit side.");
        all = new[] { turnCountdown, deckTracker, attackCounter, cardArt, deckStats, mulliganGuide, opponentTracker, cardChips, secretHelper, counterChips, cardHistory };
    }

    internal void SetAll(bool value)
    {
        bool[] previous = all.Select(entry => entry.Value).ToArray();
        bool automatic = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            foreach (var entry in all) entry.Value = value;
            try { file.Save(); }
            catch
            {
                for (int i = 0; i < all.Length; i++) all[i].Value = previous[i];
                throw;
            }
        }
        finally { file.SaveOnConfigSet = automatic; }
    }

    // Saves the deck tracker's size (shares of its default, clamped) in one write; a failed save restores both.
    internal void SetPanelSize(float widthShare, float heightShare)
    {
        int width = TrackerSizing.ToPercent(TrackerSizing.WidthShare(widthShare)), height = TrackerSizing.ToPercent(TrackerSizing.HeightShare(heightShare));
        int previousWidth = panelWidth.Value, previousHeight = panelHeight.Value;
        if (width == previousWidth && height == previousHeight) return;
        bool automatic = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            panelWidth.Value = width; panelHeight.Value = height;
            try { file.Save(); }
            catch { panelWidth.Value = previousWidth; panelHeight.Value = previousHeight; throw; }
        }
        finally { file.SaveOnConfigSet = automatic; }
    }

    private void Save<T>(ConfigEntry<T> entry, T value)
    {
        T previous = entry.Value;
        bool automatic = file.SaveOnConfigSet;
        try
        {
            file.SaveOnConfigSet = false;
            entry.Value = value;
            try { file.Save(); }
            catch { entry.Value = previous; throw; }
        }
        finally { file.SaveOnConfigSet = automatic; }
    }
}
