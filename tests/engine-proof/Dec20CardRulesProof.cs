using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class Dec20CardRulesProof
{
    internal static void Run(string issue = null)
    {
        foreach (var (number, proof) in new (string, Action)[] {
            ("664", Murmuring), ("664", MurmuringShudderwock), ("665", Morchie), ("668", Magnetic), ("434", PreAttack),
            ("675", Kindred), ("671", Shudderwock), ("679", Transform)
        })
        {
            if (issue != null && issue != number) continue;
            proof();
            Console.WriteLine("PASS #" + number);
        }
    }

    private static void Murmuring()
    {
        var g = GiftedDiscoverProof.New(4, CardClass.SHAMAN);
        var p = g.CurrentPlayer;
        Play(g, p, "LOOT_517");
        Core2026Proof.Check(g.PowerHistory.CurrentBlock == null, "#664 PLAY and enchantment blocks close");
        Core2026Proof.Check(p.Choice == null && !g.Resolution.HasSuspendedEffect, "#664 no pending choice");
        Play(g, p, "CS2_189", p.Opponent.Hero);
        Core2026Proof.Check(p.Opponent.Hero.Damage == 2, "#664 next Battlecry doubles");
        Play(g, p, "CS2_189", p.Opponent.Hero);
        Core2026Proof.Check(p.Opponent.Hero.Damage == 3, "#664 one Battlecry consumes the grant");
        End(g);
        Core2026Proof.Check(g.CurrentPlayer == p.Opponent, "#664 End Turn remains usable");
    }

    private static void MurmuringShudderwock()
    {
        var g = GiftedDiscoverProof.New(4, CardClass.SHAMAN);
        var p = g.CurrentPlayer;
        Play(g, p, "CFM_668");
        Core2026Proof.Check(p.BoardZone.Select(m => m.Card.Id).OrderBy(id => id, StringComparer.Ordinal)
            .SequenceEqual(new[] { "CFM_668", "CFM_668t", "CFM_668t2" }), "#664 Doppelgangster keeps its alternate printings");
        foreach (var minion in p.BoardZone.ToArray()) Kill(g, minion);
        End(g); End(g);

        Play(g, p, "LOOT_517");
        var shudderwock = Add(p, "GIL_820");
        shudderwock.Cost = 8;
        Generic.AddEnchantmentBlock(g, Cards.FromId("CFM_305e"), shudderwock, shudderwock);
        var play = p.Options().OfType<PlayCardTask>().First(t => t.Source == shudderwock);
        Core2026Proof.Check(g.Process(play), "#664 doubled Shudderwock play completes");
        var copies = p.BoardZone.Where(m => m.Card.Id == "GIL_820" && m != shudderwock).ToArray();
        Core2026Proof.Check(copies.Length == 4 && copies.All(m => m.AttackDamage == 7 && m.Health == 7
            && m.AppliedEnchantments.Any(e => e.Card.Id == "CFM_305e")),
            "#664 each replay summons two buffed Shudderwock copies");
        Core2026Proof.Check(g.PowerHistory.CurrentBlock == null && p.Choice == null && !g.Resolution.HasSuspendedEffect,
            "#664 replay closes history and leaves no pending choice");
        Play(g, p, "CS2_189", p.Opponent.Hero);
        End(g);
        Core2026Proof.Check(g.CurrentPlayer == p.Opponent, "#664 End Turn succeeds after Shudderwock and a subsequent play");
    }

    private static void Morchie()
    {
        for (int seed = 1; seed <= 30; seed++)
        {
            var g = GiftedDiscoverProof.New(seed, CardClass.DRUID);
            var p = g.CurrentPlayer;
            Play(g, p, "END_036");
            var regrowth = p.Choice?.Choices.Select(id => g.IdEntityDic[id]).FirstOrDefault(c => c.Card.Id == "TIME_033");
            if (regrowth == null) continue;
            var decision = g.GetPendingDecisions().Single();
            Core2026Proof.Check(g.TryAnswer(new DecisionAnswer(decision.Id, p.Id, new[] { regrowth.Id }), out _), "#665 Discover can be answered");
            TimeTravelS2Proof.WithCards(g, new[] { "CORE_EX1_169" }, () => {
                PlayEntity(g, p, regrowth);
                Core2026Proof.Check(p.Choice == null && g.Rewind == null, "#665 no timeline choice after playing discovered Rewind card");
                Core2026Proof.Check(p.TemporaryMana == 4, "#665 both sets of Nature spells cast");
            });
            End(g);
            return;
        }
        throw new InvalidOperationException("#665 no seed offered Druid of Regrowth");
    }

    private static void Magnetic()
    {
        var g = GiftedDiscoverProof.New(5, CardClass.PALADIN);
        var p = g.CurrentPlayer;
        p.BaseMana = 10;
        Summon(p, "CS2_182");
        var mech = Summon(p, "GVG_058");
        while (!p.BoardZone.IsFull) Summon(p, "CS2_182");
        var magnet = Add(p, "BOT_906");
        var normal = Add(p, "CS2_182");
        Core2026Proof.Check(!normal.IsPlayableByPlayer && magnet.IsPlayableByPlayer, "#668 full board allows Magnetic playability only");
        var options = p.Options().OfType<PlayCardTask>().ToArray();
        Core2026Proof.Check(options.All(t => t.Source != normal), "#668 full board blocks normal play");
        var merge = options.Single(t => t.Source == magnet);
        Core2026Proof.Check(merge.ZonePosition == mech.ZonePosition, "#668 option uses left drop slot");
        Core2026Proof.Check(!g.Process(PlayCardTask.Any(p, magnet, zonePosition: 0, skipPrePhase: true))
            && p.UsedMana == 0 && magnet.Zone == p.HandZone, "#668 invalid drop cannot pay or move");
        Core2026Proof.Check(g.Process(merge), "#668 full board merge accepted");
        Core2026Proof.Check(p.BoardZone.Count == 7 && magnet.Zone == p.SetasideZone && mech.AttackDamage == 3
            && mech.Health == 5 && p.UsedMana == 1, "#668 merge consumes card and buffs Mech with no extra slot");
    }

    private static void PreAttack()
    {
        var g = GiftedDiscoverProof.New(6, CardClass.MAGE);
        var p = g.CurrentPlayer;
        Play(g, p, "CS2_033");
        End(g); End(g);
        var brewer = (Minion)Play(g, p, "TLC_107");
        var egg = Summon(p.Opponent, "FP1_007");
        Summon(p.Opponent, "CS2_182");
        Core2026Proof.Check(brewer.IsRush, "#434 Kindred grants Rush");
        var attack = p.Options().Single(t => t.Source == brewer && t.Target == egg);
        Core2026Proof.Check(g.Process(attack) && egg.Zone == p.Opponent.GraveyardZone, "#434 pre-attack damage kills Egg");
        Core2026Proof.Check(brewer.NumAttacksThisTurn == 1 && brewer.IsExhausted && !p.Options().Any(t => t.Source == brewer),
            "#434 pre-attack kill spends attack");
    }

    private static void Kindred()
    {
        var g = GiftedDiscoverProof.New(7, CardClass.MAGE);
        var p = g.CurrentPlayer;
        var first = (Minion)Play(g, p, "TLC_107");
        Core2026Proof.Check(!first.IsRush, "#675 first Stormbrewer has no Kindred");
        End(g); End(g);
        var egg = Summon(p.Opponent, "FP1_007");
        var second = (Minion)Add(p, "TLC_107");
        Core2026Proof.Check(PoweredUp.IsMet(second), "#675 first Stormbrewer enables next-turn Kindred");
        int cursor = g.PowerHistory.Full.Count;
        PlayEntity(g, p, second);
        Core2026Proof.Check(second.IsRush && !second.IsExhausted, "#675 next-turn Stormbrewer gains Rush and can attack");
        var tags = g.PowerHistory.Full.Skip(cursor).OfType<PowerHistoryTagChange>().Where(row => row.EntityId == second.Id).ToArray();
        Core2026Proof.Check(tags.Any(row => row.Tag == GameTag.RUSH && row.Value == 1)
            && tags.Any(row => row.Tag == GameTag.EXHAUSTED && row.Value == 0),
            "#675 Rush grant emits RUSH=1 and EXHAUSTED=0");

        var attacks = p.Options().OfType<MinionAttackTask>().Where(task => task.Source == second).ToArray();
        var attack = attacks.SingleOrDefault(task => task.Target == egg);
        Core2026Proof.Check(attack != null && attacks.All(task => task.Target != p.Opponent.Hero),
            "#675 same-turn Rush offers an enemy minion attack only");
        Core2026Proof.Check(g.Process(attack) && egg.Zone == p.Opponent.GraveyardZone,
            "#675 Stormbrewer attacks immediately and kills Egg before combat");
        Core2026Proof.Check(second.NumAttacksThisTurn == 1 && second.IsExhausted
            && !p.Options().OfType<MinionAttackTask>().Any(task => task.Source == second),
            "#675/#434 pre-attack kill spends the Rush attack");
    }

    private static void Shudderwock()
    {
        foreach (var hasOther in new[] { false, true })
        {
            var g = GiftedDiscoverProof.New(8, CardClass.SHAMAN);
            var p = g.CurrentPlayer;
            var friendly = Summon(p, "CS2_182");
            var zola = (Minion)Play(g, p, "LOOT_516", friendly);
            Kill(g, zola);
            if (!hasOther) Kill(g, friendly);
            PoolPilotProof.EmptyHand(p);
            Play(g, p, "GIL_820");
            Core2026Proof.Check(hasOther ? p.HandZone.Single().Card.Id == friendly.Card.Id : p.HandZone.IsEmpty,
                "#671 Shudderwock excludes itself from replayed Zola targets");
        }
    }

    private static void Transform()
    {
        foreach (var id in new[] { "LOOT_161", "CS2_182" })
        {
            var g = GiftedDiscoverProof.New(9, CardClass.SHAMAN);
            var p = g.CurrentPlayer;
            End(g);
            var victim = id == "LOOT_161"
                ? (Minion)Play(g, p.Opponent, id, Summon(p.Opponent, "CS2_182"))
                : Summon(p.Opponent, id);
            End(g);
            var attachment = Cards.FromId("BOT_312e");
            Generic.AddEnchantmentBlock(g, attachment, victim, victim);
            Core2026Proof.Check(victim.HasDeathrattle, "#679 Deathrattle present before Hex");
            Play(g, p, "EX1_246", victim);
            Core2026Proof.Check(victim.Card.Id == "hexfrog" && !victim.HasDeathrattle
                && !(victim.AppliedEnchantments?.Any() ?? false), "#679 Hex clears Deathrattle state and attachments");
            var change = g.PowerHistory.Full.OfType<PowerHistoryChangeEntity>().Last(e => e.Entity.Id == victim.Id);
            Core2026Proof.Check(change.Entity.Tags.TryGetValue(GameTag.DEATHRATTLE, out int deathrattle) && deathrattle == 0,
                "#679 CHANGE_ENTITY clears prior Deathrattle presentation");
            Kill(g, victim);
            Core2026Proof.Check(p.Opponent.BoardZone.IsEmpty, "#679 neither Cube nor granted Deathrattle fires after Hex");
        }
    }
}
