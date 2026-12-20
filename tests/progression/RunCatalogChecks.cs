using System.Text.Json.Nodes;

// The checks RunCatalog makes between its definitions when it loads (plugin/RunCatalog.cs, CheckDefinitions), run on the
// definitions this assembly embeds (Dungeon Run, Monster Hunt and the chapter-test book) and on copies changed to collide.
// No two definitions may share an id, an adventure, a scenario, a save key or a client wing: the client asks about wings one
// at a time, so a shared wing would make one adventure answer for the other. A definition's bonus wing may be its own wing.
internal static class RunCatalogChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); Console.WriteLine("PASS " + message); }

    static void Reject(IEnumerable<(string, RunDefinition)> entries, string expected, string message)
    {
        try { RunCatalog.CheckDefinitions(entries); }
        catch (InvalidDataException error)
        {
            if (!error.Message.Contains(expected, StringComparison.Ordinal))
                throw new Exception(message + ": expected \"" + expected + "\", got \"" + error.Message + "\"");
            Console.WriteLine("PASS " + message);
            return;
        }
        throw new Exception("Expected rejection: " + message);
    }

    static JsonObject Embedded(string resource)
    {
        using var stream = typeof(RunCatalog).Assembly.GetManifestResourceStream(resource)
            ?? throw new Exception("missing embedded run definition " + resource);
        return JsonNode.Parse(stream).AsObject();
    }

    static (string, RunDefinition) Entry(JsonObject json)
    {
        RunDefinition definition = RunDefinition.Parse(json.ToJsonString());
        return (definition.ResourceName, definition);
    }

    static JsonArray Ints(params int[] values) => new JsonArray(values.Select(v => (JsonNode)v).ToArray());

    // A copy of the chapter-test book on ids of its own: it collides with nothing until a check changes it.
    static JsonObject OtherBook()
    {
        JsonObject json = Embedded("SoloStone.Runs.chapter-test-v1.json");
        json["id"] = "wing-test";
        json["client"]["adventure"] = 9900;
        json["client"]["scenario"] = 9901;
        json["client"]["wing"] = 9911;
        json["client"]["extraWings"] = Ints(9912);
        json["client"]["serverKey"] = 9931;
        json["client"]["clientKey"] = 9932;
        json["chapters"][0]["scenario"] = 9901;
        json["chapters"][1]["scenario"] = 9902;
        return json;
    }

    // Monster Hunt with its bonus mission moved onto a wing of the caller's choosing.
    static JsonObject HuntWithBonusWing(int wing)
    {
        JsonObject json = Embedded("SoloStone.Runs.gil-v1.json");
        json["bonusChallenge"]["wing"] = wing;
        return json;
    }

    // A second Monster Hunt-shaped definition (it has a bonus mission) on ids of its own.
    static JsonObject OtherHunt(int bonusWing)
    {
        JsonObject json = Embedded("SoloStone.Runs.gil-v1.json");
        json["id"] = "hunt-test";
        json["client"]["adventure"] = 9950;
        json["client"]["scenario"] = 9951;
        json["client"]["wing"] = 9961;
        json["client"]["extraWings"] = Ints();
        json["client"]["serverKey"] = 9971;
        json["client"]["clientKey"] = 9972;
        json["bonusChallenge"]["scenario"] = 9981;
        json["bonusChallenge"]["wing"] = bonusWing;
        return json;
    }

    internal static void Run()
    {
        if (NpcWorldJson.Parser == null) NpcWorldJson.Parser = text => MiniJSON.Json.Deserialize(text);
        string[] names = typeof(RunCatalog).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("SoloStone.Runs.", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        (string, RunDefinition)[] Shipped() => names.Select(name => Entry(Embedded(name))).ToArray();
        (string, RunDefinition)[] With(params JsonObject[] extra) => Shipped().Concat(extra.Select(Entry)).ToArray();
        (string, RunDefinition)[] ShippedExcept(string id, params JsonObject[] extra) =>
            Shipped().Where(e => e.Item2.Id != id).Concat(extra.Select(Entry)).ToArray();

        // The catalog this build ships, with the chapter-test book this assembly adds, loads; Monster Hunt's bonus mission
        // sits on one of its own extra wings, which is no conflict.
        var shipped = RunCatalog.CheckDefinitions(Shipped());
        Check(string.Join(",", shipped.Select(d => d.Id)) == "chapter-test,gil,loot", "the shipped catalog and the chapter-test book pass the catalog checks");
        RunDefinition gil = shipped.Single(d => d.Id == "gil");
        Check(gil.Client.AllWings().Contains(gil.BonusChallenge.Wing), "a bonus mission may sit on one of its own adventure's wings");
        var saved = RunCatalog.TestOverride;
        RunCatalog.TestOverride = null;
        try { Check(RunCatalog.All.Count == 3, "RunCatalog loads the embedded catalog through the same checks"); }
        finally { RunCatalog.TestOverride = saved; }
        var extended = RunCatalog.CheckDefinitions(With(OtherBook(), OtherHunt(9991)));
        Check(extended.Count == 5, "definitions on ids of their own load beside the shipped ones");
        Check(extended.Single(d => d.Id == "hunt-test").AllWings().SequenceEqual(new[] { 9961, 9991 })
            && gil.AllWings().Count(wing => wing == gil.BonusChallenge.Wing) == 1,
            "the client sees a bonus-only wing and sees a shared bonus wing exactly once");

        // Wings: every wing a definition names, main, extra or bonus, belongs to it alone.
        JsonObject book = OtherBook();
        book["client"]["wing"] = 1644;
        Reject(With(book), "SoloStone.Runs.wing-test-v1.json: wing 1644 belongs to two run modes", "two definitions cannot share a main wing");
        book = OtherBook();
        book["client"]["extraWings"] = Ints(9912, 1648);
        Reject(With(book), "SoloStone.Runs.wing-test-v1.json: wing 1648 belongs to two run modes", "two definitions cannot share an extra wing");
        book = OtherBook();
        book["client"]["wing"] = 1647;
        Reject(With(book), "wing 1647 belongs to two run modes", "a main wing cannot be another definition's extra wing");
        Reject(ShippedExcept("gil", OtherBook(), HuntWithBonusWing(9912)), "SoloStone.Runs.gil-v1.json: wing 9912 belongs to two run modes",
            "a bonus wing cannot be another definition's wing");
        Reject(new[] { Entry(HuntWithBonusWing(9912)), Entry(OtherBook()) }, "SoloStone.Runs.wing-test-v1.json: wing 9912 belongs to two run modes",
            "a wing cannot be another definition's bonus wing, whichever loads first");
        Reject(ShippedExcept("gil", HuntWithBonusWing(9990), OtherHunt(9990)), "SoloStone.Runs.hunt-test-v1.json: wing 9990 belongs to two run modes",
            "two bonus missions cannot share a wing");
        Reject(With(OtherHunt(1650)), "SoloStone.Runs.hunt-test-v1.json: wing 1650 belongs to two run modes",
            "a bonus wing cannot be another definition's extra wing");

        // The checks the catalog made before wings still fire, with their messages.
        book = OtherBook();
        book["client"]["adventure"] = 414;
        Reject(With(book), "SoloStone.Runs.wing-test-v1.json: duplicate adventure or run id.", "two definitions cannot share an adventure");
        book = OtherBook();
        book["chapters"][1]["scenario"] = 2706;
        Reject(With(book), "SoloStone.Runs.wing-test-v1.json: scenario 2706 belongs to two run modes", "two definitions cannot share a scenario");
        book = OtherBook();
        book["chapters"][1]["scenario"] = 2821;
        Reject(new[] { Entry(book), Entry(Embedded("SoloStone.Runs.gil-v1.json")) },
            "SoloStone.Runs.gil-v1.json: bonus scenario 2821 belongs to two run modes", "a bonus scenario cannot be another definition's scenario");
        book = OtherBook();
        book["client"]["clientKey"] = 42;
        Reject(With(book), "SoloStone.Runs.wing-test-v1.json: duplicate run save key 42", "two definitions cannot share a save key");
        var (_, other) = Entry(OtherBook());
        Reject(Shipped().Append(("SoloStone.Runs.other-v1.json", other)), "SoloStone.Runs.other-v1.json holds SoloStone.Runs.wing-test-v1.json",
            "a resource must hold the definition it is named for");
    }
}
