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
/// Non-Spellburst Scholomance Academy Hunter and Warrior cards (Wolpertinger, Teacher's Pet, Carrion Studies,
/// Bloated Python, Professor Slate, Overwhelm, Shan'do Wildclaw, Guardian Animals, Adorable Infestation,
/// Athletic Studies, Playmaker, Troublemaker, In Formation!, Rattlegore) proven clean-room from card text.
/// </summary>
internal static class ScholomanceHunterWarriorProof
{
    private static void Ok(bool condition, string message) => Core2026Proof.Check(condition, message);

    [GroupProof("scholomance-hunter-warrior")]
    internal static void Run()
    {
        FactsSanity();
        Wolpertinger();
        TeachersPet();
        CarrionStudies();
        BloatedPython();
        ProfessorSlate();
        Overwhelm();
        ShandoWildclaw();
        GuardianAnimals();
        AdorableInfestation();
        AthleticStudies();
        Playmaker();
        Troublemaker();
        InFormation();
        Rattlegore();
        Console.WriteLine("PASS scholomance-hunter-warrior: 14 cards (133/244/300/340/539/604/607/610/617/237/317/337/525/621 + tokens)");
    }

    // ---- fixtures ----

    private static Game Fixture(int seed, CardClass heroClass, bool history = true)
    {
        var game = new Game(new GameConfig
        {
            RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = heroClass, Player2HeroClass = CardClass.MAGE, History = history, Logging = false,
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

    private static bool HasMark(Game g, string id) =>
        g.Player1.AppliedEnchantments?.Any(e => e.Card.Id == id) == true;

    private static void ToTurn(Game g, Controller p) { while (g.CurrentPlayer != p) End(g); }

    private static bool Dead(Minion m) => m.Zone?.Type == Zone.GRAVEYARD;

    private static Minion[] Board(Controller p, string id) =>
        p.BoardZone.OfType<Minion>().Where(m => m.Card.Id == id).ToArray();

    // ---- facts ----

    private static void FactsSanity()
    {
        Ok(Cards.FromId("SCH_133").Cost == 1 && Cards.FromId("SCH_133").ATK == 1 && Cards.FromId("SCH_133").Health == 1
            && Cards.FromId("SCH_133").IsRace(Race.BEAST), "SCH_133 facts");
        Ok(Cards.FromId("SCH_244").Cost == 5 && Cards.FromId("SCH_244").ATK == 4 && Cards.FromId("SCH_244").Health == 5
            && Cards.FromId("SCH_244").Taunt && Cards.FromId("SCH_244").IsRace(Race.BEAST), "SCH_244 facts");
        Ok(Cards.FromId("SCH_300").Cost == 1 && Cards.FromId("SCH_300").Type == CardType.SPELL, "SCH_300 facts");
        Ok(Cards.FromId("SCH_340").Cost == 3 && Cards.FromId("SCH_340").ATK == 1 && Cards.FromId("SCH_340").Health == 2, "SCH_340 facts");
        Ok(Cards.FromId("SCH_340t").ATK == 4 && Cards.FromId("SCH_340t").Health == 4, "SCH_340t facts");
        Ok(Cards.FromId("SCH_539").Cost == 3 && Cards.FromId("SCH_539").ATK == 3 && Cards.FromId("SCH_539").Health == 4, "SCH_539 facts");
        Ok(Cards.FromId("SCH_604").Cost == 1 && Cards.FromId("SCH_604").Type == CardType.SPELL, "SCH_604 facts");
        Ok(Cards.FromId("SCH_607").Cost == 3 && Cards.FromId("SCH_607").ATK == 3 && Cards.FromId("SCH_607").Health == 3
            && Cards.FromId("SCH_607").ChooseOne, "SCH_607 facts");
        Ok(Cards.FromId("SCH_610").Cost == 7 && Cards.FromId("SCH_610").Type == CardType.SPELL, "SCH_610 facts");
        Ok(Cards.FromId("SCH_617").Cost == 1 && Cards.FromId("SCH_617").Type == CardType.SPELL, "SCH_617 facts");
        Ok(Cards.FromId("SCH_617t").ATK == 1 && Cards.FromId("SCH_617t").Health == 1 && Cards.FromId("SCH_617t").IsRace(Race.BEAST), "SCH_617t facts");
        Ok(Cards.FromId("SCH_237").Cost == 1 && Cards.FromId("SCH_237").Type == CardType.SPELL, "SCH_237 facts");
        Ok(Cards.FromId("SCH_317").Cost == 3 && Cards.FromId("SCH_317").ATK == 4 && Cards.FromId("SCH_317").Health == 3, "SCH_317 facts");
        Ok(Cards.FromId("SCH_337").Cost == 8 && Cards.FromId("SCH_337").ATK == 6 && Cards.FromId("SCH_337").Health == 8, "SCH_337 facts");
        Ok(Cards.FromId("SCH_337t").ATK == 3 && Cards.FromId("SCH_337t").Health == 3, "SCH_337t facts");
        Ok(Cards.FromId("SCH_525").Cost == 2 && Cards.FromId("SCH_525").Type == CardType.SPELL, "SCH_525 facts");
        Ok(Cards.FromId("SCH_621").Cost == 9 && Cards.FromId("SCH_621").ATK == 9 && Cards.FromId("SCH_621").Health == 9
            && Cards.FromId("SCH_621").IsRace(Race.UNDEAD), "SCH_621 facts");
    }

    // ---- cards ----

    private static void Wolpertinger()
    {
        var g = Fixture(1, CardClass.HUNTER); var p = g.Player1;
        Play(g, p, "SCH_133");
        var wolverines = Board(p, "SCH_133");
        Ok(wolverines.Length == 2, "the Battlecry summons a copy");
        Ok(wolverines.All(m => m.AttackDamage == 1 && m.Health == 1 && m.Card.IsRace(Race.BEAST)), "two 1/1 Beasts");
        // A nearly full board only fits the played body.
        var g2 = Fixture(1, CardClass.HUNTER); var p2 = g2.Player1;
        for (int i = 0; i < 6; i++) Summon(p2, "CS2_182");
        Play(g2, p2, "SCH_133");
        Ok(p2.BoardZone.Count == 7 && Board(p2, "SCH_133").Length == 1, "no copy when the board is full");
    }

    private static void TeachersPet()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var g = Fixture(seed, CardClass.HUNTER); var p = g.Player1;
            var pet = Summon(p, "SCH_244");
            Ok(pet.Card.Taunt && pet.HasDeathrattle, "Teacher's Pet enters with Taunt and a Deathrattle");
            Kill(g, pet);
            var summoned = p.BoardZone.OfType<Minion>().LastOrDefault();
            Ok(summoned != null && summoned.Card.IsRace(Race.BEAST) && summoned.Card.Cost == 3,
                "the Deathrattle summons a random 3-Cost Beast (seed " + seed + ")");
        }
        // The freed slot itself hosts the Beast even on a full board.
        var g2 = Fixture(1, CardClass.HUNTER); var p2 = g2.Player1;
        for (int i = 0; i < 6; i++) Summon(p2, "CS2_182");
        Kill(g2, (Minion)Summon(p2, "SCH_244"));
        Ok(p2.BoardZone.Count == 7, "the Beast refills the freed slot");
        var beast = p2.BoardZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(Race.BEAST));
        Ok(beast != null && beast.Card.Cost == 3, "the Beast fills the slot the Pet freed");
    }

