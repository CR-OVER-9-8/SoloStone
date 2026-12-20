using PegasusShared;

namespace CashInRankBoundary;

// Production selection and layout helpers run against the picker and scene stubs in extract_cashin.py.
internal static class CashInRankTests
{
    internal static void Run()
    {
        var check = new List<string>();
        void Check(bool value, string message) { if (!value) check.Add(message); }

        string Resolve(string tag, string fallback) => tag == "GLOBAL_BUTTON_CLOSE" ? "Schließen" : fallback;
        Check(NativeCashInRank.ShownWord("GLOBAL_BUTTON_CLOSE", true, Resolve) == "Schließen", "measure the translated word");
        Check(NativeCashInRank.ShownWord("GLOBAL_BUTTON_CLOSE", false, Resolve) == "GLOBAL_BUTTON_CLOSE", "literal labels stay literal");
        Check(NativeCashInRank.ShownWord("missing", true, Resolve) == "missing", "missing translation uses the label");

        var watch = new NativeCashInRank.RowWatch();
        Check(!watch.Due(false, true, false), "visible row is left alone");
        Check(!watch.Due(false, false, false) && !watch.Due(false, false, false), "hide during displacement and return");
        Check(!watch.Due(true, false, true) && watch.Due(true, false, true), "returning to the original position restores a hidden row");
        watch.Completed(false);
        for (int tick = 1; tick < 10; tick++) Check(!watch.Due(true, false, false), "a new position respects cooldown");
        Check(watch.Due(true, false, false), "retry after settling elsewhere");
        watch.Completed(false);
        for (int tick = 1; tick < 20; tick++) Check(!watch.Due(true, false, false), "back off across failed positions");
        for (int tick = 0; tick < 100; tick++) Check(!watch.Due(false, false, false), "never clone during continuous movement");
        Check(!watch.Due(true, false, false) && watch.Due(true, false, false), "recover when motion ends");
        watch.Completed(true);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            Check(watch.Due(true, false, true), "three attempts at one position");
            watch.Completed(false);
            for (int tick = 1; tick < (10 << attempt); tick++) Check(!watch.Due(true, false, true), "cooldown");
        }
        Check(!watch.Due(true, false, true) && watch.Due(true, false, false), "exhausted position stays quiet until geometry changes");

        var profile = new LocalProfile();
        NativeUIProbe.RewardProfile = profile;
        SceneMgr.Current.mode = SceneMgr.Mode.TOURNAMENT;
        foreach (var (picker, format) in new[] {
            (FormatType.FT_CLASSIC, LocalProfile.ClassicFormat),
            (FormatType.FT_WILD, LocalProfile.WildFormat),
            (FormatType.FT_STANDARD, LocalProfile.StandardFormat) })
        {
            NativeUIProbe.LocalDeckFormat = picker;
            Check(NativeCashInRank.SelectedFormat() == format, "selected ladder " + format);
            Check(NativeCashInRank.StillSelected(profile, format), "same save and ladder " + format);
            Check(!NativeCashInRank.StillSelected(new LocalProfile(), format), "reject another save");
            foreach (var other in new[] { "Standard", "Wild", "Classic", null })
                if (other != format) Check(!NativeCashInRank.StillSelected(profile, other), "reject stale target " + other);
            NativeUIProjection.PickerSwitchActive = true;
            Check(!NativeCashInRank.StillSelected(profile, format), "block mid-switch");
            NativeUIProjection.PickerSwitchActive = false;
            SceneMgr.Current.transitioning = true;
            Check(NativeCashInRank.SelectedFormat() == null, "block scene changes");
            SceneMgr.Current.transitioning = false;
        }
        NativeUIProjection.CasualPlayMode = true;
        Check(NativeCashInRank.SelectedFormat() == null, "Casual cannot cash in Standard");
        NativeUIProjection.CasualPlayMode = false;
        NativeFormatLock.ClassicPlayAvailable = NativeFormatLock.WildPlayAvailable = false;
        foreach (var type in new[] { FormatType.FT_WILD, FormatType.FT_CLASSIC, FormatType.FT_CASUAL,
            FormatType.FT_TWIST, FormatType.FT_UNKNOWN, (FormatType)99 })
        {
            NativeUIProbe.LocalDeckFormat = type;
            Check(NativeCashInRank.SelectedFormat() == null, "no fallback for " + type);
        }
        NativeUIProbe.LocalDeckFormat = FormatType.FT_STANDARD;
        NativeUIProbe.RewardProfile = null;
        Check(!NativeCashInRank.StillSelected(profile, "Standard"), "save closed");
        foreach (var mode in new[] { SceneMgr.Mode.HUB, SceneMgr.Mode.GAMEPLAY, SceneMgr.Mode.COLLECTION,
            SceneMgr.Mode.DRAFT, SceneMgr.Mode.FATAL_ERROR, (SceneMgr.Mode)99 })
        {
            SceneMgr.Current.mode = mode;
            Check(NativeCashInRank.SelectedFormat() == null, "block outside picker " + mode);
        }

