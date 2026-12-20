using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.src.Loader;

internal static class ScholomanceMagePriestProof
{
    private static void Check(bool ok, string msg) { if (!ok) throw new Exception("ScholomanceMagePriestProof: " + msg); }

    private static Minion Summon(Controller c, string id) => Core2026Proof.Summon(c, id);

    private static void End(Game game) => Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), "end turn accepted");

    [GroupProof("scholomance-mage-priest")]
    internal static void Run()
    {
        LabPartner();
        Combustion();
        CramSession();
        Mozaki();
        Gandling();
        PowerWordFeast();
        FrazzledFreshman();
        FleshGiant();
        MindrenderIllucia();
        MindrenderIlluciaNoHistory();
        MindrenderIlluciaDoubled();
        CombustionShieldSpillover();
        GandlingDormant();
        InitiationSoldierTier();
        DraconicStudies();
        Initiation();
        BrittleboneDestroyer();
        Console.WriteLine("PASS scholomance-mage-priest: 12 cards (SCH_310/348/353/400, SCH_126+126t/136/137/140/159/233/512/513)");
    }

    private static Game NewGame(int seed)
    {
        return WildSetsProof.CreateGame(seed, GenerationFormat.Wild);
    }

    // Same fixture as WildSetsProof.CreateGame but with power history off (AI simulation default).
    private static Game NewGameNoHistory(int seed)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig { RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = CardClass.ROGUE, Player2HeroClass = CardClass.MAGE, History = false, Logging = false,
            Player1Deck = deck.ToList(), Player2Deck = deck.ToList(), FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild });
        game.StartGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            foreach (var opening in owner.HandZone.ToArray()) { owner.HandZone.Remove(opening); owner.SetasideZone.Add(opening); }
            owner.BaseMana = 10;
        }
        return game;
    }

    private static IPlayable AddHand(Controller c, string id) => Generic.DrawCard(c, Cards.FromId(id));

    private static IPlayable Play(Controller c, string id, ICharacter target = null)
    {
        var card = AddHand(c, id);
        Check(g(c).Process(PlayCardTask.Any(c, card, target: target)), "play " + id);
        return card;
    }

    private static Game g(Controller c) => c.Game;

    private static void LabPartner()
    {
        var g = NewGame(1);
        var p1 = g.Player1;
        Check(p1.CurrentSpellPower == 0, "no Spell Damage to begin with");
        var partner = Summon(p1, "SCH_310");
        Check(partner.Card.Cost == 1 && partner.Card.ATK == 1 && partner.Card.Health == 3, "SCH_310 is 1-mana 1/3");
        Check(p1.CurrentSpellPower == 1 && partner.SpellPower == 1, "Lab Partner grants Spell Damage +1");
    }

    private static void Combustion()
    {
        var g = NewGame(2);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var left = Summon(p2, "CS2_182");
        var middle = Summon(p2, "CS2_182");
        var right = Summon(p2, "CS2_182");
        middle.Damage = 3; // 2 Health left: the 4-damage hit carries 2 excess to both neighbors.
        Play(p1, "SCH_348", middle);
        Check(middle.IsDead, "Combustion kills the 2-Health target");
        g.DeathProcessingAndAuraUpdate();
        Check(left.Damage == 2 && right.Damage == 2, $"both neighbors take the 2 excess damage (left={left.Damage}, right={right.Damage})");

        var other = NewGame(3);
        var enemy = Summon(other.Player2, "CS2_182");
        var shielded = Summon(other.Player2, "CS2_182");
        shielded[GameTag.DIVINE_SHIELD] = 1;
        Play(other.Player1, "SCH_348", shielded);
        Check(!shielded.IsDead && shielded.Damage == 0, "Divine Shield absorbs the hit");
        other.DeathProcessingAndAuraUpdate();
        Check(enemy.Damage == 0, "a fully shielded target carries no excess damage");
        var tough = Summon(other.Player2, "CS2_182");
        Play(other.Player1, "SCH_348", tough);
        Check(tough.Damage == 4 && !tough.IsDead, "4 damage with no overkill leaves nothing for neighbors");
    }

    private static void CramSession()
    {
        var g = NewGame(4);
        var p1 = g.Player1;
        Play(p1, "SCH_353");
        Check(p1.HandZone.Count == 1, "Cram Session draws 1 card without Spell Damage");
        var partner = Summon(p1, "SCH_310");
        Play(p1, "SCH_353");
        Check(p1.HandZone.Count == 3, $"Spell Damage +1 makes Cram Session draw 2 (hand={p1.HandZone.Count})");
        Check(partner.SpellPower == 1, "fixture partner still carries Spell Damage");
    }

    private static void Mozaki()
    {
        var g = NewGame(5);
        var p1 = g.Player1;
        var mozaki = Summon(p1, "SCH_400");
        Check(mozaki.Card.Cost == 5 && mozaki.Card.ATK == 3 && mozaki.Card.Health == 8, "Mozaki is 5-mana 3/8");
        Check(p1.CurrentSpellPower == 0, "Mozaki starts without Spell Damage");
        Play(p1, "SCH_353");
        Check(p1.CurrentSpellPower == 1, "one cast grants Spell Damage +1");
        Play(p1, "SCH_353");
        Check(p1.CurrentSpellPower == 2, "each cast grants another Spell Damage +1");
    }

    private static void Gandling()
    {
        var g = NewGame(6);
        var p1 = g.Player1;
        Summon(p1, "SCH_126");
        var yeti = AddHand(p1, "CS2_182");
        g.Process(PlayCardTask.Any(p1, yeti));
        Check(yeti is Minion played && played.IsDead, "the played minion is destroyed");
        g.DeathProcessingAndAuraUpdate();
        Check(p1.BoardZone.Count == 2 && p1.BoardZone.Any(m => m.Card.Id == "SCH_126t"),
            "a 4/4 Failed Student replaces it");
        var student = p1.BoardZone.First(m => m.Card.Id == "SCH_126t");
        Check(student.Card.ATK == 4 && student.Card.Health == 4, "Failed Student is 4/4");

        // Playing Gandling itself does not re-enter the after-play sequence for its own
        // freshly-registered trigger, so Gandling survives its own play here.
        var self = NewGame(7);
        var card = AddHand(self.Player1, "SCH_126");
        self.Process(PlayCardTask.Any(self.Player1, card));
        self.DeathProcessingAndAuraUpdate();
        Check(self.Player1.BoardZone.Count == 1 && self.Player1.BoardZone.Single().Card.Id == "SCH_126",
            "Gandling itself survives its own play (no self-trigger in the after-play sequence)");
        var next = AddHand(self.Player1, "CS2_182");
        self.Process(PlayCardTask.Any(self.Player1, next));
        self.DeathProcessingAndAuraUpdate();
        Check(self.Player1.BoardZone.Select(m => m.Card.Id).OrderBy(v => v)
                .SequenceEqual(new[] { "SCH_126", "SCH_126t" }),
            "the next play is still swapped for a Failed Student");
    }

    private static void PowerWordFeast()
    {
        var g = NewGame(8);
        var p1 = g.Player1;
        var yeti = Summon(p1, "CS2_182");
        yeti.Damage = 3; // 2 Health left.
        Play(p1, "SCH_136", yeti);
        var enchants = yeti.AppliedEnchantments?.Select(e => e.Card.Id).ToList() ?? new List<string>();
        Check(yeti.AttackDamage == 6 && yeti.Health + yeti.Damage == 7, "Feast gives +2/+2");
        Check(yeti.Damage == 3, "the heal waits for the end of the turn");
        End(g);
        Check(yeti.Damage == 0 && yeti.Health == 7, "the minion is restored to full Health at end of turn");
        Check(yeti.AttackDamage == 6, "the +2/+2 persists");
        g.Process(EndTurnTask.Any(g.CurrentPlayer));
        g.Process(EndTurnTask.Any(g.CurrentPlayer));
        Check(yeti.Damage == 0 && yeti.AttackDamage == 6, "the heal fires exactly once");
    }

    private static void FrazzledFreshman()
    {
        var g = NewGame(9);
        var freshman = Summon(g.Player1, "SCH_137");
        Check(freshman.Card.Cost == 1 && freshman.Card.ATK == 1 && freshman.Card.Health == 4,
            "Frazzled Freshman is a vanilla 1-mana 1/4");
    }

    private static void FleshGiant()
    {
        var g = NewGame(10);
        var p1 = g.Player1;
        var giant = AddHand(p1, "SCH_140");
        Check(giant.Card.Cost == 10, "Flesh Giant starts at 10 mana");
        Check(giant.Cost == 10, "no discount while the hero Health has not changed");
        // Raise Dead (SCH_514) deals 3 to the own hero: two Health changes this turn.
        Play(p1, "SCH_514");
        Play(p1, "SCH_514");
        Check(p1.Hero.Damage == 6, "hero Health changed twice this turn");
        Check(giant.Cost == 8, $"Flesh Giant costs (2) less (cost={giant.Cost})");
        End(g);
        End(g); // Back to p1 on a fresh turn; the discount persists (it counts the whole game on own turns).
        Check(giant.Cost == 8, "the discount is permanent once earned");
        _ = giant;
    }

    private static void MindrenderIllucia()
    {
        var g = NewGame(11);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var mine1 = AddHand(p1, "CS2_023");
        var mine2 = AddHand(p1, "CS2_024");
        var theirs1 = AddHand(p2, "CS2_182");
        var theirs2 = AddHand(p2, "EX1_012"); // no spell, any card works
        Play(p1, "SCH_159");
        Check(p1.SetasideZone.Contains(mine1) && p1.SetasideZone.Contains(mine2), "the real hand is escrowed");
        Check(p1.HandZone.Count == 2, "the hand is replaced by a copy of the opponent's hand");
        Check(p1.HandZone.All(c => c.Card.Id == "CS2_182" || c.Card.Id == "EX1_012"), "borrowed cards match the opponent's");
        Check(p1.HandZone.All(c => c.Controller == p1), "borrowed cards belong to Illucia's owner");
        End(g);
        Check(p1.HandZone.Select(c => c.Id).SequenceEqual(new[] { mine1.Id, mine2.Id }),
            "the real hand returns in its old order at end of turn");
        Check(p2.HandZone.Contains(theirs1) && p2.HandZone.Contains(theirs2), "the opponent keeps their cards");
        Check(p1.GraveyardZone.Count >= 2, "the borrowed copies are destroyed");
    }

    private static void DraconicStudies()
    {
        var g = NewGame(12);
        var p1 = g.Player1;
        Play(p1, "SCH_233");
        Check(p1.Choice != null && p1.Choice.Choices.Count == 3, "Draconic Studies offers a Discover of three");
        Check(p1.Choice.Choices.All(id => g.IdEntityDic[id].Card.IsRace(Race.DRAGON)),
            "every Discover option is a Dragon");
        Check(g.Process(ChooseTask.Pick(p1, p1.Choice.Choices.First())), "Discover choice accepted");
        var dragon = p1.HandZone.Single(c => c.Card.IsRace(Race.DRAGON));
        int baseCost = dragon.Card.Cost;
        Check(dragon.Cost == baseCost - 1, $"the discovered Dragon costs (1) less (cost={dragon.Cost}, base={baseCost})");
        var spell = AddHand(p1, "CS2_024");
        g.AuraUpdate();
        Check(spell.Cost == spell.Card.Cost, "non-Dragons keep their cost");
        var secondDragon = AddHand(p1, "EX1_284"); // Azure Drake is a Dragon in Wild.
        g.AuraUpdate();
        Check(secondDragon.Cost == secondDragon.Card.Cost - 1, "the next Dragon in hand is discounted too");
        Check(g.Process(PlayCardTask.Any(p1, secondDragon)), "discounted Dragon is playable");
        Check(p1.HandZone.All(c => c.Cost == c.Card.Cost), "the discount is spent after one Dragon");
    }

    private static void Initiation()
    {
        var g = NewGame(13);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var weak = Summon(p2, "CS2_182");
        weak.Damage = 2; // 2 Health: a 4-damage hit kills it.
        Play(p1, "SCH_512", weak);
        g.DeathProcessingAndAuraUpdate();
        Check(p2.BoardZone.Count == 0, "the damaged enemy minion dies");
        Check(p1.BoardZone.Count == 1 && p1.BoardZone.Single().Card.Id == "CS2_182",
            "a copy is summoned on the caster's side");

        var other = NewGame(14);
        var tough = Summon(other.Player2, "CS2_182");
        Play(other.Player1, "SCH_512", tough);
        other.DeathProcessingAndAuraUpdate();
        Check(!tough.IsDead && tough.Damage == 4, "a surviving target is not copied");
        Check(other.Player1.BoardZone.Count == 0, "no copy when the minion lives");
    }

    private static void BrittleboneDestroyer()
    {
        var g = NewGame(15);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var victim = Summon(p2, "CS2_182");
        Play(p1, "SCH_514"); // Changes the own hero Health this turn.
        Play(p1, "SCH_513", victim);
        g.DeathProcessingAndAuraUpdate();
        Check(victim.IsDead, "the Battlecry destroys a minion after a hero Health change");

        var fresh = Summon(p2, "CS2_182");
        End(g);
        End(g); // p1 again, no hero Health change this turn.

        // Fix 7c: on an inactive turn the card plays cleanly WITHOUT a target (targeting is
        // unavailable, so neither a minion target is required nor accepted).
        var untargeted = AddHand(p1, "SCH_513");
        Check(g.Process(PlayCardTask.Any(p1, untargeted)), "SCH_513 plays untargeted when its predicate is inactive");
        var um = (Minion)untargeted;
        g.DeathProcessingAndAuraUpdate();
        Check(um.Zone == p1.BoardZone, "SCH_513 is on the board");
        Check(!fresh.IsDead && fresh.Damage == 0, "without a hero Health change this turn, the Battlecry does nothing");
    }

    // Fix 1: the escrow markers attach even with Game.History == false, so Illucia works in AI
    // simulations exactly as in a history-recording client match.
    private static void MindrenderIlluciaNoHistory()
    {
        var g = NewGameNoHistory(21);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Check(!g.History, "the History=false fixture really disables history");
        var mine1 = AddHand(p1, "CS2_023");
        var mine2 = AddHand(p1, "CS2_024");
        AddHand(p2, "CS2_182");
        AddHand(p2, "EX1_012");
        Play(p1, "SCH_159");
        Check(p1.SetasideZone.Contains(mine1) && p1.SetasideZone.Contains(mine2),
            "History=false: the real hand is escrowed");
        Check(p1.HandZone.All(c => c.Controller == p1 && (c.Card.Id == "CS2_182" || c.Card.Id == "EX1_012")),
            "History=false: the hand is replaced by a copy of the opponent's hand");
        End(g);
        Check(p1.HandZone.Select(c => c.Id).SequenceEqual(new[] { mine1.Id, mine2.Id }),
            "History=false: the real hand returns in its old order at end of turn");
    }

    // Fix 3: every cast gets its own batch; each return trigger fires once, so a doubled
    // end-of-turn trigger (Brann/Drakkari style double invocation) never wipes the restored hand.
    private static void MindrenderIlluciaDoubled()
    {
        var g = NewGame(22);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var mine1 = AddHand(p1, "CS2_023");
        var mine2 = AddHand(p1, "CS2_024");
        AddHand(p2, "CS2_182");
        AddHand(p2, "EX1_012");
        Play(p1, "SCH_159");
        Play(p1, "SCH_159"); // second cast in the same turn: its own batch id.
        var markers = p1.AppliedEnchantments.Where(e => e.Card.Id == "SCH_159e").ToArray();
        Check(markers.Length == 2, "each Illucia cast armed its own return marker");
        Check(p1.SetasideZone.Count >= 4, "both casts escrowed their hand");

        markers[0].Power.Trigger.SingleTask.Process(g, p1, markers[0], null, new TaskStack());
        Check(p1.HandZone.Select(c => c.Id).SequenceEqual(new[] { mine1.Id, mine2.Id }),
            "the first return trigger restores the original hand");
        int graveAfterRestore = p1.GraveyardZone.Count;
        Check(graveAfterRestore >= 4, "both casts' borrowed copies were destroyed");

        markers[0].Power.Trigger.SingleTask.Process(g, p1, markers[0], null, new TaskStack());
        markers[1].Power.Trigger.SingleTask.Process(g, p1, markers[1], null, new TaskStack());
        Check(p1.HandZone.Select(c => c.Id).SequenceEqual(new[] { mine1.Id, mine2.Id }),
            "a doubled trigger or second marker never wipes the restored hand");
        Check(p1.GraveyardZone.Count == graveAfterRestore, "the extra invocations destroyed nothing");
    }

    // Fix 5: a Divine Shield target still carries the excess over its pre-damage Health to neighbors.
    private static void CombustionShieldSpillover()
    {
        var g = NewGame(23);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var left = Summon(p2, "CS2_182");
        var middle = Summon(p2, "CS2_182");
        var right = Summon(p2, "CS2_182");
        middle.Damage = 4; // 1 Health left before the hit.
        middle[GameTag.DIVINE_SHIELD] = 1;
        Play(p1, "SCH_348", middle);
        Check(!middle.IsDead && middle.Damage == 4, "Divine Shield pops and blocks the primary damage (pre-existing wound stays)");
        g.DeathProcessingAndAuraUpdate();
        Check(middle[GameTag.DIVINE_SHIELD] == 0, "the shield was spent");
        Check(left.Damage == 3 && right.Damage == 3,
            $"the 3 excess over the shielded 1-Health target still splashes (left={left.Damage}, right={right.Damage})");
    }

    // Fix 6: playing a Dormant minion under Gandling leaves it Dormant and summons no Failed Student.
    private static void GandlingDormant()
    {
        var g = NewGame(24);
        var p1 = g.Player1;
        Summon(p1, "SCH_126");
        var sleeper = AddHand(p1, "CORE_BT_156"); // Imprisoned Vilefiend: enters play Dormant for 2 turns.
        Check(g.Process(PlayCardTask.Any(p1, sleeper)), "the Dormant minion is played");
        g.DeathProcessingAndAuraUpdate();
        Check(sleeper is Minion played && played.Zone == p1.BoardZone && played.IsDormant && played.Untouchable,
            "the played minion stays Dormant on the board");
        Check(!p1.BoardZone.Any(m => m.Card.Id == "SCH_126t"), "no Failed Student is summoned for the Dormant minion");
        Check(p1.BoardZone.Count == 2, "the Dormant minion was not destroyed (only Gandling and it remain)");

        var next = AddHand(p1, "CS2_182");
        g.Process(PlayCardTask.Any(p1, next));
        g.DeathProcessingAndAuraUpdate();
        Check(p1.BoardZone.Any(m => m.Card.Id == "SCH_126t"), "the next play is still swapped for a Failed Student");
    }

    // Fix 8: Wild SCH_512 delegates to the CORE Initiation configuration, so a killed Herald
    // Soldier copy keeps the tier it died at, exactly like CORE_SCH_512.
    private static void InitiationSoldierTier()
    {
        var g = NewGame(25);
        var p1 = g.Player1;
        var p2 = g.Player2;
        p2[HeraldRules.Progress] = 2;
        var soldierId = new EffectContext(g, p2.Id, p2.Hero.Id).Herald();
        g.DeathProcessingAndAuraUpdate();
        var soldier = (Minion)g.IdEntityDic[soldierId];
        Check(HeraldRules.IsSoldier(soldier.Card), "the fixture summoned a Herald Soldier");
        int factor = soldier[HeraldRules.RealizedFactor];
        Check(factor >= 2, "the Soldier is at least tier 2");
        Check(g.Process(PlayCardTask.Any(p1, AddHand(p1, "SCH_512"), target: soldier)), "Wild SCH_512 targets the Soldier");
        g.DeathProcessingAndAuraUpdate();
        Check(soldier.IsDead, "the Soldier dies to the 4-damage hit");
        var copy = p1.BoardZone.Single();
        Check(copy.Card.Id == soldier.Card.Id, "Initiation summons a copy of the Soldier");
        Check(copy[HeraldRules.RealizedFactor] == factor && copy.Cost == soldier.Cost,
            "the copy keeps the tier the Soldier died at");
        Check(copy.AttackDamage == copy.BaseHealth && copy.BaseHealth == soldier.BaseHealth,
            "the copy keeps the tiered stats");
    }
}