    private static void CarrionStudies()
    {
        var g = Fixture(1, CardClass.HUNTER); var p = g.Player1;
        var yeti = AddHand(g, p, "CS2_182");
        Play(g, p, "SCH_300");
        var offers = Offers(g, p, "Carrion Studies", card => card.Type == CardType.MINION && card.Deathrattle);
        // Pending Discover survives clone and snapshot with the same offers.
        var next = g.CloneExact(history: true);
        Ok(next.Player1.Choice != null && next.Player1.Choice.Choices.SequenceEqual(p.Choice.Choices),
            "Carrion Studies pending Discover survives CloneExact");
        var snapshot = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
        Ok(snapshot.Player1.Choice != null && snapshot.Player1.Choice.Choices.SequenceEqual(p.Choice.Choices),
            "Carrion Studies pending Discover survives snapshot");
        // The hand aura discounts every Deathrattle minion held.
        g.AuraUpdate();
        Ok(yeti.Cost == 4, "plain minions keep their cost");
        var picked = Pick(g, p, 1);
        Ok(p.HandZone.Contains(picked) && picked.Cost == Math.Max(0, offers[1].Cost - 1),
            "the discovered Deathrattle minion enters the hand already discounted");
        Ok(HasMark(g, "SCH_300e"), "the Carrion Studies enchantment is live");
        // Only a Deathrattle minion consumes it.
        p.UsedMana = 0;
        Ok(g.Process(PlayCardTask.Any(p, yeti)), "play a plain minion");
        Ok(HasMark(g, "SCH_300e"), "a non-Deathrattle play does not consume the discount");
        var drMinion = p.HandZone.First(c => c is Minion && c.Card.Deathrattle);
        if (drMinion != null)
        {
            p.UsedMana = 0;
            Ok(g.Process(PlayCardTask.Any(p, drMinion)), "play the discounted Deathrattle minion");
            Ok(p.HandZone.All(c => c.Cost == c.Card.Cost), "the discount is gone after a Deathrattle minion is played");
            Ok(!HasMark(g, "SCH_300e"), "the enchantment is consumed");
        }
    }

