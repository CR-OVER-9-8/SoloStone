using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using UnityEngine;
using static MatchOverlay;

// The match tracker, IMGUI overlays during a match. The deck tracker defaults to the right on desktop and left on Phone UI,
// listing the cards still in the player's deck (DeckTrackerRows), each row over the card's art from the game's own deck lists
// (CardArt). It reads only what the player has seen: OwnDeckLedger's observations of the player's own side. With Deck Stats on,
// the deck's record from the profile sits under the title, and the stats key adds each card's win rates (DeckStats); during the
// mulligan the mulligan guide shows under each offered card how often it was kept and the win rate with it in the opening hand.
// The attack counters (off by default): a number beside each hero (AttackCounter), from the public board. The list and the
// counters refresh only when the native board has settled (ClientBridge.BoardSettled), so a draw never leaves the list, and an
// attack never changes a counter, before its animation shows it. Before the first refresh the deck tracker shows the chosen
// decklist. The overlays only read: the toggle key (MatchOverlay) hides them. The deck tracker alone takes input, on its own panel: a handle
// in its upper inside corner resizes it, the outside button collapses it to its title bar, and a list taller than the panel scrolls. Size and
// minimized state are saved in the plugin's config (MatchTrackerSettings). Every path fails closed: an
// error disables them for the session with one warning.
// The opponent tracker: a panel opposite the deck tracker listing the opponent's cards the player has seen (OpponentTrackerRows), from the
// engine's history as the player's fair view shows it (HistoryFacts.ProjectForFairView, the view the NPC plays from, here for the
// player's side): played, summoned, discarded and otherwise revealed cards from their starting deck, then the cards they created and
// played. A Secret stays hidden until it is revealed; nothing in their hand or deck shows. Under the name: their class; the last
// line: their hand and deck counts, as on the deck tracker's. It fails closed on its own: an error turns only the opponent tracker off for the session.
// The card chips (NativeCardChips), the secret helper (NativeSecretHelper) and the card history (NativeCardHistory) refresh and draw with them.
internal static class NativeMatchTracker
{
    private static MatchTrackerSettings settings;
    private static ManualLogSource log;
    private static bool failed;
    private static NativeMatch tracked;
    private static int observedHistory = -1;
    // Which trackers the last refresh filled: a tracker switched on mid-match must not wait for the next engine event.
    private static int observedTrackers;
    private static string lastSummary;
    private static DeckTrackerView view;
    // The deck's stats over its earlier matches (this one is still pending), and the line under the title.
    private static DeckStats stats;
    private static string recordLine;
    // The attack counters: friendly and opposing, and where each hero is on screen (GUI coordinates, empty when unknown).
    private static int friendlyAttack = -1, opposingAttack = -1;
    // Cards in the player's hand, for the line at the bottom of the deck tracker.
    private static int friendlyHand;
    private static Rect friendlyHero, opposingHero;
    private static int heroesFrame = -100;
    // The opponent tracker: what the player has seen of the opponent's cards, and the panel's header.
    private static OpponentTrackerView opponent;
    private static bool opponentFailed;
    private static string opponentName = "Opponent", opponentTitle = "Opponent", opponentClass = "";
#if ENGINE_SOURCE
    private static OwnDeckLedger ledger;
#endif

    internal static void Initialize(ManualLogSource logger) { log = logger; settings = MatchOverlay.Settings; NativeCardChips.Initialize(logger); NativeSecretHelper.Initialize(logger); NativeCardHistory.Initialize(logger); NativeTrackerPreview.Initialize(logger); }

    // Called from OfflineProbe.Update, once per frame.
    internal static void Tick()
    {
        NativeCardHistory.Sweep();
        NativeTrackerPreview.Sweep();
        if (failed || settings == null) return;
        try
        {
            var match = ClientBridge.CurrentMatch;
            var game = match?.Game;
            if (!settings.AnyTracker || game == null || !MatchOverlay.InMatch()) { Forget(); return; }
            if (!ReferenceEquals(match, tracked))
            {
                Forget(); tracked = match;
                deckName = string.IsNullOrWhiteSpace(match.PlayerDeckName) ? "Deck" : match.PlayerDeckName.Trim();
                view = DeckTrackerRows.Decklist(game.Player1.DeckCards.Select(c => c.Id).ToList(), Describe);
                friendlyHand = game.Player1.HandZone?.Count ?? 0;
#if ENGINE_SOURCE
                string startingClass = game.Player2?.BaseClass.ToString();
#else
                string startingClass = game.Player2?.Hero?.Card?.Class.ToString();
#endif
                LoadStats(startingClass);
                opponentName = string.IsNullOrWhiteSpace(match.OpponentName) ? "Opponent" : match.OpponentName.Trim();
                opponentClass = DeckStatsText.ClassName(startingClass);
                opponent = OpponentTrackerRows.Build(null, null, game.Player2?.HandZone?.Count ?? 0, game.Player2?.DeckZone?.Count ?? 0, Describe);
            }
#if ENGINE_SOURCE
            if (settings.AttackCounter && Time.frameCount - heroesFrame >= 30) { heroesFrame = Time.frameCount; PlaceHeroes(); }
            int history = game.PowerHistory?.Full?.Count ?? 0;
            int trackers = (settings.DeckTracker ? 1 : 0) | (settings.OpponentTracker ? 2 : 0) | (settings.CardChips ? 4 : 0) | (settings.SecretHelper ? 8 : 0) | (settings.CounterChips ? 16 : 0);
            if (trackers != observedTrackers) { observedTrackers = trackers; observedHistory = -1; }
            if (history == observedHistory || !ClientBridge.BoardSettled()) return;
            bool friendlyTurn = game.CurrentPlayer == game.Player1;
            friendlyAttack = AttackCounter.For(game.Player1, friendlyTurn);
            friendlyHand = game.Player1.HandZone?.Count ?? 0;
            opposingAttack = AttackCounter.For(game.Player2, !friendlyTurn);
            if (settings.DeckTracker)
            {
                ledger = OwnDeckLedger.Observe(game, game.Player1, ledger, shared: false);
                var known = ledger.Track(game, game.Player1);
                view = DeckTrackerRows.Build(game.Player1.DeckCards.Select(c => c.Id), known.Known, known.Unknown, known.UnseenRemoved, known.Remaining, Describe);
            }
            if (settings.OpponentTracker && !opponentFailed) ObserveOpponent(game, match);
            if (settings.CardChips || settings.CounterChips) NativeCardChips.Observe(game, match, settings.CardChips, settings.CounterChips); else NativeCardChips.Forget();
            if (settings.SecretHelper) NativeSecretHelper.Observe(game); else NativeSecretHelper.Forget();
            observedHistory = history;
            string summary = view?.Summary ?? "off";
            summary += " attack=" + friendlyAttack + "/" + opposingAttack;
            if (summary != lastSummary) { lastSummary = summary; log.LogInfo("DECK_TRACKER " + summary); }
            string seen = settings.OpponentTracker ? opponent?.Summary : null;
            if (seen != null && seen != lastOpponent) { lastOpponent = seen; log.LogInfo("OPPONENT_TRACKER " + seen); }
#endif
        }
        catch (Exception error) { Fail(error); }
    }

#if ENGINE_SOURCE
    private static string lastOpponent;