        // The row in the popup: the plank on OK's left with a fifth of OK's height between the plates, the pair centred on
        // the spot OK has to itself, both plates centred on OK's line. OK's spot is x 600 here.
        var ok = new UnityEngine.Rect(500, 100, 200, 80);     // x 500..700, y 100..180
        var plank = new UnityEngine.Vector2(400, 80);
        NativeCashInRank.ChestRow(ok, plank, out var cash, out var okMoved);
        Check(MathF.Abs(okMoved.yMin - ok.yMin) < 0.01f && MathF.Abs(okMoved.yMax - ok.yMax) < 0.01f, "OK keeps its line");
        Check(MathF.Abs(cash.center.y - ok.center.y) < 0.01f, "the plank is centred on OK's line");
        Check(MathF.Abs(okMoved.xMin - cash.xMax - 16f) < 0.01f, "a fifth of OK's height (16) separates the plates");
        Check(MathF.Abs((cash.xMin + okMoved.xMax) / 2f - 600f) < 0.01f, "the pair is centred on OK's spot");
        Check(MathF.Abs(cash.xMin - 292f) < 0.01f && MathF.Abs(okMoved.xMin - 708f) < 0.01f, "OK moves right by half the plank and gap");
        Check(!NativeCashInRank.Overlaps(cash, okMoved), "the plates do not touch");

        // The row keeps OK's line unless a plate would run off the bottom of the screen there (the Phone popup on a 16:9
        // screen lays its OK across the bottom edge): then the whole row comes up by what is missing, with 12 px to spare.
        Check(NativeCashInRank.ChestRowLift(ok, plank) == 0f, "a row that is on the screen keeps OK's line");
        var cutOk = UnityEngine.Rect.MinMaxRect(500f, -60f, 700f, 55f);
        Check(MathF.Abs(NativeCashInRank.ChestRowLift(cutOk, plank) - 72f) < 0.01f, "a row across the bottom edge comes up by what is missing");
        Check(MathF.Abs(NativeCashInRank.ChestRowLift(UnityEngine.Rect.MinMaxRect(500f, 5f, 700f, 120f), new UnityEngine.Vector2(400, 200)) - 49.5f) < 0.01f,
            "a plank that reaches lower than OK decides the lift");