    private static void BloatedPython()
    {
        var g = Fixture(1, CardClass.HUNTER); var p = g.Player1;
        var python = Summon(p, "SCH_340");
        Ok(python.HasDeathrattle, "Bloated Python has a Deathrattle");
        Kill(g, python);
        var handler = Board(p, "SCH_340t").FirstOrDefault();
        Ok(handler != null && handler.AttackDamage == 4 && handler.Health == 4, "a 4/4 Hapless Handler is summoned");
    }

    private static void ProfessorSlate()
    {
        // A 1-damage spell kills through Poisonous.
        {
            var g = Fixture(1, CardClass.HUNTER); var p = g.Player1;
            var slate = Summon(p, "SCH_539");
            var yeti = Summon(p.Opponent, "CS2_182");
            Play(g, p, "CS1_130", yeti); // Holy Smite, 2 damage
            Ok(Dead(yeti), "the 1-damage spell is Poisonous and kills");
            // Damage spells to heroes are not Poisonous.
            int heroDamage = p.Opponent.Hero.Damage;
            Play(g, p, "CS2_029", p.Opponent.Hero);
            Ok(p.Opponent.Hero.Damage == heroDamage + 6, "heroes take the damage but are not destroyed by Poisonous");
        }
        // No Slate on board: no Poisonous.
        {
            var g = Fixture(2, CardClass.HUNTER); var p = g.Player1;
            var yeti = Summon(p.Opponent, "CS2_182");
            Play(g, p, "CS1_130", yeti);
            Ok(!Dead(yeti) && yeti.Damage == 2, "without Professor Slate the 2-damage spell just damages");
        }
        // The opponent's Slate does not poison my spells; Silence turns my own off.
        {
            var g = Fixture(3, CardClass.HUNTER); var p = g.Player1;
            Summon(p.Opponent, "SCH_539");
            var yeti = Summon(p.Opponent, "CS2_182");
            Play(g, p, "CS1_130", yeti);
            Ok(!Dead(yeti) && yeti.Damage == 2, "the opponent's Professor Slate does not poison my spells");
            var mine = Summon(p, "SCH_539");
            var second = Summon(p.Opponent, "CS2_182");
            Play(g, p, "CS1_130", second);
            Ok(Dead(second), "my own Slate poisons again");
            mine.Silence();
            var third = Summon(p.Opponent, "CS2_182");
            Play(g, p, "CS1_130", third);
            Ok(!Dead(third) && third.Damage == 2, "a silenced Professor Slate stops poisoning");
        }
    }

    private static void Overwhelm()
    {
        // Two damage with no Beasts; +1 per Beast.
        {
            var g = Fixture(1, CardClass.HUNTER); var p = g.Player1;
            var yeti = Summon(p.Opponent, "CS2_182");
            Play(g, p, "SCH_604", yeti);
            Ok(yeti.Damage == 2, "Overwhelm deals 2 with no Beasts");
            Summon(p, "SCH_133"); Summon(p, "SCH_133");
            Play(g, p, "SCH_604", yeti);
            Ok(yeti.Damage == 6, "two Beasts push it to 4 more");
        }
        // Dormant Beasts do not count.
        {
            var g = Fixture(2, CardClass.HUNTER); var p = g.Player1;
            var sleeping = Summon(p, "SCH_133");
            sleeping[GameTag.DORMANT] = 1;
            var yeti = Summon(p.Opponent, "CS2_182");
            Play(g, p, "SCH_604", yeti);
            Ok(yeti.Damage == 2, "a Dormant Beast is not counted");
        }
        // Enough Beasts kill outright.
        {
            var g = Fixture(3, CardClass.HUNTER); var p = g.Player1;
            for (int i = 0; i < 3; i++) Summon(p, "SCH_133");
            var wisp = Summon(p.Opponent, "CS2_231");
            Play(g, p, "SCH_604", wisp);
            Ok(Dead(wisp), "5 damage destroys the 1/1");
        }
    }

