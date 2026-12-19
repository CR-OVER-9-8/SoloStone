using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class UldNeutralProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_157", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.HandZone.Count == 0, "inactive");
            Play(g, p, "ULD_131");
            Play(g, p, id);
            Expect(p.HandZone.Count == 1, "active quest");
        });
        UldumProof.Case("ULD_174", (g, p, id) =>
        {
            Kill(g, (Minion)Play(g, p, id));
            Expect(p.BoardZone.Single().Card.Id == "ULD_174t", "hatch");
        });
        UldumProof.Case("ULD_177", (g, p, id) =>
        {
            int before = p.DeckZone.Count;
            Kill(g, (Minion)Play(g, p, id));
            Expect(p.HandZone.Count == 8 && p.DeckZone.Count == before - 8, "eight draws");
        });
        UldumProof.Case("ULD_178", (g, p, id) =>
        {
            var body = Play(g, p, id);
            var tags = new Dictionary<string, GameTag>
            {
                ["ULD_178a"] = GameTag.WINDFURY, ["ULD_178a2"] = GameTag.DIVINE_SHIELD,
                ["ULD_178a3"] = GameTag.TAUNT, ["ULD_178a4"] = GameTag.RUSH
            };
            Expect(p.Choice.Choices.Count == 4, "four keyword choices");
            foreach (int first in p.Choice.Choices.ToArray())
            {
                var branch = g.CloneExact(history: true);
                var firstName = branch.IdEntityDic[first].Card.Id;
                CoreCostProof.Answer(branch, first);
                var remaining = branch.Player1.Choice.Choices;
                Expect(remaining.Count == 3 && remaining.All(i => branch.IdEntityDic[i].Card.Id != firstName),
                    "second prompt excludes the first keyword");
                var pending = branch.SaveSnapshot();
                foreach (int second in remaining)
                {
                    var restored = Game.LoadSnapshotWithPools(pending, g.OfflinePools);
                    var secondName = restored.IdEntityDic[second].Card.Id;
                    CoreCostProof.Answer(restored, second);
                    var result = restored.IdEntityDic[body.Id];
                    Expect(restored.Player1.Choice == null && tags.All(kv =>
                        (result[kv.Value] > 0) == (kv.Key == firstName || kv.Key == secondName)),
                        $"Siamat grants exactly {firstName} and {secondName}");
                }
            }
            CoreCostProof.Answer(g, p.Choice.Choices.First());
            CoreCostProof.Answer(g, p.Choice.Choices.First());
        });
        UldumProof.Case("ULD_179", (g, p, id) =>
        {
            var yeti = Summon(p, "CS2_182");
            var guard = Summon(p, "ULD_193");
            int attack = guard.AttackDamage;
            var commander = (Minion)Play(g, p, id);
            Expect(guard.AttackDamage == attack + 2, "taunt buff");
            Play(g, p, "ULD_143", yeti);
            Expect(yeti.HasTaunt && yeti.AttackDamage == 10, "new Taunt gains the aura");
            Play(g, p, "EX1_332", guard);
            Expect(!guard.HasTaunt && guard.AttackDamage == attack, "lost Taunt loses the aura");
            Kill(g, commander);
            Expect(yeti.AttackDamage == 8, "aura removal");
        });
        UldumProof.Case("ULD_182", (g, p, id) =>
        {
            var ally = Summon(p, "CS2_182");
            Play(g, p, id); End(g);
            Expect(ally.Damage == 1, "other ally");
        });
        UldumProof.Case("ULD_183", (g, p, id) =>
        {
            var ally = (Minion)Add(p, "CS2_182");
            Add(p, "CS2_029");
            Kill(g, (Minion)Play(g, p, id));
            Expect(ally.AttackDamage == 7 && ally.Health == 8, "hand buff");
        });
        UldumProof.Case("ULD_184", (g, p, id) =>
        {
            Kill(g, (Minion)Play(g, p, id));
            Expect(p.Opponent.Hero.Damage == 3, "enemy hero");
        });
        UldumProof.Case("ULD_185", (g, p, id) =>
        {
            var body = (Minion)Play(g, p, id);
            int attack = body.AttackDamage;
            body.TakeDamage(p.Opponent.Hero, 1); g.DeathProcessingAndAuraUpdate();
            Expect(body.AttackDamage == attack + 2, "damaged");
            body.TakeHeal(p.Hero, 1); g.DeathProcessingAndAuraUpdate();
            Expect(body.AttackDamage == attack, "healed");
        });
        UldumProof.Case("ULD_188", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.Choice.Choices.Count == 3 && p.Choice.Choices.All(i => g.IdEntityDic[i].Card.Cost == 4), "four-cost only");
            CoreCostProof.Answer(g, p.Choice.Choices.First());
        });
        UldumProof.Case("ULD_189", (g, p, id) =>
        {
            var body = (Minion)Play(g, p, id);
            Expect(body.Health == body.Card.Health * 2, "double health");
        });
        UldumProof.Case("ULD_190", (g, p, id) =>
        {
            Play(g, p, id, p.Opponent.Hero);
            Expect(p.Opponent.Hero.Damage == 5, "battlecry");
        });
        UldumProof.Case("ULD_191", (g, p, id) =>
        {
            var ally = Summon(p, "CS2_182");
            Play(g, p, id, ally);
            Expect(ally.Health == 7, "sidekick");
        });
        UldumProof.Case("ULD_196", (g, p, id) =>
        {
            var ally = Summon(p, "CS2_182");
            ally.Damage = 4;
            Play(g, p, id);
            Expect(ally.Damage == 0, "adjacent heal");
        });
        UldumProof.Case("ULD_197", (g, p, id) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            Play(g, p, id);
            Expect(enemy.AttackDamage == 2, "weaken");
            End(g);
            Expect(enemy.AttackDamage == 4, "expire");
        });
        UldumProof.Case("ULD_208", (g, p, id) =>
        {
            p.Hero.Damage = 7;
            Kill(g, (Minion)Play(g, p, id));
            Expect(p.Hero.Damage == 4 && p.BoardZone.Single().Health == 1, "heal and revive");
            Kill(g, p.BoardZone.Single());
            Expect(p.Hero.Damage == 1 && !p.BoardZone.Any(), "second heal");
        });
        UldumProof.Case("ULD_214", (g, p, id) =>
        {
            var enemy = Add(p.Opponent, "CS2_182");
            var ally = Add(p, "CS2_182");
            Play(g, p, id);
            Expect(enemy.Cost == 3 && ally.Cost == 4, "opposing discount");
        });
        UldumProof.Case("ULD_215", (g, p, id) =>
        {
            Play(g, p, id); End(g);
            Expect(p.BoardZone.Last().Card.Id == "ULD_215t", "Scarab");
        });
        UldumProof.Case("ULD_250", (g, p, id) =>
        {
            Kill(g, (Minion)Play(g, p, id));
            Expect(p.HandZone.Count == 2 && p.HandZone.All(x => x.Card.Id == "ULD_215t"), "Scarab pair");
        });
        UldumProof.Case("ULD_271", (g, p, id) => Expect(((Minion)Play(g, p, id)).Damage == 3, "self damage"));
        UldumProof.Case("ULD_290", (g, p, id) =>
        {
            Play(g, p, id);
            var ally = (Minion)Add(p, "CS2_182");
            Play(g, p, "CS2_182");
            Expect(ally.AttackDamage == 5 && ally.Health == 6, "only held minion");
        });
        UldumProof.Case("ULD_719", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.BoardZone.Count == 3 && p.BoardZone.All(x => x.Card.Id == id), "non-recursive hares");
        });
        foreach (var id in new[] { "ULD_205", "ULD_274", "ULD_275", "ULD_721", "ULD_723" })
            UldumProof.Case(id, (g, p, card) =>
            {
                Kill(g, (Minion)Play(g, p, card));
                var revived = p.BoardZone.Single();
                Expect(revived.Health == 1 && revived[GameTag.REBORN] == 0, "single revival");
                if (card == "ULD_721") Expect(revived[GameTag.DIVINE_SHIELD] == 1, "fresh shield");
                Kill(g, revived);
                Expect(!p.BoardZone.Any(), "no third life");
            });
        foreach (var pair in new[] { ("ULD_193", GameTag.TAUNT), ("ULD_194", GameTag.POISONOUS), ("ULD_450", GameTag.LIFESTEAL) })
            UldumProof.Case(pair.Item1, (g, p, id) => Expect(Play(g, p, id)[pair.Item2] == 1, "keyword"));
    }
}
