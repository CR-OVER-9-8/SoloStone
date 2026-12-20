using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class RetailRulesProof
{
    private static readonly string[] Heads = new[] { "CATA_432t2", "CATA_432t4", "CATA_432t3", "CATA_432t1" };

    // Retail (Colossal + Knife Juggler clip): a played Colossal body summons its appendages first, and every
    // summon — appendage or body — fires the board's summon triggers once, so the Juggler deals five knives in
    // appendage-before-body order and only then does the play block complete.
    [GroupProof("retail-rules-proof")]
    internal static void Run()
    {
        foreach (int seed in Enumerable.Range(1, 3))
        {
            var g = HeraldProof.New(CardClass.PALADIN, seed); var p = g.Player1;
            var juggler = Summon(p, "NEW1_019");
            p.Opponent.Hero[GameTag.HEALTH] = 1000;
            var order = new List<string>();
            int knivesAtBody = -1;
            g.TriggerManager.AfterSummonTrigger += entity => {
                order.Add(entity.Card.Id);
                if (entity.Card.Id == "CATA_432") knivesAtBody = p.Opponent.Hero.Damage;
            };
            var body = (Minion)Play(g, p, "CATA_432");
            Core2026Proof.Check(order.SequenceEqual(Heads.Append("CATA_432")), "appendage AFTER_SUMMON fires before the body summon");
            Core2026Proof.Check(knivesAtBody == 4, "all four appendage knives land before the body summon fires");
            Core2026Proof.Check(p.Opponent.Hero.Damage == 5, "five knives for four appendages and the body, got " + p.Opponent.Hero.Damage);
            Core2026Proof.Check(ColossalRules.AppendagesOf(body).Count() == 4
                && ColossalRules.AppendagesOf(body).All(h => ColossalRules.BodyOf(h) == body),
                "appendage links intact");
            Core2026Proof.Check(p.BoardZone.Contains(juggler), "juggler survives the sequence");
        }
        Console.WriteLine("PASS retail-rules: Colossal appendage-before-body Knife Juggler order");
        RepeatedKillRewards();
        CorpseRepeatHit();
        RepeatedDaze();
        RepeatedTorchAfterAcidmaw();
    }

    private static void RepeatedTorchAfterAcidmaw()
    {
        var g = HeraldProof.New(CardClass.PRIEST);
        var p = g.Player1;
        Play(g, p, "EDR_464");
        var victim = Summon(p.Opponent, "CS2_182");
        victim.Damage = 1;
        Summon(p, "AT_063"); // Acidmaw destroys damaged minions regardless of remaining Health.
        var torch = Add(p, "CATA_585");
        torch[GameTag.TAG_SCRIPT_DATA_NUM_1] = 1;
        PlayEntity(g, p, torch, victim);
        Core2026Proof.Check(victim.Zone == p.Opponent.GraveyardZone && victim.Health > 0,
            "Acidmaw destroys the target despite remaining Health");
        Core2026Proof.Check(p.HandZone.Count(c => c.Card.Id == "CATA_585" && c[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1) == 1,
            "only the repeated Torch hit is entirely excess");
    }

    private static void RepeatedDaze()
    {
        foreach (bool freesSlot in new[] { false, true })
        {
            var g = HeraldProof.New(CardClass.PRIEST);
            var p = g.Player1;
            Play(g, p, "EDR_464");
            End(g);
            var victim = Play(g, p.Opponent, freesSlot ? "TLC_603" : "CS2_182");
            while (!p.Opponent.HandZone.IsFull) Add(p.Opponent, "CS2_182");
            End(g);
            Play(g, p, "CATA_215", (Minion)victim);
            Core2026Proof.Check(victim.Zone == p.Opponent.GraveyardZone && p.Opponent.HandZone.Count == (freesSlot ? 9 : 10),
                $"repeated Daze cannot return a dead target, slot freed={freesSlot}, zone={victim.Zone.Type}, cards={p.Opponent.HandZone.Count}");
            Core2026Proof.Check(!g.HistoryFacts.Query.Burns().Any(), "repeated Daze cannot burn a dead target");
        }
    }

    private static void RepeatedKillRewards()
    {
        var g = HeraldProof.New(CardClass.PRIEST, 7);
        var p = g.Player1;
        Play(g, p, "EDR_464");
        var victim = Summon(p.Opponent, "CS2_120");
        p.Hero.Damage = 12;
        var bolt = Play(g, p, "END_025", victim);
        Core2026Proof.Check(victim.Damage == 6 && p.Hero.Damage == 6, "both Eternal Firebolt hits heal");
        var wounded = Summon(p.Opponent, "CS2_182");
        wounded.Damage = wounded.Health - 1;
        Play(g, p, "CATA_585", wounded);
        var excess = p.HandZone.Where(c => c.Card.Id == "CATA_585").Select(c => c[GameTag.TAG_SCRIPT_DATA_NUM_1]).ToArray();
        foreach (var next in new[] { g, g.CloneExact(history: true), SabberStoneCore.Model.Game.LoadSnapshot(g.SaveSnapshot()) })
        {
            End(next);
            var returns = next.Player1.HandZone.Where(c => c.Card.Id == "END_025").ToArray();
            Core2026Proof.Check(returns.Length == 2 && returns.Any(c => c.Id == bolt.Id) && returns[0].Id != returns[1].Id,
                $"both Eternal Firebolt casts return separate cards, got {returns.Length}");
        }
        Core2026Proof.Check(excess.SequenceEqual(new[] { 7, 8 }),
            "each Torch hit counts only its own excess, got " + string.Join(",", excess));
    }

    // Retail (Tyrande + Eternal Firebolt clip): the granted repeat still resolves on the victim the first
    // cast killed — the corpse takes the hit, Lifesteal heals and damage listeners fire — while the corpse
    // is not re-killed: exactly one Deathrattle draw, and an Overkill spell's repeat hit fires none.
    private static void CorpseRepeatHit()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var g = HeraldProof.New(CardClass.WARRIOR, seed); var p = g.Player1;
            p.Opponent.Hero[GameTag.HEALTH] = 1000;
            Play(g, p, "EDR_464"); // Tyrande grants three repeat charges
            var frothing = Summon(p, "EX1_604"); // damage listener: +1 Attack per minion damage event
            var victim = Summon(p, "EX1_096"); // Loot Hoarder: its Deathrattle draws exactly once
            var fireball = Add(p, "CS2_029"); fireball.HasLifeSteal = true;
            p.Hero.Damage = 20;
            int hand = p.HandZone.Count;
            PlayEntity(g, p, fireball, victim); // the primary cast kills; the granted repeat fires at the corpse
            Core2026Proof.Check(victim.Zone.Type == Zone.GRAVEYARD && victim.Damage == 12,
                "repeat hit resolves on the dead target, 12 damage registered on the corpse");
            Core2026Proof.Check(p.Hero.Damage == 8, "Lifesteal heals for the kill and for the repeat corpse hit");
            Core2026Proof.Check(frothing.AttackDamage == frothing.Card.ATK + 2, "damage listeners fire for the kill and the corpse hit");
            Core2026Proof.Check(p.HandZone.Count == hand, "exactly one Deathrattle draw; the corpse is not re-killed");
            var victim2 = Summon(p, "EX1_096");
            Play(g, p, "TRL_347", victim2); // Baited Arrow: an Overkill spell whose primary cast legitimately overkills
            Core2026Proof.Check(victim2.Zone.Type == Zone.GRAVEYARD && victim2.Damage == 6,
                "repeat Overkill spell hit still resolves on the corpse");
            Core2026Proof.Check(p.BoardZone.Count(m => m.Card.Id == "TRL_347t") == 1,
                "primary Overkill summons once; the repeat hit on the already-dead corpse fires none");
        }
        Console.WriteLine("PASS retail-rules: repeat corpse hit resolves without Overkill or a second Deathrattle");
    }
}