    private static void ShandoWildclaw()
    {
        // Branch one: transform into a copy of a friendly Beast.
        {
            var g = Fixture(1, CardClass.HUNTER); var p = g.Player1;
            var beast = Summon(p, "SCH_133");
            var wildclaw = Add(p, "SCH_607");
            Ok(g.Process(PlayCardTask.Any(p, wildclaw, beast, chooseOne: 1)), "play the transform branch");
            var transformed = p.BoardZone.OfType<Minion>().LastOrDefault();
            Ok(transformed != null && transformed.Card.IsSameCardAs(beast.Card),
                "Shan'do Wildclaw became a copy of the Beast");
            Ok(transformed.AttackDamage == beast.AttackDamage && transformed.Health == beast.Health,
                "the copy matches the Beast's stats");
        }
        // Branch two: Beasts in the deck get +1/+1.
        {
            var g = Fixture(2, CardClass.HUNTER); var p = g.Player1;
            var deckBeast = (Minion)Entity.FromCard(p, Cards.FromId("SCH_133"));
            p.DeckZone.Add(deckBeast);
            var wildclaw = Add(p, "SCH_607");
            Ok(g.Process(PlayCardTask.Any(p, wildclaw, chooseOne: 2)), "play the deck buff branch");
            Ok(deckBeast.AttackDamage == 2 && deckBeast.Health == 2, "the deck Beast is Riled Up +1/+1");
            Ok(p.DeckZone.OfType<Minion>().Where(m => m.Card.IsSameCardAs(Cards.FromId("SCH_133")))
                .All(m => m.AttackDamage == 2 && m.Health == 2), "only Beasts are buffed");
            var yeti = (Minion)p.DeckZone.First(m => m.Card.Id == "CS2_182");
            Ok(yeti.AttackDamage == 4 && yeti.Health == 5, "non-Beasts are untouched");
        }
        // Non-Beast targets are refused by the transform branch.
        {
            var g = Fixture(3, CardClass.HUNTER); var p = g.Player1;
            var yeti = Summon(p, "CS2_182");
            var wildclaw = Add(p, "SCH_607");
            var options = p.Options().Where(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == wildclaw.Id)
                .Where(t => t.ChooseOne == 1).Select(t => t.Target).ToArray();
            Ok(options.All(t => t == null || t.Controller != p || (t is Minion m && !m.Card.IsRace(Race.BEAST))),
                "the transform branch never offers a non-Beast friendly target");
            Ok(!g.Process(PlayCardTask.Any(p, wildclaw, yeti, chooseOne: 1)),
                "the transform branch refuses a non-Beast friendly target");
        }
    }

