"""Compile the cash-in gate, format resolution and chest-plank layout against isolated scene boundaries."""
from pathlib import Path
import re
import sys

source = (Path(__file__).parents[2] / "plugin/NativeCashInRank.cs").read_text()

# The scene/format gate is a set of small members; pull each verbatim out of the production class.
patterns = {
    "RowWatch": r"^    internal sealed class RowWatch\n    \{.*?^    \}",
    "ShownWord": r"^    internal static string ShownWord\(.*? : text;",
    "MovedBounds": r"^    internal static Rect MovedBounds\(.*?^    \}",
    "Union": r"^    private static Rect Union\(Rect a, Rect b\).*?b\.yMax\)\);",
    "SelectedFormat": r"^    internal static string SelectedFormat\(\)\n    \{.*?^    \}",
    "StillSelected": r"^    internal static bool StillSelected\(.*?SelectedFormat\(\);",
    "ChestRow": r"^    internal static void ChestRow\(Rect ok, Vector2 plank, out Rect cash, out Rect okMoved\)\n    \{.*?^    \}",
    "ChestRowLift": r"^    internal static float ChestRowLift\(Rect ok, Vector2 plank, float safe = 12f\) =>\n.*?plank\.y / 2f\)\);",
    "ChestRowFits": r"^    internal static bool ChestRowFits\(Rect cash, Rect ok, Rect frame, Vector2 screen, Rect\[\] others\)\n    \{.*?^    \}",
    "ChestWidthScale": r"^    internal static float ChestWidthScale\(.*?probe\);",
    "Overlaps": r"^    internal static bool Overlaps\(Rect a, Rect b\) =>.*?yMin >= b\.yMax\);",
    "SameFrame": r"^    internal static bool SameFrame\(Rect a, Rect b\) =>.*?b\.height\) < 0\.5f;",
}
members = []
for name, pattern in patterns.items():
    found = re.search(pattern, source, re.M | re.S)
    if found is None:
        raise ValueError("Missing production cash-in member: " + name)
    members.append(found.group())

Path(sys.argv[1]).write_text("namespace CashInRankBoundary\n{\n    using PegasusShared;\n    using UnityEngine;\n\n" + """
    // Isolated boundaries standing in for the client types the gate reads.
    internal sealed class SceneMgr
    {
        internal enum Mode { FATAL_ERROR, HUB, COLLECTION, GAMEPLAY, TOURNAMENT, DRAFT }
        internal static SceneMgr Get() => Current;
        internal static SceneMgr Current = new SceneMgr { mode = Mode.HUB };
        internal Mode mode;
        internal bool transitioning;
        internal Mode GetMode() => mode;
        internal bool IsTransitioning() => transitioning;
    }

    internal sealed class LocalProfile
    {
        internal const string ClassicFormat = "Classic", StandardFormat = "Standard", WildFormat = "Wild";
    }

    internal static class NativeUIProbe
    {
        internal static LocalProfile RewardProfile;
        internal static FormatType LocalDeckFormat;
    }

    internal static class NativeUIProjection
    {
        internal static bool PickerSwitchActive, CasualPlayMode;
    }

    internal static class NativeFormatLock
    {
        internal static bool ClassicPlayAvailable = true, WildPlayAvailable = true;
    }
}

namespace PegasusShared
{
    internal enum FormatType { FT_UNKNOWN, FT_STANDARD, FT_WILD, FT_CLASSIC, FT_CASUAL, FT_TWIST }
}

namespace UnityEngine
{
    // The few shapes the layout helper reads; written from what the plugin calls, nothing more.
    internal struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    internal struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public float xMin => x;
        public float xMax => x + width;
        public float yMin => y;
        public float yMax => y + height;
        public Vector2 center => new Vector2(x + width / 2, y + height / 2);
        public static Rect MinMaxRect(float xMin, float yMin, float xMax, float yMax) =>
            new Rect(xMin, yMin, xMax - xMin, yMax - yMin);
    }

    internal static class Screen { public static int width, height; }
}

namespace CashInRankBoundary
{
    using PegasusShared;
    using UnityEngine;

    // The production members, verbatim.
    internal static class NativeCashInRank
    {
""" + "\n\n".join(members) + "\n    }\n}\n")
