using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

internal static class UldShamanProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_158", (g, p, id) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            Play(g, p, id);
            Expect(enemy.Damage == 1 && p.OverloadOwed == 1, "overload and damage");
        });
        UldumProof.Case("ULD_169", (g, p, id) =>
        {
            var body = Add(p, id);
            Summon(p.Opponent, "CS2_182");
            Summon(p, "CS2_182");
            Expect(body.Cost == body.Card.Cost - 2, "both boards");
        });
        UldumProof.Case("ULD_170", (g, p, id) =>
        {
            Play(g, p, id);
            Summon(p, "DAL_614");
            Play(g, p, id, p.Opponent.Hero);
            Expect(p.Opponent.Hero.Damage == 3, "conditional targeting");
        });
        UldumProof.Case("ULD_171", (g, p, id) =>
        {
            var totem = Summon(p, "CS2_052");
            var other = Summon(p, "CS2_182");
            Play(g, p, id);
            Expect(totem.AttackDamage == 2 && other.AttackDamage == 4, "Totems only");
        });
        UldumProof.Case("ULD_172", (g, p, id) =>
        {
            Summon(p, "ULD_174"); Summon(p.Opponent, "ULD_208");
            Play(g, p, id);
            Expect(p.BoardZone.Single().Card.IsRace(Race.MURLOC) &&
                p.Opponent.BoardZone.Single().Card.IsRace(Race.MURLOC), "transform both boards");

            var revived = Summon(p, "ULD_723");
            Kill(g, revived);
            var body = p.BoardZone.Last();
            new TransformTask("ULD_723", EntityType.TARGET, clearNativeKeywords: true).Process(g, p, body, body);
            Expect(body[GameTag.HAS_BEEN_REBORN] == 0 && body[GameTag.REBORN] == 1, "fresh Murmy");
            Kill(g, body);
            Expect(p.BoardZone.Last() != body && p.BoardZone.Last().Card.Id == "ULD_723", "Murmy revives");
            var muted = Summon(p, "ULD_174");
            Play(g, p, "EX1_332", muted);
            new TransformTask("TRL_520", EntityType.TARGET, clearNativeKeywords: true).Process(g, p, muted, muted);
            Expect(!muted.IsSilenced && muted.HasDeathrattle, "fresh Tastyfin Deathrattle");
        });
        UldumProof.Case("ULD_173", (g, p, id) =>
        {
            var ally = Summon(p, "CS2_182");
            var body = (Minion)Play(g, p, id);
            Expect(ally.AttackDamage == 4, "inactive");
            Play(g, p, "ULD_158");
            Expect(ally.AttackDamage == 6 && body.AttackDamage == body.Card[GameTag.ATK], "owed, exclude self");
            End(g); End(g);
            Expect(ally.AttackDamage == 6, "locked");
            End(g); End(g);
            Expect(ally.AttackDamage == 4, "unlocked");
        });
        UldumProof.Case("ULD_276", (g, p, id) =>
        {
            Play(g, p, id); End(g);
            Expect(p.HandZone.Single().Card[GameTag.MARK_OF_EVIL] == 1, "Lackey");
        });
        UldumProof.Case("ULD_413", (g, p, id) =>
        {
            Summon(p, "CS2_052"); Summon(p, "CS2_182");
            Play(g, p, id);
            Expect(p.BoardZone.Count == 3 && p.BoardZone.Count(m => m.Card.Id == "CS2_052") == 2, "one copy");
        });
    }
}
