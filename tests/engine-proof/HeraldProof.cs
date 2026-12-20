using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class HeraldProof
{
    internal static Game New(CardClass cls, int seed = 1, CardClass opponent = CardClass.MAGE, OfflinePoolManifest pools = null)
    {
        var g = new Game(new GameConfig { RandomSeed = seed, StartPlayer = 1, Shuffle = false,
            SkipMulligan = true, Logging = false, History = true, Player1HeroClass = cls,
            Player2HeroClass = opponent, ReplayPools = pools,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList() });
        g.StartGame();
        foreach (var p in new[] { g.Player1, g.Player2 })
        { foreach (var x in p.HandZone.ToArray()) { p.HandZone.Remove(x); p.SetasideZone.Add(x); } p.BaseMana = 10; }
        return g;
    }
    internal static Minion Herald(Game g, Controller p, IEntity source = null)
    {
        int id = new EffectContext(g, p.Id, (source ?? p.Hero).Id).Herald();
        g.DeathProcessingAndAuraUpdate();
        return id == 0 ? null : (Minion)g.IdEntityDic[id];
    }
    private static void Check(bool condition, string message) => Core2026Proof.Check(condition, "Herald: " + message);
    internal static void Run()
    {
        IndirectCasts();
        foreach (var cls in new[] { (CardClass)14, CardClass.SHAMAN, CardClass.WARLOCK, CardClass.WARRIOR })
        for (int seed = 1; seed <= 3; seed++)
        {
            var g = New(cls, seed); var p = g.Player1;
            Check(HeraldRules.Count(p) == 0 && !p.NativeTags.ContainsKey(HeraldRules.Progress), "no default progression tag");
            var source = Summon(p, "CS2_182"); var right = Summon(p, "CS2_182");
            Minion first = null;
            for (int count = 0; count <= 5; count++)
            {
                int expectedFactor = new[] { 1, 1, 2, 2, 4, 4 }[count];
                var m = Herald(g, p, source);
                Check(m != null && m.Card.Id == HeraldRules.Soldier(cls), "class-specific identity");
                Check(m.ZonePosition == source.ZonePosition + (first == null ? 1 : 2) && right.ZonePosition > m.ZonePosition, "right of source, after earlier Soldier");
                Check(m.AttackDamage - (m.AuraEffects?.ATK ?? 0) == m.Card.ATK * expectedFactor
                    && m.BaseHealth == m.Card.Health * expectedFactor && m.Cost == m.Card.Cost * expectedFactor, "realized stats, scaled cost");
                Check(m[GameTag.TAG_SCRIPT_DATA_NUM_1] == m.Card[GameTag.TAG_SCRIPT_DATA_NUM_1] * expectedFactor,
                    "effect magnitude scales with body");
                Check(HeraldRules.Count(p) == count + 1 && HeraldRules.Count(p.Opponent) == 0, "owner-only count");
                if (first == null) first = m;
                else { Check(first.BaseHealth == first.Card.Health, "existing Soldier keeps creation tier"); Kill(g, m); }
            }
            var clone = g.CloneExact(history: true); var restored = Game.LoadSnapshot(g.SaveSnapshot());
            Check(Canonical.State(g) == Canonical.State(clone) && Canonical.State(g) == Canonical.State(restored), "clone/snapshot state");
            int before = HeraldRules.Count(p);
            Herald(clone, clone.Player1); Herald(restored, restored.Player1);
            Check(HeraldRules.Count(p) == before && Canonical.State(clone) == Canonical.State(restored), "clone isolation and replay");
            var copied = (Minion)Generic.Copy(p, source, first, Zone.PLAY);
            g.DeathProcessingAndAuraUpdate();
            Check(copied.BaseHealth == first.BaseHealth && copied[HeraldRules.RealizedFactor] == 1, "copy does not reapply current tier");
            copied.Silence(); g.DeathProcessingAndAuraUpdate();
            Check(copied.AttackDamage - (copied.AuraEffects?.ATK ?? 0) == copied.Card.ATK && copied.BaseHealth == copied.Card.Health
                && copied[GameTag.TAG_SCRIPT_DATA_NUM_1] == copied.Card[GameTag.TAG_SCRIPT_DATA_NUM_1]
                && HeraldRules.Count(p) == before, "Silence restores printed stats and text while preserving progression");
            var transformed = (Minion)Generic.ChangeEntityBlock(p, first, Cards.FromId("CS2_182"), true);
            Check(transformed[HeraldRules.RealizedFactor] == 0 && transformed[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0
                && HeraldRules.Count(p) == before, "transform clears Soldier state and never Heralds");
            while (!p.BoardZone.IsFull) Summon(p, "CS2_182");
            Check(Herald(g, p) == null && HeraldRules.Count(p) == before + 1, "full board advances without wrong returned ID");
        }
        Azshara(); AlAkir(); ChoGall(); Ragnaros(); Boundaries(); CopyAndReturn();
        SuccumbToMadness(); MoatLurker(); WildResummons(); ResummonsAfterCheatDeath();
        DeathCopiesAfterCheatDeath();
        RebornAfterCheatDeath();
        ReincarnateAfterCheatDeath();
        Console.WriteLine("PASS Herald primitive: four profiles, tiers 0..5, summon/copy/Silence/transform/full board, expiry, cross-class fallback (a/b/c/d), indirect casts, clone/snapshot/RNG");
    }
    private static void Azshara()
    {
        var g = New((CardClass)14); var p = g.Player1;
        p[HeraldRules.Progress] = 4;
        var m = Herald(g, p);
        Check(p.Hero.AttackDamage == 4, "self-summon grants scaled hero attack");
        var copy = (Minion)Generic.Copy(p, m, m, Zone.PLAY);
        Check(p.Hero.AttackDamage == 8 && copy.AttackDamage == 8, "copied Soldier repeats summon ability once");
        End(g); Check(p.Hero.AttackDamage == 0, "hero attack expires");
        var raised = Summon(p, "CATA_525t");
        Check(raised.AttackDamage == 8 && p.Hero.AttackDamage == 4, "fresh resummon uses current tier, including opponent turn");
        End(g); Check(p.Hero.AttackDamage == 0, "opponent-turn buff expires that turn");
    }
    private static void AlAkir()
    {
        var g = New(CardClass.SHAMAN); var p = g.Player1; p[HeraldRules.Progress] = 4;
        var left = Summon(p, "CS2_182"); var right = Summon(p, "CS2_182");
        var m = Herald(g, p, left);
        Check(left.AttackDamage == 8 && right.AttackDamage == 8, "adjacent +4 on both sides");
        var clone = g.CloneExact(history: true);
        ((Minion)clone.IdEntityDic[m.Id]).Silence(); clone.DeathProcessingAndAuraUpdate();
        Check(((Minion)clone.IdEntityDic[left.Id]).AttackDamage == 4 && left.AttackDamage == 8, "aura clone isolation");
        Kill(g, left); var next = Summon(p, "CS2_182");
        Check(right.AttackDamage == 8 && next.AttackDamage == 4, "adjacency recomputed");
        m.Silence(); g.DeathProcessingAndAuraUpdate();
        Check(right.AttackDamage == 4, "Silence removes adjacent aura");
        g = New(CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = 4;
        left = Summon(p, "CS2_182"); m = Herald(g, p);
        var enemy = Summon(p.Opponent, "CS2_182");
        new ControlTask(EntityType.TARGET, true).Process(g, p, p.Hero, m, new TaskStack());
        g.DeathProcessingAndAuraUpdate();
        Check(left.AttackDamage == 4 && enemy.AttackDamage == 8 && m[HeraldRules.RealizedFactor] == 4,
            "control change moves aura and preserves creation tier");
        Check(HeraldRules.Count(p) == 5 && HeraldRules.Count(p.Opponent) == 0, "control change does not transfer progression");
        Kill(g, m); Check(enemy.AttackDamage == 4, "source leaving play removes aura");
    }
    private static void ChoGall()
    {
        var g = New(CardClass.WARLOCK); var p = g.Player1; p[HeraldRules.Progress] = 2;
        var m = Herald(g, p); var victim = Summon(p, "CS2_182");
        End(g);
        Check(victim.Zone.Type == Zone.GRAVEYARD && m.AttackDamage == 6 && m.BaseHealth == 6, "right neighbor destroyed for +4/+4");
        victim = Summon(p, "CS2_182"); End(g);
        Check(victim.Zone.Type == Zone.PLAY && m.AttackDamage == 6, "opponent end turn does not trigger");
        m.Silence(); End(g); Check(victim.Zone.Type == Zone.PLAY, "Silence stops consumption");
        var isolated = New(CardClass.WARLOCK); var only = Herald(isolated, isolated.Player1);
        End(isolated); Check(only.AttackDamage == 1, "no neighbor means no buff");
    }
    private static void Ragnaros()
    {
        var g = New(CardClass.WARRIOR); var p = g.Player1; p[HeraldRules.Progress] = 4;
        var m = Herald(g, p); var clone = g.CloneExact(history: true); var restored = Game.LoadSnapshot(g.SaveSnapshot());
        Kill(g, m); Kill(clone, (Minion)clone.IdEntityDic[m.Id]); Kill(restored, (Minion)restored.IdEntityDic[m.Id]);
        Check(p.Opponent.Hero.Damage == 8, "deathrattle scaled damage");
        Check(Canonical.State(g) == Canonical.State(clone) && Canonical.State(g) == Canonical.State(restored), "random deathrattle replay");
        m = Herald(g, p); m.Silence(); Kill(g, m);
        Check(p.Opponent.Hero.Damage == 8, "Silence removes deathrattle");
        g = New(CardClass.WARRIOR, 2); p = g.Player1; p[HeraldRules.Progress] = 2;
        Summon(p.Opponent, "CS2_182"); Summon(p.Opponent, "CS2_182"); m = Herald(g, p);
        clone = g.CloneExact(history: true); restored = Game.LoadSnapshot(g.SaveSnapshot());
        Kill(g, m); Kill(clone, (Minion)clone.IdEntityDic[m.Id]); Kill(restored, (Minion)restored.IdEntityDic[m.Id]);
        Check(p.Opponent.Hero.Damage + p.Opponent.BoardZone.Sum(x => x.Damage) == 4,
            "exactly one random enemy takes scaled damage");
        Check(Canonical.State(g) == Canonical.State(clone) && Canonical.State(g) == Canonical.State(restored),
            "multi-target random selection uses replayable game RNG");
    }
    private static void CopyAndReturn()
    {
        var g = New((CardClass)14); var p = g.Player1;
        var m = Herald(g, p); m.Silence(); g.DeathProcessingAndAuraUpdate();
        int beforeAttack = p.Hero.AttackDamage;
        var copy = (Minion)Generic.Copy(p, m, m, Zone.PLAY); g.DeathProcessingAndAuraUpdate();
        Check(copy.IsSilenced && p.Hero.AttackDamage == beforeAttack, "silenced copy neither scales nor triggers");
        p[HeraldRules.Progress] = 4;
        new SabberStoneCore.Tasks.SimpleTasks.ReturnHandTask(EntityType.TARGET)
            .Process(g, p, p.Hero, m, new TaskStack());
        Check(m.Zone.Type == Zone.HAND && m[HeraldRules.RealizedFactor] == 0, "bounce clears realized state");
        PlayEntity(g, p, m);
        Check(m.AttackDamage == 2 && m.BaseHealth == 1 && m.Cost == 1 && p.Hero.AttackDamage == beforeAttack + 1,
            "playing a reset Soldier keeps its printed hand tier and summon magnitude (#553)");
        ResummonKeepsOriginalTier();
    }

    // #192 (retail build 258741): resummoning a Soldier preserves its original Herald tier & Cost, never upgrading to current tier.
    private static void ResummonKeepsOriginalTier()
    {
        // 1. Ancestral Spirit (CopyTask from graveyard) — mirrors retail Corpse Raiser / Moat Lurker trace.
        var g = New(CardClass.SHAMAN); var p = g.Player1; p[HeraldRules.Progress] = 2;
        var tier1 = Herald(g, p);
        Check(tier1.AttackDamage == 2 && tier1.BaseHealth == 4 && tier1.Cost == 2 && tier1[HeraldRules.RealizedFactor] == 2,
            "tier 1 Shaman Soldier has 2-Cost 2/4");
        Play(g, p, "CS2_038", tier1);
        p[HeraldRules.Progress] = 4;
        Kill(g, tier1);
        var back = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(back.AttackDamage == 2 && back.BaseHealth == 4 && back.Cost == 2 && back[HeraldRules.RealizedFactor] == 2
            && HeraldRules.Magnitude(back) == 2, "Ancestral Spirit resummons tier 1 Soldier at 2-Cost 2/4 even at Herald tier 2");

        // 2. Ascendance (CATA_567) — original #192 report.
        g = New(CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = 2;
        tier1 = Herald(g, p);
        Play(g, p, "CATA_567");
        var evolved = p.BoardZone.Single();
        Check(evolved.Card.Id != "CATA_565t" && evolved.Card.Cost == 3, "Ascendance evolves 2-Cost tier 1 Soldier into a 3-Cost minion");
        p[HeraldRules.Progress] = 4;
        Kill(g, evolved);
        back = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(back.AttackDamage == 2 && back.BaseHealth == 4 && back.Cost == 2 && back[HeraldRules.RealizedFactor] == 2,
            "Ascendance Deathrattle returns tier 1 Soldier at 2-Cost 2/4 even at Herald tier 2");

        // 3. Slime 'em! (CAP_805) — #192 follow-up report.
        g = New(CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = 2;
        tier1 = Herald(g, p);
        Play(g, p, "CAP_805");
        p[HeraldRules.Progress] = 4;
        var ecto = p.HandZone.Single(c => c.Card.Id == "CAP_805t");
        PlayEntity(g, p, ecto);
        back = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(back.AttackDamage == 2 && back.BaseHealth == 4 && back.Cost == 2 && back[HeraldRules.RealizedFactor] == 2,
            "Slime 'em! resummons tier 1 Soldier at 2-Cost 2/4 even at Herald tier 2");

        // 4. Reborn keeps original tier & Cost.
        g = New(CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = 2;
        tier1 = Herald(g, p); tier1[GameTag.REBORN] = 1;
        p[HeraldRules.Progress] = 4;
        Kill(g, tier1);
        back = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(back.AttackDamage == 2 && back.BaseHealth == 4 && back.Health == 1 && back.Cost == 2 && back[HeraldRules.RealizedFactor] == 2,
            "Reborn restores tier 1 Soldier as 2-Cost 2/1 (max 4), not tier 2");

        // 5. Resuscitate keeps original tier & Cost (matches 2-Cost slot for dead tier 1 Soldier).
        g = New(CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = 2;
        tier1 = Herald(g, p); Kill(g, tier1);
        p[HeraldRules.Progress] = 4;
        Play(g, p, "TLC_818");
        back = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(back.AttackDamage == 2 && back.BaseHealth == 4 && back.Cost == 2 && back[HeraldRules.RealizedFactor] == 2,
            "Resuscitate brings back dead tier 1 Soldier at 2-Cost 2/4 even at Herald tier 2");

        // 6. Silence restores printed Cost (1) alongside printed stats.
        back.Silence();
        Check(back.Cost == 1 && back.AttackDamage == 1 && back.BaseHealth == 2, "Silence resets Soldier Cost back to printed 1");
        SilencedResummonAndCopies();
        TieredDeathRecords();
    }

    // #192 follow-ups: the remaining resummon/transform paths that must read a Soldier's death or realized tier
    // Also covers transform-copies, both Frostmournes, Memoriam Manifest, Initiation and the
    // TierCost evolve band of Blessing of the Wind.
    private static void TieredDeathRecords()
    {
        // 1. TransformCopyTask keeps the copied Soldier's tier in both board-state modes.
        var g = New(CardClass.SHAMAN); var p = g.Player1;
        foreach (bool preserve in new[] { false, true })
        {
            g = New(CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = 2;
            var tier1 = Herald(g, p);
            var form = Summon(p, "CS2_182");
            new TransformCopyTask().ProcessBoardState(g, p, form, tier1, new TaskStack(), preserveBoardState: preserve);
            g.DeathProcessingAndAuraUpdate();
            Check(form.Card.Id == "CATA_565t" && form[HeraldRules.RealizedFactor] == 2
                && form[GameTag.TAG_SCRIPT_DATA_NUM_1] == tier1[GameTag.TAG_SCRIPT_DATA_NUM_1] && form.Cost == 2,
                $"TransformCopyTask (preserveBoardState: {preserve}) keeps the copied tier 1 Soldier's factor and 2-Cost");
            Check(form.AttackDamage - (form.AuraEffects?.ATK ?? 0) == 2 && form.BaseHealth == 4,
                $"TransformCopyTask (preserveBoardState: {preserve}) keeps the copied 2/4 body");
        }

        // 2. Frostmourne (CORE_RLK_086) releases a killed Soldier at the tier it died at (KillKey entry capture).
        g = New(CardClass.WARRIOR, 1, CardClass.SHAMAN); p = g.Player1;
        var enemy = g.Player2; enemy[HeraldRules.Progress] = 2;
        var soldier = Herald(g, enemy);
        Play(g, p, "CORE_RLK_086");
        Check(g.Process(p.Options().Single(t => t.PlayerTaskType == PlayerTaskType.HERO_ATTACK && t.Target?.Id == soldier.Id)),
            "Frostmourne hero attack on the enemy Soldier accepted");
        g.DeathProcessingAndAuraUpdate();
        Check(soldier.Zone.Type == Zone.GRAVEYARD, "Frostmourne killed the enemy tier 1 Soldier");
        p.Hero.Weapon.Destroy(); g.DeathProcessingAndAuraUpdate();
        var released = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(released.AttackDamage == 2 && released.BaseHealth == 4 && released.Cost == 2 && released[HeraldRules.RealizedFactor] == 2,
            "Frostmourne releases the killed tier 1 Soldier at 2-Cost 2/4, not at its controller's Herald tier");

        // 3. The Lich King's Frostmourne (ICC_314t1) Trapped Souls carry the captured tier (GetCapturedCardTask).
        g = New(CardClass.WARRIOR, 1, CardClass.SHAMAN); p = g.Player1; enemy = g.Player2;
        enemy[HeraldRules.Progress] = 2;
        soldier = Herald(g, enemy);
        Play(g, p, "ICC_314t1");
        Check(g.Process(p.Options().Single(t => t.PlayerTaskType == PlayerTaskType.HERO_ATTACK && t.Target?.Id == soldier.Id)),
            "Wild Frostmourne hero attack on the enemy Soldier accepted");
        g.DeathProcessingAndAuraUpdate();
        Check(soldier.Zone.Type == Zone.GRAVEYARD
            && p.Hero.Weapon.AppliedEnchantments.Any(e => e.Card.Id == "ICC_314t1e"
                && e[HeraldRules.CapturedFactor] == 2), "the Trapped Soul captured the tier 1 death factor");
        p.Hero.Weapon.Destroy(); g.DeathProcessingAndAuraUpdate();
        released = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(released.AttackDamage == 2 && released.BaseHealth == 4 && released.Cost == 2 && released[HeraldRules.RealizedFactor] == 2,
            "the Trapped Soul releases the killed tier 1 Soldier at 2-Cost 2/4");

        // 4. Memoriam Manifest (TIME_616) ranks a dead Soldier by its death tier and resummons it there.
        g = New(CardClass.DEATHKNIGHT); p = g.Player1; p[HeraldRules.Progress] = 4;
        var tier2 = Herald(g, p);
        Check(tier2.Card.Id == "CATA_780t" && tier2.Cost == 4 && tier2.AttackDamage == 4 && tier2.BaseHealth == 4,
            "tier 2 Soldier of Onyxia is a 4-Cost 4/4 Undead");
        Kill(g, tier2);
        Kill(g, Summon(p, "RLK_708"));
        p[HeraldRules.Progress] = 0;
        Play(g, p, "TIME_616");
        var risen = p.BoardZone.Single(x => x.Card.Id == "CATA_780t");
        Check(risen.AttackDamage == 4 && risen.BaseHealth == 4 && risen.Cost == 4 && risen[HeraldRules.RealizedFactor] == 4,
            "Memoriam Manifest ranks the dead tier 2 Soldier at Cost 4 over the 3-Cost Undead and resummons it at its death tier");

        // 5. Initiation (CORE_SCH_512) summons the copy of a killed Soldier at the tier it died at.
        g = New(CardClass.PRIEST, 1, CardClass.SHAMAN); p = g.Player1;
        enemy = g.Player2; enemy[HeraldRules.Progress] = 2;
        soldier = Herald(g, enemy);
        Play(g, p, "CORE_SCH_512", soldier);
        g.DeathProcessingAndAuraUpdate();
        var initiation = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(initiation.AttackDamage == 2 && initiation.BaseHealth == 4 && initiation.Cost == 2
            && initiation[HeraldRules.RealizedFactor] == 2, "Initiation's copy of the killed tier 1 Soldier is 2-Cost 2/4");

        // 6. Blessing of the Wind (EDR_448p) evolves a Soldier from its TierCost, so tier 1 -> 3 and tier 2 -> 5
        // at one Imbue (printed 1/2/4 + magnitude, never the printed Cost alone).
        foreach (var (progress, expected) in new[] { (2, 3), (4, 5) })
        {
            g = New(CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = progress;
            var tiered = Herald(g, p);
            var wind = (HeroPower)Entity.FromCard(p, Cards.FromId("EDR_448p"));
            p.Hero.HeroPower = wind;
            wind[GameTag.TAG_SCRIPT_DATA_NUM_1] = 1;
            wind.Power.PowerTask.Process(g, p, wind, tiered, null);
            g.DeathProcessingAndAuraUpdate();
            Check(tiered.Card.Id != "CATA_565t" && tiered.Card.Cost == expected,
                $"Blessing of the Wind evolves a Herald tier {progress / 2} Soldier (scaled Cost {expected - 1}) into a {expected}-Cost minion");
        }
    }

    private static void SuccumbToMadness()
    {
        foreach (var cls in new[] { CardClass.DEATHKNIGHT, CardClass.ROGUE })
        foreach (bool queued in new[] { false, true })
        {
            var g = New(cls); var p = g.Player1;
            var spell = Add(p, "EDR_455");
            p[HeraldRules.Progress] = 2;
            var soldier = Herald(g, p);
            Kill(g, soldier);
            p[HeraldRules.Progress] = 4;

            if (queued)
            {
                Generic.CreateChoiceCards(p, p.Hero, null, ChoiceType.GENERAL, ChoiceAction.HAND,
                    new[] { Cards.FromId("CS2_182") }, null);
                int firstOffer = p.Choice.Choices.Single();
                new EffectContext(g, p.Id, p.Hero.Id).CastSpell(spell.Id, HistoryCastKind.Effect);
                Check(p.Choice.Choices.Single() == firstOffer && p.Choice.NextChoice?.SourceId == spell.Id,
                    "Succumb to Madness appends its choice behind the pending choice");
                Check(g.Process(ChooseTask.Pick(p, firstOffer)), "pending choice remains answerable");
            }
            else PlayEntity(g, p, spell);

            int offer = p.Choice.Choices.Single();
            Check(g.Process(ChooseTask.Pick(p, offer)), "Succumb to Madness Dragon choice accepted");
            var risen = p.BoardZone.Single();
            Check(risen.Id == offer && risen.Card.Id == soldier.Card.Id && risen.Cost == 2
                && risen.AttackDamage == 2 && risen.BaseHealth == 2 && risen[HeraldRules.RealizedFactor] == 2,
                $"Succumb to Madness resummons {soldier.Card.Id} at its death tier (queued: {queued})");
        }
    }

    private static void MoatLurker()
    {
        var g = New(CardClass.WARRIOR, 1, CardClass.SHAMAN); var p = g.Player1; var enemy = g.Player2;
        enemy[HeraldRules.Progress] = 2;
        var soldier = Herald(g, enemy);
        var lurker = (Minion)Play(g, p, "KAR_041", soldier);
        Check(soldier.Zone == enemy.GraveyardZone && lurker[HeraldRules.CapturedFactor] == 2,
            "Moat Lurker destroys the enemy Soldier and captures its tier");
        enemy[HeraldRules.Progress] = 4;
        Kill(g, lurker);
        var risen = enemy.BoardZone.Single();
        Check(risen.Card.Id == soldier.Card.Id && risen.AttackDamage == 2 && risen.BaseHealth == 4
            && risen.Cost == 2 && risen[HeraldRules.RealizedFactor] == 2,
            "Moat Lurker resummons the Soldier for its owner at the captured tier");
    }

    // #192: Silence resets RealizedFactor to 0, which every tier reader must read as factor 1 (Tier 0),
    // and the copy/resummon class sweep (Enchantment.CopyAttachment, PayloadRules.CaptureEffect, SummonCopyTask,
    // TransformCopyTask, Copy, Gigafin, Calia, SummonAllFriendlyDiedThisTurn) must preserve the captured or realized tier.
    private static void SilencedResummonAndCopies()
    {
        // 1. A silenced Soldier resummons at Tier 0 (1-Cost base stats) even at Herald tier 2.
        var g = New(CardClass.SHAMAN); var p = g.Player1; p[HeraldRules.Progress] = 2;
        var tier1 = Herald(g, p);
        tier1.Silence(); g.DeathProcessingAndAuraUpdate();
        Check(tier1[HeraldRules.RealizedFactor] == 0 && tier1.Cost == 1, "Silence resets the realized factor and Cost");
        Play(g, p, "CS2_038", tier1);
        p[HeraldRules.Progress] = 4;
        Kill(g, tier1);
        var back = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(back.AttackDamage == back.Card.ATK && back.BaseHealth == back.Card.Health && back.Cost == 1
            && back[HeraldRules.RealizedFactor] == 1 && HeraldRules.Magnitude(back) == back.Card[GameTag.TAG_SCRIPT_DATA_NUM_1],
            "Ancestral Spirit resummons the silenced Soldier at Tier 0 (1-Cost printed stats), not Herald tier 2");

        // 2. A silenced Soldier evolves through Ascendance and returns at Tier 0: the capture reads factor 0 as 1.
        g = New(CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = 2;
        tier1 = Herald(g, p);
        tier1.Silence(); g.DeathProcessingAndAuraUpdate();
        Play(g, p, "CATA_567");
        var evolved = p.BoardZone.Single(x => !HeraldRules.IsSoldier(x.Card));
        Check(evolved.Card.Cost == 2, "Ascendance evolves the silenced 1-Cost Soldier into a 2-Cost minion");
        p[HeraldRules.Progress] = 4;
        Kill(g, evolved);
        back = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(back.AttackDamage == back.Card.ATK && back.BaseHealth == back.Card.Health && back.Cost == 1,
            "Ascendance Deathrattle returns the silenced Soldier at Tier 0 even at Herald tier 2");

        // 3. Board copies keep the scaled Cost, and an explicit scalar discount survives the copy (never re-based to
        // printed Cost * factor). A created-in-play copy folds its own tag changes into its FULL_ENTITY, so the wire
        // proof reads the published snapshot, not a separate COST tag change.
        g = New(CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = 2;
        tier1 = Herald(g, p);
        var taskCopy = new SabberStoneCore.Tasks.SimpleTasks.SummonCopyTask(SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET);
        taskCopy.Process(g, p, p.Hero, tier1, new TaskStack());
        g.DeathProcessingAndAuraUpdate();
        var summoned = p.BoardZone.Last(x => x.Card.Id == "CATA_565t" && x.Id != tier1.Id);
        Check(summoned.Cost == 2 && summoned[HeraldRules.RealizedFactor] == 2
            && summoned.AttackDamage - (summoned.AuraEffects?.ATK ?? 0) == 2 && summoned.BaseHealth == 4,
            "SummonCopyTask board copy of a tier 1 Soldier keeps the scaled 2-Cost 2/4 body");
        var summonSnapshot = g.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryFullEntity>()
            .Single(e => e.Entity.Id == summoned.Id).Entity.Tags;
        Check(summonSnapshot.TryGetValue(GameTag.COST, out int publishedCost) && publishedCost == 2,
            "SummonCopyTask board copy publishes its FULL_ENTITY with the scaled Cost");
        ((Playable)tier1).SetCostValue(1, persistent: false);
        var discounted = (Minion)Generic.Copy(p, p.Hero, tier1, Zone.PLAY);
        g.DeathProcessingAndAuraUpdate();
        Check(discounted.Cost == 1 && discounted[HeraldRules.RealizedFactor] == 2,
            "board copy keeps an explicit scalar Cost discount instead of re-basing to the scaled printed Cost");
        p[HeraldRules.Progress] = 4;
        var copied = (Minion)Generic.Copy(p, summoned, summoned, Zone.PLAY);
        g.DeathProcessingAndAuraUpdate();
        Check(copied.Cost == 2 && copied[HeraldRules.RealizedFactor] == 2
            && copied.AttackDamage - (copied.AuraEffects?.ATK ?? 0) == 2 && copied.BaseHealth == 4,
            "Generic board copy of a tier 1 Soldier keeps the scaled 2-Cost 2/4 body at Herald tier 2");
        var copySnapshot = g.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryFullEntity>()
            .Single(e => e.Entity.Id == copied.Id).Entity.Tags;
        Check(copySnapshot.TryGetValue(GameTag.COST, out int copiedCost) && copiedCost == 2,
            "Generic board copy publishes its FULL_ENTITY with the scaled Cost, never a duplicate scalar set");

        // 4. A copied Ascendance enchantment keeps the captured tier: the copy's Deathrattle returns the Soldier at tier 1.
        g = New(CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = 2;
        tier1 = Herald(g, p);
        Play(g, p, "CATA_567");
        evolved = p.BoardZone.Single(x => !HeraldRules.IsSoldier(x.Card));
        p[HeraldRules.Progress] = 4;
        var evolveCopy = (Minion)Generic.Copy(p, evolved, evolved, Zone.PLAY);
        g.DeathProcessingAndAuraUpdate();
        Kill(g, evolveCopy);
        back = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(back.AttackDamage == 2 && back.BaseHealth == 4 && back.Cost == 2 && back[HeraldRules.RealizedFactor] == 2,
            "copied Ascendance Deathrattle preserves the captured tier 1 at Herald tier 2");
        Kill(g, p.BoardZone.Single(x => !HeraldRules.IsSoldier(x.Card)));
        var returns = p.BoardZone.Where(x => x.Card.Id == "CATA_565t").ToArray();
        Check(returns.Length == 2 && returns.All(m => m.AttackDamage - (m.AuraEffects?.ATK ?? 0) == 2 && m.BaseHealth == 4 && m.Cost == 2),
            "the original Ascendance return still preserves tier 1");

        // 5. Calia Menethil preserves the Soldier's tier at death.
        g = New(CardClass.PRIEST, 1, CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = 2;
        tier1 = Herald(g, p);
        Check(tier1.Card.Id == "CATA_565t", "Priest vs Shaman Herald resolves the opponent's Shaman Soldier");
        Kill(g, tier1);
        p[HeraldRules.Progress] = 4;
        PlayEntity(g, p, Add(p, "CORE_CATA_002"));
        back = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(back.AttackDamage == 2 && back.BaseHealth == 4 && back.Cost == 2 && back[HeraldRules.RealizedFactor] == 2,
            "Calia Menethil resummons the dead tier 1 Soldier at 2-Cost 2/4 even at Herald tier 2");

        // 6. Gigafin swallows a Soldier and releases it at the tier it was eaten at (CaptureFrom/ApplyCapturedTier).
        g = New(CardClass.MAGE, 1, CardClass.SHAMAN); var enemy = g.Player2;
        enemy[HeraldRules.Progress] = 2;
        var swallowed = Herald(g, enemy);
        enemy[HeraldRules.Progress] = 4;
        var fin = (Minion)Play(g, g.Player1, "TSC_962");
        Check(swallowed.Zone.Type != Zone.PLAY, "Gigafin swallows the enemy Soldier");
        Kill(g, fin); g.DeathProcessingAndAuraUpdate();
        var released = enemy.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(released.AttackDamage == 2 && released.BaseHealth == 4 && released.Cost == 2 && released[HeraldRules.RealizedFactor] == 2,
            "Gigafin releases the swallowed tier 1 Soldier at 2-Cost 2/4 even at Herald tier 2");

        // 7. Kel'Thuzad's task preserves Soldier tier alongside fresh non-Soldier summons.
        g = New(CardClass.SHAMAN); p = g.Player1; p[HeraldRules.Progress] = 2;
        tier1 = Herald(g, p);
        Kill(g, tier1);
        var taka = Summon(p, "DINO_430");
        PayloadRules.StoreCard(taka, 1, Cards.FromId("CS2_171"),
            PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.Resummon);
        Kill(g, taka);
        Check(PayloadRules.Entries(taka, 1).Length == 1, "Taka retains its stored Beast in the graveyard");
        p[HeraldRules.Progress] = 4;
        SabberStoneCore.Tasks.ComplexTask.SummonAllFriendlyDiedThisTurn()
            .Process(g, p, p.Hero, null, new TaskStack());
        g.DeathProcessingAndAuraUpdate();
        back = p.BoardZone.Single(x => x.Card.Id == "CATA_565t");
        Check(back.AttackDamage == 2 && back.BaseHealth == 4 && back.Cost == 2 && back[HeraldRules.RealizedFactor] == 2,
            "SummonAllFriendlyDiedThisTurn resummons the tier 1 Soldier at 2-Cost 2/4 even at Herald tier 2");
        var freshTaka = p.BoardZone.Single(x => x.Card.IsSameCardAs(taka.Card));
        Check(PayloadRules.Entries(freshTaka, 1).Length == 0 && freshTaka[GameTag.DISPLAYED_CREATOR] == 0,
            "SummonAllFriendlyDiedThisTurn resummons Taka without its stored Beast or a displayed creator tag");
    }

    private static void WildResummons()
    {
        var g = New(CardClass.PRIEST, opponent: CardClass.SHAMAN); var p = g.Player1;
        p[HeraldRules.Progress] = 2;
        var soldier = Herald(g, p);
        Kill(g, soldier);
        p[HeraldRules.Progress] = 4;
        var servitude = Add(p, "ICC_213");
        Generic.CreateChoiceCards(p, p.Hero, null, ChoiceType.GENERAL, ChoiceAction.HAND,
            new[] { Cards.FromId("CS2_182") }, null);
        int pending = p.Choice.Choices.Single();
        new EffectContext(g, p.Id, p.Hero.Id).CastSpell(servitude.Id, HistoryCastKind.Effect);
        Check(p.Choice.Choices.Single() == pending && p.Choice.NextChoice?.SourceId == servitude.Id,
            "Eternal Servitude queues its offer behind the pending choice");
        var offer = g.IdEntityDic[p.Choice.NextChoice.Choices.Single()];
        Check(offer.Card.IsSameCardAs(soldier.Card) && offer.Cost == 2 && offer[HeraldRules.RealizedFactor] == 2,
            "Eternal Servitude's queued Soldier offer has its death tier");
        Check(g.Process(ChooseTask.Pick(p, pending)) && g.Process(ChooseTask.Pick(p, offer.Id)),
            "Eternal Servitude picks the Soldier offer");
        var risen = p.BoardZone.Single();
        Check(risen.Id == offer.Id && risen.AttackDamage == 2 && risen.BaseHealth == 4 && risen.Cost == 2,
            "Eternal Servitude summons the tier 1 Soldier at 2-Cost 2/4");

        g = New(CardClass.PRIEST, opponent: CardClass.SHAMAN); p = g.Player1;
        p[HeraldRules.Progress] = 2;
        soldier = Herald(g, p);
        Kill(g, soldier);
        p[HeraldRules.Progress] = 4;
        Play(g, p, "LOOT_507");
        risen = p.BoardZone.Single();
        Check(risen.Card.IsSameCardAs(soldier.Card) && risen.AttackDamage == 2 && risen.BaseHealth == 4
            && risen.Cost == 2 && risen[HeraldRules.RealizedFactor] == 2,
            "Diamond Spellstone summons the tier 1 Soldier at 2-Cost 2/4");
    }

    private static void ResummonsAfterCheatDeath()
    {
        var g = New(CardClass.DEATHKNIGHT); var p = g.Player1;
        Play(g, p, "LOOT_204");
        p[HeraldRules.Progress] = 2;
        var soldier = Herald(g, p);
        End(g);
        Kill(g, soldier);
        Check(soldier.Zone == p.HandZone && soldier[HeraldRules.RealizedFactor] == 0,
            "Cheat Death returns the Soldier to hand and resets its factor");
        End(g);
        p[HeraldRules.Progress] = 4;

        var clone = g.CloneExact(history: true);
        var restored = Game.LoadSnapshot(g.SaveSnapshot());
        foreach (var (game, spell) in new[] {
            (g, "ICC_213"), (clone, "LOOT_507"),
            (restored, "TLC_818"), (g.CloneExact(history: true), "TIME_616"),
            (g.CloneExact(history: true), "BRM_017")
        })
        {
            var death = game.HistoryFacts.Query.Deaths().Single();
            Check(death.EntityId == soldier.Id && death.HeraldFactor == 2 && HeraldRules.TierCost(death) == 2,
                $"{spell} reads tier 1 from the death fact after Cheat Death");
            var owner = game.Player1;
            if (spell == "TLC_818")
            {
                Play(game, owner, "LOOT_204");
                var returned = Summon(owner, "CS2_171");
                End(game);
                Kill(game, returned);
                Check(returned.Zone == owner.HandZone && game.HistoryFacts.Query.Deaths().Any(d => d.EntityId == returned.Id),
                    "Cheat Death returns a 1-Cost non-Soldier and still records its death");
                End(game);
                Kill(game, Summon(owner, "CS2_127"));
            }
            Play(game, owner, spell);
            if (spell == "ICC_213")
                Check(game.Process(ChooseTask.Pick(owner, owner.Choice.Choices.Single())), "Eternal Servitude picks the Soldier");
            if (spell == "TLC_818")
                Check(owner.BoardZone.Count == 2 && owner.BoardZone.Any(m => m.Card.Id == "CS2_127" && m[GameTag.REBORN] == 1)
                    && owner.HandZone.Any(m => m.Card.Id == "CS2_171"),
                    "Resuscitate raises the graveyard non-Soldier and excludes the non-Soldier returned by Cheat Death");
            var risen = owner.BoardZone.Single(x => x.Card.IsSameCardAs(soldier.Card));
            Check(risen.Card.IsSameCardAs(soldier.Card) && risen.Cost == 2 && risen.AttackDamage == 2
                && risen.BaseHealth == 2 && risen[HeraldRules.RealizedFactor] == 2,
                $"{spell} summons the tier 1 Soldier at 2-Cost 2/2 after Cheat Death");
        }
    }

    private static void DeathCopiesAfterCheatDeath()
    {
        foreach (var (cardId, name) in new[] {
            ("CS2_038", "Ancestral Spirit"), ("ICC_257", "Corpse Raiser"), ("TIME_620", "Untimely Death")
        })
        {
            var g = New(CardClass.SHAMAN); var p = g.Player1;
            Play(g, p, "LOOT_204");
            p[HeraldRules.Progress] = 2;
            var soldier = Herald(g, p);
            if (cardId != "TIME_620") Play(g, p, cardId, soldier);

            p[HeraldRules.Progress] = 4;
            End(g);
            if (cardId == "TIME_620")
            {
                // Untimely Death is deferred. Exercise its pending continuation in the death pass.
                var secret = Entity.FromCard(p, Cards.FromId(cardId), zone: p.SecretZone);
                secret[LifecycleRules.DeathContinuationTarget] = soldier.Id;
            }
            Kill(g, soldier);
            Check(soldier.Zone == p.HandZone && soldier[HeraldRules.RealizedFactor] == 0,
                $"Cheat Death returns the Soldier to hand and resets its factor in the {name} case");
            var copy = p.BoardZone.Single(m => m.Card.IsSameCardAs(soldier.Card));
            var history = g.HistoryFacts.Query;
            Check(history.LatestHandEntry(soldier.Id).Sequence < history.Summons().Single(m => m.EntityId == copy.Id).Sequence,
                $"Cheat Death resolves before {name} resummons the Soldier");
            Check(copy.Id != soldier.Id && copy.Cost == 2 && copy.AttackDamage == 2 && copy.Health == 4
                && copy[HeraldRules.RealizedFactor] == 2,
                $"{name} restores the Tier 1, 2-Cost 2/4 Soldier after Cheat Death at controller Tier 2");
        }
    }

    private static void RebornAfterCheatDeath()
    {
        var g = New(CardClass.DEATHKNIGHT); var p = g.Player1;
        Play(g, p, "LOOT_204");
        p[HeraldRules.Progress] = 2;
        var soldier = Herald(g, p);
        soldier[GameTag.REBORN] = 1;
        p[HeraldRules.Progress] = 4;
        End(g);
        Kill(g, soldier);
        Check(soldier.Zone == p.HandZone && soldier[HeraldRules.RealizedFactor] == 0,
            "Cheat Death resets the original Soldier before Reborn");
        var reborn = p.BoardZone.Single();
        Check(reborn.Id != soldier.Id && reborn.Card.IsSameCardAs(soldier.Card) && reborn[GameTag.HAS_BEEN_REBORN] == 1
            && reborn[HeraldRules.RealizedFactor] == 2 && reborn.Cost == 2 && reborn.AttackDamage == 2
            && reborn.BaseHealth == 2 && reborn.Health == 1, "Reborn restores the Soldier as a tier 1, 2-Cost 2/1");

        End(g);
        PlayEntity(g, p, soldier);
        Kill(g, soldier);
        Check(g.HistoryFacts.Query.Deaths().Where(d => d.EntityId == soldier.Id).Select(d => d.HeraldFactor)
            .SequenceEqual(new[] { 2, 1 }), "the same Soldier dies again at its reset hand tier after replay (#553)");
        Play(g, p, "CAP_806");
        var raised = p.BoardZone.Single(m => m.Id != reborn.Id && m.Card.IsSameCardAs(soldier.Card));
        Check(raised.Cost == 2 && raised.AttackDamage == 2 && raised.Health == 2 && raised[HeraldRules.RealizedFactor] == 2,
            "Raith van Geist uses the death that produced the Reborn Soldier");
    }

    private static void ReincarnateAfterCheatDeath()
    {
        var g = New(CardClass.SHAMAN); var p = g.Player1;
        Play(g, p, "LOOT_204");
        p[HeraldRules.Progress] = 2;
        var soldier = Herald(g, p);
        p[HeraldRules.Progress] = 4;
        End(g);
        Play(g, p.Opponent, "FP1_025", soldier);
        Check(soldier.Zone == p.HandZone && soldier[HeraldRules.RealizedFactor] == 0,
            "Cheat Death returns Reincarnate's target to hand and resets its tier");
        var returned = p.BoardZone.Single();
        Check(returned.Id != soldier.Id && returned.Card.IsSameCardAs(soldier.Card) && returned.Cost == 2
            && returned.AttackDamage == 2 && returned.Health == 4 && returned[HeraldRules.RealizedFactor] == 2,
            "Reincarnate restores the Soldier at its original 2-Cost 2/4 tier");
    }

    private static void Boundaries()
    {
        // Cross-class: Herald cards play for every class; see CrossClass() for the Soldier-class order.
        CrossClass();
        var warrior = New(CardClass.WARRIOR); var owner = warrior.Player1;
        Summon(owner, "LOE_077"); Play(warrior, owner, "CATA_525");
        Check(HeraldRules.Count(owner) == 2 && owner.BoardZone.Count(x => x.Card.Id == "CATA_580t") == 2,
            "Brann repeats both summons and increments using controller profile");
        var soldiers = owner.BoardZone.Where(x => x.Card.Id == "CATA_580t").ToArray();
        Check(soldiers[0].Id < soldiers[1].Id, "Brann Soldiers retain entity creation order on board");
    }

    // Wiki (tier C, ClayByte DM): own class, else the Herald card's class, else the opponent's class; no lock-in; one shared count.
    // Branch (d), neither side has a Soldier class, is UNPINNED: the card plays, no Soldier, no progress.
    private static void CrossClass()
    {
        // Priest plays Rite of Twilight (Rogue): Soldier of Sinestra, plain play and Combo.
        var g = New(CardClass.PRIEST); var p = g.Player1;
        Play(g, p, "CATA_785");
        Check(HeraldRules.Count(p) == 1 && p.BoardZone.Single().Card.Id == "CATA_158t" && p.Opponent.Hero.Damage == 0
            && p[HeraldRules.Profile] == 0 && p.HeroClass == CardClass.PRIEST, "Priest plays Rite: Sinestra, no damage, no lock-in");
        Play(g, p, "CATA_785", p.Opponent.Hero);
        Check(HeraldRules.Count(p) == 2 && p.Opponent.Hero.Damage == 3 && p.BoardZone.Count(m => m.Card.Id == "CATA_158t") == 2,
            "Priest Rite Combo: Soldier plus 3 damage");
        // Mage: Rite then Fel Infusion: Sinestra, then Azshara (wiki example); one shared count, tier from it.
        g = New(CardClass.MAGE); p = g.Player1;
        Play(g, p, "CATA_785"); Play(g, p, "CATA_530");
        var soldiers = p.BoardZone.Where(m => HeraldRules.IsSoldier(m.Card)).ToArray();
        Check(soldiers.Select(m => m.Card.Id).SequenceEqual(new[] { "CATA_158t", "CATA_525t" }) && p[HeraldRules.Profile] == 0
            && HeraldRules.Count(p) == 2 && p.Hero.HasLifeSteal, "Mage Rite then Fel Infusion: Sinestra then Azshara (no lock-in), lifesteal resolves");
        Play(g, p, "CATA_561");
        var third = p.BoardZone.Where(m => HeraldRules.IsSoldier(m.Card)).Last();
        Check(third.Card.Id == "CATA_565t" && third[HeraldRules.RealizedFactor] == 2 && HeraldRules.Count(p) == 3
            && p.HandZone.Count(c => c.Card.Id == "CATA_561t") == 2, "count shared across classes: third Herald is tier 1; Ritual tail resolves");
        // Neutral Envoy: opponent's class decides; Mage opponent: no Soldier, no progress, the card still plays.
        g = New(CardClass.PRIEST, 1, CardClass.ROGUE); p = g.Player1;
        Play(g, p, "CATA_722");
        Check(p.BoardZone.Any(m => m.Card.Id == "CATA_158t") && HeraldRules.Count(p) == 1 && p[HeraldRules.Profile] == 0,
            "Priest Envoy vs Rogue: opponent's Sinestra");
        g = New(CardClass.PRIEST, 1, CardClass.MAGE); p = g.Player1;
        Play(g, p, "CATA_722");
        Check(p.BoardZone.Count == 1 && p.BoardZone.Single().Card.Id == "CATA_722" && HeraldRules.Count(p) == 0,
            "Priest Envoy vs Mage (unpinned d): plays, no Soldier, no progress");
        NeutralHeraldCards();
        // Own class beats the card's class and the opponent's; a Warrior keeps its Soldier for a Rogue card.
        g = New(CardClass.WARRIOR, 1, CardClass.ROGUE); p = g.Player1;
        Play(g, p, "CATA_785");
        Check(p.BoardZone.Single().Card.Id == "CATA_580t" && p[HeraldRules.Profile] == (int)CardClass.WARRIOR, "own class wins");
        // Source-aware: a card from one class resolves its own class even if the opponent has a Soldier class.
        g = New(CardClass.PRIEST, 1, CardClass.WARLOCK); p = g.Player1;
        Play(g, p, "CATA_785");
        Check(p.BoardZone.Single().Card.Id == "CATA_158t", "card class beats opponent class");
        // Full board still advances.
        g = New(CardClass.PRIEST); p = g.Player1; while (!p.BoardZone.IsFull) Summon(p, "CS2_182");
        Play(g, p, "CATA_530");
        Check(HeraldRules.Count(p) == 1 && p.Hero.HasLifeSteal && p.BoardZone.Count == 7, "full board: progress and Lifesteal still resolve");
        // Every Herald spell/minion is castable on every class (hand play and automatic casts).
        foreach (var cls in new[] { CardClass.DRUID, CardClass.HUNTER, CardClass.MAGE, CardClass.PALADIN, CardClass.PRIEST })
        {
            g = New(cls); p = g.Player1;
            foreach (var id in new[] { "CATA_530", "CATA_561", "CATA_156", "CATA_785" })
            {
                var spell = (Spell)Entity.FromCard(p, Cards.FromId(id), zone: p.DeckZone);
                Check(HeraldRules.CanAutoCast(spell) && HeraldRules.CanCast(p, spell, null), $"{cls} may auto-cast {id}");
            }
            g = New(cls); p = g.Player1; p.UsedMana = 10;
            var viaPlayTask = (Spell)Entity.FromCard(p, Cards.FromId("CATA_530"), zone: p.DeckZone);
            new PlayTask(PlayType.SPELL, true).Process(g, p, p.Hero, null, new TaskStack { Playables = new List<IPlayable> { viaPlayTask } });
            Check(viaPlayTask.Zone == p.GraveyardZone && HeraldRules.Count(p) == 1 && p.Hero.HasLifeSteal && p.RemainingMana == 0,
                $"{cls} PlayTask auto-casts a Herald spell");
        }
        // Wire contract: entity tag = source-aware class, controller tag = source-independent class.
        g = New(CardClass.PRIEST, 1, CardClass.ROGUE); p = g.Player1;
        var rite = Add(p, "CATA_785"); var dh = Add(p, "CATA_525"); var envoy = Add(p, "CATA_722");
        Check(HeraldRules.Class(p, rite.Card) == CardClass.ROGUE && HeraldRules.Class(p, dh.Card) == (CardClass)14
            && HeraldRules.Class(p, envoy.Card) == CardClass.ROGUE && HeraldRules.WireClass(p) == CardClass.ROGUE,
            "source-aware class per card; controller class from the opponent");
        g = New(CardClass.PRIEST); p = g.Player1;
        Check(HeraldRules.Class(p) == CardClass.INVALID && HeraldRules.WireClass(p) == CardClass.INVALID, "no Soldier class anywhere: INVALID (unpinned d)");
        // Hero replacement keeps the controller's own class profile (selected profile), cross-class fallbacks never change it.
        g = New(CardClass.ROGUE); p = g.Player1; Play(g, p, "CATA_530");
        Check(p[HeraldRules.Profile] == (int)CardClass.ROGUE && p.BoardZone.Single().Card.Id == "CATA_158t",
            "Rogue's own Soldier for a DH card; profile stored for own class only");
    }

    // Neutral multi-class Herald cards (Envoy of the End CATA_722, Ultraxion CATA_497) held by a class with no Soldier of its own
    // (owner hit the block live: Priest + Envoy). Branch (c) opponent class; branch (d, UNPINNED) none. Also what the held card's
    // text names: NativeHeraldText.Shown(card tag, controller tag), the Soldier name the client prints.
    private static void NeutralHeraldCards()
    {
        foreach (var id in new[] { "CATA_722", "CATA_497" })
        {
            // (c) Priest vs Rogue: the Rogue Soldier, progress advances, nothing stored, the body stays.
            var g = New(CardClass.PRIEST, 1, CardClass.ROGUE); var p = g.Player1;
            var held = Add(p, id);
            string shown = NativeHeraldText.Shown((int)HeraldRules.Class(p, held.Card), (int)HeraldRules.WireClass(p));
            Check(shown == "GAMEPLAY_HERALD_ROGUE", $"{id} held by a Priest vs Rogue names the Rogue Soldier: {shown}");
            Check(held.IsPlayableByPlayer, $"{id} lit for a Priest");
            PlayEntity(g, p, held);
            Check(p.BoardZone.Any(m => m.Card.Id == id) && p.BoardZone.Count(m => m.Card.Id == "CATA_158t") == 1
                && HeraldRules.Count(p) == 1 && p[HeraldRules.Profile] == 0, $"{id} Priest vs Rogue: body stays, Sinestra, progress 1, no lock-in");
            // (d) Priest vs Mage: plays, body stays, no Soldier, no progress; generic held text.
            g = New(CardClass.PRIEST, 1, CardClass.MAGE); p = g.Player1;
            held = Add(p, id);
            shown = NativeHeraldText.Shown((int)HeraldRules.Class(p, held.Card), (int)HeraldRules.WireClass(p));
            Check(shown == NativeHeraldText.DefaultKey, $"{id} held by a Priest vs Mage names no Soldier (generic text): {shown}");
            Check(held.IsPlayableByPlayer, $"{id} lit for a Priest vs Mage");
            PlayEntity(g, p, held);
            Check(p.BoardZone.Count == 1 && p.BoardZone.Single().Card.Id == id && !p.BoardZone.Any(m => HeraldRules.IsSoldier(m.Card))
                && HeraldRules.Count(p) == 0 && p[HeraldRules.Profile] == 0, $"{id} Priest vs Mage: plays, body stays, no Soldier, no progress");
        }
        // Text for every tag: own Soldier of the card wins over the controller's, unknown falls through, 0/0 is the generic string.
        Check(NativeHeraldText.Shown(14, 7) == "GAMEPLAY_HERALD_DEMONHUNTER" && NativeHeraldText.Shown(0, 7) == "GAMEPLAY_HERALD_ROGUE"
            && NativeHeraldText.Shown(0, 0) == NativeHeraldText.DefaultKey && NativeHeraldText.Shown(3, 0) == NativeHeraldText.DefaultKey
            && NativeHeraldText.Key(1) == "GAMEPLAY_HERALD_DEATHKNIGHT" && NativeHeraldText.Key(8) == "GAMEPLAY_HERALD_SHAMAN"
            && NativeHeraldText.Key(9) == "GAMEPLAY_HERALD_WARLOCK" && NativeHeraldText.Key(10) == "GAMEPLAY_HERALD_WARRIOR",
            "held Herald text keys follow the pinned builder's switch");
        // Keyword tooltip (second reader of 4534): Priest vs Shaman holding Rite (Rogue) and Fel Infusion (DH) names the CARD's Soldier,
        // not the controller's Shaman; no card class falls back to the controller; a Mage opponent leaves the generic text.
        var vs = New(CardClass.PRIEST, 1, CardClass.SHAMAN).Player1;
        int controllerTag = (int)HeraldRules.WireClass(vs);
        Check(controllerTag == (int)CardClass.SHAMAN
            && NativeHeraldText.TooltipKey(NativeHeraldText.TooltipClass((int)HeraldRules.Class(vs, Cards.FromId("CATA_785")), controllerTag)) == "GLOBAL_KEYWORD_HERALD_ROGUE_TEXT"
            && NativeHeraldText.TooltipKey(NativeHeraldText.TooltipClass((int)HeraldRules.Class(vs, Cards.FromId("CATA_525")), controllerTag)) == "GLOBAL_KEYWORD_HERALD_DEMON_HUNTER_TEXT"
            && NativeHeraldText.TooltipKey(NativeHeraldText.TooltipClass(0, controllerTag)) == "GLOBAL_KEYWORD_HERALD_SHAMAN_TEXT"
            && NativeHeraldText.TooltipKey(NativeHeraldText.TooltipClass(0, 0)) == NativeHeraldText.DefaultTooltipKey
            && NativeHeraldText.TooltipKey(1) == "GLOBAL_KEYWORD_HERALD_DEATH_KNIGHT_TEXT" && NativeHeraldText.TooltipKey(9) == "GLOBAL_KEYWORD_HERALD_WARLOCK_TEXT"
            && NativeHeraldText.TooltipKey(10) == "GLOBAL_KEYWORD_HERALD_WARRIOR_TEXT", "Herald keyword tooltip names the card's own Soldier, falls back to the controller");
        // Own class tag per branch (a) own, (b) card class, (c) opponent class, (d) none: the entity tag the prefix reads.
        var w = New(CardClass.WARRIOR, 1, CardClass.ROGUE).Player1;
        var rite = Add(w, "CATA_785");
        Check(HeraldRules.Class(w, rite.Card) == CardClass.WARRIOR, "(a) own class on the card tag");
        var pr = New(CardClass.PRIEST, 1, CardClass.ROGUE).Player1;
        Check(HeraldRules.Class(pr, Cards.FromId("CATA_525")) == (CardClass)14 && HeraldRules.Class(pr, Cards.FromId("CATA_722")) == CardClass.ROGUE,
            "(b) card class and (c) opponent class on the card tag");
        Check(HeraldRules.Class(New(CardClass.PRIEST).Player1, Cards.FromId("CATA_722")) == CardClass.INVALID, "(d) none: card tag 0");
    }

    private static void IndirectCasts()
    {
        var g = New(CardClass.MAGE); var p = g.Player1;
        Summon(p, "LOOT_414");
        var spell = Entity.FromCard(p.Opponent, Cards.FromId("CATA_530"), zone: p.Opponent.DeckZone);
        Play(g, p, "LOOT_541");
        Check(spell.Controller == p && spell.Zone == p.DeckZone, "Togwaggle transfers Herald spell to a Mage deck");
        var clone = g.CloneExact(history: true); var restored = Game.LoadSnapshot(g.SaveSnapshot());
        End(g);
        Check(spell.Zone == p.GraveyardZone && HeraldRules.Count(p) == 1
            && p.BoardZone.Any(m => m.Card.Id == "CATA_525t") && p[HeraldRules.Profile] == 0,
            $"Grand Archivist casts the stolen Herald spell: Azshara from the card's class, no lock-in; zone={spell.Zone?.Type}");
        End(clone); End(restored);
        Check(Canonical.State(g) == Canonical.State(clone) && Canonical.State(g) == Canonical.State(restored),
            "indirect cross-class cast replays after clone and snapshot");

        foreach (var cls in new[] { CardClass.WARRIOR })
        foreach (string path in new[] { "direct", "explicit" })
        {
            g = New(cls); p = g.Player1;
            var held = (Spell)Add(p, "CATA_530");
            var before = Canonical.State(g); var history = Canonical.History(g);
            clone = g.CloneExact(history: true);
            // An invalid supplied target is still rejected before effects or removal (class never matters).
            ICharacter target = p.Opponent.Hero;
            if (path == "direct") Generic.CastSpell(p, g, held, target, 0);
            else
            {
                var task = new PlayTask(PlayType.SPELL, EntityType.OP_HERO);
                task.Process(g, p, p.Hero, null, new TaskStack { Playables = new List<IPlayable> { held } });
            }
            Check(before == Canonical.State(g) && history == Canonical.History(g)
                && g.Random.Next() == clone.Random.Next(), $"{cls} invalid indirect cast preserves state/history/RNG, path={path}");
        }

        foreach (bool fullBoard in new[] { false, true })
        {
            g = New(CardClass.WARRIOR); p = g.Player1;
            if (fullBoard) while (!p.BoardZone.IsFull) Summon(p, "CS2_182");
            p.UsedMana = 10;
            var valid = (Spell)Entity.FromCard(p, Cards.FromId("CATA_530"), zone: p.DeckZone);
            new PlayTask(PlayType.SPELL, true).Process(g, p, p.Hero, null,
                new TaskStack { Playables = new List<IPlayable> { valid } });
            Check(valid.Zone == p.GraveyardZone && HeraldRules.Count(p) == 1 && p.Hero.HasLifeSteal
                && p.RemainingMana == 0 && p.BoardZone.Count == (fullBoard ? 7 : 1),
                "supported automatic cast ignores mana and retains full-board progression/Lifesteal");
        }
    }
}
