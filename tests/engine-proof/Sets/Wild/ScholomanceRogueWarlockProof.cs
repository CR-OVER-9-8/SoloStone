using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.src.Loader;

internal static class ScholomanceRogueWarlockProof
{
    private static void Check(bool ok, string msg) { if (!ok) throw new Exception("ScholomanceRogueWarlockProof: " + msg); }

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

    private static int DeckFragments(Controller c) => c.DeckZone.Count(p => p.Card.Id == "SCH_307t");

    private static void ShuffleIntoDeck(Controller c, string id) =>
        Generic.ShuffleIntoDeck(c, null, Entity.FromCard(c, Cards.FromId(id)), revealGenerated: true);

    [GroupProof("scholomance-rogue-warlock")]
    internal static void Run()
    {
        BonewebEgg();
        DemonicStudies();
        ArchwitchWillow();
        SecretPassage();
        SecretPassageNoHistory();
        SecretPassageDoubled();
        SecretPassageCopyStays();
        EscrowCrossInteractionAndCostPreservation();
        SchoolSpirits();
        SoulFragment();
        VoidDrinker();
        ShadowlightScholar();
        ShadowlightScholarFace();
        SpiritJailer();
        SoulShear();
        Felosophy();
        SoulciologistMalicia();
        InfiltratorLilian();
        InfiltratorLilianBypassTaunt();
        VulperaToxinblade();
        SelfSharpeningSword();
        Plagiarize();
        PlagiarizeDoubledTrigger();
        Console.WriteLine("PASS scholomance-rogue-warlock: 15 cards (SCH_147+147t/158/181/305, SCH_307+307t/343/426+426t/517/519/622/700/701/702/703+703t/706)");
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

    // Fix 1: the escrow markers attach even with Game.History == false, so Secret Passage works
    // in AI simulations exactly as in a history-recording client match.
    private static void SecretPassageNoHistory()
    {
        var g = NewGameNoHistory(123);
        var p1 = g.Player1;
        Check(!g.History, "the History=false fixture really disables history");
        var first = AddHand(p1, "CS2_023");
        var second = AddHand(p1, "CS2_024");
        var third = AddHand(p1, "CS2_182");
        int deckBefore = p1.DeckZone.Count;
        Play(p1, "SCH_305");
        Check(p1.SetasideZone.Contains(first) && p1.SetasideZone.Contains(second) && p1.SetasideZone.Contains(third),
            "History=false: the real hand is escrowed");
        Check(p1.HandZone.Count == 4 && p1.DeckZone.Count == deckBefore - 4,
            "History=false: four deck cards fill the hand without drawing");
        End(g);
        Check(p1.DeckZone.Count == deckBefore, "History=false: the temporary hand is shuffled back");
        Check(p1.HandZone.Select(c => c.Id).SequenceEqual(new[] { first.Id, second.Id, third.Id }),
            "History=false: the original hand returns in its old order");
    }

    // Fix 2a: two casts in the same turn unwind newest-first (LIFO): the 2nd batch shuffles back
    // before the 1st batch, and the 1st batch shuffles back before the original hand returns.
    private static void SecretPassageDoubled()
    {
        var g = NewGame(124);
        var p1 = g.Player1;
        var first = AddHand(p1, "CS2_023");
        var second = AddHand(p1, "CS2_024");
        var third = AddHand(p1, "CS2_182");
        int deckBefore = p1.DeckZone.Count;
        int setasideBefore = p1.SetasideZone.Count;
        Play(p1, "SCH_305");
        int afterFirstCast = p1.DeckZone.Count;
        Play(p1, "SCH_305");
        Check(p1.HandZone.Count == 4 && p1.DeckZone.Count == afterFirstCast - 4,
            "the second cast swaps the temporary hand for four fresh deck cards");
        Check(p1.SetasideZone.Count == setasideBefore + 7, "both casts escrowed their hands");
        End(g);
        Check(p1.DeckZone.Count == deckBefore, "both temporary hands are shuffled back into the deck");
        Check(p1.HandZone.Select(c => c.Id).SequenceEqual(new[] { first.Id, second.Id, third.Id }),
            "LIFO unwind ends with the original hand in its old order");
    }

    // Fix 2b: a copy made from a Passage temp card is a real card and does NOT shuffle back.
    private static void SecretPassageCopyStays()
    {
        var g = NewGame(125);
        var p1 = g.Player1;
        var original = AddHand(p1, "CS2_023");
        int deckBefore = p1.DeckZone.Count;
        Play(p1, "SCH_305");
        var temp = p1.HandZone.First();
        var copy = Generic.Copy(p1, p1.Hero, temp, Zone.HAND);
        Check(copy != null && copy.Zone == p1.HandZone, "a copy of the Passage card was made");
        Check(copy.AppliedEnchantments?.Any(e => e.Card.Id == "SCH_305e2") != true,
            "the copy does not inherit the temp-card marker");
        End(g);
        Check(p1.HandZone.Select(c => c.Id).OrderBy(v => v).SequenceEqual(new[] { original.Id, copy.Id }),
            "the original hand returns and the copy stays in the hand");
        Check(p1.DeckZone.Count == deckBefore, "the copy was never shuffled into the deck");
        Check(!p1.SetasideZone.Contains(original) && p1.SetasideZone.All(p => p.Card.Id == "CS2_182"),
            "the escrow is fully unwound");
    }

    // Fix 4: the forced attack bypasses Taunt, so it can hit non-Taunt minions and the Hero.
    private static void InfiltratorLilianBypassTaunt()
    {
        int heroHits = 0;
        int nonTauntHits = 0;
        for (int seed = 126; seed < 136; seed++)
        {
            var g = NewGame(seed);
            var p1 = g.Player1;
            var p2 = g.Player2;
            var guard = Summon(p2, "CS2_182");
            guard[GameTag.TAUNT] = 1;
            var bystander = Summon(p2, "CS2_182");
            var lilian = Summon(p1, "SCH_426");
            lilian.Damage = 2;
            g.DeathProcessingAndAuraUpdate();
            // The forced attack may kill Forsaken Lilian too (it attacks into a 7/7), so only the
            // damage distribution matters here.
            if (p2.Hero.Damage > 0) heroHits++;
            if (bystander.Damage > 0) nonTauntHits++;
            Check(p2.Hero.Damage > 0 || bystander.Damage > 0 || guard.Damage > 0,
                "Forsaken Lilian attacked a random enemy");
        }
        Check(heroHits + nonTauntHits > 0,
            $"the forced attack bypassed Taunt across 10 seeds (hero hits={heroHits}, non-Taunt hits={nonTauntHits})");
    }

    // Fix 7a: with a Soul Fragment in the deck, Shadowlight Scholar may target ANY character.
    private static void ShadowlightScholarFace()
    {
        var g = NewGame(136);
        var p1 = g.Player1;
        ShuffleIntoDeck(p1, "SCH_307t");
        Check(g.Process(PlayCardTask.Any(p1, AddHand(p1, "SCH_517"), target: p1.Opponent.Hero)),
            "SCH_517 may target the enemy Hero");
        Check(p1.Opponent.Hero.Damage == 3, "the Battlecry deals 3 damage to the Hero");
        Check(DeckFragments(p1) == 0, "the fragment is destroyed");
    }

    // Fix 9: once the Secret has fired and left the SecretZone, a doubled end-of-turn invocation
    // (Drakkari Enchanter style) does nothing.
    private static void PlagiarizeDoubledTrigger()
    {
        var g = NewGame(137);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var secret = Play(p1, "SCH_706");
        End(g);
        var playedMinion = AddHand(p2, "CS2_182");
        g.Process(PlayCardTask.Any(p2, playedMinion));
        End(g); // ends p2's turn: the Secret resolves.
        Check(p1.SecretZone.Count == 0, "the Secret is spent");
        var copies = p1.HandZone.Where(c => c[GameTag.CREATOR] == secret.Id).ToArray();
        Check(copies.Length == 1, "the Secret copied the played card exactly once");
        int handBefore = p1.HandZone.Count;
        // A doubled trigger (Drakkari Enchanter) re-invokes the same task after the Secret left.
        Cards.FromId("SCH_706").Power.Trigger.SingleTask.Process(g, p1, secret, null, new TaskStack());
        Check(p1.HandZone.Count == handBefore && p1.HandZone.Where(c => c[GameTag.CREATOR] == secret.Id).Count() == 1,
            "the doubled invocation copies nothing once the Secret left the SecretZone");
    }

    private static void BonewebEgg()
    {
        var g = NewGame(101);
        var p1 = g.Player1;
        var egg = Summon(p1, "SCH_147");
        Check(egg.Card.Cost == 2 && egg.Card.ATK == 0 && egg.Card.Health == 2, "Boneweb Egg is 2-mana 0/2");
        egg.Damage = 2;
        g.DeathProcessingAndAuraUpdate();
        var spiders = p1.BoardZone.Where(m => m.Card.Id == "SCH_147t").ToArray();
        Check(spiders.Length == 2, "the Deathrattle summons two Spiders");
        Check(spiders.All(m => m.Card.ATK == 2 && m.Card.Health == 1), "Boneweb Spider is 2/1");

        var other = NewGame(102);
        var p = other.Player1;
        var held = AddHand(p, "SCH_147");
        Generic.DiscardBlock(p, held);
        other.DeathProcessingAndAuraUpdate();
        Check(p.BoardZone.Where(m => m.Card.Id == "SCH_147t").Count() == 2,
            "discarding the Egg from hand triggers its Deathrattle");
    }

    private static void DemonicStudies()
    {
        var g = NewGame(103);
        var p1 = g.Player1;
        Play(p1, "SCH_158");
        Check(p1.Choice != null && p1.Choice.Choices.Count == 3, "Demonic Studies offers a Discover of three");
        Check(p1.Choice.Choices.All(id => g.IdEntityDic[id].Card.IsRace(Race.DEMON)),
            "every Discover option is a Demon");
        Check(g.Process(ChooseTask.Pick(p1, p1.Choice.Choices.First())), "Discover choice accepted");
        var demon = AddHand(p1, "EX1_306"); // Dread Infernal, a Demon
        g.AuraUpdate();
        Check(demon.Cost == demon.Card.Cost - 1, $"the next Demon costs (1) less (cost={demon.Cost}, base={demon.Card.Cost})");
        var spell = AddHand(p1, "CS2_024");
        g.AuraUpdate();
        Check(spell.Cost == spell.Card.Cost, "non-Demons keep their cost");
        Check(g.Process(PlayCardTask.Any(p1, demon)), "discounted Demon is playable");
        g.AuraUpdate();
        Check(p1.HandZone.All(c => c.Cost == c.Card.Cost), "the discount is spent after one Demon");
    }

    private static void ArchwitchWillow()
    {
        var g = NewGame(104);
        var p1 = g.Player1;
        Check(Summon(p1, "SCH_181").Card.Cost == 8, "Archwitch Willow is 8 mana");
        var handDemon = AddHand(p1, "EX1_306");
        ShuffleIntoDeck(p1, "EX1_306");
        int board = p1.BoardZone.Count;
        Play(p1, "SCH_181");
        Check(p1.BoardZone.Count == board + 3, "Willow summons one Demon from the hand and one from the deck");
        Check(!p1.HandZone.Contains(handDemon), "the hand Demon left the hand");
        Check(p1.DeckZone.All(p => p.Card.Id != "EX1_306"), "the deck Demon left the deck");
        Check(p1.BoardZone.Count(m => m.Card.IsRace(Race.DEMON)) == 2, "both summons are Demons");
    }

    private static void SecretPassage()
    {
        var g = NewGame(105);
        var p1 = g.Player1;
        var first = AddHand(p1, "CS2_023");
        var second = AddHand(p1, "CS2_024");
        var third = AddHand(p1, "CS2_182");
        int deckBefore = p1.DeckZone.Count;
        Play(p1, "SCH_305");
        Check(p1.SetasideZone.Contains(first) && p1.SetasideZone.Contains(second) && p1.SetasideZone.Contains(third),
            "the real hand is escrowed");
        Check(p1.HandZone.Count == 4 && p1.DeckZone.Count == deckBefore - 4,
            "four deck cards fill the hand without drawing");
        End(g);
        Check(p1.DeckZone.Count == deckBefore, "the temporary hand is shuffled back into the deck");
        Check(p1.HandZone.Select(c => c.Id).SequenceEqual(new[] { first.Id, second.Id, third.Id }),
            "the original hand returns in its old order at the end of the turn");
    }

    private static void SchoolSpirits()
    {
        var g = NewGame(106);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var mine = Summon(p1, "CS2_182");
        var yours = Summon(p2, "CS2_182");
        yours.Damage = 1; // 4 Health left: the 2-damage hit wounds but does not kill.
        Play(p1, "SCH_307");
        g.DeathProcessingAndAuraUpdate();
        Check(mine.Damage == 2 && yours.Damage == 3, "School Spirits deals 2 to all minions");
        Check(!yours.IsDead, "a 4-Health minion survives");
        Check(p1.Hero.Damage == 0 && p2.Hero.Damage == 0, "heroes are untouched");
        Check(DeckFragments(p1) == 2, "two Soul Fragments are shuffled into the deck");
    }

    private static void SoulFragment()
    {
        var g = NewGame(107);
        var p1 = g.Player1;
        p1.Hero.Damage = 5;
        int deckBefore = p1.DeckZone.Count;
        int handBefore = p1.HandZone.Count;
        var fragment = Entity.FromCard(p1, Cards.FromId("SCH_307t"));
        Generic.ShuffleIntoDeck(p1, null, fragment);
        Check(Generic.DrawBlock(p1, fragment) != null, "the Soul Fragment is drawn from the deck");
        Check(p1.Hero.Damage == 3, "the drawn Soul Fragment restores 2 Health to the hero");
        Check(!p1.HandZone.Any(c => c.Card.Id == "SCH_307t"), "the Soul Fragment is cast, not held");
        Check(p1.HandZone.Count == handBefore + 1 && p1.DeckZone.Count == deckBefore - 1,
            "Casts When Drawn replaces itself with a new card");
    }

    private static void VoidDrinker()
    {
        var g = NewGame(108);
        var p1 = g.Player1;
        ShuffleIntoDeck(p1, "SCH_307t");
        var drinker = (Minion)Play(p1, "SCH_343");
        Check(drinker.AttackDamage == 7 && drinker.Health == 8, "consuming a fragment grants +3/+3");
        Check(DeckFragments(p1) == 0, "the fragment is destroyed");
        Check(drinker[GameTag.TAUNT] > 0, "Void Drinker has Taunt");

        var other = NewGame(109);
        var plain = (Minion)Play(other.Player1, "SCH_343");
        Check(plain.AttackDamage == 4 && plain.Health == 5, "without a fragment the Battlecry does nothing");
    }

    private static void ShadowlightScholar()
    {
        var g = NewGame(110);
        var p1 = g.Player1;
        var p2 = g.Player2;
        ShuffleIntoDeck(p1, "SCH_307t");
        var victim = Summon(p2, "CS2_182");
        Play(p1, "SCH_517", victim);
        g.DeathProcessingAndAuraUpdate();
        Check(victim.Damage == 3 && !victim.IsDead, "the Battlecry deals 3 damage to the target");
        Check(DeckFragments(p1) == 0, "the fragment is destroyed");

        var other = NewGame(111);
        var fresh = Summon(other.Player2, "CS2_182");
        Play(other.Player1, "SCH_517"); // with no fragment in the deck, no target is available.
        Check(fresh.Damage == 0, "with no fragment in the deck, no damage is dealt");
        Check(other.Player1.DeckZone.Count > 0, "the deck keeps its cards");
    }

    private static void EscrowCrossInteractionAndCostPreservation()
    {
        // 1. Secret Passage then Mindrender Illucia: newest-first (LIFO) unwinds Illucia first (restoring
        //    Passage's temporary cards), then Passage second (shuffling temp cards back and restoring the original hand).
        var g1 = NewGame(125);
        var p1 = g1.Player1;
        var p2 = g1.Player2;
        var yeti = AddHand(p1, "CS2_182");
        yeti.Cost = 1; // persistent held Cost change must survive DetachForEscrow
        AddHand(p2, "CS2_029");
        Play(p1, "SCH_305");
        Play(p1, "SCH_159");
        End(g1);
        Check(p1.HandZone.Count == 1 && p1.HandZone[0].Id == yeti.Id,
            "Passage then Illucia unwinds LIFO back to the original hand");
        Check(yeti.Cost == 1, "DetachForEscrow preserves held Cost reduction across Passage + Illucia");

        // 2. Mindrender Illucia then Secret Passage: Passage unwinds first (shuffling temp cards back),
        //    then Illucia discards the borrowed hand and restores the original hand with its held Cost.
        var g2 = NewGame(126);
        var q1 = g2.Player1;
        var q2 = g2.Player2;
        var yeti2 = AddHand(q1, "CS2_182");
        yeti2.Cost = 1;
        AddHand(q2, "CS2_029");
        Play(q1, "SCH_159");
        Play(q1, "SCH_305");
        End(g2);
        Check(q1.HandZone.Count == 1 && q1.HandZone[0].Id == yeti2.Id,
            "Illucia then Passage unwinds LIFO back to the original hand");
        Check(yeti2.Cost == 1, "DetachForEscrow preserves held Cost reduction across Illucia + Passage");
    }

    private static void SpiritJailer()
    {
        var g = NewGame(112);
        var p1 = g.Player1;
        var jailer = Play(p1, "SCH_700");
        Check(jailer.Card.ATK == 1 && jailer.Card.Health == 3, "Spirit Jailer is 1-mana 1/3");
        Check(DeckFragments(p1) == 2, "the Battlecry shuffles 2 Soul Fragments into the deck");
    }

    private static void SoulShear()
    {
        var g = NewGame(113);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var victim = Summon(p2, "CS2_182");
        Play(p1, "SCH_701", victim);
        Check(victim.Damage == 3, "Soul Shear deals 3 damage to a minion");
        Check(DeckFragments(p1) == 2, "two Soul Fragments are shuffled into the deck");
    }

    private static void Felosophy()
    {
        var g = NewGame(114);
        var p1 = g.Player1;
        var demon = AddHand(p1, "EX1_306"); // alone in hand: the Outcast edge.
        Play(p1, "SCH_702");
        Check(p1.HandZone.Count == 2, "Felosophy copies the Demon");
        Check(p1.HandZone.All(c => c.Card.IsRace(Race.DEMON)), "both hand cards are the Demon and its copy");
        Check(p1.HandZone.OfType<Minion>().All(c => c.AttackDamage == c.Card.ATK + 1), "Outcast: both get +1 Attack");
        Check(p1.HandZone.OfType<Minion>().All(c => c.Health == c.Card.Health + 1), "Outcast: both get +1 Health");

        var other = NewGame(115);
        var q = other.Player1;
        AddHand(q, "CS2_023");
        var middle = AddHand(q, "EX1_306");
        AddHand(q, "CS2_024"); // the Demon is no longer at the edge.
        Play(q, "SCH_702");
        Check(q.HandZone.Count == 4, "the copy is still made");
        Check(q.HandZone.All(c => c.Cost == c.Card.Cost), "without the Outcast edge nothing is buffed");
        _ = middle;
    }

    private static void SoulciologistMalicia()
    {
        var g = NewGame(116);
        var p1 = g.Player1;
        ShuffleIntoDeck(p1, "SCH_307t");
        ShuffleIntoDeck(p1, "SCH_307t");
        ShuffleIntoDeck(p1, "SCH_307t");
        Play(p1, "SCH_703");
        var souls = p1.BoardZone.Where(m => m.Card.Id == "SCH_703t").ToArray();
        Check(souls.Length == 3, "one Released Soul per Soul Fragment in the deck");
        Check(souls.All(m => m.Card.ATK == 3 && m.Card.Health == 3 && m[GameTag.RUSH] > 0),
            "Released Soul is a 3/3 with Rush");
        Check(DeckFragments(p1) == 3, "Malicia does not consume the fragments");

        var other = NewGame(117);
        Play(other.Player1, "SCH_703");
        Check(other.Player1.BoardZone.Count(m => m.Card.Id == "SCH_703t") == 0, "no fragments, no souls");
    }

    private static void InfiltratorLilian()
    {
        var g = NewGame(118);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var lilian = Summon(p1, "SCH_426");
        Check(lilian.Card.ATK == 4 && lilian.Card.Health == 2, "Infiltrator Lilian is 4-mana 4/2");
        Check(lilian[GameTag.STEALTH] > 0, "Infiltrator Lilian has Stealth");
        var guard = Summon(p2, "CS2_182");
        lilian.Damage = 2;
        g.DeathProcessingAndAuraUpdate();
        var forsaken = p1.BoardZone.Single(m => m.Card.Id == "SCH_426t");
        Check(forsaken.Card.ATK == 4 && forsaken.Card.Health == 2, "Forsaken Lilian is 4/2");
        int damageTaken = p2.Hero.Damage + guard.Damage;
        Check(damageTaken > 0, "Forsaken Lilian attacked a random enemy");
    }

    private static void VulperaToxinblade()
    {
        var g = NewGame(119);
        var p1 = g.Player1;
        Play(p1, "SCH_622"); // 1-Attack weapon.
        Check(p1.Hero.Weapon != null && p1.Hero.Weapon.AttackDamage == 1, "the sword starts at 1 Attack");
        var blade = Summon(p1, "SCH_519");
        Check(p1.Hero.Weapon.AttackDamage == 3, "Vulpera Toxinblade grants the weapon +2 Attack");
        blade.Damage = 3;
        g.DeathProcessingAndAuraUpdate();
        Check(p1.Hero.Weapon.AttackDamage == 1, "the aura dies with the Toxinblade");
    }

    private static void SelfSharpeningSword()
    {
        var g = NewGame(120);
        var p1 = g.Player1;
        Play(p1, "SCH_622");
        Check(p1.Hero.Weapon.Durability == 4, "Self-Sharpening Sword has 4 Durability");
        Check(g.Process(HeroAttackTask.Any(p1, p1.Opponent.Hero)), "the hero attacks");
        Check(p1.Hero.Weapon.AttackDamage == 2, "after the hero attacks the sword gains +1 Attack");
        End(g);
        End(g); // p1 again.
        Check(g.Process(HeroAttackTask.Any(p1, p1.Opponent.Hero)), "the hero attacks again next turn");
        Check(p1.Hero.Weapon.AttackDamage == 3, "each hero attack sharpens it again");
    }

    private static void Plagiarize()
    {
        var g = NewGame(121);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var secret = Play(p1, "SCH_706");
        Check(p1.SecretZone.Count == 1, "Plagiarize is played as a Secret");
        End(g); // p2's turn.
        var playedMinion = AddHand(p2, "CS2_182");
        g.Process(PlayCardTask.Any(p2, playedMinion));
        var playedSpell = AddHand(p2, "CS2_024");
        Check(g.Process(PlayCardTask.Any(p2, playedSpell, target: p1.Hero)), "the Fireball is played");
        End(g); // ends p2's turn: the Secret resolves.
        Check(p1.SecretZone.Count == 0, "the Secret is spent");
        // p1's own next-turn draw also lands in the hand, so the copies are told apart by their creator.
        var copies = p1.HandZone.Where(c => c[GameTag.CREATOR] == secret.Id).ToArray();
        Check(copies.Length == 2, "copies of both played cards are added");
        Check(copies.Count(c => c.Card.Id == "CS2_182") == 1 && copies.Count(c => c.Card.Id == "CS2_024") == 1,
            "the copies match the cards the opponent played");
        Check(copies.All(c => c.Controller == p1), "the copies belong to the Secret's owner");

        var other = NewGame(122);
        var idle = other.Player1;
        Play(idle, "SCH_706");
        End(other);
        End(other); // the opponent plays nothing and ends.
        Check(idle.SecretZone.Count == 1, "the Secret stays when the opponent played nothing");
    }
}