    // The opponent's cards as the player's fair view of the history shows them. The fair view keeps a fact's card only when the
    // player saw it, and hides the entity of a card now in a hidden zone; the same fact in the full history (matched by sequence)
    // gives the entity, which says whether the card was in the opponent's starting deck. Entity ids are public in the client too.
    private static void ObserveOpponent(SabberStoneCore.Model.Game game, NativeMatch match)
    {
        try
        {
            var them = game.Player2;
            var full = new Dictionary<long, SabberStoneCore.Model.HistoryCardFact>();
            foreach (var fact in game.HistoryFacts.Query.Events<SabberStoneCore.Model.HistoryCardFact>()) full[fact.Sequence] = fact;
            var fair = game.HistoryFacts.ProjectForFairView(game, game.Player1.PlayerId);
            var revealed = new Dictionary<int, string>();
            var created = new Dictionary<int, string>(); // by entity: a created card played twice is still one card
            foreach (var fact in fair.Query.Events<SabberStoneCore.Model.HistoryCardFact>())
            {
                if (!fact.DefinitionKnown || !full.TryGetValue(fact.Sequence, out var source)) continue;
                var card = SabberStoneCore.Model.Cards.FromAssetId(fact.DbfId);
                if (card == null || card.Id == "GAME_005" || card.Type == SabberStoneCore.Enums.CardType.HERO_POWER
                    || card.Type == SabberStoneCore.Enums.CardType.ENCHANTMENT) continue;
                // Flare sends face-down Secrets to the graveyard without showing their identity,
                // whereas public discards (e.g. Orb of Destruction) and steals to Player1 (e.g. Kezan Mystic) do reveal it.
                if (card.IsSecret && !card.IsQuest && !(fact is SabberStoneCore.Model.CardDiscardedFact)
                    && (!game.IdEntityDic.TryGetValue(source.EntityId, out var entity)
                        || entity[SabberStoneCore.Enums.GameTag.REVEALED] == 0
                            && entity.Controller != game.Player1
                            && !game.HistoryFacts.Query.Transfers().Any(t => t.EntityId == source.EntityId && t.ControllerId == game.Player1.Id))) continue;
                if (match.OpponentStartedWith(source.EntityId)) { if (!revealed.ContainsKey(source.EntityId)) revealed[source.EntityId] = card.Id; }
                else if (fact is SabberStoneCore.Model.CardPlayedFact && fact.ControllerId == them.Id && !created.ContainsKey(source.EntityId)) created[source.EntityId] = card.Id;
            }
            opponent = OpponentTrackerRows.Build(revealed.Values, created.Values, them.HandZone.Count, them.DeckZone.Count, Describe);
        }
        catch (Exception error)
        {
            opponentFailed = true; opponent = null;
            log?.LogWarning("OPPONENT_TRACKER off for the session: " + error);
        }
    }
#endif

    // The deck's record and card rates from the profile's settled matches. A profile that can't answer leaves the tracker without
    // stats, not off.
    private static void LoadStats(string opponentClass)
    {
        stats = null; recordLine = null;
        try
        {
            var profile = LocalLadder.Profile;
            string deck = profile?.Pending?.Deck;
            if (profile == null || deck == null) return;
            stats = profile.DeckStatsFor(deck);
            string against = DeckStatsText.Against(opponentClass, stats.Against(opponentClass));
            recordLine = DeckStatsText.Record(stats.Wins, stats.Losses) + (against == null ? "" : "   " + against);
            log.LogInfo("DECK_STATS deck=" + deck + " record=" + stats.Wins + "-" + stats.Losses + " tracked=" + stats.TrackedGames
                + " cards=" + stats.Cards.Count + " opponent=" + opponentClass);
        }
        catch (Exception error) { stats = null; recordLine = null; log.LogWarning("DECK_STATS unavailable for this match: " + error.Message); }
    }

