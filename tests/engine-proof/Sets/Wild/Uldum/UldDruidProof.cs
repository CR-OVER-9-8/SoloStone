using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldDruidProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_133", (g, p, id) =>
        {
            Play(g, p, id); End(g);
            Expect(p.HandZone.Count == 1, "spare mana");
        });
        UldumProof.Case("ULD_134", (g, p, id) =>
        {
            var enemy = Summon(p.Opponent, "CS2_171");
            Play(g, p, id, enemy);
            Expect(enemy.Zone == p.Opponent.GraveyardZone && p.BoardZone.Count == 3, "stop after lethal");
            while (!p.BoardZone.IsFull) Summon(p, "CS2_120");
            Summon(p.Opponent, "CS2_182");
            p.UsedMana = 0;
            var blocked = Add(p, id);
            Expect(!p.Options().Any(t => t.Source == blocked), "blocked on full board");
        });
        UldumProof.Case("ULD_135", (g, p, id) =>
        {
            p.Hero.Damage = 17;
            Expect(g.Process(PlayCardTask.Any(p, Add(p, id), p.Hero, chooseOne: 2)), "heal mode");
            Expect(p.Hero.Damage == 5 && !p.BoardZone.Any(), "heal alone");
            p.UsedMana = 0;
            Expect(g.Process(PlayCardTask.Any(p, Add(p, id), chooseOne: 1)), "summon mode");
            Expect(p.BoardZone.Single().Card.Id == "ULD_135at", "Ancient");
        });
        UldumProof.Case("ULD_136", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.Choice.Choices.Count > 0 && p.Choice.Choices.All(i => g.IdEntityDic[i].Card[GameTag.CHOOSE_ONE] == 1), "Choose One offers");
            CoreCostProof.Answer(g, p.Choice.Choices.First());
        });
        UldumProof.Case("ULD_137", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.BoardZone.Count == 1, "empty hand");
            Add(p, "ULD_273"); Play(g, p, id);
            Expect(p.BoardZone.Count(m => m.Card.Id == "ULD_137t") == 2, "held large spell");
        });
        UldumProof.Case("ULD_138", (g, p, id) =>
        {
            var body = Add(p, id);
            Play(g, p, "ULD_273");
            Expect(body.Cost == 0, "paid seven");
            End(g); End(g);
            Expect(body.Cost == 5, "discount expires");
        });
        UldumProof.Case("ULD_139", (g, p, id) =>
        {
            Add(p, "CS2_182");
            Play(g, p, id);
            Expect(p.HandZone.Count == 1, "duplicates");
            while (p.DeckZone.Count > 1) p.SetasideZone.Add(p.DeckZone.Remove(0));
            Add(p, "CS2_120"); Play(g, p, id);
            Expect(p.HandZone.Select(x => x.Card.Id).SequenceEqual(new[] { "CS2_182", "CS2_120", "CS2_182", "CS2_120" }), "copy order");
        });
        UldumProof.Case("ULD_292", (g, p, id) =>
        {
            var full = g.CloneExact(history: true);
            var owner = full.Player1;
            while (owner.BoardZone.FreeSpace > 1) Summon(owner, "CS2_120");
            var surger = Add(owner, id);
            var modes = owner.Options().OfType<PlayCardTask>().Where(x => x.Source == surger).ToArray();
            Expect(modes.Any(x => x.ChooseOne == 1) && modes.All(x => x.ChooseOne != 2), "one slot permits buff only");
            var quest = (Spell)Play(g, p, "ULD_131");
            QuestRules.Advance(quest, 4);
            Play(g, p, id);
            Expect(p.BoardZone.Count == 2 && p.BoardZone.All(m => m.Health == 5 && m.AttackDamage == 5), "buff before copy");
        });
    }
}
