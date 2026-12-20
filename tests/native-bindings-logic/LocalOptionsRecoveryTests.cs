internal static class LocalOptionsRecoveryTests
{
    internal static void Run()
    {
        string[] original = { "missing separator", "=no key", " \t=empty key", "missingValue=", "emptyValue= \t", "=",
            "  # comment unchanged", " ", "vsync=1", "unknownOption=a=b", "locale=zhCN" };
        var lines = original;
        LocalOptionsRecovery.SkipMalformedOptionLines(ref lines);
        if (lines.Take(6).Any(line => line != "")
            || !lines.Skip(6).SequenceEqual(original.Skip(6)) || original[0] != "missing separator")
            throw new Exception("Malformed entries must reach the native loader as skipped blanks, with valid lines intact.");
        if (!LocalOptionsRecovery.HasOptionAssignment("key==value") || LocalOptionsRecovery.HasOptionAssignment("key= "))
            throw new Exception("Single-line updates must skip only malformed assignments.");
        Console.WriteLine("PASS six malformed local options become blanks before native parsing");
    }
}