    private static void Forget()
    {
        if (tracked == null) return;
        CardArt.Clear();
        tracked = null; view = null; observedHistory = -1; lastSummary = null; measuredView = null; drawnWidth = 0f; deckName = title = "Deck";
        panelShown = resizing = scrollDragging = false; listScroll = 0f; fittedWidth = -1f;
        stats = null; recordLine = null;
        opponent = null; opponentName = opponentTitle = "Opponent"; opponentClass = ""; measuredOpponent = null; opponentWidth = 0f;
        NativeCardChips.Forget();
        NativeSecretHelper.Forget();
        NativeCardHistory.Forget();
#if ENGINE_SOURCE
        lastOpponent = null;
#endif
        friendlyAttack = opposingAttack = -1; friendlyHero = opposingHero = Rect.zero; heroesFrame = -100;
#if ENGINE_SOURCE
        ledger = null;
#endif
    }

    // Each hero portrait's rendered bounds, flipped to GUI coordinates (top-left origin).
    private static void PlaceHeroes()
    {
        var state = GameState.Get();
        friendlyHero = HeroRect(state?.GetFriendlySidePlayer()); opposingHero = HeroRect(state?.GetOpposingSidePlayer());
    }

    private static Rect HeroRect(Player player)
    {
        var actor = player?.GetHero()?.GetCard()?.GetActor();
        if (actor == null || !actor.gameObject.activeInHierarchy) return Rect.zero;
        // The portrait mesh only: the whole actor's renderers reach far beyond it (the friendly hero's measured to mid-board).
        return MatchOverlay.GuiRect(actor.GetMeshRenderer(), actor.gameObject.layer);
    }

    private static DeckTrackerRows.Card Describe(string id)
    {
        var card = SabberStoneCore.Model.Cards.FromId(id);
        return new DeckTrackerRows.Card { Name = card?.Name ?? id, Cost = card?.Cost ?? 0, Legendary = card?.Rarity == SabberStoneCore.Enums.Rarity.LEGENDARY };
    }

    private static void Fail(Exception error)
    {
        failed = true; view = null; friendlyAttack = opposingAttack = -1;
        try { CardArt.Clear(); } catch (Exception) { }
        try { NativeTrackerPreview.Clear(); } catch (Exception) { }
        log?.LogWarning("MATCH_TRACKER disabled for the session: " + error);
    }

    // Drawing. Sizes are shares of the screen height, like the brand label; rows shrink to fit a long list.
    private sealed class StyleSet
    {
        internal GUIStyle Name, Number, Header, Note, Small;
        internal readonly Dictionary<string, float> TileNameWidths = new Dictionary<string, float>();
    }
    private static readonly Dictionary<int, StyleSet> stylesByRow = new Dictionary<int, StyleSet>();
    private static StyleSet activeStyles;
    private static GUIStyle name => activeStyles.Name;
    private static GUIStyle number => activeStyles.Number;
    private static GUIStyle header => activeStyles.Header;
    private static GUIStyle note => activeStyles.Note;
    private static GUIStyle small => activeStyles.Small;
    private static int styleRow;
    private static Texture2D panel, badge, zeroBadge, fade, tile, countBox;
    internal static readonly Color PanelColor = new Color(.05f, .06f, .09f, .78f);
    // Rows are tiles a little taller than a line of text, so the card art reads; a long list shrinks them to fit.
    internal const float RowShare = .034f, WidthRows = 8f, MaxWidthRows = 11.5f, TopShare = .075f, BottomShare = .9f, MarginShare = .012f;
    // Text and the stats header are sized from this share of the screen, not from the taller tiles.
    internal const float TextShare = .026f;
    // Card art fills the right part of a tile, between the name's start and the count box, fading out towards the cost badge; the
    // stats columns are this many text lines wide.
    internal const float ArtStart = .28f, FadeShare = .5f, ColumnRows = 2.4f, StatsLine = .9f, TileGap = .08f;
    internal static readonly Color TileColor = new Color(.08f, .09f, .12f, 1f);
    internal static readonly string[] ColumnNames = { "Mulligan", "Drawn", "Played" };
    // The panel is as wide as its longest name needs, between WidthRows and MaxWidthRows rows; measured once per list and size.
    private static DeckTrackerView measuredView;
    private static int measuredRow;
    private static float nameWidth, drawnWidth;
    internal static float PanelWidth(int height) => panelShown && panelRect.width > 0 ? panelRect.width : drawnWidth > 0 ? drawnWidth : height * RowShare * WidthRows;
    // The header names the chosen deck; a name too long for the widest panel ends in an ellipsis.
    private static string deckName = "Deck", title = "Deck";

    private static string Fit(string text, float width, GUIStyle style)
    {
        if (Measure(text, style).x <= width) return text;
        for (int length = text.Length - 1; length > 0; length--)
        {
            string cut = text.Substring(0, length).TrimEnd() + "…";
            if (Measure(cut, style).x <= width) return cut;
        }
        return "…";
    }