        // The row shows only whole: both plates inside the popup's frame (the same fifth to spare on the sides, on the
        // frame's top and bottom line to within half a pixel), on the screen, and neither over another control of the popup.
        var frame = new UnityEngine.Rect(100, 50, 1000, 500);
        var screen = new UnityEngine.Vector2(1200f, 800f);
        var none = new UnityEngine.Rect[0];
        var wideHit = new UnityEngine.Rect(ok.x - 20, ok.y, ok.width + 20, ok.height);
        var occupied = NativeCashInRank.MovedBounds(ok, wideHit, okMoved);
        Check(!NativeCashInRank.ChestRowFits(cash, occupied, frame, screen, none), "a moved collider cannot steal cash-in clicks");
        Check(NativeCashInRank.SameFrame(NativeCashInRank.MovedBounds(ok, default, okMoved), okMoved), "no collider uses plate bounds");
        Check(NativeCashInRank.ChestRowFits(cash, okMoved, frame, screen, none), "a roomy frame shows the row");
        Check(!NativeCashInRank.ChestRowFits(cash, okMoved, new UnityEngine.Rect(300, 50, 800, 500), screen, none), "a plank past the frame's left edge is refused");
        Check(!NativeCashInRank.ChestRowFits(cash, okMoved, new UnityEngine.Rect(100, 50, 790, 500), screen, none), "OK past the frame's right edge is refused");
        Check(!NativeCashInRank.ChestRowFits(cash, okMoved, new UnityEngine.Rect(100, 120, 1000, 430), screen, none), "plates below the frame's bottom line are refused");
        Check(!NativeCashInRank.ChestRowFits(cash, okMoved, frame, new UnityEngine.Vector2(900f, 800f), none), "a plate past the screen's right edge is refused");
        Check(!NativeCashInRank.ChestRowFits(cash, okMoved, frame, new UnityEngine.Vector2(1200f, 150f), none), "a plate past the screen's top edge is refused");
        Check(NativeCashInRank.ChestRowFits(new UnityEngine.Rect(cash.x, cash.y - 0.3f, cash.width, cash.height), okMoved, new UnityEngine.Rect(100, 100, 1000, 400), screen, none),
            "a plate on the frame's bottom line to within half a pixel is inside");
        Check(!NativeCashInRank.ChestRowFits(cash, okMoved, frame, screen, new[] { new UnityEngine.Rect(300, 100, 100, 80) }), "a plank over another control is refused");
        Check(!NativeCashInRank.ChestRowFits(cash, okMoved, frame, screen, new[] { new UnityEngine.Rect(720, 100, 100, 80) }), "a moved OK over another control is refused");
        Check(!NativeCashInRank.ChestRowFits(cash, okMoved, frame, screen, new[] { new UnityEngine.Rect(760, 100, 30, 300) }), "a plate over the scroll track is refused");
        Check(!NativeCashInRank.ChestRowFits(cash, okMoved, new UnityEngine.Rect(0, 0, 0, 0), screen, none), "no measured frame refuses the row");

        // The plate width for the label: the kit's label box grows linearly with the width scale, so one wide probe gives
        // the scale that holds the label with 3% to spare — never below the native width, never above the probe.
        Check(MathF.Abs(NativeCashInRank.ChestWidthScale(250f, 700f, 300f, 3f) - 1.262f) < 0.001f, "a label wider than the native box widens the plate");
        Check(NativeCashInRank.ChestWidthScale(250f, 700f, 100f, 3f) == 1f, "a label that fits the native plate keeps the native width");
        Check(NativeCashInRank.ChestWidthScale(250f, 700f, 900f, 3f) == 3f, "a label wider than the probe is capped at the probe");