    private static void GuardianAnimals()
    {
        var g = Fixture(1, CardClass.HUNTER); var p = g.Player1;
        for (int i = 0; i < 3; i++) p.DeckZone.Add(Entity.FromCard(p, Cards.FromId("SCH_133")));
        var pet = Entity.FromCard(p, Cards.FromId("SCH_244"));
        p.DeckZone.Add(pet);
        Ok(g.Process(PlayCardTask.Any(p, Add(p, "SCH_610"))), "play Guardian Animals");
        var recruited = p.BoardZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.BEAST)).ToArray();
        Ok(recruited.Length == 2, "two Beasts are recruited");
        Ok(recruited.All(m => m.IsRush), "both Beasts gain Rush");
        Ok(recruited.All(m => m.Card.Cost <= 5), "only Beasts that cost (5) or less");
        Ok(!p.DeckZone.Contains(recruited[0]) && !p.DeckZone.Contains(recruited[1]), "the recruits left the deck");
        Ok(p.DeckZone.OfType<Minion>().Count(m => m.Card.IsRace(Race.BEAST)) == 2, "one Beast stays behind");
        // A deferred "whenever you summon" draw reaction cannot interrupt the spell: the Buzzard's SUMMON
        // trigger fires in the Summon Resolution Step, after both recruits are chosen, so both Beasts are
        // recruited and the draw lands on the emptied deck.
        {
            var g4 = Fixture(5, CardClass.HUNTER); var p4 = g4.Player1;
            Summon(p4, "CS2_237"); // Starving Buzzard: whenever you summon a Beast, draw a card
            foreach (var filler in p4.DeckZone.ToArray()) p4.DeckZone.Remove(filler);
            p4.DeckZone.Add(Entity.FromCard(p4, Cards.FromId("SCH_133")));
            p4.DeckZone.Add(Entity.FromCard(p4, Cards.FromId("SCH_133")));
            Ok(g4.Process(PlayCardTask.Any(p4, Add(p4, "SCH_610"))),
                "play Guardian Animals while a Buzzard draw reaction is live");
            Ok(Board(p4, "SCH_133").Length == 2, "both Beasts are recruited before the deferred draw");
            Ok(p4.HandZone.Count(c => c.Card.Id == "SCH_133") == 0,
                "the Buzzard's draw fires after the spell, when no Beast is left");
            Ok(p4.DeckZone.OfType<Minion>().Count(m => m.Card.Id == "SCH_133") == 0, "no Beast is left in the deck");
            Ok(Board(p4, "SCH_133").All(m => m.IsRush), "the recruits still gain Rush");
        }
        // Non-Beasts are never recruited; a deck with a single recruit still works.
        var g2 = Fixture(2, CardClass.HUNTER); var p2 = g2.Player1;
        p2.DeckZone.Add(Entity.FromCard(p2, Cards.FromId("SCH_133")));
        Ok(g2.Process(PlayCardTask.Any(p2, Add(p2, "SCH_610"))), "play with one Beast in the deck");
        Ok(Board(p2, "SCH_133").Length == 1, "the single Beast is recruited with Rush");
        Ok(Board(p2, "SCH_133").Single().IsRush, "the lone recruit has Rush");
        // The spell needs board space before it is played.
        var g3 = Fixture(3, CardClass.HUNTER); var p3 = g3.Player1;
        for (int i = 0; i < 7; i++) Summon(p3, "CS2_182");
        var spell = Add(p3, "SCH_610");
        Ok(!p3.Options().Any(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == spell.Id),
            "no play option on a full board");
    }

    private static void AdorableInfestation()
    {
        var g = Fixture(1, CardClass.HUNTER); var p = g.Player1;
        var yeti = Summon(p, "CS2_182");
        Play(g, p, "SCH_617", yeti);
        Ok(yeti.AttackDamage == 5 && yeti.Health == 6, "the target gains +1/+1");
        var cub = Board(p, "SCH_617t").FirstOrDefault();
        Ok(cub != null && cub.AttackDamage == 1 && cub.Health == 1, "a 1/1 Cub is summoned");
        Ok(p.HandZone.Any(c => c.Card.Id == "SCH_617t"), "a Cub is added to the hand");
        Ok(cub.Card.IsRace(Race.BEAST), "the Cub is a Beast");
        // The spell requires a minion target.
        var g2 = Fixture(2, CardClass.HUNTER); var p2 = g2.Player1;
        var spell = Add(p2, "SCH_617");
        Ok(p2.Options().Where(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == spell.Id)
            .All(t => t.Target is Minion || t.Target == null), "only minion targets are offered");
        // A full board skips the summon but the Cub is still added to the hand.
        var g3 = Fixture(3, CardClass.HUNTER); var p3 = g3.Player1;
        for (int i = 0; i < 7; i++) Summon(p3, "CS2_182");
        var fullTarget = p3.BoardZone[0];
        var spell3 = Add(p3, "SCH_617");
        Ok(g3.Process(PlayCardTask.Any(p3, spell3, fullTarget)), "play Adorable Infestation onto a full board");
        Ok(p3.BoardZone.Count == 7, "no Cub is summoned onto a full board");
        Ok(p3.HandZone.Any(c => c.Card.Id == "SCH_617t"), "the Cub is still added to the hand");
        Ok(fullTarget.AttackDamage == 5 && fullTarget.Health == 6, "the +1/+1 still lands on the target");
    }

    private static void AthleticStudies()
    {
        var g = Fixture(1, CardClass.WARRIOR); var p = g.Player1;
        var yeti = AddHand(g, p, "CS2_182");
        Play(g, p, "SCH_237");
        var offers = Offers(g, p, "Athletic Studies", card => card.Type == CardType.MINION && card.Rush);
        g.AuraUpdate();
        Ok(yeti.Cost == 4, "plain minions keep their cost");
        var picked = Pick(g, p, 0);
        Ok(p.HandZone.Contains(picked) && picked.Cost == Math.Max(0, offers[0].Cost - 1),
            "the discovered Rush minion enters the hand already discounted");
        // Only a Rush minion consumes it.
        p.UsedMana = 0;
        Ok(g.Process(PlayCardTask.Any(p, yeti)), "play a plain minion");
        Ok(HasMark(g, "SCH_237e"), "a non-Rush play does not consume the discount");
        var rushMinion = p.HandZone.FirstOrDefault(c => c is Minion && c.Card.Rush);
        Ok(rushMinion != null, "the discovered Rush minion is held");
        p.UsedMana = 0;
        Ok(g.Process(PlayCardTask.Any(p, rushMinion)), "play the discounted Rush minion");
        Ok(!HasMark(g, "SCH_237e"), "the discount is consumed");
        Ok(p.HandZone.All(c => c.Cost == c.Card.Cost), "hand costs are back to printed");
    }

    private static void Playmaker()
    {
        var g = Fixture(1, CardClass.WARRIOR); var p = g.Player1;
        var playmaker = Summon(p, "SCH_317");
        // A non-Rush play summons nothing.
        var yeti = AddHand(g, p, "CS2_182");
        p.UsedMana = 0;
        Ok(g.Process(PlayCardTask.Any(p, yeti)), "play a plain minion");
        Ok(Board(p, "CS2_182").Length == 1, "no copy for a non-Rush minion");
        // A Rush play summons a copy with 1 Health remaining.
        var wyvern = Add(p, "DAL_378t1"); // 5/5 Rush Wyvern
        p.UsedMana = 0;
        Ok(g.Process(PlayCardTask.Any(p, wyvern)), "play a Rush minion");
        var copies = Board(p, "DAL_378t1");
        Ok(copies.Length == 2, "a copy is summoned");
        var copy = copies.First(m => m != wyvern);
        Ok(copy.Health == 1, "the copy has 1 Health remaining");
        Ok(copy.IsRush, "the copy keeps Rush");
        // Summon listeners see the 1-Health arrival: Steward of Darkshire shields the copy on entry.
        var g3 = Fixture(3, CardClass.WARRIOR); var p3 = g3.Player1;
        Summon(p3, "SCH_317");
        Summon(p3, "OG_310"); // Steward of Darkshire: whenever you summon a 1-Health minion, give it Divine Shield
        var wyvern3 = Add(p3, "DAL_378t1");
        p3.UsedMana = 0;
        Ok(g3.Process(PlayCardTask.Any(p3, wyvern3)), "play a Rush minion beside Playmaker and Steward");
        var copy3 = Board(p3, "DAL_378t1").First(m => m != wyvern3);
        Ok(copy3.Health == 1, "the copy enters at 1 Health");
        Ok(copy3.HasDivineShield, "the summon listener saw a 1-Health arrival and answered");
        // A full board caps the copy out.
        var g2 = Fixture(2, CardClass.WARRIOR); var p2 = g2.Player1;
        Summon(p2, "SCH_317");
        for (int i = 0; i < 5; i++) Summon(p2, "CS2_182");
        var wyvern2 = Add(p2, "DAL_378t1");
        p2.UsedMana = 0;
        Ok(g2.Process(PlayCardTask.Any(p2, wyvern2)), "play a Rush minion on a 6-minion board");
        Ok(p2.BoardZone.Count == 7 && Board(p2, "DAL_378t1").Length == 1, "no copy when the board is full");
    }

    private static void Troublemaker()
    {
        // Empty enemy board: both Ruffians hit the enemy hero.
        {
            var g = Fixture(1, CardClass.WARRIOR); var p = g.Player1;
            Summon(p, "SCH_337");
            End(g);
            var ruffians = Board(p, "SCH_337t");
            Ok(ruffians.Length == 2 && ruffians.All(m => m.AttackDamage == 3 && m.Health == 3), "two 3/3 Ruffians are summoned");
            Ok(p.Opponent.Hero.Damage == 6, "both Ruffians attacked the enemy hero");
            Ok(p.Opponent.Hero.Damage + p.Opponent.Hero.Health == 30, "the hero survived the forced attacks");
            Ok(ruffians.All(m => !Dead(m)), "the Ruffians survive with nobody to retaliate");
            End(g); ToTurn(g, p);
            Ok(Board(p, "SCH_337t").Length == 2, "the trigger fires once per end of turn");
        }
        // Forced attacks ignore Taunt and never pick Dormant minions.
        {
            var g = Fixture(2, CardClass.WARRIOR); var p = g.Player1;
            Summon(p, "SCH_337");
            var taunt = Summon(p.Opponent, "CS2_121"); // Frostwolf Grunt, a Taunt body
            var hidden = Summon(p.Opponent, "CS2_182");
            hidden[GameTag.DORMANT] = 1;
            End(g);
            Ok(Board(p, "SCH_337t").Length >= 1, "Ruffians were summoned (some may fall to retaliation)");
            int dealt = p.Opponent.Hero.Damage + p.Opponent.BoardZone.Interactable.Sum(m => m.Damage)
                + p.Opponent.GraveyardZone.OfType<Minion>().Where(m => m.Card.Id != "SCH_337t").Sum(m => m.Damage);
            Ok(dealt == 6, "6 damage landed across the interactable enemies (Taunt ignored)");
            Ok(hidden.Damage == 0, "the Dormant minion was never attacked");
        }
    }

    private static void InFormation()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var g = Fixture(seed, CardClass.WARRIOR); var p = g.Player1;
            Play(g, p, "SCH_525");
            Ok(p.HandZone.Count == 2, "In Formation! adds two cards (seed " + seed + ")");
            Ok(p.HandZone.All(c => c.Card.Type == CardType.MINION && c.Card.Taunt), "both are random Taunt minions");
        }
        // A full hand burns the overflow beyond the played slot.
        var g2 = Fixture(1, CardClass.WARRIOR); var p2 = g2.Player1;
        var spell = Add(p2, "SCH_525");
        while (p2.HandZone.Count < 10) Add(p2, "CS2_182");
        Ok(g2.Process(PlayCardTask.Any(p2, spell)), "play from a full hand");
        Ok(p2.HandZone.Count == 10 && p2.HandZone.Count(c => c.Card.Taunt) == 1, "only one Taunt minion fits");
    }

    private static void Rattlegore()
    {
        // The chain steps -1/-1 per death and stops at 1/1.
        {
            var g = Fixture(1, CardClass.WARRIOR); var p = g.Player1;
            var gore = (Minion)Play(g, p, "SCH_621");
            Ok(gore.AttackDamage == 9 && gore.Health == 9, "Rattlegore enters 9/9");
            Kill(g, (Minion)gore);
            var second = p.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
            Ok(second.AttackDamage == 8 && second.Health == 8, "resummoned 8/8");
            Kill(g, second);
            var third = p.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
            Ok(third.AttackDamage == 7 && third.Health == 7, "resummoned 7/7");
            // The next body steps off the dying body's current stats.
            Kill(g, third);
            var fourth = p.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
            Ok(fourth.AttackDamage == 6 && fourth.Health == 6, "the chain keeps stepping to 6/6");
            // Silence prevents the resummon and keeps the reduced stage's base stats (6/6, not 9/9).
            fourth.Silence();
            Ok(!fourth.HasDeathrattle && fourth.AttackDamage == 6 && fourth.Health == 6,
                "Silence removes the Deathrattle while keeping the reduced 6/6 base stats");
            Kill(g, fourth);
            Ok(p.BoardZone.Count(m => m.Card.Id == "SCH_621") == 0, "a silenced Rattlegore stays dead");
            // Ordinary copy of an 8/8 stage (e.g. Mirage Caller) inherits stage 8 and resummons a 7/7.
            var gCopy = Fixture(9, CardClass.WARRIOR); var pCopy = gCopy.Player1;
            Kill(gCopy, (Minion)Play(gCopy, pCopy, "SCH_621"));
            var stage8 = pCopy.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
            var copy = (Minion)Generic.Copy(pCopy, stage8, stage8, Zone.PLAY);
            copy.AttackDamage = 1; copy.BaseHealth = 1;
            Kill(gCopy, copy);
            var fromCopy = pCopy.BoardZone.OfType<Minion>().Single(m => m.Id != stage8.Id && m.Card.Id == "SCH_621");
            Ok(fromCopy.AttackDamage == 7 && fromCopy.Health == 7, "an ordinary copy of stage-8 Rattlegore resummons a 7/7");
        }
        // The chain stops when a 1/1 dies.
        {
            var g = Fixture(2, CardClass.WARRIOR); var p = g.Player1;
            var gore = Play(g, p, "SCH_621");
            Minion current = (Minion)gore;
            for (int expected = 8; expected >= 1; expected--)
            {
                Kill(g, current);
                current = p.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
                Ok(current.AttackDamage == expected && current.Health == expected, "the chain steps to " + expected + "/" + expected);
            }
            Kill(g, current);
            Ok(p.BoardZone.Count(m => m.Card.Id == "SCH_621") == 0, "the 1/1's death ends the chain");
        }
        // Printed-stage tracking: buffs on the dying body never carry over, never derail the chain, and the
        // next body respawns in the dying one's exact slot.
        {
            var g = Fixture(5, CardClass.WARRIOR); var p = g.Player1;
            var gore = (Minion)Play(g, p, "SCH_621");
            gore.AttackDamage += 4; gore.Health += 4; // a buffed 13/13
            Kill(g, gore);
            var second = p.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
            Ok(second.AttackDamage == 8 && second.Health == 8, "a buffed 9/9 still respawns at the printed 8/8 stage");
            second.AttackDamage = 1; // Aldor Peacekeeper pins Attack at 1: a 1/8 body
            Kill(g, second);
            var third = p.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
            Ok(third.AttackDamage == 7 && third.Health == 7, "an 8/8 set to 1/8 still respawns 7/7");
            // The next body takes the dying one's exact slot: neighbours never shift.
            int slot = third.ZonePosition;
            var right = Summon(p, "CS2_182");
            Ok(right.ZonePosition == slot + 1, "a neighbour sits to the right of Rattlegore");
            Kill(g, third);
            var fourth = p.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
            Ok(fourth.ZonePosition == slot && fourth.AttackDamage == 6 && fourth.Health == 6,
                "the 6/6 stage respawns in the dying body's slot");
            Ok(right.ZonePosition == slot + 1, "the right neighbour never shifts left");
            // A buffed 1/1 stops cleanly: stage 1 ends the chain even with stats above 1/1.
            var current = fourth;
            for (int stage = 5; stage >= 1; stage--)
            {
                Kill(g, current);
                current = p.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
                Ok(current.AttackDamage == stage && current.Health == stage, "the chain keeps stepping to " + stage + "/" + stage);
            }
            current.AttackDamage += 2; current.Health += 2; // a buffed 3/3
            Kill(g, current);
            Ok(p.BoardZone.Count(m => m.Card.Id == "SCH_621") == 0, "a buffed stage-1 Rattlegore stops the chain");
        }
        // The chain survives CloneExact and snapshot with History off.
        {
            var g = Fixture(3, CardClass.WARRIOR, history: false); var p = g.Player1;
            var gore = Play(g, p, "SCH_621");
            Kill(g, (Minion)gore);
            var second = p.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
            Ok(second.AttackDamage == 8 && second.Health == 8, "resummoned 8/8 without history");
            var clone = g.CloneExact(history: false);
            var cloneSecond = clone.Player1.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
            Ok(cloneSecond.AttackDamage == 8 && cloneSecond.Health == 8, "the chain stats survive CloneExact");
            Kill(clone, cloneSecond);
            Ok(clone.Player1.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621").Health == 7,
                "the cloned chain keeps stepping");
            var snapshot = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
            var snapSecond = snapshot.Player1.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621");
            Ok(snapSecond.AttackDamage == 8 && snapSecond.Health == 8, "the chain stats survive SaveSnapshot");
            Kill(snapshot, snapSecond);
            Ok(snapshot.Player1.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "SCH_621").Health == 7,
                "the snapshot chain keeps stepping");
            // The freed slot of the dying Rattlegore hosts the next body even on a full board.
            var g2 = Fixture(4, CardClass.WARRIOR); var p2 = g2.Player1;
            var gore2 = Play(g2, p2, "SCH_621");
            for (int i = 0; i < 6; i++) Summon(p2, "CS2_182");
            Kill(g2, (Minion)gore2);
            Ok(p2.BoardZone.Count == 7 && p2.BoardZone.Count(m => m.Card.Id == "SCH_621") == 1,
                "the next Rattlegore takes the slot the dying one freed");
        }
    }
}