    // Called from OfflineProbe.OnGUI. Everything is drawn on Repaint; the deck tracker also takes input (HandleInput) on the
    // mouse and wheel events, against the rectangles its last repaint stored.
    internal static void Draw()
    {
        // Unity can repaint while the startup client check is still waiting to initialize gameplay.
        if (settings == null || failed) return;
        if (MatchOverlay.Hidden) { panelShown = false; resizing = scrollDragging = false; return; }
        var type = Event.current.type;
        if (type != EventType.Repaint)
        {
            try { HandleInput(); } catch (Exception error) { Fail(error); }
            return;
        }
        try
        {
            panelShown = false;
            if (settings.AttackCounter) { Counter(friendlyHero, friendlyAttack, false); Counter(opposingHero, opposingAttack, true); }
            hoveredId = null;
            if (settings.OpponentTracker && !opponentFailed) DrawOpponent();
            if (settings.CardChips || settings.CounterChips) NativeCardChips.Draw();
            if (settings.CardHistory) NativeCardHistory.Draw();
            if (settings.SecretHelper) NativeSecretHelper.Draw();
            if (settings.MulliganGuide && stats != null) MulliganGuide();
            if (!settings.DeckTracker || view == null) { resizing = scrollDragging = false; return; }
            bool statsShown = settings.DeckStats && stats != null, columns = statsShown && MatchOverlay.StatsShown;
            int height = Screen.height, width = Screen.width;
            int lines = view.Rows.Count + (view.Unknown > 0 ? 1 : 0);
            float extra = (statsShown ? StatsLine : 0f) + (columns ? StatsLine * 2 : 0f) + (view.UnseenRemoved > 0 ? 1f : 0f) + 1f;
            float top = height * TopShare, available = height * BottomShare - top;
            // `line` sizes text and the header lines, `row` the card tiles; a long list shrinks the tiles first, then the text.
            float line = height * TextShare;
            float row = Mathf.Min(height * RowShare, (available - line * (1.6f + extra)) / Mathf.Max(1, lines));
            line = Mathf.Min(line, row);
            if (row < height * TextShare * .75f) { row = available / (lines + 1.6f + extra); line = row; }
            Styles(Mathf.Max(8, Mathf.RoundToInt(line)));
            float pad = line * .35f;
            // The header's title keeps clear of the resize handle and the minimize button.
            float handleSize = line * .8f, buttonSize = line * 1.1f, headerRoom = handleSize + pad + buttonSize;
            if (!ReferenceEquals(measuredView, view) || measuredRow != styleRow)
            {
                nameWidth = view.Unknown > 0 ? Measure("Unknown card", name).x : 0f;
                foreach (var entry in view.Rows) nameWidth = Mathf.Max(nameWidth, Measure(entry.Name, name).x);
                // Row(): cost badge, a gap, the name, then the count column. The header: the deck's name. The last line: the counts.
                float needed = Mathf.Max(pad * 2 + row * .86f + line * .35f + nameWidth + row * 1.2f,
                    pad * 2 + headerRoom + Measure(deckName, header).x, pad * 2 + Measure(Counts(10, 99), name).x);
                drawnWidth = Mathf.Clamp(needed, height * RowShare * WidthRows, height * RowShare * MaxWidthRows);
                measuredView = view; measuredRow = styleRow;
                fittedWidth = -1f;
            }
            // The default size is the panel's full size: also its maximum. The player's size is a share of it.
            float column = line * ColumnRows;
            float defaultWidth = drawnWidth + (columns ? column * ColumnNames.Length : 0f);
            float headerHeight = pad + line * (1.3f + (statsShown ? StatsLine : 0f) + (columns ? StatsLine : 0f));
            float footerHeight = pad + line * ((view.UnseenRemoved > 0 ? 1f : 0f) + (columns ? StatsLine : 0f) + 1f);
            float defaultHeight = headerHeight + footerHeight + lines * row;
            float widthShare = resizing ? dragWidthShare : settings.PanelWidthShare, heightShare = resizing ? dragHeightShare : settings.PanelHeightShare;
            bool minimized = settings.PanelMinimized;
            float panelWidth = TrackerSizing.Size(defaultWidth, widthShare, TrackerSizing.MinWidthShare);
            float restoredHeight = TrackerSizing.Size(defaultHeight, heightShare, TrackerSizing.MinHeightShare);
            bool left = settings.PanelOnLeft(UniversalInputManager.UsePhoneUI);
            float x = TrackerSizing.PanelX(width, panelWidth, height * MarginShare, left);
            float panelTop = top + defaultHeight - restoredHeight;
            float panelHeight = minimized ? pad * 2 + line * 1.3f : restoredHeight;
            var panelArea = new Rect(x, panelTop, panelWidth, panelHeight);
            float scale = panelWidth / defaultWidth;
            float columnWidth = column * scale, listWidth = panelWidth - pad * 2 - (columns ? columnWidth * ColumnNames.Length : 0f);
            float titleWidth = panelWidth - pad * 2 - headerRoom;
            if (!Mathf.Approximately(fittedWidth, titleWidth)) { fittedWidth = titleWidth; title = Fit(deckName, titleWidth, header); }
            GUI.DrawTexture(panelArea, panel);
            float y = panelTop + pad, inner = panelWidth - pad * 2;
            Text(new Rect(x + pad * 2 + (left ? buttonSize : handleSize), y, titleWidth, line * 1.3f), title, header, Align.Left);
            float handleWidth = handleSize + pad * 2;
            float handleX = TrackerSizing.CornerX(x, panelWidth, handleWidth, right: left);
            var buttonArea = new Rect(TrackerSizing.CornerX(x + pad, inner, buttonSize, right: !left),
                y + (line * 1.3f - buttonSize) / 2f, buttonSize, buttonSize);
            GUI.DrawTexture(buttonArea, countBox);
            Text(buttonArea, minimized ? "+" : "–", number, Align.Center);
            minimizeRect = buttonArea;
            handleRect = minimized ? Rect.zero : new Rect(handleX, panelTop, handleWidth, handleWidth);
            if (!minimized) Grip(handleX + pad, panelTop + pad, handleSize, right: left);
            panelOnLeft = left;
            panelShown = true; panelRect = panelArea; shownDefaultWidth = defaultWidth; shownDefaultHeight = defaultHeight;
            scrollStep = line * .9f; listRect = Rect.zero; listContent = 0f;
            if (minimized) { dragScrollTrack = Rect.zero; Preview(panelArea, !left); return; }
            y += line * 1.3f;
            if (statsShown)
            {
                Text(new Rect(x + pad, y, inner, line * StatsLine), recordLine ?? "", small, Align.Left);
                y += line * StatsLine;
            }
            float columnsX = pad + listWidth;
            if (columns)
            {
                for (int i = 0; i < ColumnNames.Length; i++)
                    Text(new Rect(x + columnsX + columnWidth * i, y, columnWidth, line * StatsLine), ColumnNames[i], small, Align.Center);
                y += line * StatsLine;
            }
            // The list scrolls between the header and the footer when the panel is shorter than it.
            float viewHeight = Mathf.Max(0f, panelHeight - headerHeight - footerHeight);
            listContent = lines * row;
            listScroll = TrackerSizing.ClampScroll(listScroll, listContent, viewHeight);
            var list = new Rect(x, y, panelWidth, viewHeight);
            listRect = list; listViewHeight = viewHeight;
            globalMouse = Event.current.mousePosition;
            GUI.BeginGroup(list, new GUIContent(), emptyStyle = emptyStyle ?? new GUIStyle());
            try
            {
                float ly = -listScroll;
                foreach (var entry in view.Rows)
                {
                    if (ly + row > 0 && ly < viewHeight)
                    {
                        Row(pad, ly, listWidth, row, entry.Id, entry.Cost.ToString(), entry.Name, entry.Count, entry.Legendary);
                        HoverIn(entry.Id, new Rect(pad, ly, listWidth, row), list);
                        if (columns) Rates(columnsX, ly, columnWidth, row, stats.For(entry.Id), entry.Count > 0);
                    }
                    ly += row;
                }
                if (view.Unknown > 0 && ly + row > 0 && ly < viewHeight) Row(pad, ly, listWidth, row, null, "?", "Unknown card", view.Unknown, false);
            }
            finally { GUI.EndGroup(); }
            y += viewHeight;
            DrawScrollbar(list, line, pad);
            if (view.UnseenRemoved > 0)
            {
                Text(new Rect(x + pad, y, inner, line), view.UnseenRemoved + (view.UnseenRemoved == 1 ? " card" : " cards") + " left unseen", note, Align.Left);
                y += line;
            }
            if (columns)
            {
                Text(new Rect(x + pad, y, inner, line * StatsLine), stats.TrackedGames == 0 ? "Win rates start with your next game"
                    : "Win rates over " + stats.TrackedGames + (stats.TrackedGames == 1 ? " game" : " games") + " (" + settings.StatsKey + " hides them)", small, Align.Left);
                y += line * StatsLine;
            }
            Text(new Rect(x + pad, y, inner, line), Counts(friendlyHand, view.Remaining), name, Align.Left);
            Preview(panelArea, !left);
        }
        catch (Exception error) { Fail(error); }
    }