        // The live desktop row (2560x1440, measured 2026-12-19 on the Ranked Rewards popup): the frame spans x 370..2156
        // and y 139..1295, OK's plate is 358 x 115 at the bottom centre (its spot is x 1266.6), and the plank is 585 x 116
        // at OK's letter size. The pair lands inside the frame with a fifth of OK's height (23) between the plates.
        var liveOk = UnityEngine.Rect.MinMaxRect(1087.5f, 139.4f, 1445.7f, 254.8f);
        var livePlank = new UnityEngine.Vector2(584.6f, 115.6f);
        NativeCashInRank.ChestRow(liveOk, livePlank, out var liveCash, out var liveOkMoved);
        Check(MathF.Abs((liveCash.xMin + liveOkMoved.xMax) / 2f - 1266.6f) < 0.15f, "the live pair is centred on OK's spot");
        Check(MathF.Abs(liveOkMoved.xMin - liveCash.xMax - 23.08f) < 0.01f, "the live plates keep a fifth of OK's height apart");
        Check(MathF.Abs(liveCash.yMin - liveOk.yMin) < 0.15f && MathF.Abs(liveCash.yMax - liveOk.yMax) < 0.15f, "the live plates share OK's top and bottom");
        var liveScreen = new UnityEngine.Vector2(2560f, 1440f);
        Check(NativeCashInRank.ChestRowFits(liveCash, liveOkMoved, UnityEngine.Rect.MinMaxRect(370.5f, 139.4f, 2155.6f, 1294.9f), liveScreen,
            new[] { UnityEngine.Rect.MinMaxRect(2086f, 266f, 2146f, 1136f) }), "the live desktop popup, scroll track included, has room for the row");
        Check(!NativeCashInRank.ChestRowFits(liveCash, liveOkMoved, UnityEngine.Rect.MinMaxRect(1000f, 139.4f, 2155.6f, 1294.9f), liveScreen, none),
            "a popup too narrow for the pair refuses the row");

        // The Phone row (2560x1440 in Phone UI, measured the same day): the popup's OK sits across the bottom edge of the
        // screen, so the pair comes up by what is missing — 12 px to spare under the plates — and lands inside the frame.
        var phoneOk = UnityEngine.Rect.MinMaxRect(961.33f, -83.95f, 1564.93f, 110.55f);   // OK's plate where the client put it
        var phonePlank = new UnityEngine.Vector2(985f, 194.8f);
        float phoneLift = NativeCashInRank.ChestRowLift(phoneOk, phonePlank);
        Check(MathF.Abs(phoneLift - 96.1f) < 0.01f, "the Phone row comes up by what runs off the bottom edge");
        var phoneLine = new UnityEngine.Rect(phoneOk.x, phoneOk.y + phoneLift, phoneOk.width, phoneOk.height);
        NativeCashInRank.ChestRow(phoneLine, phonePlank, out var phoneCash, out var phoneOkMoved);
        Check(phoneCash.yMin >= 12f - 0.01f && phoneOkMoved.yMin >= 12f - 0.01f, "both Phone plates are whole on the screen");
        Check(NativeCashInRank.ChestRowFits(phoneCash, phoneOkMoved, UnityEngine.Rect.MinMaxRect(131.9f, -1.1f, 2385.2f, 1452.9f), liveScreen,
            new[] { UnityEngine.Rect.MinMaxRect(2292f, 140f, 2376f, 1238f) }), "the live Phone popup, scroll track included, has room for the row");

        // The frame watch: two frames count as the same only within half a pixel on every edge. The live intro moved the
        // popup's bottom edge from y 353 down to 139 and raised its title from 1238 to 1295 after the show coroutine, so
        // a row laid out against either half-arrived frame has to be laid out again.
        var settled = UnityEngine.Rect.MinMaxRect(370f, 139f, 2156f, 1295f);
        Check(NativeCashInRank.SameFrame(settled, UnityEngine.Rect.MinMaxRect(370.4f, 139.4f, 2156.4f, 1295.4f)),
            "frames within half a pixel on every edge are the same");
        Check(!NativeCashInRank.SameFrame(settled, UnityEngine.Rect.MinMaxRect(370f, 353f, 2156f, 1295f)),
            "a frame whose bottom edge has not dropped yet is not the settled frame");
        Check(!NativeCashInRank.SameFrame(settled, UnityEngine.Rect.MinMaxRect(370f, 139f, 2156f, 1238f)),
            "a frame whose title has not risen yet is not the settled frame");

        if (check.Count != 0) throw new Exception("cash-in gate: " + string.Join("; ", check));
    }
}
