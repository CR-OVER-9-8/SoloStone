using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

// Plugin-only. The run modes this build ships: data/runs/*.json, embedded as SoloStone.Runs.<id>-v<n>.json and parsed with
// the strict EmbeddedJson parser once, on first use. A definition that fails to parse fails loudly: it is shipped data.
internal static class RunCatalog
{
    private const string Prefix = "SoloStone.Runs.";
    private static readonly Lazy<IReadOnlyList<RunDefinition>> all = new Lazy<IReadOnlyList<RunDefinition>>(Load);

    // Test seam (CI suites only): stands in for the shipped catalog, for example with a shipped adventure paused. Null
    // restores the embedded catalog.
    internal static IReadOnlyList<RunDefinition> TestOverride;

    internal static IReadOnlyList<RunDefinition> All => TestOverride ?? all.Value;

    // The run mode whose client scenario this is (Dungeon Run: 2663), or null.
    internal static RunDefinition ForScenario(int scenario) =>
        scenario == 0 ? null : All.FirstOrDefault(d => d.Client.Scenario == scenario || d.ChapterFor(scenario) != null);

    internal static RunDefinition ForBonusScenario(int scenario) =>
        scenario == 0 ? null : All.FirstOrDefault(definition => definition.BonusChallenge != null && definition.BonusChallenge.Scenario == scenario);

    internal static RunDefinition ForAdventure(int adventure) =>
        adventure == 0 ? null : All.FirstOrDefault(definition => definition.Client.Adventure == adventure);

    // The run mode that owns this client save key (its server or its client key), or null. Key 0 is no key.
    internal static RunDefinition ForSaveKey(int key) =>
        key == 0 ? null : All.FirstOrDefault(definition => definition.Client.ServerKey == key || definition.Client.ClientKey == key);

    // A client save batch that writes any key of a paused run mode is refused whole, before anything in it is written: the
    // client is told the batch failed, so writing its other requests first would commit part of a refused batch.
    internal static bool WritesPausedRun(IEnumerable<int> keys) =>
        keys != null && keys.Any(key => ForSaveKey(key) is { } definition && !definition.Enabled);

    // Whether the Modes screen opens the adventure chooser (true) or the one visible run mode's own screen. It counts the
    // ways in, not the adventures: a mode's bonus challenge is a mode of its own that only the chooser offers (shown
    // locked there until earned; the client asks CanPlayMode). One adventure with a bonus challenge still needs the
    // chooser, or pausing every other adventure would leave its bonus challenge with no way in. visible: the run modes
    // the player can see.
    internal static bool UsesChooser(IEnumerable<RunDefinition> visible) =>
        visible.Where(definition => definition?.Enabled == true).Sum(definition => definition.BonusChallenge == null ? 1 : 2) > 1;

    private static IReadOnlyList<RunDefinition> Load()
    {
        if (NpcWorldJson.Parser == null) NpcWorldJson.Parser = EmbeddedJson.Parse;
        var assembly = Assembly.GetExecutingAssembly();
        // Parsed lazily, one resource at a time, so a resource is checked against the ones before it as it is read.
        IReadOnlyList<RunDefinition> definitions = CheckDefinitions(assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal)
            .Select(name =>
            {
                using (Stream stream = assembly.GetManifestResourceStream(name))
                using (var reader = new StreamReader(stream))
                    return (name, RunDefinition.Parse(reader.ReadToEnd()));
            }));
        // The reward table loads with the definitions it pays (#27): every shipped round has a row, and no row — paid under
        // any pace a save can carry — exceeds the receipt amount cap a paid receipt must fit (LocalProfile's validation).
        RunRewardTable rewards = RunRewardTable.Rewards();
        rewards.CheckPayoutBounds(GrindTiers.All, LocalProfile.MaximumRunRewardAmount);
        foreach (RunDefinition definition in definitions)
            rewards.CheckCoverage(definition.Rounds.Count);
        return definitions;
    }

    // The checks between a catalog's definitions, apart from where they are read (Load: the embedded resources; the suites:
    // definitions of their own). Each resource must hold the definition it is named for, and no two definitions may share
    // a run id, an adventure, a scenario (chapters and bonus mission included), a save key or a client wing: the client asks
    // about wings one at a time (OwnsWing, IsWingEventActive), so a shared wing would answer for both adventures. The main
    // wing, the extra wings and the bonus mission's wing all count; a definition's bonus wing may be one of its own wings
    // (Monster Hunt's bonus mission is on 1650, one of its extra wings).
    internal static IReadOnlyList<RunDefinition> CheckDefinitions(IEnumerable<(string Name, RunDefinition Definition)> entries)
    {
        var definitions = new List<RunDefinition>();
        var saveKeys = new HashSet<int>();
        var scenarios = new HashSet<int>();
        var wings = new HashSet<int>();
        foreach ((string name, RunDefinition definition) in entries)
        {
            if (definition.ResourceName != name) throw new InvalidDataException(name + " holds " + definition.ResourceName);
            if (definitions.Any(d => d.Id == definition.Id || d.Client.Adventure == definition.Client.Adventure))
                throw new InvalidDataException(name + ": duplicate adventure or run id.");
            foreach (int scenario in definition.Scenarios())
                if (!scenarios.Add(scenario))
                    throw new InvalidDataException(name + ": scenario " + scenario + " belongs to two run modes");
            if (definition.BonusChallenge != null && !scenarios.Add(definition.BonusChallenge.Scenario))
                throw new InvalidDataException(name + ": bonus scenario " + definition.BonusChallenge.Scenario + " belongs to two run modes");
            foreach (int key in new[] { definition.Client.ServerKey, definition.Client.ClientKey })
                if (!saveKeys.Add(key)) throw new InvalidDataException(name + ": duplicate run save key " + key);
            foreach (int wing in definition.AllWings())
                if (!wings.Add(wing)) throw new InvalidDataException(name + ": wing " + wing + " belongs to two run modes");
            definitions.Add(definition);
        }
        return definitions;
    }
}