    // The deck tracker's input state and the rectangles its last repaint drew, for HandleInput.
    private static bool panelShown, panelOnLeft, resizing, scrollDragging;
    private static Rect panelRect, handleRect, minimizeRect, listRect, dragScrollTrack;
    private static float shownDefaultWidth, shownDefaultHeight, listContent, listViewHeight, listScroll, scrollStep, thumbMinimum, fittedWidth = -1f;
    private static float dragWidthShare = 1f, dragHeightShare = 1f, dragStartWidthShare, dragStartHeightShare, scrollGrab;
    private static Vector2 dragStart, globalMouse;
    private static GUIStyle emptyStyle;

    // The vertical stroke sits against the panel's inner corner on either side.
    private static Texture2D light;
    private static void Grip(float x, float y, float size, bool right)
    {
        float thick = Mathf.Max(2f, size * .18f);
        light = light ?? Solid(Color.white);
        GUI.color = new Color(1f, 1f, 1f, .75f);
        GUI.DrawTexture(new Rect(x, y, size, thick), light);
        GUI.DrawTexture(new Rect(TrackerSizing.CornerX(x, size, thick, right), y, thick, size), light);
        GUI.color = Color.white;
    }

    // The scrollbar's thumb, in the right padding beside the list; it only shows when the list is longer than its view.
    private static void DrawScrollbar(Rect list, float line, float pad)
    {
        dragScrollTrack = Rect.zero;
        if (listContent <= listViewHeight + 1f || listViewHeight <= 0f) return;
        float barWidth = Mathf.Max(3f, Mathf.Min(pad * .8f, line * .25f));
        thumbMinimum = line * 1.2f;
        float thumb = TrackerSizing.ThumbLength(listContent, listViewHeight, thumbMinimum);
        float offset = TrackerSizing.ThumbOffset(listScroll, listContent, listViewHeight, thumb);
        light = light ?? Solid(Color.white);
        GUI.color = new Color(1f, 1f, 1f, .5f);
        GUI.DrawTexture(new Rect(list.xMax - pad + (pad - barWidth) / 2f, list.y + offset, barWidth, thumb), light);
        GUI.color = Color.white;
        dragScrollTrack = new Rect(list.xMax - pad, list.y, pad, listViewHeight);
    }

