using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldPriestProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_262", (g, p, id) =>
        {
            var amet = (Minion)Play(g, p, id);
            amet.Damage = 3;
            var ally = (Minion)Play(g, p, "CS2_120");
            Expect(ally.Health == amet.Health, "Amet current health");
            var sprite = (Minion)Play(g, p, "EDR_469");
            Expect(sprite.Untouchable && sprite.Health == sprite.Card.Health, "Amet skips Dormant");
        });
        UldumProof.Case("ULD_265", (g, p, id) =>
        {
            var ally = Summon(p, "CS2_182");
            Play(g, p, id, ally);
            Kill(g, ally);
            Expect(p.BoardZone.Single().Health == 1, "granted revival");
            Kill(g, Summon(p, "ULD_723"));
            var murmy = p.BoardZone.Single(m => m.Card.Id == "ULD_723");
            Play(g, p, id, murmy);
            Kill(g, murmy);
            Expect(p.BoardZone.Any(m => m.Card.Id == "ULD_723" && m != murmy), "second Murmy revival");
        });
        UldumProof.Case("ULD_266", (g, p, id) =>
        {
            var ally = Summon(p, "CS2_182");
            Kill(g, (Minion)Play(g, p, id));
            Expect(ally.AttackDamage == 5 && ally.Health == 6, "buff before Reborn");
        });
        UldumProof.Case("ULD_268", (g, p, id) =>
        {
            Expect(Cards.FromId(id).ConsumesHistory, "enrolls history consumer");
            Play(g, p, id);
            Expect(p.BoardZone.Count == 1, "empty history");
            var taka = Summon(p, "DINO_430");
            PayloadRules.StoreCard(taka, 1, Cards.FromId("CS2_171"), PayloadPolicy.Copy | PayloadPolicy.Resummon);
            Kill(g, taka);
            Play(g, p, id);
            var revived = p.BoardZone.Single(m => m.Card.Id == "DINO_430");
            Expect(PayloadRules.Entries(revived, 1).Single().Card.Id == "CS2_171", "resummon payload");
            Expect(revived[GameTag.REBORN] == 1, "resurrection with Reborn");
        });
        UldumProof.Case("ULD_269", (g, p, id) =>
        {
            var egg = Summon(p, "ULD_174");
            egg.Damage = 1;
            Play(g, p, id, egg);
            Expect(egg.Zone == p.GraveyardZone && p.BoardZone.Any(m => m.Card.Id == "ULD_174t") &&
                p.BoardZone.Single(m => m.Card.Id == "ULD_174").Damage == 0, "rattle then fresh egg");
            p[HeraldRules.Progress] = 2;
            var soldier = Summon(p, "CATA_565t");
            p[HeraldRules.Progress] = 4;
            Play(g, p, id, soldier);
            Expect(p.BoardZone.Single(m => m.Card.Id == "CATA_565t")[HeraldRules.RealizedFactor] == 2, "original Soldier tier");
        });
        UldumProof.Case("ULD_270", (g, p, id) =>
        {
            p.Hero.Damage = 7; Play(g, p, id); End(g);
            Expect(p.Hero.Damage == 2, "damaged hero only");
        });
        UldumProof.Case("ULD_272", (g, p, id) =>
        {
            p.Hero.Damage = 3;
            Summon(p, "CS2_142");
            var enemy = Summon(p.Opponent, "CS2_182");
            Play(g, p, id);
            Expect(enemy.Damage == 2 && p.Opponent.Hero.Damage == 2 && p.Hero.Damage == 2, "scale damage only");
        });
        UldumProof.Case("ULD_714", (g, p, id) =>
        {
            p.Hero.Damage = 7;
            Summon(p, "CS2_142");
            var enemy = Summon(p.Opponent, "CS2_182");
            Play(g, p, id, enemy);
            Expect(enemy.Damage == 4 && p.Hero.Damage == 3, "scaled lifesteal");
        });
        UldumProof.Case("ULD_718", (g, p, id) =>
        {
            Summon(p, "ULD_174"); Summon(p.Opponent, "ULD_208");
            Play(g, p, id);
            Expect(!p.BoardZone.Any() && !p.Opponent.BoardZone.Any(), "silence before destruction");
        });
    }
}
