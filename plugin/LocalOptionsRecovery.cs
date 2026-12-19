internal static class LocalOptionsRecovery
{
    // LoadAllLines already skips blank lines. Keep their positions for native diagnostics.
    internal static void SkipMalformedOptionLines(ref string[] __0)
    {
        var lines = __0;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i]?.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("#", System.StringComparison.Ordinal)
                || HasOptionAssignment(line)) continue;
            if (ReferenceEquals(__0, lines)) __0 = (string[])lines.Clone();
            __0[i] = string.Empty;
        }
    }

    internal static bool HasOptionAssignment(string __0)
    {
        int separator = __0?.IndexOf('=') ?? -1;
        return separator > 0 && !string.IsNullOrWhiteSpace(__0.Substring(0, separator))
            && !string.IsNullOrWhiteSpace(__0.Substring(separator + 1));
    }
}