    // Mouse and wheel events over the deck tracker. A click or wheel turn on the panel is used here, so the rest of the IMGUI does not
    // see it; the game reads the mouse through its own input, which a plain IMGUI overlay can't stop (see docs/TESTING.md).
    private static void HandleInput()
    {
        var current = Event.current;
        var type = current.type;
        // A plain move (no button held) or a fresh press while a drag is open means its mouse-up was lost: finish the drag now.
        if ((resizing || scrollDragging) && (type == EventType.MouseMove || type == EventType.MouseDown)) EndDrag();
        if (type != EventType.MouseDown && type != EventType.MouseDrag && type != EventType.MouseUp && type != EventType.ScrollWheel) return;
        if (!panelShown) { if (type == EventType.MouseUp) resizing = scrollDragging = false; return; }
        Vector2 mouse = current.mousePosition;
        if (type == EventType.ScrollWheel)
        {
            if (!panelRect.Contains(mouse)) return;
            if (!settings.PanelMinimized) listScroll = TrackerSizing.ClampScroll(listScroll + current.delta.y * scrollStep, listContent, listViewHeight);
            current.Use();
            return;
        }
        if (type == EventType.MouseDown)
        {
            if (current.button != 0) { if (panelRect.Contains(mouse)) current.Use(); return; }
            if (minimizeRect.Contains(mouse))
            {
                try { settings.PanelMinimized = !settings.PanelMinimized; }
                catch (Exception error) { log?.LogWarning("MATCH_TRACKER can't save the minimized state: " + error.Message); }
                current.Use();
            }
            else if (handleRect.width > 0f && handleRect.Contains(mouse))
            {
                resizing = true; dragStart = mouse;
                dragStartWidthShare = dragWidthShare = settings.PanelWidthShare; dragStartHeightShare = dragHeightShare = settings.PanelHeightShare;
                current.Use();
            }
            else if (dragScrollTrack.width > 0f && dragScrollTrack.Contains(mouse))
            {
                float thumb = TrackerSizing.ThumbLength(listContent, listViewHeight, thumbMinimum);
                float offset = TrackerSizing.ThumbOffset(listScroll, listContent, listViewHeight, thumb);
                float thumbTop = listRect.y + offset;
                scrollGrab = mouse.y >= thumbTop && mouse.y <= thumbTop + thumb ? mouse.y - thumbTop : thumb / 2f;
                scrollDragging = true;
                listScroll = TrackerSizing.ScrollAtThumbOffset(mouse.y - listRect.y - scrollGrab, listContent, listViewHeight, thumb);
                current.Use();
            }
            else if (panelRect.Contains(mouse)) current.Use();
            return;
        }
        if (type == EventType.MouseDrag)
        {
            if (resizing)
            {
                float grow = panelOnLeft ? mouse.x - dragStart.x : dragStart.x - mouse.x;
                dragWidthShare = TrackerSizing.ShareAfterDrag(dragStartWidthShare, shownDefaultWidth, grow, TrackerSizing.MinWidthShare);
                dragHeightShare = TrackerSizing.ShareAfterDrag(dragStartHeightShare, shownDefaultHeight, dragStart.y - mouse.y, TrackerSizing.MinHeightShare);
                current.Use();
            }
            else if (scrollDragging)
            {
                float thumb = TrackerSizing.ThumbLength(listContent, listViewHeight, thumbMinimum);
                listScroll = TrackerSizing.ScrollAtThumbOffset(mouse.y - listRect.y - scrollGrab, listContent, listViewHeight, thumb);
                current.Use();
            }
            return;
        }
        // MouseUp
        if (resizing || scrollDragging) { EndDrag(); current.Use(); }
    }

    // Finishes an open resize or scrollbar drag: saves the dragged size and clears the drag state. Called on mouse-up, and when the
    // mouse-up never arrives (focus lost, application paused, or a move/press with the drag still open).
    internal static void EndDrag()
    {
        bool wasResizing = resizing;
        resizing = scrollDragging = false;
        if (!wasResizing || settings == null) return;
        try { settings.SetPanelSize(dragWidthShare, dragHeightShare); }
        catch (Exception error) { log?.LogWarning("MATCH_TRACKER can't save the panel size: " + error.Message); }
    }

    // The opponent tracker's panel, down the left edge: the opponent's name and class, the cards seen from their deck, the ones they
    // created, then their hand and deck counts. Sized like the deck tracker's, shrinking its rows to fit.
    private static OpponentTrackerView measuredOpponent;
    private static int measuredOpponentRow;
    private static float opponentWidth;
    private static void DrawOpponent()
    {
        var seen = opponent;
        if (seen == null) return;
        int height = Screen.height;
        bool created = seen.Created.Count > 0;
        int lines = Math.Max(1, seen.Deck.Count) + seen.Created.Count;
        float extra = StatsLine + (created ? StatsLine : 0f) + 1f;
        float top = height * TopShare, available = height * BottomShare - top;
        float line = height * TextShare;
        float row = Mathf.Min(height * RowShare, (available - line * (1.6f + extra)) / lines);
        line = Mathf.Min(line, row);
        if (row < height * TextShare * .75f) { row = available / (lines + 1.6f + extra); line = row; }
        Styles(Mathf.Max(8, Mathf.RoundToInt(line)));
        float pad = line * .35f;
        string counts = opponentClass ?? "";
        if (!ReferenceEquals(measuredOpponent, seen) || measuredOpponentRow != styleRow)
        {
            float names = Measure("No cards seen yet", note).x;
            foreach (var entry in seen.Deck.Concat(seen.Created)) names = Mathf.Max(names, Measure(entry.Name, name).x);
            float needed = Mathf.Max(pad * 2 + row * .86f + line * .35f + names + row * 1.2f,
                pad * 2 + Mathf.Max(Measure(counts, small).x, Measure(Counts(10, 99), name).x));
            opponentWidth = Mathf.Clamp(needed, height * RowShare * WidthRows, height * RowShare * MaxWidthRows);
            opponentTitle = Fit(opponentName, opponentWidth - pad * 2, header);
            measuredOpponent = seen; measuredOpponentRow = styleRow;
        }
        bool left = !settings.DeckTracker || !settings.PanelOnLeft(UniversalInputManager.UsePhoneUI);
        float x = TrackerSizing.PanelX(Screen.width, opponentWidth, height * MarginShare, left), listWidth = opponentWidth - pad * 2;
        float panelHeight = pad * 2 + line * (1.3f + extra) + lines * row;
        GUI.DrawTexture(new Rect(x, top, opponentWidth, panelHeight), panel);
        float y = top + pad;
        Text(new Rect(x + pad, y, listWidth, line * 1.3f), opponentTitle, header, Align.Left);
        y += line * 1.3f;
        Text(new Rect(x + pad, y, listWidth, line * StatsLine), counts, small, Align.Left);
        y += line * StatsLine;
        if (seen.Deck.Count == 0) { Text(new Rect(x + pad, y, listWidth, row), "No cards seen yet", note, Align.Left); y += row; }
        foreach (var entry in seen.Deck) { Row(x + pad, y, listWidth, row, entry.Id, entry.Cost.ToString(), entry.Name, entry.Count, entry.Legendary); Hover(entry.Id, new Rect(x + pad, y, listWidth, row)); y += row; }
        if (created)
        {
            Text(new Rect(x + pad, y, listWidth, line * StatsLine), "Created", small, Align.Left);
            y += line * StatsLine;
            foreach (var entry in seen.Created) { Row(x + pad, y, listWidth, row, entry.Id, entry.Cost.ToString(), entry.Name, entry.Count, entry.Legendary); Hover(entry.Id, new Rect(x + pad, y, listWidth, row)); y += row; }
        }
        Text(new Rect(x + pad, y, listWidth, line), Counts(seen.Hand, seen.Remaining), name, Align.Left);
        Preview(new Rect(x, top, opponentWidth, panelHeight), !left);
    }

