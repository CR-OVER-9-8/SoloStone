using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using DeepCloneableRandom = SabberStoneCore.Model.Util.DeepCloneableRandom;
using static Core2026Proof;

internal static class LackeyProof
{
    [GroupProof("conscripter-lackeys")]
    internal static void Run()
    {
        var game = ImbueProof.Make(CardClass.PRIEST);
        var owner = game.Player1;
        var faceless = Generate(game, "DAL_613");
        PlayEntity(game, owner, faceless);
        var summoned = owner.BoardZone.Single(m => m != faceless);
        Core2026Proof.Check(owner.BoardZone.Count == 2 && summoned.Card.Cost == 2,
            "Faceless Lackey summons one minion from the exact printed 2-Cost bucket");

        game = ImbueProof.Make(CardClass.PRIEST);
        owner = game.Player1;
        faceless = Generate(game, "DAL_613");
        while (owner.BoardZone.Count < 6) Summon(owner, "CS2_231");
        var occupants = owner.BoardZone.Select(m => m.Id).ToHashSet();
        PlayEntity(game, owner, faceless);
        Core2026Proof.Check(owner.BoardZone.IsFull && owner.BoardZone.Where(m => m != faceless).Select(m => m.Id).ToHashSet().SetEquals(occupants),
            "Faceless Lackey leaves existing minions in place when its play fills the board");

        game = ImbueProof.Make(CardClass.PRIEST);
        owner = game.Player1;
        var draconic = Generate(game, "DRG_052");
        PlayEntity(game, owner, draconic);
        Core2026Proof.Check(owner.Choice != null, "Draconic Lackey opens a Discover");
        var offers = owner.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
        Core2026Proof.Check(offers.Length == 3 && offers.All(card => card is Minion && card.Card.IsRace(Race.DRAGON)),
            "Draconic Lackey offers three Dragons");
        B18GeneratedProof.Answer(game, offers[1].Id);
        Core2026Proof.Check(owner.Choice == null && owner.HandZone.Single().Id == offers[1].Id,
            "only the selected Dragon enters hand");
        Console.WriteLine("PASS EVIL Conscripter generates both Lackeys; exact summon, full board, Dragon Discover");
    }

    internal static IPlayable Generate(Game game, string expected)
    {
        var conscripter = (Minion)Play(game, game.Player1, "DAL_413");
        var pool = LegacyGenerationV1.Get("Lackeys");
        int seed = Enumerable.Range(1, 100).First(candidate =>
            pool[new DeepCloneableRandom(candidate).Next(pool.Count)].Id == expected);
        game.SetRandomSeed(seed);
        Kill(game, conscripter);
        var lackey = game.Player1.HandZone.Single();
        Core2026Proof.Check(lackey.Card.Id == expected, "seeded EVIL Conscripter generates " + expected);
        return lackey;
    }
}
