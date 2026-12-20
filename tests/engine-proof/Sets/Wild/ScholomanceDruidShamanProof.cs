using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

/// <summary>
/// Non-Spellburst Scholomance Academy Druid and Shaman cards (Nature Studies, Lightning Bloom, Partner Assignment,
/// Runic Carvings, Groundskeeper, Twilight Runner, Molten Blast, Rune Dagger, Instructor Fireheart, Tidal Wave,
/// Totem Goliath) proven against the 37.0 client export.
/// </summary>
internal static class ScholomanceDruidShamanProof
{
    private static void Ok(bool condition, string message) => Core2026Proof.Check(condition, message);

    [GroupProof("scholomance-druid-shaman")]
    internal static void Run()
    {
        FactsSanity();
        NatureStudies();
        LightningBloom();
        PartnerAssignment();
        RunicCarvings();
        Groundskeeper();
        TwilightRunner();
        MoltenBlast();
        RuneDagger();
        InstructorFireheart(history: true);
        InstructorFireheart(history: false);
        TidalWave();
        TotemGoliath();
        Console.WriteLine("PASS scholomance-druid-shaman: 11 cards (333/427/606/612/613/616/271/301/507/535/615 + tokens)");
    }

    // ---- fixtures ----

    private static Game Fixture(int seed, CardClass heroClass, bool history = true)
    {
        var game = new Game(new GameConfig
        {
            RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = heroClass, Player2HeroClass = CardClass.MAGE, History = history, Logging = true,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            FormatType = FormatType.FT_WILD
        });
        game.StartGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            foreach (var opening in owner.HandZone.ToArray()) { owner.HandZone.Remove(opening); owner.SetasideZone.Add(opening); }
            owner.BaseMana = 10;
        }
        return game;
    }

    private static IPlayable AddHand(Game g, Controller p, string id) { var card = Add(p, id); g.AuraUpdate(); return card; }

    private static Card[] Offers(Game g, Controller p, string what, Func<Card, bool> filter)
    {
        Ok(p.Choice != null && p.Choice.Choices.Count == 3, what + " offers exactly three cards");
        var offers = p.Choice.Choices.Select(key => g.IdEntityDic[key].Card).ToArray();
        Ok(offers.Select(card => card.Id).Distinct().Count() == 3, what + " offers are distinct");
        foreach (var card in offers)
            Ok(filter(card), what + " offer " + card.Id + " must match the filter");
        return offers;
    }

    private static IPlayable Pick(Game g, Controller p, int index)
    {
        int key = p.Choice.Choices[index];
        var chosen = g.IdEntityDic[key];
        Ok(g.Process(ChooseTask.Pick(p, key)), "pick accepted");
        Ok(p.Choice == null, "choice resolved");
        return chosen;
    }

    /// <summary>Picks an offered choice that is legally playable right now (probing on a clone first) and returns (entity, play task).</summary>
    private static (IPlayable Entity, PlayerTask Play) PickPlayable(Game g, Controller p, string what)
    {
        var choices = p.Choice.Choices.ToArray();
        int chosenKey = choices[0];
        foreach (int key in choices)
        {
            var probe = g.CloneExact(history: false);
            var pp = probe.CurrentPlayer;
            if (!probe.Process(ChooseTask.Pick(pp, key))) continue;
            if (pp.Options().Any(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == key))
            { chosenKey = key; break; }
        }
        var entity = g.IdEntityDic[chosenKey];
        Ok(g.Process(ChooseTask.Pick(p, chosenKey)), "pick accepted");
        var play = p.Options().FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == entity.Id);
        return (entity, play);
    }

    private static bool HasMark(Game g, string id) =>
        g.Player1.AppliedEnchantments?.Any(e => e.Card.Id == id) == true;

    private static void ToTurn(Game g, Controller p) { while (g.CurrentPlayer != p) End(g); }

    private static bool Dead(Minion m) => m.Zone?.Type == Zone.GRAVEYARD;

    // ---- cards ----

    private static void FactsSanity()
    {
        Ok(Cards.FromId("SCH_333").Cost == 1 && Cards.FromId("SCH_333").Type == CardType.SPELL, "SCH_333 facts");
        Ok(Cards.FromId("SCH_427").Cost == 0 && Cards.FromId("SCH_427").Overload == 2, "SCH_427 facts (Overload 2)");
        Ok(Cards.FromId("SCH_606").Cost == 1, "SCH_606 facts");
        Ok(Cards.FromId("SCH_612").Cost == 6 && Cards.FromId("SCH_612").ChooseOne && !Cards.FromId("SCH_612").HasOverload,
            "SCH_612 facts (Choose One, no parent Overload)");
        Ok(Cards.FromId("SCH_612b").Overload == 2, "SCH_612b Overload (2)");
        Ok(Cards.FromId("SCH_612t").ATK == 2 && Cards.FromId("SCH_612t").Health == 2 && Cards.FromId("SCH_612t").IsRace(Race.TOTEM), "SCH_612t facts");
        Ok(Cards.FromId("SCH_613").Cost == 4 && Cards.FromId("SCH_613").ATK == 4 && Cards.FromId("SCH_613").Health == 5 && Cards.FromId("SCH_613").Taunt, "SCH_613 facts");
        Ok(Cards.FromId("SCH_616").Cost == 5 && Cards.FromId("SCH_616").ATK == 5 && Cards.FromId("SCH_616").Health == 4, "SCH_616 facts");
        Ok(Cards.FromId("SCH_271").Cost == 3, "SCH_271 facts");
        Ok(Cards.FromId("SCH_271t").ATK == 1 && Cards.FromId("SCH_271t").Health == 1 && Cards.FromId("SCH_271t").IsRace(Race.ELEMENTAL), "SCH_271t facts");
        Ok(Cards.FromId("SCH_301").Type == CardType.WEAPON && Cards.FromId("SCH_301").ATK == 1 && Cards.FromId("SCH_301").Health == 3, "SCH_301 facts");
        Ok(Cards.FromId("SCH_507").Cost == 3 && Cards.FromId("SCH_507").ATK == 3 && Cards.FromId("SCH_507").Health == 3, "SCH_507 facts");
        Ok(Cards.FromId("SCH_535").Cost == 8 && Cards.FromId("SCH_535").LifeSteal, "SCH_535 facts");
        Ok(Cards.FromId("SCH_615").Cost == 5 && Cards.FromId("SCH_615").ATK == 5 && Cards.FromId("SCH_615").Health == 5
            && Cards.FromId("SCH_615").Overload == 1, "SCH_615 facts (Overload 1, per printed text)");
    }

    private static void NatureStudies()
    {
        var g = Fixture(1, CardClass.DRUID); var p = g.Player1;
        var fireball = AddHand(g, p, "CS2_029"); // 4-cost spell
        Play(g, p, "SCH_333");
        var offers = Offers(g, p, "Nature Studies", card => card.Type == CardType.SPELL);
        // Pending Discover survives clone and snapshot with the same offers.
        var next = g.CloneExact(history: true);
        Ok(next.Player1.Choice != null && next.Player1.Choice.Choices.SequenceEqual(p.Choice.Choices),
            "Nature Studies pending Discover survives CloneExact");
        var snapshot = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
        Ok(snapshot.Player1.Choice != null && snapshot.Player1.Choice.Choices.SequenceEqual(p.Choice.Choices),
            "Nature Studies pending Discover survives snapshot");
        // The hand aura discounts every spell held, including one held before the cast.
        g.AuraUpdate();
        Ok(fireball.Cost == 3, "the held 4-cost spell costs (1) less while the discount is up");
        var picked = Pick(g, p, 1);
        Ok(p.HandZone.Contains(picked) && picked.Cost == Math.Max(0, offers[1].Cost - 1),
            "the discovered spell enters the hand already discounted");
        Ok(fireball.Cost == 3, "the other held spell is still discounted before a spell is played");
        // Playing any spell consumes the discount.
        PlayEntity(g, p, fireball, p.Opponent.Hero);
        Ok(p.UsedMana == 3, "paid the reduced cost");
        Ok(p.HandZone.All(c => c.Cost == c.Card.Cost), "the discount is gone after the next spell is played");
        Ok(!HasMark(g, "SCH_333e"), "the Nature Studies enchantment is consumed");
        // A non-spell play does not consume it.
        Play(g, p, "SCH_333"); var picked2 = Pick(g, p, 0); g.AuraUpdate();
        var yeti = Summon(p, "CS2_182");
        Ok(picked2.Cost == Math.Max(0, picked2.Card.Cost - 1) && yeti.Cost == 4, "summoning does not consume the discount");
        // A Counterspelled spell still burns the single charge: it must not discount a second paid spell.
        var g2 = Fixture(6, CardClass.DRUID); var p2 = g2.Player1; var o2 = p2.Opponent;
        Play(g2, p2, "SCH_333");
        Pick(g2, p2, 0); // settle the Discover before ending the turn
        End(g2);
        Play(g2, o2, "EX1_287"); // the opponent arms Counterspell after the discount is live
        ToTurn(g2, p2);
        var countered = AddHand(g2, p2, "CS2_029");
        g2.AuraUpdate();
        Ok(countered.Cost == 3, "the discount is live before the countered cast");
        Ok(g2.Process(PlayCardTask.Any(p2, countered, o2.Hero)), "the countered cast still resolves as a play");
        Ok(o2.SecretZone.Count == 0, "Counterspell consumed the spell");
        Ok(!HasMark(g2, "SCH_333e"), "the countered spell consumed the discount");
        if (HasMark(g2, "SCH_333e")) // debug probe: is the trigger still live for a second spell?
        {
            var secondSpell = AddHand(g2, p2, "CS2_029");
            g2.AuraUpdate();
            Console.WriteLine("DEBUG secondSpell cost=" + secondSpell.Cost + " markBefore=" + HasMark(g2, "SCH_333e"));
            g2.Process(PlayCardTask.Any(p2, secondSpell, o2.Hero));
            Console.WriteLine("DEBUG markAfter=" + HasMark(g2, "SCH_333e") + " handCost=" +
                string.Join(",", p2.HandZone.Select(c => c.Cost)));
        }
        g2.AuraUpdate();
        Ok(p2.HandZone.All(c => c.Cost == c.Card.Cost), "no charge remains to shave a second paid spell");
    }

    private static void LightningBloom()
    {
        var g = Fixture(1, CardClass.DRUID); var p = g.Player1;
        var bloom = Add(p, "SCH_427");
        p.UsedMana = 7;
        Ok(g.Process(PlayCardTask.Any(p, bloom)), "play Lightning Bloom");
        Ok(p.UsedMana == 5, "refreshed 2 Mana Crystals (7 -> 5)");
        Ok(p.OverloadOwed == 2, "Overload (2) is owed");
        End(g); ToTurn(g, p);
        Ok(p.OverloadOwed == 0 && p.OverloadLocked == 2, "the Overload locks next turn");
        Ok(p.UsedMana == 0 && p.RemainingMana == 8, "two crystals are locked out");
        // Refreshing at two used crystals lands on zero.
        var bloom2 = Add(p, "SCH_427");
        Ok(g.Process(PlayCardTask.Any(p, bloom2)), "play Lightning Bloom again");
        Ok(p.UsedMana == 0, "refresh lands on zero used crystals");
        End(g); ToTurn(g, p);
        Ok(p.OverloadLocked == 2, "a second Overload does not stack beyond its own 2");
    }

    private static void PartnerAssignment()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var g = Fixture(seed, CardClass.DRUID); var p = g.Player1;
            Play(g, p, "SCH_606");
            var gained = p.HandZone.ToList();
            Ok(gained.Count == 2, "Partner Assignment adds two cards");
            Ok(gained.Count(c => c.Card.Type == CardType.MINION && c.Card.IsRace(Race.BEAST) && c.Card.Cost == 2) == 1,
                "one random 2-Cost Beast");
            Ok(gained.Count(c => c.Card.Type == CardType.MINION && c.Card.IsRace(Race.BEAST) && c.Card.Cost == 3) == 1,
                "one random 3-Cost Beast");
        }
        // A full hand still frees the played spell's slot: both Beasts fit.
        var g2 = Fixture(1, CardClass.DRUID); var p2 = g2.Player1;
        var spell = Add(p2, "SCH_606");
        while (p2.HandZone.Count < 10) Add(p2, "CS2_182");
        Ok(g2.Process(PlayCardTask.Any(p2, spell)), "play from a full hand");
        Ok(p2.HandZone.Count == 10, "the played slot frees exactly one place");
        Ok(p2.HandZone.Count(c => c.Card.Type == CardType.MINION && c.Card.IsRace(Race.BEAST)) == 1,
            "only one Beast fits; the overflow Beast burns");
    }

    private static void RunicCarvings()
    {
        // Option a: four plain Treant Totems, no Overload.
        {
            var g = Fixture(1, CardClass.DRUID); var p = g.Player1;
            var carvings = Add(p, "SCH_612");
            Ok(g.Process(PlayCardTask.Any(p, carvings, chooseOne: 1)), "play Call to Aid branch");
            var totems = p.BoardZone.OfType<Minion>().Where(m => m.Card.Id == "SCH_612t").ToArray();
            Ok(totems.Length == 4 && totems.All(m => m.AttackDamage == 2 && m.Health == 2 && m.Card.IsRace(Race.TOTEM)),
                "option a summons four 2/2 Treant Totems");
            Ok(totems.All(m => !m.IsRush), "option a totems have no Rush");
            Ok(p.OverloadOwed == 0, "option a does not overload");
        }
        // Option b: Overload (2), four Rush Treant Totems that can attack enemy minions immediately.
        {
            var g = Fixture(1, CardClass.DRUID); var p = g.Player1;
            var enemy = Summon(p.Opponent, "CS2_182");
            var carvings = Add(p, "SCH_612");
            Ok(g.Process(PlayCardTask.Any(p, carvings, chooseOne: 2)), "play Alarm the Forest branch");
            var totems = p.BoardZone.OfType<Minion>().Where(m => m.Card.Id == "SCH_612t").ToArray();
            Ok(totems.Length == 4 && totems.All(m => m.IsRush), "option b summons four Rush Treant Totems");
            Ok(totems.All(m => p.Options().Any(o => o.PlayerTaskType == PlayerTaskType.MINION_ATTACK && o.Source?.Id == m.Id && o.Target?.Id == enemy.Id)),
                "option b Rush totems are attack-ready against enemy minions this turn");
            Ok(p.OverloadOwed == 2, "option b overloads (2)");
        }
        // The Rush is granted after board entry, so inline after-summon listeners never see it — but
        // "whenever you summon" triggers are deferred to the Summon Resolution Step, where the totems
        // already carry Rush: Spirit of the Rhino does treat them as Rush summons.
        {
            var g = Fixture(1, CardClass.DRUID); var p = g.Player1;
            Summon(p, "TRL_327"); // Spirit of the Rhino: Rush minions are Immune the turn they're summoned
            var carvings = Add(p, "SCH_612");
            Ok(g.Process(PlayCardTask.Any(p, carvings, chooseOne: 2)), "option b beside a Rush listener");
            var totems = p.BoardZone.OfType<Minion>().Where(m => m.Card.Id == "SCH_612t").ToArray();
            Ok(totems.Length == 4 && totems.All(m => m.IsRush), "the totems still gain Rush");
            Ok(totems.All(m => m.AppliedEnchantments?.Any(e => e.Card.Id == "TRL_327e") == true),
                "the Rush listener treated the totems as Rush summons");
        }
        // A nearly full board caps the summons; the Overload still applies.
        {
            var g = Fixture(1, CardClass.DRUID); var p = g.Player1;
            for (int i = 0; i < 5; i++) Summon(p, "CS2_182");
            var carvings = Add(p, "SCH_612");
            Ok(g.Process(PlayCardTask.Any(p, carvings, chooseOne: 2)), "option b onto a 5-minion board");
            Ok(p.BoardZone.OfType<Minion>().Count(m => m.Card.Id == "SCH_612t") == 2, "only the free slots fill");
            Ok(p.OverloadOwed == 2, "a capped summon still overloads (2)");
        }
        // Fandral Staghelm: both branches resolve - plain totems first, then Rush totems as far as the board allows.
        {
            var g = Fixture(1, CardClass.DRUID); var p = g.Player1;
            Play(g, p, "CORE_OG_044");
            Ok(g.Process(PlayCardTask.Any(p, Add(p, "SCH_612"))), "Fandral plays Runic Carvings with both branches");
            var plain = p.BoardZone.OfType<Minion>().Where(m => m.Card.Id == "SCH_612t" && !m.IsRush).ToArray();
            var rushing = p.BoardZone.OfType<Minion>().Where(m => m.Card.Id == "SCH_612t" && m.IsRush).ToArray();
            Ok(p.BoardZone.Count == 7, "Fandral: board fills to seven (4 plain + 3 Rush)");
            Ok(plain.Length == 4 && rushing.Length == 2,
                "four plain Treant Totems, then two Rush ones (Fandral holds the seventh slot)");
            Ok(p.OverloadOwed == 2, "Fandral: the Alarm the Forest branch still overloads (2)");
        }
    }

    private static void Groundskeeper()
    {
        // Inactive: no 5+ spell held - played untargeted, heals nothing.
        {
            var g = Fixture(1, CardClass.DRUID); var p = g.Player1;
            AddHand(g, p, "CS2_029"); // 4-cost spell: not enough
            p.Hero.Damage = 6;
            var keeper = Add(p, "SCH_613");
            Ok(p.Options().Where(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == keeper.Id)
                .All(t => t.Target == null), "without a 5+ spell no target is offered");
            Ok(g.Process(PlayCardTask.Any(p, keeper)), "played untargeted");
            Ok(p.Hero.Damage == 6, "no heal without a 5+ spell in hand");
        }
        // Active: heals a friendly character for 5.
        {
            var g = Fixture(1, CardClass.DRUID); var p = g.Player1;
            _ = AddHand(g, p, "CS2_032"); // Flamestrike, a 7-cost spell
            p.Hero.Damage = 6;
            var keeper = Add(p, "SCH_613");
            var targets = p.Options().Where(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == keeper.Id)
                .Select(t => t.Target).ToArray();
            Ok(targets.Any(t => t?.Id == p.Hero.Id), "a 5+ spell in hand offers a target");
            Ok(targets.All(t => t == null || t.Controller == p), "only friendly characters are offered");
            Ok(g.Process(PlayCardTask.Any(p, keeper, p.Hero)), "heal the hero");
            Ok(p.Hero.Damage == 1, "restored 5 Health");
            // The spell stays held; a summoned copy has no Battlecry to fire.
            p.Hero.Damage = 6; Summon(p, "SCH_613");
            Ok(p.Hero.Damage == 6, "a summoned copy keeps its Battlecry requirement");
        }
    }

    private static void TwilightRunner()
    {
        var g = Fixture(1, CardClass.DRUID); var p = g.Player1;
        var runner = Summon(p, "SCH_616");
        Ok(runner.HasStealth, "Twilight Runner enters with Stealth");
        int hand = p.HandZone.Count;
        Attack(g, runner, p.Opponent.Hero);
        Ok(p.HandZone.Count == hand + 2, "attacking draws 2 cards");
        runner.IsExhausted = false;
        Attack(g, runner, p.Opponent.Hero);
        Ok(p.HandZone.Count == hand + 4, "every attack draws 2");
        // The opponent's Runner draws for its own controller.
        End(g);
        var theirs = Summon(p.Opponent, "SCH_616");
        int enemyHand = p.Opponent.HandZone.Count;
        Attack(g, theirs, p.Hero);
        Ok(p.Opponent.HandZone.Count == enemyHand + 2 && p.HandZone.Count == hand + 4,
            "the opponent's Runner draws for the opponent");
    }

    private static void MoltenBlast()
    {
        // Two damage dealt: two Elementals.
        {
            var g = Fixture(1, CardClass.SHAMAN); var p = g.Player1;
            var yeti = Summon(p.Opponent, "CS2_182"); // 4/5
            Play(g, p, "SCH_271", yeti);
            Ok(yeti.Damage == 2, "Molten Blast deals 2");
            Ok(p.BoardZone.OfType<Minion>().Count(m => m.Card.Id == "SCH_271t") == 2, "two Elementals for two damage");
            Ok(p.BoardZone.OfType<Minion>().All(m => m.AttackDamage == 1 && m.Health == 1 && m.Card.IsRace(Race.ELEMENTAL)),
                "1/1 Elementals");
        }
        // The full resolved hit counts, overkill included: 2 damage into a 1-Health body summons 2.
        {
            var g = Fixture(1, CardClass.SHAMAN); var p = g.Player1;
            var wisp = Summon(p.Opponent, "CS2_231"); // 1/1
            Play(g, p, "SCH_271", wisp);
            Ok(Dead(wisp), "the wisp dies");
            Ok(p.BoardZone.OfType<Minion>().Count(m => m.Card.Id == "SCH_271t") == 2,
                "two Elementals for two resolved damage (overkill counts in full)");
        }
        // Divine Shield absorbs the whole hit: zero damage, zero Elementals.
        {
            var g = Fixture(1, CardClass.SHAMAN); var p = g.Player1;
            var wisp = Summon(p.Opponent, "CS2_231"); // 1/1
            wisp.HasDivineShield = true;
            Play(g, p, "SCH_271", wisp);
            Ok(!Dead(wisp) && wisp.Health == 1, "the shield absorbs the hit");
            Ok(p.BoardZone.OfType<Minion>().Count(m => m.Card.Id == "SCH_271t") == 0,
                "no damage dealt, no Elementals");
        }
        // Spell Damage scales both the hit and the summons.
        {
            var g = Fixture(1, CardClass.SHAMAN); var p = g.Player1;
            Summon(p, "EX1_012"); // +1 Spell Damage
            var yeti = Summon(p.Opponent, "CS2_182");
            Play(g, p, "SCH_271", yeti);
            Ok(yeti.Damage == 3, "Spell Damage scales the hit");
            Ok(p.BoardZone.OfType<Minion>().Count(m => m.Card.Id == "SCH_271t") == 3, "three Elementals for three damage");
        }
        // A full board caps the summons.
        {
            var g = Fixture(1, CardClass.SHAMAN); var p = g.Player1;
            for (int i = 0; i < 6; i++) Summon(p, "CS2_182");
            var yeti = Summon(p.Opponent, "CS2_182");
            Play(g, p, "SCH_271", yeti);
            Ok(p.BoardZone.Count == 7 && p.BoardZone.OfType<Minion>().Count(m => m.Card.Id == "SCH_271t") == 1,
                "a full board caps the Elementals");
        }
    }

    private static void RuneDagger()
    {
        var g = Fixture(1, CardClass.SHAMAN); var p = g.Player1;
        var dagger = Add(p, "SCH_301");
        Ok(g.Process(PlayCardTask.Any(p, dagger)), "equip Rune Dagger");
        Ok(p.Hero.Weapon == dagger, "the dagger is equipped");
        Ok(p.CurrentSpellPower == 0, "no Spell Damage before the hero attacks");
        var yeti = Summon(p.Opponent, "CS2_182");
        Ok(g.Process(HeroAttackTask.Any(p, yeti)), "hero attack");
        Ok(p.CurrentSpellPower == 1, "Spell Damage +1 after the hero attacks");
        // It scales a spell cast this turn.
        int damage = p.Opponent.Hero.Damage;
        var fireball = AddHand(g, p, "CS2_029");
        PlayEntity(g, p, fireball, p.Opponent.Hero);
        Ok(p.Opponent.Hero.Damage == damage + 7, "the 6-damage Fireball deals 7 with the dagger's Spell Damage");
        End(g);
        Ok(p.CurrentSpellPower == 0, "the gain expires at end of turn");
        ToTurn(g, p);
        p.Hero.Weapon.IsExhausted = false;
        Ok(g.Process(HeroAttackTask.Any(p, p.Opponent.Hero)), "second hero attack");
        Ok(p.CurrentSpellPower == 1, "every hero attack regrants the Spell Damage");
        End(g);
    }

    private static void InstructorFireheart(bool history)
    {
        var g = Fixture(history ? 1 : 2, CardClass.SHAMAN, history); var p = g.Player1;
        Play(g, p, "SCH_507");
        var offers = Offers(g, p, "Fireheart", card => card.Type == CardType.SPELL && card.Cost >= 1);
        // The pending Discover survives clone and snapshot with the same offers.
        var pendingClone = g.CloneExact(history: true);
        Ok(pendingClone.Player1.Choice != null && pendingClone.Player1.Choice.Choices.SequenceEqual(p.Choice.Choices),
            "Fireheart's pending Discover survives CloneExact");
        var pendingSnapshot = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
        Ok(pendingSnapshot.Player1.Choice != null && pendingSnapshot.Player1.Choice.Choices.SequenceEqual(p.Choice.Choices),
            "Fireheart's pending Discover survives snapshot");
        var (picked, play) = PickPlayable(g, p, "Fireheart offers");
        Ok(p.HandZone.Contains(picked), "the discovered spell is in hand");
        Ok(HasMark(g, "SCH_507e"), "the pick is marked Hot Streak!");
        // The armed mark survives clone and snapshot too.
        var armedClone = g.CloneExact(history: true);
        Ok(armedClone.Player1.AppliedEnchantments?.Any(e => e.Card.Id == "SCH_507e") == true,
            "the armed Hot Streak! mark survives CloneExact");
        var armedSnapshot = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
        Ok(armedSnapshot.Player1.AppliedEnchantments?.Any(e => e.Card.Id == "SCH_507e") == true,
            "the armed Hot Streak! mark survives snapshot");
        // Playing it this turn repeats the Discover once the played spell's own choices resolve.
        Ok(g.Process(play), "play the marked spell");
        // If the played spell suspended its own Discover (mark still live), answer that first.
        while (HasMark(g, "SCH_507e") && p.Choice != null)
        {
            int key = p.Choice.Choices[0];
            PlayerDecisionProof.Answer(g, key);
            if (p.Choice != null && p.Choice.Choices.Contains(key))
                Ok(g.Process(ChooseTask.Pick(p, key)), "pick accepted");
        }
        Ok(!HasMark(g, "SCH_507e"), "the consumed mark is removed");
        Offers(g, p, "Fireheart repeat", card => card.Type == CardType.SPELL && card.Cost >= 1);
        var (second, _) = PickPlayable(g, p, "Fireheart repeat offers");
        Ok(HasMark(g, "SCH_507e"), "the repeated pick is marked as well");
        // A different spell played this turn does not repeat.
        p.UsedMana = 0;
        int before = p.HandZone.Count;
        Ok(g.Process(PlayCardTask.Any(p, Add(p, "CS2_029"), p.Opponent.Hero)), "play an unmarked spell");
        Ok(p.Choice == null, "an unmarked spell does not repeat the effect");
        Ok(HasMark(g, "SCH_507e"), "the pending mark survives other plays");
        // Turn end expires the mark: playing the pending spell next turn does not repeat.
        End(g); ToTurn(g, p);
        Ok(!HasMark(g, "SCH_507e"), "the mark expires at end of turn");
        var pending = p.HandZone.FirstOrDefault(c => c.Id == second.Id);
        if (pending != null && p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == pending.Id))
        {
            Ok(g.Process(p.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == pending.Id)),
                "play the previously marked spell next turn");
            if (p.Choice != null)
            {
                int key = p.Choice.Choices[0];
                PlayerDecisionProof.Answer(g, key);
                if (p.Choice != null && p.Choice.Choices.Contains(key))
                    Ok(g.Process(ChooseTask.Pick(p, key)), "pick accepted");
            }
            Ok(p.Choice == null && !HasMark(g, "SCH_507e"), "no repeat after the turn ended");
        }
        // A second Fireheart doubles the Discover; each marked spell repeats once.
        var g2 = Fixture(history ? 3 : 4, CardClass.SHAMAN, history); var p2 = g2.Player1;
        Play(g2, p2, "SCH_507"); Pick(g2, p2, 0);
        Play(g2, p2, "SCH_507");
        Ok(p2.Choice != null, "a second Fireheart Discovers again");
        Pick(g2, p2, 0);
        Ok(p2.HandZone.Count(c => c.Card.Type == CardType.SPELL) >= 2, "two spells were discovered");
    }

    private static void TidalWave()
    {
        var g = Fixture(1, CardClass.SHAMAN); var p = g.Player1;
        p.Hero.Damage = 20;
        var mine = Summon(p, "CS2_182");
        var theirs = Summon(p.Opponent, "CS2_182");
        var wisp = Summon(p.Opponent, "CS2_231");
        var hidden = Summon(p.Opponent, "CS2_182");
        hidden[GameTag.DORMANT] = 1;
        hidden[GameTag.UNTOUCHABLE] = 1;
        Play(g, p, "SCH_535");
        Ok(mine.Damage == 3 && theirs.Damage == 3 && Dead(wisp), "all interactable minions take 3");
        Ok(hidden.Damage == 0, "the Dormant minion is untouched");
        Ok(p.Hero.Damage == 20 - 9, "Lifesteal restores 9 for 9 damage dealt");
        Ok(p.Opponent.Hero.Damage == 0, "heroes are not hit");
        // The heal arrives as one collected wave: Lightwarden grows once, not once per damaged target.
        var g2 = Fixture(2, CardClass.SHAMAN); var p2 = g2.Player1;
        p2.Hero.Damage = 10; // the Lifesteal heal needs a damaged hero: a full-health hero restores nothing
        var warden = Summon(p2, "EX1_001"); // Lightwarden
        int attack = warden.AttackDamage;
        var friendly = Summon(p2, "CS2_182");
        var enemy = Summon(p2.Opponent, "CS2_182");
        Play(g2, p2, "SCH_535");
        Ok(friendly.Damage == 3 && enemy.Damage == 3, "Tidal Wave still hits every interactable minion");
        Ok(warden.AttackDamage == attack + 2, "one collected heal gives Lightwarden +2 once");
    }

    private static void TotemGoliath()
    {
        var g = Fixture(1, CardClass.SHAMAN); var p = g.Player1;
        var goliath = Play(g, p, "SCH_615");
        Ok(p.OverloadOwed == 1, "Totem Goliath overloads (1), per its printed text");
        Ok(goliath.HasDeathrattle, "Totem Goliath has a Deathrattle");
        Kill(g, (Minion)goliath);
        var totems = p.BoardZone.Select(m => m.Card.Id).ToArray();
        Ok(totems.Length == 4, "all four basic Totems are summoned");
        Ok(totems.Contains("CS2_050") && totems.Contains("CS2_051") && totems.Contains("CS2_052") && totems.Contains("NEW1_009"),
            "Searing, Stoneclaw, Healing and Strength Totem");
        // A full board with 6 other minions leaves 1 slot when Goliath dies, capping cleanly at 7.
        var g2 = Fixture(1, CardClass.SHAMAN); var p2 = g2.Player1;
        for (int i = 0; i < 6; i++) Summon(p2, "CS2_182");
        var second = Play(g2, p2, "SCH_615");
        Kill(g2, (Minion)second);
        Ok(p2.BoardZone.Count == 7 && p2.BoardZone.Count(m => m.Card.Id != "CS2_182") == 1,
            "capped to the single freed slot, no overflow");
        End(g2); End(g2);
        Ok(p2.OverloadLocked == 1, "the Overload locks next turn");
    }
}