    // A tracker's last line: "4 cards in hand  ·  25 in deck".
    private static string Counts(int hand, int deck) => hand + (hand == 1 ? " card in hand" : " cards in hand") + "  ·  " + deck + " in deck";

    // The tile under the mouse in this frame's panels, shown full size beside its panel (NativeTrackerPreview).
    private static string hoveredId;
    private static Rect hoveredRow;
    private static void Hover(string id, Rect area)
    {
        if (id != null && area.Contains(Event.current.mousePosition)) { hoveredId = id; hoveredRow = area; }
    }
    // A row drawn inside the list's group (`local` is in the group's coordinates, `group` the group in screen coordinates): the
    // mouse is tested in screen coordinates, and only where the group shows the row.
    private static void HoverIn(string id, Rect local, Rect group)
    {
        if (id == null || !group.Contains(globalMouse)) return;
        var screen = new Rect(group.x + local.x, group.y + local.y, local.width, local.height);
        if (screen.Contains(globalMouse)) { hoveredId = id; hoveredRow = screen; }
    }
    private static void Preview(Rect panelArea, bool rightPanel)
    {
        if (hoveredId == null || !panelArea.Contains(Event.current.mousePosition)) return;
        NativeTrackerPreview.Show(hoveredId, hoveredRow, panelArea, rightPanel);
    }

    // A card's three win rates (opening hand, drawn, played), each shaded red to green around 50%.
    private static void Rates(float x, float y, float column, float row, DeckCardStat stat, bool live)
    {
        int[] wins = { stat?.OpeningWins ?? 0, stat?.DrawnWins ?? 0, stat?.PlayedWins ?? 0 };
        int[] games = { stat?.OpeningGames ?? 0, stat?.DrawnGames ?? 0, stat?.PlayedGames ?? 0 };
        for (int i = 0; i < wins.Length; i++)
        {
            float[] shade = DeckStatsText.Shade(wins[i], games[i]);
            number.normal.textColor = new Color(shade[0], shade[1], shade[2], live ? 1f : .5f);
            Text(new Rect(x + column * i, y, column, row), DeckStatsText.Rate(wins[i], games[i]), number, Align.Center);
        }
        number.normal.textColor = Color.white;
    }

    // Under each card offered in the mulligan: how often it was kept when offered, and the win rate with it in the opening hand.
    private static void MulliganGuide()
    {
        var mulligan = MulliganManager.Get();
        if (mulligan == null || !mulligan.IsMulliganActive()) return;
        List<Card> cards = mulligan.GetStartingCards();
        if (cards == null) return;
        float line = Screen.height * TextShare;
        Styles(Mathf.Max(8, Mathf.RoundToInt(line)));
        foreach (Card card in cards)
        {
            var actor = card?.GetActor();
            if (actor == null || !actor.gameObject.activeInHierarchy) continue;
            Rect rect = MatchOverlay.GuiRect(actor.GetMeshRenderer(), actor.gameObject.layer);
            if (rect.width <= 0) continue;
            var stat = stats.For(card.GetEntity()?.GetCardId());
            var area = new Rect(rect.center.x - line * 3.3f, rect.yMax + line * .3f, line * 6.6f, line * 2.1f);
            GUI.DrawTexture(area, panel);
            string kept = stat == null || stat.OfferedGames == 0 ? "Kept: never offered" : "Kept " + stat.KeptGames + " of " + stat.OfferedGames;
            Text(new Rect(area.x, area.y + line * .1f, area.width, line), kept, small, Align.Center);
            int wins = stat?.OpeningWins ?? 0, games = stat?.OpeningGames ?? 0;
            float[] shade = DeckStatsText.Shade(wins, games);
            number.normal.textColor = new Color(shade[0], shade[1], shade[2]);
            Text(new Rect(area.x, area.y + line, area.width, line), "Mulligan win rate " + DeckStatsText.Rate(wins, games), number, Align.Center);
            number.normal.textColor = Color.white;
        }
    }

