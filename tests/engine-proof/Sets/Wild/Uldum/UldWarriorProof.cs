using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldWarriorProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_195", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.Choice.Choices.Count == 3 && p.Choice.Choices.All(i => g.IdEntityDic[i].Card[GameTag.TAUNT] == 1), "Taunt choices");
            CoreCostProof.Answer(g, p.Choice.Choices.First());
        });
        UldumProof.Case("ULD_206", (g, p, id) =>
        {
            Kill(g, (Minion)Play(g, p, id));
            var body = p.BoardZone.Single();
            Expect(body.Health == 1 && body[GameTag.RUSH] == 1 && body[GameTag.REBORN] == 0, "reborn rusher");
        });
        UldumProof.Case("ULD_253", (g, p, id) =>
        {
            Add(p, id);
            Play(g, p, "ULD_256");
            PlayEntity(g, p, p.HandZone.Single());
            Expect(p.BoardZone.Count == 2 && p.BoardZone.All(m => m.AttackDamage == 5 && m.Health == 8), "buffed Wardens");
        });
        foreach (var buff in new[] { "ULD_256", "ULD_258" })
            UldumProof.Case(buff, (g, p, id) =>
            {
                var guard = (Minion)Add(p, "ULD_253");
                var yeti = (Minion)Add(p, "CS2_182");
                Play(g, p, id);
                if (id == "ULD_258") End(g);
                Expect(guard.AttackDamage == 5 && yeti.AttackDamage == 4, "Taunts only");
            });
        UldumProof.Case("ULD_707", (g, p, id) =>
        {
            Summon(p, "CS2_182").Damage = 1;
            Summon(p.Opponent, "CS2_182").Damage = 1;
            var spared = Summon(p, "CS2_120");
            Play(g, p, id);
            Expect(p.BoardZone.Single() == spared && !p.Opponent.BoardZone.Any(), "both boards");
        });
        UldumProof.Case("ULD_708", (g, p, id) =>
        {
            Play(g, p, id);
            for (int i = 1; i <= 2; i++)
            {
                Expect(g.Process(HeroAttackTask.Any(p, p.Opponent.Hero)), "swing");
                Expect(p.HandZone.Count(x => x.Card[GameTag.MARK_OF_EVIL] == 1) == i, "Lackey");
                if (i == 1) { End(g); End(g); }
            }
        });
        UldumProof.Case("ULD_709", (g, p, id) =>
        {
            Play(g, p, id);
            Play(g, p, "CS2_106");
            var target = Summon(p.Opponent, "CS2_182");
            Expect(g.Process(HeroAttackTask.Any(p, target)) && p.Hero.Armor == 1 && p.Hero.Damage == 0, "armor before retaliation");
        });
        UldumProof.Case("ULD_720", (g, p, id) =>
        {
            var ally = Summon(p, "CS2_182");
            ally.Damage = 2;
            Play(g, p, id, ally);
            Expect(p.BoardZone.Count(m => m.Card.Id == "CS2_182" && m.Health == 3) == 2, "damaged copy");
            var berserker = Summon(p, "ULD_185");
            berserker.Damage = 1;
            g.DeathProcessingAndAuraUpdate();
            Play(g, p, id, berserker);
            var copy = p.BoardZone.Single(m => m.Card.Id == "ULD_185" && m != berserker);
            Expect(g.History && copy.Health == 1 && copy.AttackDamage == 3
                && copy.AppliedEnchantments.Count(e => e.Card.Id == "ULD_185e") == 1, "single Enrage bonus and attachment");
            copy.Damage = 0;
            g.DeathProcessingAndAuraUpdate();
            Expect(copy.AttackDamage == 1 && (copy.AppliedEnchantments?.Count(e => e.Card.Id == "ULD_185e") ?? 0) == 0,
                "healing removes Enrage and its history attachment");
        });
    }
}
