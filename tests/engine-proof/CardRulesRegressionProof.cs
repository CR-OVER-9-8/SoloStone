using System.Xml.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class CardRulesRegressionProof
{
    [GroupProof("card-rules-regression")]
    internal static void Run()
    {
        Renounce();
        RenounceHandQuest();
        RenounceShatter();
        Ransom();
        Mirror();
        MirrorImages();
        HeldSoldier();
        Ectoplasm();
        SideSlots();
        WildSentence();
        Console.WriteLine("PASS card rules regressions");
    }

    private static void Renounce()
    {
        foreach (bool mixed in new[] { false, true })
        {
            var game = HeraldProof.New(CardClass.DEATHKNIGHT);
            var p = game.Player1;
            var kept = Add(p, "CS2_182");
            if (mixed)
            {
                Add(p, "EX1_319");
                Add(p, "SCH_514");
                Entity.FromCard(p, Cards.FromId("EX1_319"), zone: p.DeckZone, zonePos: 2);
                Entity.FromCard(p, Cards.FromId("SCH_514"), zone: p.DeckZone, zonePos: 7);
            }
            var hand = p.HandZone.ToArray();
            var deck = p.DeckZone.ToArray();
            Play(game, p, "OG_118");
            var chosen = p.Hero.HeroPower.Card.Class;
            bool Replaced(IPlayable old, IPlayable card) => old.Zone == p.SetasideZone && old != card
                && CardClassRules.IsClassCard(card.Card, chosen) && card.Cost == Math.Max(0, card.Card.Cost - 1);
            Core2026Proof.Check(p.DeckZone.Count == deck.Length && deck.Select((old, i) => old.Card.Id is "EX1_319" or "SCH_514"
                ? Replaced(old, p.DeckZone[i]) : p.DeckZone[i] == old).All(ok => ok),
                "#577 preserve deck order and replace single- and dual-class Warlock cards");
            Core2026Proof.Check(p.HandZone[0] == kept && p.HandZone.Count == hand.Length
                && hand.Skip(1).Select((old, i) => Replaced(old, p.HandZone[i + 1])).All(ok => ok),
                "#577 replace consecutive single- and dual-class Warlock cards in hand");
        }
    }

    private static void RenounceHandQuest()
    {
        var game = HeraldProof.New(CardClass.DEATHKNIGHT);
        var p = game.Player1;
        var quest = (Spell)Play(game, p, "END_017");
        var warlock = Add(p, "EX1_319");
        BattleAtTheEndTimeProof.Fill(game, p);
        foreach (var card in p.HandZone.Where(card => card != warlock).ToArray())
            p.SetasideZone.Add(p.HandZone.Remove(card));
        Core2026Proof.Check(quest.QuestProgress == 1, "Battle at the End Time is waiting for an empty hand");

        Play(game, p, "OG_118");
        Core2026Proof.Check(quest.Zone == p.SecretZone && quest.QuestProgress == 1 && p.HandZone.Count == 1,
            "#577 replacing the last held card keeps Battle at the End Time at stage one");
        BattleAtTheEndTimeProof.Empty(game, p);
        Core2026Proof.Check(quest.QuestProgress == 2 && p.HandZone.Single().Card.Id == "END_017t",
            "#577 emptying the hand after replacement still completes the quest");
    }

    private static void RenounceShatter()
    {
        const string parent = "CATA_820";
        var catalog = OfflinePoolFixtures.FixtureCatalog(new[] { parent });
        catalog.Root.Element("Members").Elements("Card").Where(row => (string)row.Attribute("cardId") != parent).Remove();
        var game = HeraldProof.New(CardClass.DEATHKNIGHT, pools: OfflinePoolFixtures.Manifest(catalog));
        var p = game.Player1;
        Add(p, "CS2_182"); // Keep the halves apart.
        Add(p, "EX1_319");
        game.SetRandomSeed(5); // Hunter roll. Supply Run is the fixture's only replacement.
        Play(game, p, "OG_118");
        var halves = p.HandZone.Where(card => card.Card.Shatter?.ParentId == parent).ToArray();
        Core2026Proof.Check(halves.Select(card => card.Card.Id).SequenceEqual(new[] { "CATA_820t", "CATA_820t2" })
            && halves.All(card => card.Cost == card.Card.Cost - 1), "#577 Shatter halves both inherit the Renounce discount");
    }

    private static void Ransom()
    {
        foreach (var (brann, space) in new[] { (false, 10), (true, 10), (true, 1), (false, 0) })
        {
            var game = HeraldProof.New(CardClass.DRUID);
            var p = game.Player1;
            var other = p.Opponent;
            if (brann) Summon(p, "LOE_077");
            for (int i = 0; i < 10 - space; i++) Add(other, "CS2_182");
            var mine = p.DeckZone.ToArray();
            var theirs = other.DeckZone.ToArray();
            Play(game, p, "LOOT_541");
            Core2026Proof.Check(other.HandZone.Count(c => c.Card.Id == "LOOT_541t") == Math.Min(space, brann ? 2 : 1)
                && p.DeckZone.SequenceEqual(brann ? mine : theirs) && other.DeckZone.SequenceEqual(brann ? theirs : mine),
                $"#554 each swap gives one Ransom subject to hand capacity, Brann={brann}, space={space}");
        }
    }

    private static void Mirror()
    {
        var game = HeraldProof.New(CardClass.MAGE, opponent: CardClass.DRUID);
        var p = game.Player1;
        Play(game, p, "EX1_294");
        End(game);
        var claw = Add(p.Opponent, "EX1_165");
        Core2026Proof.Check(game.Process(p.Opponent.Options().OfType<PlayCardTask>().First(t => t.Source == claw && t.ChooseOne == 1)), "play Cat");
        var copy = p.BoardZone.Single();
        Core2026Proof.Check(copy.IsRush && p.Opponent.BoardZone.Single().AttackableByRush, "Mirror copies the Rush form");
        End(game);
        Core2026Proof.Check(p.Options().Any(t => t is MinionAttackTask && t.Source == copy && t.Target == p.Opponent.Hero),
            "#576 copied Cat can attack face next turn");
    }

    private static void MirrorImages()
    {
        var game = HeraldProof.New(CardClass.MAGE);
        var p = game.Player1;
        Summon(p, "CS2_122"); // Raid Leader gives the 0/2 tokens enough Attack to attack.
        Play(game, p, "CS2_027");
        Play(game, p, "EX1_277");
        End(game);
        End(game);
        var images = p.BoardZone.Where(m => m.Card.Id == "CS2_mirror").ToArray();
        Core2026Proof.Check(images.Length == 2 && images.All(m => p.Options().Any(t => t is MinionAttackTask
            && t.Source == m && t.Target == p.Opponent.Hero)), "#566 buffed Mirror Images can attack face after Arcane Missiles");
    }

    private static void HeldSoldier()
    {
        foreach (int factor in new[] { 1, 2, 4 })
        {
            var game = PinnedPoolFixture.Use(HeraldProof.New(CardClass.DEATHKNIGHT));
            var p = game.Player1;
            var held = (Minion)Add(p, "CATA_780t");
            if (factor > 1)
            {
                HeraldRules.ConfigureSummon(held, HeraldRules.FactorToTier(factor));
                Effects.ReduceCost(1).ApplyTo(held);
                Core2026Proof.Check(held.Cost == factor - 1, "#553 scaled Soldier has a hand discount");
            }
            HeraldProof.Herald(game, p);
            HeraldProof.Herald(game, p);
            PlayEntity(game, p, held);
            Core2026Proof.Check(held.Zone == p.BoardZone && held.AttackDamage == factor && held.BaseHealth == factor && held.Cost == factor
                && HeraldRules.SoldierFactor(held) == factor && HeraldRules.Magnitude(held) == 2 * factor,
                $"#553 held Soldier plays with its own tier {factor} body, Cost and summon magnitude");
        }
    }

    private static void Ectoplasm()
    {
        foreach (var cls in new[] { CardClass.SHAMAN, CardClass.WARLOCK })
        foreach (int factor in new[] { 1, 2 })
        {
            var game = HeraldProof.New(cls);
            var p = game.Player1;
            p[HeraldRules.Progress] = factor == 1 ? 0 : 2;
            var soldier = HeraldProof.Herald(game, p);
            Summon(p, "CS2_182");
            Play(game, p, "CAP_805");
            p[HeraldRules.Progress] = 4;
            PlayEntity(game, p, p.HandZone.Single(c => c.Card.Id == "CAP_805t"));
            var back = p.BoardZone.Single(m => m.Card.Id == soldier.Card.Id);
            var adjacent = p.BoardZone.Single(m => m != back);
            Core2026Proof.Check(back.Cost == factor && back.AttackDamage == factor && back.BaseHealth == back.Card.Health * factor
                && HeraldRules.Magnitude(back) == back.Card[GameTag.TAG_SCRIPT_DATA_NUM_1] * factor, "#454 captured tier, cost and stats");
            Core2026Proof.Check(adjacent.AttackDamage == adjacent.Card.ATK + (cls == CardClass.SHAMAN ? factor : 0), "#454 only Al'Akir buffs neighbor");
            if (cls == CardClass.WARLOCK)
            {
                End(game);
                Core2026Proof.Check(adjacent.Zone == p.GraveyardZone && back.AttackDamage == 3 * factor && back.BaseHealth == 3 * factor,
                    "#454 Cho'gall consumes right neighbor at original tier");
            }
        }
    }

    private static void SideSlots()
    {
        foreach (int side in new[] { 1, 2 })
        for (int slot = 0; slot <= 2; slot++)
        {
            var game = HeraldProof.New(CardClass.MAGE);
            var p = game.Player1;
            var board = EitherSideRules.Destination(p, side);
            Summon(board, "CS2_182");
            Summon(board, "CS2_231");
            var card = Add(p, "CAP_004");
            var play = p.Options().OfType<PlayCardTask>().Single(t => t.Source == card && t.ChooseOne == side && t.ZonePosition == slot);
            Core2026Proof.Check(game.Process(play) && board.BoardZone.GetSlot(slot) == card, $"#565 side {side} slot {slot}");
        }
    }

    private static void WildSentence()
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig { StartPlayer = 1, RandomSeed = 17, SkipMulligan = true, History = true,
            Player1HeroClass = CardClass.WARLOCK, Player1Deck = deck, Player2Deck = deck.ToList(),
            FormatType = FormatType.FT_WILD, PoolFormat = GenerationFormat.Wild });
        game.StartGame();
        var p = game.Player1;
        var other = p.Opponent;
        var held = Add(other, "CS2_182");
        Play(game, p, "CAP_404");
        End(game);
        other.BaseMana = 4;
        Core2026Proof.Check(held.Cost == 6 && !other.Options().Any(t => t.Source == held), "#594 four mana cannot pay taxed Yeti");
        var fresh = Add(other, "CS2_182");
        game.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(fresh.Cost == 6, "#594 Wild hand entry taxed");
        PlayEntity(game, other, held);
        Core2026Proof.Check(other.UsedMana == 6, "#594 tax paid");
        End(game);
        Core2026Proof.Check(fresh.Cost == 4, "#594 Wild tax expires");
    }
}