    // A badge left of the hero portrait, level with its middle: the attack total.
    // A pill in the card chips' style: the player's on the left of their hero, the opponent's under the bottom of their portrait.
    private static void Counter(Rect hero, int attack, bool opposing)
    {
        if (attack < 0 || hero.width <= 0) return;
        var color = attack > 0 ? new Color(1f, .62f, .55f) : new Color(.85f, .86f, .9f);
        if (opposing) NativeCardChips.Badge("Attack " + attack, color, hero.center.x, hero.yMax, NativeCardChips.Anchor.Centre);
        else NativeCardChips.Badge("Attack " + attack, color, hero.xMin - Screen.height * TextShare * .4f, hero.center.y, NativeCardChips.Anchor.Right);
    }

    // A card tile for another screen (NativeStatsScreen): the tracker's row at that height, with text sized to match.
    // `dim` greys a tile out without a count box (a ruled-out Secret).
    internal static void Tile(float x, float y, float width, float row, string id, string cost, string text, int count, bool legendary,
        bool dim = false)
    {
        if (settings == null) return;
        Styles(Mathf.Max(8, Mathf.RoundToInt(row * TextShare / RowShare)));
        Row(x, y, width, row, id, cost, text, count, legendary, dim);
    }

    // How wide a list of single-copy tiles at this height must be for its longest name: Row()'s cost badge and gap, the name, and a
    // little room at the end.
    internal static float TileWidth(float row, IEnumerable<string> names)
    {
        if (settings == null) return 0f;
        Styles(Mathf.Max(8, Mathf.RoundToInt(row * TextShare / RowShare)));
        float widest = 0f;
        foreach (string text in names)
        {
            if (!activeStyles.TileNameWidths.TryGetValue(text, out float width))
                activeStyles.TileNameWidths[text] = width = Measure(text, name).x;
            widest = Mathf.Max(widest, width);
        }
        return widest + row * 1.4f;
    }

    // One card as a tile: a solid bar, the cost badge on the left, the card's art on the right fading out into the bar, the name over
    // both, and the copies left in a box at the right end (none for a single copy).
    private static void Row(float x, float y, float width, float row, string id, string cost, string text, int count, bool legendary,
        bool dim = false)
    {
        float alpha = count > 0 && !dim ? 1f : .38f, gap = row * TileGap, top = y + gap / 2, tall = row - gap, size = tall * .82f, inset = (tall - size) / 2f;
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(x, top, width, tall), tile);
        float box = count != 1 && !dim ? tall : 0f;
        bool art = false;
        if (settings.CardArt && id != null && CardArt.TryGet(id, out var picture))
        {
            var area = new Rect(x + width * ArtStart, top, width * (1f - ArtStart) - box, tall);
            DrawPart(area, picture.Texture, CardArt.Fit(picture, area.width, area.height));
            GUI.DrawTexture(new Rect(area.x - 1f, area.y, area.width * FadeShare + 1f, area.height), fade);
            art = true;
        }
        // A card with no copies left is dimmed by a veil of the tile's colour over the bar and art, not by drawing them see-through:
        // a see-through fade no longer hid the art's left edge, so the art started at a hard line.
        if (alpha < 1f)
        {
            GUI.color = new Color(1f, 1f, 1f, 1f - alpha);
            GUI.DrawTexture(new Rect(x, top, width, tall), tile);
        }
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTexture(new Rect(x + inset, top + inset, size, size), alpha < 1f ? zeroBadge : badge);
        Text(new Rect(x + inset, top, size, tall), cost, number, Align.Center);
        Color nameColor = legendary ? new Color(1f, .74f, .3f) : new Color(.95f, .95f, .97f);
        name.normal.textColor = nameColor;
        var nameArea = new Rect(x + inset + size + tall * .3f, top, width - inset - size - tall * .3f - box - tall * .1f, tall);
        if (art) Shadowed(nameArea, text, name, Align.Left, nameColor); else Text(nameArea, text, name, Align.Left);
        if (box > 0)
        {
            GUI.DrawTexture(new Rect(x + width - box, top, box, tall), countBox);
            number.normal.textColor = count == 0 ? new Color(.7f, .7f, .72f) : new Color(1f, .82f, .35f);
            Text(new Rect(x + width - box, top, box, tall), count.ToString(), number, Align.Center);
            number.normal.textColor = Color.white;
        }
        GUI.color = Color.white;
    }

    private static void Styles(int row)
    {
        if (activeStyles != null && styleRow == row) return;
        styleRow = row;
        if (stylesByRow.TryGetValue(row, out activeStyles)) return;
        panel = panel ?? Solid(PanelColor);
        badge = badge ?? Solid(new Color(.16f, .36f, .72f, .95f));
        zeroBadge = zeroBadge ?? Solid(new Color(.3f, .3f, .34f, .95f));
        fade = fade ?? Fade(TileColor);
        tile = tile ?? Solid(TileColor);
        countBox = countBox ?? Solid(new Color(.03f, .035f, .05f, 1f));
        GUIStyle Make(float share, Color color) => MatchOverlay.Label(Mathf.RoundToInt(row * share), color);
        stylesByRow[row] = activeStyles = new StyleSet {
            Name = Make(.6f, Color.white), Number = Make(.6f, Color.white),
            Header = Make(.72f, new Color(1f, 1f, 1f, .95f)), Note = Make(.52f, new Color(1f, .8f, .45f)),
            Small = Make(.5f, new Color(.82f, .85f, .9f))
        };
    }

    // A left-to-right fade from the panel's colour to clear, laid over the left part of the card art.
    private static Texture2D Fade(Color color)
    {
        const int steps = 32;
        var texture = new Texture2D(steps, 1) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        for (int i = 0; i < steps; i++) texture.SetPixel(i, 0, new Color(color.r, color.g, color.b, 1f - (float)i / (steps - 1)));
        texture.Apply();
        return texture;
    }
}
