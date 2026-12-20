using System.Globalization;
using System.IO;

namespace SabberStoneCore.Presentation
{
    // The embedded presentation tables are hand-maintained, so a drifted row must fail loudly at load with its line
    // number: a silently defaulted slot, selection or recipe key plays no cue at all, and nothing else in the build
    // would notice. Every loader validates column count, enums, flags and prefab format through these checks.
    internal static class TableFormat
    {
        internal static void Check(bool ok, string table, int line, string what)
        {
            if (!ok) throw new InvalidDataException($"{table} line {line}: {what}.");
        }

        internal static InvalidDataException Error(string table, int line, string what) =>
            new InvalidDataException($"{table} line {line}: {what}.");

        internal static int Integer(string table, int line, string value, string what)
        {
            Check(int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed),
                table, line, $"{what} must be an integer, got '{value}'");
            return parsed;
        }

        // Prefab rows pin "name:32 lowercase hex chars" AssetBundle ids; anything else cannot address the client asset.
        internal static void Prefab(string table, int line, string value)
        {
            int split = value != null ? value.LastIndexOf(':') : -1;
            Check(split > 0 && value.Length - split == 33 && IsHex(value[(split + 1)..]),
                table, line, $"prefab must be 'name:32 hex chars', got '{value}'");
        }

        private static bool IsHex(string value)
        {
            foreach (char c in value)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }
    }
}
