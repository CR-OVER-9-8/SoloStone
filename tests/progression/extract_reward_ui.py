"""Compile the production native reward callbacks against the progression test boundary."""
from pathlib import Path
import sys

source = (Path(__file__).parents[2] / "plugin/NativeRewardUI.cs").read_text(encoding="utf-8")
ranges = (
    ("private static List<RewardData> RewardItems(", "// Also the"),
    ("private static void ObserveRewardActor(", "private static void BeforeRewardDestroy("),
    ("private static void CompleteAfterFade(", "// Arena returns"),
    ("private static void Fallback(", "// Once Done showed"),
    ("private static void ShowFallbackPopup(", "private static void ShowAckRetry("),
    ("private static bool CurrentReceipt(", "// Ids of the current"),
)
body = "\n".join(source[source.index(start):source.index(end, source.index(start))].rstrip()
                 for start, end in ranges)
Path(sys.argv[1]).write_text(
    "internal static partial class NativeRewardBoundary\n{\n" + body + "\n}\n", encoding="utf-8"
)
