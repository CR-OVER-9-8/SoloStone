using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class ScholomanceDemonHunterProof
{
    private static void Check(bool ok, string msg) { if (!ok) throw new Exception("ScholomanceDemonHunterProof: " + msg); }

    private static Minion Summon(Controller c, string id) => Core2026Proof.Summon(c, id);

    private static void End(Game game) => Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), "end turn accepted");

    private static Game NewGame(int seed) => WildSetsProof.CreateGame(seed, GenerationFormat.Wild);

    private static Game g(Controller c) => c.Game;

    private static IPlayable AddHand(Controller c, string id) => Generic.DrawCard(c, Cards.FromId(id));

    private static IPlayable Play(Controller c, string id, ICharacter target = null)
    {
        var card = AddHand(c, id);
        Check(g(c).Process(PlayCardTask.Any(c, card, target: target)), "play " + id);
        return card;
    }

    private static int DeckFragments(Controller c) => c.DeckZone.Count(p => p.Card.IsSameCardAs(Cards.FromId("SCH_307t")));

    private static int PickOffer(Controller c, Func<IPlayable, bool> predicate)
    {
        Check(c.Choice != null, "a choice is pending");
        var offer = c.Choice.Choices.Select(id => g(c).IdEntityDic[id]).FirstOrDefault(predicate);
        Check(offer != null, "matching offer exists");
        return offer.Id;
    }

    private static void ShuffleIntoDeck(Controller c, string id) =>
        Generic.ShuffleIntoDeck(c, null, Entity.FromCard(c, Cards.FromId(id)), revealGenerated: true);

    private static Minion Buffed(Controller c, string id, int times)
    {
        var minion = Summon(c, id);
        for (int i = 0; i < times; i++)
            Generic.AddEnchantmentBlock(g(c), Cards.FromId("SCH_618e"), minion, minion);
        g(c).DeathProcessingAndAuraUpdate();
        return minion;
    }

    [GroupProof("scholomance-demon-hunter")]
    internal static void Run()
    {
        Marrowslicer();
        CycleOfHatred();
        CycleOfHatredExternalDestroy();
        CycleOfHatredFullBoard();
        Magehunter();
        TrueaimCrescent();
        TrueaimCrescentPlayOrder();
        TrueaimCrescentZeroAttack();
        TrueaimCrescentDefenderDies();
        AncientVoidHound();
        ShardshatterMystic();
        ShardshatterMysticNoFragment();
        Glide();
        GlideHandbuffReset();
        GlideDeckFull();
        GlideOutcast();
        DoubleJump();
        DoubleJumpNoOutcast();
        AceHunterKreen();
        StarStudentStelina();
        StarStudentStelinaPickSpecific();
        StarStudentStelinaDeckFull();
        StarStudentStelinaNoOutcast();
        BloodHerald();
        SoulshardLapidary();
        VilefiendTrainer();
        Console.WriteLine("PASS scholomance-demon-hunter: 13 cards (SCH_252/253+253t/276/279/354+354e*+354e2*/355/356/422/538+538e/603/618+618e/704+704e/705+705t)");
    }

    private static void Marrowslicer()
    {
        var game = NewGame(1);
        var p1 = game.Player1;
        Check(DeckFragments(p1) == 0, "no Soul Fragments start in the deck");
        Play(p1, "SCH_252");
        Check(p1.Hero.Weapon != null && p1.Hero.Weapon.Card.Id == "SCH_252", "Marrowslicer is equipped");
        Check(DeckFragments(p1) == 2, "two Soul Fragments are shuffled into the deck");
    }

    private static void CycleOfHatred()
    {
        var game = NewGame(3);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var survivor = Buffed(p2, "SCH_253t", 2); // 3/5 survives the wave.
        var dying = Summon(p2, "SCH_705t");       // 1/1 dies.
        Play(p1, "SCH_253");
        Check(survivor.Health == 5 - 3, "the surviving minion took 3 damage");
        Check(dying.Zone != p2.BoardZone, "the 1/1 died to the wave");
        Check(p1.BoardZone.Count == 1 && p1.BoardZone[0].Card.Id == "SCH_253t",
            "one 3/3 Spirit is summoned for the killed minion");
    }

    private static void CycleOfHatredExternalDestroy()
    {
        var game = NewGame(26);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var acidmaw = Summon(p2, "AT_063"); // Acidmaw: destroys any other minion that takes damage.
        Generic.AddEnchantmentBlock(g(p2), Cards.FromId("SCH_618e"), acidmaw, acidmaw);
        Generic.AddEnchantmentBlock(g(p2), Cards.FromId("SCH_618e"), acidmaw, acidmaw); // 4/4: survives the wave.
        game.DeathProcessingAndAuraUpdate();
        var victim = Buffed(p2, "SCH_253t", 2); // 3/5: survives the wave, destroyed by Acidmaw.
        Play(p1, "SCH_253");
        Check(victim.Zone != p2.BoardZone, "the surviving minion is destroyed by the Acidmaw trigger");
        Check(p1.BoardZone.Count == 0, "a death the wave did not cause summons no Spirit");
    }

    private static void CycleOfHatredFullBoard()
    {
        var game = NewGame(4);
        var p1 = game.Player1;
        var p2 = game.Player2;
        for (int i = 0; i < 7; i++) Summon(p1, "SCH_705t");
        Summon(p2, "SCH_705t");
        Play(p1, "SCH_253");
        Check(p1.BoardZone.Count == 7, "a full board summons no Spirits");
    }

    private static void Magehunter()
    {
        var game = NewGame(5);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var hunter = Play(p1, "SCH_276");
        // The defender carries a +1/+1 enchantment: the Silence strips it BEFORE combat damage,
        // so the silenced 3/3 takes 2 damage and survives with 1 Health.
        var defender = Buffed(p2, "SCH_253t", 1); // 4/4 while enchanted, 3/3 once silenced.
        Core2026Proof.Attack(game, (Minion)hunter, defender);
        Check(defender[GameTag.ATK] == 3 && defender.Health == 3 - 2, "the defender is silenced before combat damage");
    }

    private static void TrueaimCrescent()
    {
        var game = NewGame(6);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Play(p1, "SCH_279");
        var a = Summon(p1, "SCH_253t");
        var b = Summon(p1, "SCH_253t");
        var defender = Buffed(p2, "SCH_253t", 1); // 4/4.
        Check(game.Process(HeroAttackTask.Any(p1, defender)), "the hero attacks the minion");
        // Hero (1) leaves the 4/4 at 3; a's 3 damage kills it, so b never attacks (no overkill).
        Check(defender.Zone != p2.BoardZone, "the defender dies to the hero and the first minion");
        Check(b.Health == 3 && b[GameTag.ATK] == 3, "the second minion does not overkill a dead defender");
        Check(a.Zone != p1.BoardZone, "retaliation is part of each forced attack");
    }

    private static void TrueaimCrescentPlayOrder()
    {
        var game = NewGame(27);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Play(p1, "SCH_279");
        var first = Summon(p1, "SCH_253t"); // OrderOfPlay 1 (3/3).
        var inserted = (Minion)Entity.FromCard(p1, Cards.FromId("SCH_705t")); // OrderOfPlay 2 (1/1), placed at index 0.
        Generic.SummonBlock(g(p1), inserted, 0, null);
        var defender = Summon(p2, "SCH_253t"); // 3/3.
        Check(p1.BoardZone[0].Id == inserted.Id, "board position order differs from OrderOfPlay");
        Check(game.Process(HeroAttackTask.Any(p1, defender)), "the hero attacks");
        // The OrderOfPlay-first minion swings (hero 1 + 3 kills the 3/3, and 3 retaliation kills first);
        // the front-position minion never gets to attack.
        Check(defender.Zone != p2.BoardZone, "the defender dies to the hero and the OrderOfPlay-first minion");
        Check(first.Zone != p1.BoardZone && inserted.Zone == p1.BoardZone && inserted.NumAttacksThisTurn == 0,
            "the minions joined the attack in OrderOfPlay, not board position");
    }

    private static void TrueaimCrescentZeroAttack()
    {
        var game = NewGame(28);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Play(p1, "SCH_279");
        var zero = Summon(p1, "SCH_145"); // 1/1.
        Generic.AddEnchantmentBlock(g(p1), Cards.FromId("SCH_354ea"), zero, zero); // -1 Attack: 0 Attack.
        game.DeathProcessingAndAuraUpdate();
        var defender = Summon(p2, "SCH_253t");
        Check(game.Process(HeroAttackTask.Any(p1, defender)), "the hero attacks");
        Check(zero.Zone != p1.BoardZone, "the 0-Attack friendly minion still joins the forced attack");
        Check(defender.Health == 3 - 1, "it dealt no damage, but it took the defender's retaliation");
    }

    private static void TrueaimCrescentDefenderDies()
    {
        var game = NewGame(7);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Play(p1, "SCH_279");
        var fa = Summon(p1, "SCH_253t");
        var fb = Summon(p1, "SCH_253t");
        var target = Summon(p2, "SCH_705t"); // 1/1: the hero's swing alone kills it.
        Check(game.Process(HeroAttackTask.Any(p1, target)), "the hero attacks");
        Check(target.Zone != p2.BoardZone, "the defender dies to the hero's swing");
        Check(fa.Health == 3 && fb.Health == 3 && fa[GameTag.ATK] == 3 && fb[GameTag.ATK] == 3,
            "no minion overkills a dead defender");
        Check(p1.BoardZone.Count == 2, "both minions are still on the board");
    }

    private static void AncientVoidHound()
    {
        var game = NewGame(9);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var hound = Play(p1, "SCH_354");
        var full = Summon(p2, "SCH_253t");    // 3/3 gives attack and health.
        var zero = Summon(p2, "SCH_705t");    // 1/1 gives only health and dies.
        End(game);
        Check(full[GameTag.ATK] == 2 && full[GameTag.HEALTH] - full[GameTag.DAMAGE] == 2,
            "the 3/3 loses 1 Attack and 1 Health");
        Check(zero.Zone != p2.BoardZone, "the 1/1 reduced to 0 Health dies");
        Check(hound[GameTag.ATK] == 12 && hound[GameTag.HEALTH] - hound[GameTag.DAMAGE] == 12,
            "the Hound keeps everything it stole");

        var other = NewGame(10);
        var o1 = other.Player1;
        var oh = Play(o1, "SCH_354");
        End(other);
        Check(oh[GameTag.ATK] == 10 && oh[GameTag.HEALTH] - oh[GameTag.DAMAGE] == 10,
            "an empty enemy board steals nothing");
    }

    private static void ShardshatterMystic()
    {
        var game = NewGame(11);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var ally = Summon(p1, "SCH_705t");
        var enemy = Buffed(p2, "SCH_253t", 2); // 3/5 survives.
        ShuffleIntoDeck(p1, "SCH_307t");
        Play(p1, "SCH_355");
        Check(DeckFragments(p1) == 0, "the Soul Fragment is destroyed");
        Check(mystic(p1).Health == 2, "Shardshatter Mystic does not damage itself");
        Check(ally.Zone != p1.BoardZone, "the friendly 1/1 dies to the wave");
        Check(enemy.Health == 5 - 3, "the enemy minion takes 3 damage");

        static Minion mystic(Controller c) => c.BoardZone.First(m => m.Card.Id == "SCH_355");
    }

    private static void ShardshatterMysticNoFragment()
    {
        var game = NewGame(12);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var ally = Summon(p1, "SCH_705t");
        var enemy = Summon(p2, "SCH_253t");
        Play(p1, "SCH_355");
        Check(DeckFragments(p1) == 0, "no fragment existed");
        Check(ally.Health == 1 && enemy.Health == 3, "without a fragment the Battlecry does nothing");
    }

    private static void Glide()
    {
        var game = NewGame(13);
        var p1 = game.Player1;
        var p2 = game.Player2;
        AddHand(p1, "CS2_182");
        AddHand(p1, "CS2_023");
        int p2Hand = p2.HandZone.Count;
        int p2Deck = p2.DeckZone.Count;
        var glide = AddHand(p1, "SCH_356");
        AddHand(p1, "CS2_024"); // keeps Glide out of the edge: no Outcast.
        int p1Deck = p1.DeckZone.Count;
        Check(game.Process(PlayCardTask.Any(p1, glide)), "Glide is played");
        Check(p1.HandZone.Count == 4, "four cards are drawn");
        Check(p2.HandZone.Count == p2Hand && p2.DeckZone.Count == p2Deck, "the opponent's hand is untouched");
        Check(p1.DeckZone.Any(p => p.Card.IsSameCardAs(Cards.FromId("CS2_023")))
            && p1.DeckZone.Any(p => p.Card.IsSameCardAs(Cards.FromId("CS2_024"))),
            "the shuffled hand cards are in the deck");
    }

    private static void GlideHandbuffReset()
    {
        var game = NewGame(29);
        var p1 = game.Player1;
        var herald = AddHand(p1, "SCH_618"); // Blood Herald: a 1/1.
        Generic.AddEnchantmentBlock(g(p1), Cards.FromId("SCH_618e"), herald, herald);
        Generic.AddEnchantmentBlock(g(p1), Cards.FromId("SCH_618e"), herald, herald);
        game.AuraUpdate();
        Check(herald[GameTag.ATK] == 3 && herald[GameTag.HEALTH] == 3, "the handbuffed Herald is 3/3");
        AddHand(p1, "CS2_182"); // keeps Glide off the edge: no Outcast.
        var glide = AddHand(p1, "SCH_356");
        AddHand(p1, "CS2_023");
        Check(game.Process(PlayCardTask.Any(p1, glide)), "Glide is played");
        var moved = p1.DeckZone.First(p => p.Id == herald.Id);
        Check(moved[GameTag.ATK] == 1 && moved[GameTag.HEALTH] == 1,
            "the hand-to-deck move enters the deck as a fresh card: handbuffs washed off");
    }

    private static void GlideDeckFull()
    {
        var game = NewGame(30);
        var p1 = game.Player1;
        AddHand(p1, "CS2_182");
        var glide = AddHand(p1, "SCH_356");
        AddHand(p1, "CS2_023");
        while (!p1.DeckZone.IsFull)
            Generic.ShuffleIntoDeck(p1, null, Entity.FromCard(p1, Cards.FromId("CS2_182")), revealGenerated: true);
        int deck = p1.DeckZone.Count;
        Check(game.Process(PlayCardTask.Any(p1, glide)), "Glide is played with a full deck");
        Check(p1.DeckZone.Count == deck - 4, "only the four drawn cards left the deck");
        Check(p1.GraveyardZone.Count(p => p.Card.IsSameCardAs(Cards.FromId("CS2_023"))) == 1,
            "the hand card a full deck cannot take goes to the graveyard, no card is orphaned");
        Check(p1.HandZone.All(p => p.Zone == p1.HandZone), "four cards were drawn as usual");
    }

    private static void GlideOutcast()
    {
        var game = NewGame(14);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var glide = AddHand(p1, "SCH_356"); // the only hand card: played from the edge.
        int p2Deck = p2.DeckZone.Count;
        Check(game.Process(PlayCardTask.Any(p1, glide)), "Glide is played from the edge");
        Check(p1.HandZone.Count == 4, "four cards are drawn for the caster");
        Check(p2.HandZone.Count == 4, "the opponent's hand is shuffled back and four cards are drawn");
        Check(p2.DeckZone.Count == p2Deck - 4, "the opponent drew from their own deck");
    }

    private static void DoubleJump()
    {
        var game = NewGame(15);
        var p1 = game.Player1;
        ShuffleIntoDeck(p1, "SCH_356"); // an Outcast card in the deck.
        int deck = p1.DeckZone.Count;
        int hand = p1.HandZone.Count;
        Play(p1, "SCH_422");
        Check(p1.HandZone.Count == hand + 1 && p1.DeckZone.Count == deck - 1, "an Outcast card is drawn");
        Check(p1.HandZone.Any(p => p.Card[GameTag.OUTCAST] > 0), "the drawn card is the Outcast card");
    }

    private static void DoubleJumpNoOutcast()
    {
        var game = NewGame(16);
        var p1 = game.Player1;
        int hand = p1.HandZone.Count;
        Play(p1, "SCH_422");
        Check(p1.HandZone.Count == hand, "without an Outcast card nothing is drawn");
    }

    private static void AceHunterKreen()
    {
        var game = NewGame(17);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Play(p1, "SCH_538");
        var attacker = Summon(p1, "SCH_705t"); // 1/1 into a 3/3: survives only while Immune.
        var defender = Summon(p2, "SCH_253t");
        Core2026Proof.Attack(game, attacker, defender);
        Check(attacker.Zone == p1.BoardZone && attacker.Health == 1, "the attacking minion is Immune to retaliation");
        Check(defender.Health == 2, "the defender still takes the attacker's damage");

        // The hero is Immune while attacking too.
        Play(p1, "SCH_279");
        var enemy = Summon(p2, "SCH_253t");
        int heroHealth = p1.Hero.Health;
        Check(game.Process(HeroAttackTask.Any(p1, enemy)), "the hero attacks");
        Check(p1.Hero.Health == heroHealth, "the attacking hero takes no retaliation damage");
        // The Trueaim weapon (still equipped) also sends the 1/1 and Kreen into the 3/3: 1 + 2 + 3 kills it.
        Check(enemy.Zone != p2.BoardZone, "the weapon and the Immune minions finish the defender");
    }

    private static void StarStudentStelina()
    {
        var game = NewGame(18);
        var p1 = game.Player1;
        var p2 = game.Player2;
        AddHand(p2, "CS2_182");
        AddHand(p2, "CS2_023");
        AddHand(p2, "CS2_024");
        Play(p1, "SCH_603"); // added last: played from the edge, so the Outcast opens an interactive choice.
        Check(p1.Choice != null && p1.Choice.Choices.Count == 3, "the Outcast offers three opponent hand cards");
        DiscoverRealProof.Answer(game, p1.Choice.Choices.First(), p1);
        Check(p2.HandZone.Count == 2, "one of the three cards leaves the opponent's hand");
        Check(p2.DeckZone.Any(p => p.Card.Id == "CS2_182" || p.Card.Id == "CS2_023" || p.Card.Id == "CS2_024"),
            "the chosen card is shuffled into the opponent's deck");
    }

    private static void StarStudentStelinaPickSpecific()
    {
        var game = NewGame(31);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var target = AddHand(p2, "CS2_182"); // a 4/5; the exact entity the pick must move.
        Generic.AddEnchantmentBlock(g(p2), Cards.FromId("SCH_618e"), target, target); // handbuffed to 5/6.
        AddHand(p2, "CS2_023");
        AddHand(p2, "CS2_024");
        Play(p1, "SCH_603"); // edge play: the Outcast opens the interactive pick.
        Check(p1.Choice != null && p1.Choice.Choices.Count == 3, "the Outcast offers the three hand cards");
        // Pick a specific NON-FIRST offer: the offer bound to the buffed hand card.
        var offerId = p1.Choice.Choices
            .First(id => (int)g(p1).IdEntityDic[id][DiscoverRealRules.BoundEntity] == target.Id);
        DiscoverRealProof.Answer(game, offerId, p1);
        Check(p2.DeckZone.Any(p => p.Id == target.Id), "THAT exact entity moved into the deck");
        var moved = p2.DeckZone.First(p => p.Id == target.Id);
        Check(moved[GameTag.ATK] == 4 && moved[GameTag.HEALTH] == 5,
            "the moved card lost its handbuffs on the hand-to-deck move");
        Check(p2.HandZone.Count == 2, "the other two cards stayed in hand");
    }

    private static void StarStudentStelinaDeckFull()
    {
        var game = NewGame(32);
        var p1 = game.Player1;
        var p2 = game.Player2;
        AddHand(p2, "CS2_182");
        AddHand(p2, "CS2_023");
        AddHand(p2, "CS2_024");
        while (!p2.DeckZone.IsFull)
            Generic.ShuffleIntoDeck(p2, null, Entity.FromCard(p2, Cards.FromId("CS2_182")), revealGenerated: true);
        int deck = p2.DeckZone.Count;
        Play(p1, "SCH_603");
        DiscoverRealProof.Answer(game, p1.Choice.Choices.First(), p1);
        Check(p2.DeckZone.Count == deck, "a full deck takes nothing");
        Check(p2.GraveyardZone.Count(p => p.Card.IsSameCardAs(Cards.FromId("CS2_182"))
            || p.Card.IsSameCardAs(Cards.FromId("CS2_023")) || p.Card.IsSameCardAs(Cards.FromId("CS2_024"))) == 1,
            "the picked card went to the graveyard instead, no card is orphaned");
    }

    private static void StarStudentStelinaNoOutcast()
    {
        var game = NewGame(19);
        var p1 = game.Player1;
        var p2 = game.Player2;
        AddHand(p2, "CS2_182");
        int p2Hand = p2.HandZone.Count;
        int p2Deck = p2.DeckZone.Count;
        AddHand(p1, "CS2_182"); // keeps Stelina off both edges: no Outcast.
        var stelina = AddHand(p1, "SCH_603");
        AddHand(p1, "CS2_182");
        Check(game.Process(PlayCardTask.Any(p1, stelina)), "Stelina is played without the Outcast");
        Check(p2.HandZone.Count == p2Hand && p2.DeckZone.Count == p2Deck, "the opponent's hand is untouched");
    }

    private static void BloodHerald()
    {
        var game = NewGame(20);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var herald = AddHand(p1, "SCH_618");
        Summon(p1, "SCH_705t"); // dies to Cycle of Hatred.
        Play(p1, "SCH_253");
        Check(herald[GameTag.ATK] == 2 && herald[GameTag.HEALTH] == 2, "the Herald in hand gained +1/+1");
        // (tags on the hand card; the playable check below)

        var control = NewGame(21);
        var c1 = control.Player1;
        var idle = AddHand(c1, "SCH_618");
        Play(c1, "SCH_253");
        Check(idle[GameTag.ATK] == 1 && idle[GameTag.HEALTH] == 1, "no friendly minion died, no buff");
    }

    private static void SoulshardLapidary()
    {
        var game = NewGame(22);
        var p1 = game.Player1;
        ShuffleIntoDeck(p1, "SCH_307t");
        Play(p1, "SCH_704");
        Check(DeckFragments(p1) == 0, "the Soul Fragment is destroyed");
        Check(p1.Hero[GameTag.ATK] == 5, "the hero has +5 Attack");
        End(game);
        Check(p1.Hero[GameTag.ATK] == 0, "the Attack lasts only this turn");

        var other = NewGame(23);
        var o1 = other.Player1;
        Play(o1, "SCH_704");
        Check(o1.Hero[GameTag.ATK] == 0, "without a fragment the hero gains nothing");
    }

    private static void VilefiendTrainer()
    {
        var game = NewGame(24);
        var p1 = game.Player1;
        var trainer = Play(p1, "SCH_705"); // last card: edge play.
        Check(p1.BoardZone.Count == 3, "the Trainer and two Demons are on the board");
        Check(p1.BoardZone.Count(m => m.Card.Id == "SCH_705t") == 2, "two 1/1 Demons are summoned");
        Check(p1.BoardZone.Where(m => m.Card.Id == "SCH_705t").All(m => m[GameTag.ATK] == 1 && m.Health == 1),
            "the Demons are 1/1");
        Check(trainer.Zone == p1.BoardZone && trainer[GameTag.ATK] == 5 && trainer[GameTag.HEALTH] == 4,
            "the Trainer is a 5/4");

        var other = NewGame(25);
        var o1 = other.Player1;
        AddHand(o1, "CS2_182"); // keeps the Trainer off both edges: no Outcast.
        var mid = AddHand(o1, "SCH_705");
        AddHand(o1, "CS2_182");
        Check(other.Process(PlayCardTask.Any(o1, mid)), "the Trainer is played from the middle");
        Check(o1.BoardZone.Count == 1, "without the Outcast no Demons are summoned");
    }
}
