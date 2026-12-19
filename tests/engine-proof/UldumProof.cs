using HsSim;
using SabberStoneCore.Enums;
using SabberStoneCore.Actions;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class UldumProof
{
    private static readonly HashSet<string> Covered = new();

    private static void VerifyEvent(string id, int seed)
    {
        var g = WildSetsProof.CreateGame(seed, SabberStoneCore.Config.GenerationFormat.Wild);
        var p = g.Player1;
        var quest = (Spell)Play(g, p, id);
        Core2026Proof.Check(quest.QuestProgress == 0, id + " initial progress");
        if (id == "ULD_431") Summon(p, "ULD_217");
        if (id == "ULD_326") Add(p, "CS2_182");
        if (id == "ULD_155") Summon(p.Opponent, "CS2_182");
        if (id == "ULD_291") Play(g, p, "CS2_182");
        Core2026Proof.Check(quest.QuestProgress == 0, id + " unrelated event");
        QuestRules.Advance(quest, quest.QuestTotalProgress - 1);
        var bytes = g.SaveSnapshot();
        var clone = g.CloneExact(history: true);
        var restored = Game.LoadSnapshotWithPools(bytes, g.OfflinePools);
        Core2026Proof.Check(bytes.SequenceEqual(restored.SaveSnapshot()), id + " pending snapshot");
        foreach (var game in new[] { g, clone, restored })
        {
            var owner = game.Player1;
            switch (id)
            {
                case "ULD_131": End(game); End(game); break;
                case "ULD_155": Play(game, owner, "CS2_182"); break;
                case "ULD_433": Play(game, owner, "CS2_029", owner.Opponent.Hero); break;
                case "ULD_431": Play(game, owner, "ULD_217"); break;
                case "ULD_724": owner.Hero.Damage = 2; Play(game, owner, "CS2_007", owner.Hero); break;
                case "ULD_326": Add(owner, "CS2_029"); game.DeathProcessingAndAuraUpdate(); break;
                case "ULD_291": Play(game, owner, "EX1_015"); break;
                case "ULD_140": Play(game, owner, "CS2_023"); break;
                case "ULD_711":
                    Play(game, owner, "CS2_106");
                    Core2026Proof.Check(game.Process(HeroAttackTask.Any(owner, owner.Opponent.Hero)), "swing");
                    break;
            }
            Core2026Proof.Check(owner.Hero.HeroPower.Card.Id == id + (id == "ULD_711" ? "p3" : "p"), id + " event completion");
            owner.UsedMana = 0;
            if (id == "ULD_131") Core2026Proof.Check(owner.ChooseBoth && owner.Hero.HeroPower.IsPassiveHeroPower, "passive reward");
            else
            {
                if (id == "ULD_431") Summon(owner, "DAL_575");
                var target = id == "ULD_431" || id == "ULD_724" ? Summon(owner, "CS2_182") : null;
                Core2026Proof.Check(game.Process(HeroPowerTask.Any(owner, target)), id + " activate reward");
                switch (id)
                {
                    case "ULD_155": Core2026Proof.Check(owner.BoardZone.First().AttackDamage == 6, "Roar"); break;
                    case "ULD_433": Core2026Proof.Check(owner.HandZone.Count == 1, "Scroll"); break;
                    case "ULD_431": Core2026Proof.Check(owner.BoardZone.Count(m => m.Card.Id == "CS2_182" && m.AttackDamage == 2 && m.Health == 2) == 2, "Khadgar doubles Wraps at 2/2"); break;
                    case "ULD_724": Core2026Proof.Check(target.AttackDamage == 7, "Eye"); break;
                    case "ULD_326": Core2026Proof.Check(owner.Hero.Weapon?.Card.Id == "ULD_326t", "Blade"); break;
                    case "ULD_291":
                        int count = owner.HandZone.Count;
                        Play(game, owner, "EX1_015");
                        Core2026Proof.Check(owner.HandZone.Count == count + 2, "double draw");
                        End(game);
                        Core2026Proof.Check(!owner.ExtraBattlecry, "Heart expires");
                        break;
                    case "ULD_140": Core2026Proof.Check(owner.HandZone.Last().Cost == 0, "Tome"); break;
                    case "ULD_711": Core2026Proof.Check(owner.BoardZone.Single().Card.Id == "ULD_711t", "Golem"); break;
                }
            }
        }
        Core2026Proof.Check(Canonical.State(g) == Canonical.State(clone) && Canonical.State(g) == Canonical.State(restored), id + " continuation");
    }

    internal static void Case(string id, Action<Game, Controller, string> scenario)
    {
        Covered.Add(id);
        for (int seed = 1; seed <= 3; seed++)
        {
            var game = WildSetsProof.CreateGame(seed, SabberStoneCore.Config.GenerationFormat.Wild);
            try
            {
                scenario(game, game.Player1, id);
                var state = Canonical.State(game);
                Core2026Proof.Check(state == Canonical.State(game.CloneExact(history: true)), "clone");
                var restored = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
                Core2026Proof.Check(state == Canonical.State(restored), "snapshot");
            }
            catch (Exception error) { throw new Exception($"{id} seed {seed}", error); }
        }
    }

    internal static void Run()
    {
        Covered.Clear();
        foreach (var id in new[] { "ULD_131", "ULD_155", "ULD_433", "ULD_431", "ULD_724", "ULD_326", "ULD_291", "ULD_140", "ULD_711" })
        {
            Covered.Add(id);
            for (int seed = 1; seed <= 3; seed++) VerifyEvent(id, seed);
            var game = QuestLifecycleProof.Fixture();
            var owner = game.Player1;
            var old = owner.Hero.HeroPower;
            var quest = (Spell)Play(game, owner, id);
            if (quest.QuestProgress != 0 || quest.QuestTotalProgress < 4) throw new Exception(id + " opening");
            QuestRules.Advance(quest, quest.QuestTotalProgress - 1);
            if (owner.Hero.HeroPower != old) throw new Exception(id + " premature completion");
            QuestRules.Advance(quest, 2);
            if (id == "ULD_131")
            {
                var replay = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
                var druid = replay.Player1;
                Core2026Proof.Check(druid[GameTag.CHOOSE_BOTH] == 1 && druid.ChooseBoth, "restored Tear aura");
                var baseline = replay.SaveSnapshot();
                var other = Summon(druid, "CS2_182");
                var generated = Generic.DrawCard(druid,
                    GeneratedDefinitionRules.Creation(Cards.FromId("END_010"), Cards.FromId("CORE_EX1_012")));
                druid.UsedMana = 0;
                Core2026Proof.Check(replay.Process(PlayCardTask.Any(druid, generated)) && druid.Choice == null
                    && other.AttackDamage == 1 && other.Health == 1, "Tear runs both generated components");
                replay.RestoreRewindBaseline(baseline);
                druid = replay.Player1;
                Core2026Proof.Check(druid[GameTag.CHOOSE_BOTH] == 1 && druid.ChooseBoth, "rewound Tear aura");
                new SabberStoneCore.Tasks.SimpleTasks.ReplaceHeroPower(old.Card).Process(replay, druid, druid.Hero, null);
                Core2026Proof.Check(druid[GameTag.CHOOSE_BOTH] == 0 && !druid.ChooseBoth, "replaced Tear");
            }
            var reward = owner.Hero.HeroPower;
            if (reward.Card.Id != id + (id == "ULD_711" ? "p3" : "p") || QuestRules.Advance(quest) ||
                owner.Hero.HeroPower != reward || owner.ChooseBoth != (id == "ULD_131"))
                throw new Exception(id + " replacement");
        }
        QuestBoundaries();
        Console.WriteLine("Uldum quest replacements passed");
        UldHunterProof.Run();
        UldWarriorProof.Run();
        UldPaladinProof.Run();
        UldPriestProof.Run();
        UldDruidProof.Run();
        UldShamanProof.Run();
        UldMageProof.Run();
        UldRogueProof.Run();
        UldWarlockProof.Run();
        UldNeutralSpecialProof.Run();
        UldNeutralMoreProof.Run();
        UldNeutralProof.Run();
        var expected = Cards.All.Where(c => c.Collectible && c.Id.StartsWith("ULD_", StringComparison.Ordinal))
            .Select(c => c.Id).Except(new[] { "ULD_003", "ULD_181", "ULD_217", "ULD_273" }).ToHashSet();
        if (Covered.Count != 131 || !Covered.SetEquals(expected))
            throw new Exception("Uldum coverage missing " + string.Join(", ", expected.Except(Covered))
                + " extra " + string.Join(", ", Covered.Except(expected)));
        Console.WriteLine("Uldum card scenarios passed for 131 new printings across three seeds");
    }

    private static void QuestBoundaries()
    {
        foreach (var id in new[] { "ULD_131", "ULD_155", "ULD_433", "ULD_431", "ULD_724",
            "ULD_326", "ULD_291", "ULD_140", "ULD_711" })
        {
            var g = WildSetsProof.CreateGame(19, SabberStoneCore.Config.GenerationFormat.Wild);
            var p = g.Player1;
            var quest = (Spell)Play(g, p, id);
            void Progress(int n) => Core2026Proof.Check(quest.QuestProgress == n,
                $"{id} expected progress {n}, got {quest.QuestProgress}");
            switch (id)
            {
                case "ULD_131":
                    p.OverloadLocked = 2;
                    p.UsedMana = 8;
                    End(g); End(g);
                    Progress(0);
                    for (int i = 0; i < 4; i++) { End(g); End(g); }
                    p.Hero.Damage = 15;
                    Play(g, p, "ULD_135", p.Hero);
                    Core2026Proof.Check(p.Hero.Damage == 3 && p.BoardZone.Single().Card.Id == "ULD_135at",
                        "Ossirian Tear combines both Hidden Oasis modes");
                    break;
                case "ULD_155":
                    for (int i = 0; i < 5; i++) Summon(p, "CS2_182");
                    Progress(5);
                    Play(g, p, "ULD_713");
                    Progress(7);
                    break;
                case "ULD_433":
                    Play(g, p, "CS2_023");
                    Progress(1);
                    End(g);
                    Play(g, p.Opponent, "CS2_023");
                    Progress(1);
                    break;
                case "ULD_431":
                    Kill(g, (Minion)Play(g, p, "ULD_217"));
                    Progress(1);
                    QuestRules.Advance(quest, 4);
                    while (!p.BoardZone.IsFull) Summon(p, "CS2_182");
                    p.UsedMana = 0;
                    Core2026Proof.Check(!p.Options().Any(t => t is HeroPowerTask), "Wraps blocked on a full board");
                    break;
                case "ULD_724":
                    Play(g, p, "CS2_007", p.Hero);
                    Progress(0);
                    p.Hero.Damage = 1;
                    Play(g, p, "CS2_007", p.Hero);
                    Progress(1);
                    break;
                case "ULD_326":
                    Add(p, "CS2_182");
                    Add(p, "ULD_285");
                    g.DeathProcessingAndAuraUpdate();
                    Progress(0);
                    Play(g, p, "ULD_328");
                    Progress(2);
                    break;
                case "ULD_291":
                    Summon(p, "EX1_015");
                    Progress(0);
                    Play(g, p, "EX1_015");
                    Progress(1);
                    break;
                case "ULD_140":
                    Add(p, "CS2_182");
                    Progress(0);
                    Play(g, p, "CS2_023");
                    Progress(2);
                    break;
                case "ULD_711":
                    Play(g, p, "CS2_106");
                    Progress(0);
                    QuestRules.Advance(quest, 5);
                    Core2026Proof.Check(g.Process(HeroPowerTask.Any(p)) && p.Hero.HeroPower.IsExhausted, "first golem");
                    Core2026Proof.Check(g.Process(HeroAttackTask.Any(p, p.Opponent.Hero)) && !p.Hero.HeroPower.IsExhausted,
                        "hero attack refreshes the reward");
                    Core2026Proof.Check(g.Process(HeroPowerTask.Any(p)) && p.BoardZone.Count == 2, "second golem");
                    break;
            }
        }
    }
}
