using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldRogueProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_186", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.HandZone.Single().Card[GameTag.REBORN] == 1, "Reborn pool");
        });
        UldumProof.Case("ULD_231", (g, p, id) =>
        {
            Play(g, p, id); Play(g, p, "ULD_285");
            Expect(p.HandZone.Single().Card[GameTag.COMBO] == 1, "Combo pool");
        });
        UldumProof.Case("ULD_280", (g, p, id) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            Kill(g, (Minion)Play(g, p, id));
            Expect(enemy.Zone == p.Opponent.HandZone, "return enemy");
        });
        UldumProof.Case("ULD_285", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.Hero.Weapon.AttackDamage == 2, "first");
            Play(g, p, id);
            Expect(p.Hero.Weapon.AttackDamage == 4, "combo");
        });
        UldumProof.Case("ULD_286", (g, p, id) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            Play(g, p, id, enemy);
            Play(g, p, "EX1_246", enemy);
            var restored = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
            var display = restored.Player1.DeckZone.Where(x => x.Card.Id == "ULD_286t")
                .Select(x => x[GameTag.TAG_SCRIPT_DATA_NUM_1]).Distinct().Single();
            Expect(display != enemy.Id && restored.IdEntityDic[display].Card.Id == "CS2_182"
                && restored.Player1.Opponent.BoardZone.Single().Card.Id != "CS2_182", "frozen Shadow name after Hex and restore");
            var shadows = p.DeckZone.Where(x => x.Card.Id == "ULD_286t").ToArray();
            Expect(shadows.Length == 3, "shuffle three");
            foreach (var shadow in shadows) if (shadow.Zone == p.DeckZone) Generic.Draw(p, shadow);
            g.DeathProcessingAndAuraUpdate();
            Expect(p.BoardZone.Count(m => m.Card.Id == "CS2_182") == 3 && p.HandZone.Count >= 1, "draw summons");
        });
        UldumProof.Case("ULD_286", (g, p, id) =>
        {
            End(g);
            Play(g, p.Opponent, "ULD_168");
            var lackey = Summon(p.Opponent, "DAL_614");
            End(g);
            Expect(lackey.AttackDamage == 4 && lackey.BaseHealth == 4, "enemy Tekahn aura active");
            DiscoverRealProof.Deck(p);
            Play(g, p, id, lackey);
            var original = p.DeckZone.First();
            Play(g, p, "TIME_432");
            CoreCostProof.Answer(g, p.Choice.Choices.Single());
            CoreCostProof.Answer(g, p.Choice.Choices.Single());
            var copy = p.HandZone.Single(card => card.Card.Id == "ULD_286t");
            int display = copy[GameTag.TAG_SCRIPT_DATA_NUM_1];
            var stored = PayloadRules.Entries(copy, 1).Single();
            Expect(display == original[GameTag.TAG_SCRIPT_DATA_NUM_1] && g.IdEntityDic[display].Card == lackey.Card
                && stored.Id != display && !PayloadRules.SharedWith(stored, p.PlayerId)
                && !PayloadRules.SharedWith(stored, p.Opponent.PlayerId),
                "Shadow copy in hand names the public definition and keeps its payload private");
            PlayEntity(g, p, copy);
            var summoned = p.BoardZone.Single();
            Expect(summoned.Card == lackey.Card && summoned.AttackDamage == 1 && summoned.Health == 1,
                "Shadow summons a living Lackey outside the enemy Tekahn aura");
        });
        UldumProof.Case("ULD_288", (g, p, id) =>
        {
            var egg = (Minion)Add(p, "ULD_174");
            Play(g, p, id);
            Expect(egg.AttackDamage == 1 && egg.Health == 1 && egg.Cost == 1, "change Deathrattle");
        });
        foreach (var key in new[] { "ULD_327", "ULD_328" })
            UldumProof.Case(key, (g, p, id) =>
            {
                Play(g, p, id);
                Expect(p.HandZone.Count == (id == "ULD_327" ? 1 : 2) &&
                    p.HandZone.All(x => x.Card.Class != CardClass.NEUTRAL && !CardClassRules.IsClassCard(x.Card, p.HeroClass)), "off class");
            });
        UldumProof.Case("ULD_715", (g, p, id) =>
        {
            Play(g, p, id);
            foreach (var player in new[] { p, p.Opponent })
                Expect(player.Hero.Weapon.Card.Id == "ULD_715t" && player.Hero.Weapon[GameTag.POISONOUS] == 1, "two poisonous knives");
        });
    }
}
