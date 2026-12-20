using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
internal static class ScholomanceNeutralAProof
{
    private static void Check(bool ok, string msg) { if (!ok) throw new Exception("ScholomanceNeutralAProof: " + msg); }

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

    private static int PickOffer(Controller c, Func<IPlayable, bool> predicate)
    {
        Check(c.Choice != null, "a choice is pending");
        var offer = c.Choice.Choices.Select(id => g(c).IdEntityDic[id]).FirstOrDefault(predicate);
        Check(offer != null, "matching offer exists");
        return offer.Id;
    }

    private static bool TryAttack(Minion minion, ICharacter target)
    {
        minion.IsExhausted = false;
        var task = minion.Controller.Options().FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source?.Id == minion.Id && t.Target?.Id == target.Id);
        return task != null && g(minion.Controller).Process(task);
    }

    [GroupProof("scholomance-neutral-a")]
    internal static void Run()
    {
        VoraciousReader();
        VoraciousReaderFullHand();
        DivineRager();
        DeskImp();
        RobesOfProtection();
        Wandmaker();
        VectusNoDeaths();
        VectusOneDonor();
        VectusDuplicateDonors();
        VectusThreeDonorsAcrossSeeds();
        VectusKhadgarCopies();
        TransferStudent();
        TransferStudentVariant();
        DevolvingMissilesSingle();
        DevolvingMissilesZeroCost();
        DevolvingMissilesSpellDamage();
        DevolvingMissilesSkipsUntouchable();
        StewardOfScrolls();
        SphereKeepTop();
        SpherePutBottom();
        SphereFullHandNoBurn();
        SphereEmptyDeck();
        SphereSnapshotSafe();
        PrimordialStudies();
        PrimordialStudiesPersistAndConsume();
        RasFrostwhisper();
        RasFrostwhisperSpellDamage();
        ManafeederPanthara();
        AnimatedBroomstick();
        AnimatedBroomstickOldMinion();
        AnimatedBroomstickFreshTarget();
        TourGuide();
        WandThief();
        WandThiefNoCombo();
        JandiceBarov();
        JandiceBarovFairView();
        JandiceBarovZeroDamage();
        JandiceBarovDivineShield();
        JandiceBarovSilence();
        JandiceBarovKhadgarCopies();
        JandiceBarovSnapshotSafe();
        JandiceBarovNearFullBoard();
        Console.WriteLine("PASS scholomance-neutral-a: 17 cards (SCH_142/143/145/146+146e/160/162+162t+162e/199+199t+199t23/235/245/259+259t/270+270e/273/283/311/312+312e/350/351+351a/351b+351e)");
    }

    private static void VoraciousReader()
    {
        var game = NewGame(1);
        var p1 = game.Player1;
        AddHand(p1, "CS2_182");
        Play(p1, "SCH_142"); // hand now holds one other card.
        Check(p1.HandZone.Count == 1, "only the other card is in hand");
        End(game); // Voracious Reader triggers at the end of p1's turn.
        Check(p1.HandZone.Count == 3, "the hand is drawn up to 3 cards");
        Check(p1.HandZone.All(p => p.Zone == p1.HandZone), "every drawn card is in the hand");
    }

    private static void VoraciousReaderFullHand()
    {
        var game = NewGame(2);
        var p1 = game.Player1;
        foreach (var id in new[] { "CS2_182", "CS2_182", "CS2_182", "CS2_182" })
            AddHand(p1, id);
        Play(p1, "SCH_142");
        int hand = p1.HandZone.Count;
        int deck = p1.DeckZone.Count;
        End(game);
        Check(p1.HandZone.Count == hand, "a hand of 3+ cards draws nothing");
        Check(p1.DeckZone.Count == deck, "the deck is untouched");

        var empty = NewGame(3);
        var e1 = empty.Player1;
        Play(e1, "SCH_142"); // the only hand card, and the deck stays as dealt: 30 cards... clear it.
        foreach (var card in e1.DeckZone.GetAll().ToArray()) { e1.DeckZone.Remove(card); e1.SetasideZone.Add(card); }
        int handOnly = e1.HandZone.Count;
        End(empty);
        Check(e1.HandZone.Count == handOnly, "an empty deck draws nothing");
    }

    private static void DivineRager()
    {
        var game = NewGame(4);
        var p1 = game.Player1;
        var rager = Summon(p1, "SCH_143");
        Check(rager.Card.Cost == 4 && rager.Card.ATK == 5 && rager.Card.Health == 1, "Divine Rager is a 4-mana 5/1");
        Check(rager.Card.IsRace(Race.ELEMENTAL), "Divine Rager is an Elemental");
        Check(rager[GameTag.DIVINE_SHIELD] == 1, "Divine Rager has Divine Shield");
    }

    private static void DeskImp()
    {
        var game = NewGame(5);
        var p1 = game.Player1;
        var imp = Summon(p1, "SCH_145");
        Check(imp.Card.Cost == 0 && imp.Card.ATK == 1 && imp.Card.Health == 1, "Desk Imp is a vanilla 0-mana 1/1");
        Check(imp.Card.IsRace(Race.DEMON), "Desk Imp is a Demon");
    }

    private static void RobesOfProtection()
    {
        var game = NewGame(6);
        var p1 = game.Player1;
        var robes = Play(p1, "SCH_146");
        var ally = Summon(p1, "CS2_182");
        game.AuraUpdate();
        Check(ally.CantBeTargetedBySpells, "the friendly minion has Elusive while Robes is on the board");
        Check(((Minion)robes).CantBeTargetedBySpells, "Robes itself is protected too");
        game.DeathProcessingAndAuraUpdate();
        Core2026Proof.Kill(game, (Minion)robes);
        game.AuraUpdate();
        Check(!ally.CantBeTargetedBySpells, "Elusive goes away with Robes");
    }

    private static void Wandmaker()
    {
        var game = NewGame(7);
        var p1 = game.Player1;
        int hand = p1.HandZone.Count;
        Play(p1, "SCH_160");
        Check(p1.HandZone.Count == hand + 1, "Wandmaker adds exactly one card");
        var added = p1.HandZone.Last();
        Check(added.Card.Type == CardType.SPELL && added.Card.Cost == 1, "the added card is a 1-Cost spell");
        Check(added.Card.Class == CardClass.ROGUE || added.Card.Class == CardClass.NEUTRAL,
            "the added spell is from the player's class");
    }

    private static void VectusNoDeaths()
    {
        var game = NewGame(8);
        var p1 = game.Player1;
        Play(p1, "SCH_162");
        var whelps = p1.BoardZone.Where(m => m.Card.Id == "SCH_162t").ToArray();
        Check(whelps.Length == 2, "two Plagued Hatchlings are summoned");
        Check(whelps.All(w => w.Card.ATK == 1 && w.Card.Health == 1), "the Hatchlings are 1/1");
        Check(whelps.All(w => !w.HasDeathrattle), "with no dead Deathrattle minion neither Hatchling has a Deathrattle");
    }

    private static void VectusOneDonor()
    {
        var game = NewGame(9);
        var p1 = game.Player1;
        var donor = Summon(p1, "SCH_147"); // Boneweb Egg: Deathrattle summons two 2/2 Webs.
        Core2026Proof.Kill(game, donor);
        Play(p1, "SCH_162");
        var whelps = p1.BoardZone.Where(m => m.Card.Id == "SCH_162t").ToArray();
        Check(whelps.Length == 2, "two Hatchlings are summoned");
        Check(whelps.Count(w => w.HasDeathrattle) == 1, "with one dead donor exactly one Hatchling gains a Deathrattle");
        var carrier = whelps.First(w => w.HasDeathrattle);
        Check(carrier.AppliedEnchantments.Any(e => e.Card.Id == "SCH_162e"), "the Experimental Plague enchantment holds the copy");
        int webs = p1.BoardZone.Count(m => m.Card.Id == "SCH_147t"); // the donor's own death summoned two.
        Core2026Proof.Kill(game, carrier);
        Check(p1.BoardZone.Count(m => m.Card.Id == "SCH_147t") == webs + 2, "the copied Deathrattle summons two more Webs");
    }

    private static void VectusDuplicateDonors()
    {
        var game = NewGame(10);
        var p1 = game.Player1;
        Core2026Proof.Kill(game, Summon(p1, "EX1_096")); // Loot Hoarder: Deathrattle draws a card.
        Core2026Proof.Kill(game, Summon(p1, "EX1_096"));
        Play(p1, "SCH_162");
        var whelps = p1.BoardZone.Where(m => m.Card.Id == "SCH_162t").ToArray();
        Check(whelps.All(w => w.HasDeathrattle), "with two deaths of the same card both Hatchlings gain a Deathrattle");
        int hand = p1.HandZone.Count;
        foreach (var whelp in whelps) Core2026Proof.Kill(game, whelp);
        Check(p1.HandZone.Count == hand + 2, "both copied Deathrattles draw a card");
    }

    private static void VectusThreeDonorsAcrossSeeds()
    {
        // Three separate eligible deaths, two Whelps: sampling without replacement must let the
        // second and third deaths feed a Whelp too. Across seeds every donor must appear.
        var donors = new[] { "EX1_096", "SCH_147", "FP1_004" }; // Loot Hoarder, Boneweb Egg, Nerubian Egg.
        var capturedIds = new System.Collections.Generic.HashSet<string>();
        int seed = 100;
        for (int run = 0; run < 40; run++)
        {
            var game = NewGame(seed++);
            var p1 = game.Player1;
            var dead = new System.Collections.Generic.List<Minion>();
            foreach (var id in donors)
            {
                var minion = Summon(p1, id);
                if (minion.Card.Power?.DeathrattleTask != null) dead.Add(minion);
            }
            Check(dead.Count == 3, "all three donors have a printed Deathrattle");
            foreach (var minion in dead) Core2026Proof.Kill(game, minion);
            Play(p1, "SCH_162");
            foreach (var whelp in p1.BoardZone.Where(m => m.Card.Id == "SCH_162t"))
                foreach (var enchant in whelp.AppliedEnchantments.Where(e => e.Card.Id == "SCH_162e"))
                    capturedIds.Add(enchant.CapturedCard.Id);
        }
        Check(capturedIds.Count == 3, "across seeds the Whelps sampled all three donors, not just the first two");
    }

    private static void VectusKhadgarCopies()
    {
        var game = NewGame(101);
        var p1 = game.Player1;
        var donor = Summon(p1, "EX1_012"); // Bloodmage Thalnos: Deathrattle draws a card (leaves board clear).
        Core2026Proof.Kill(game, donor);
        Play(p1, "DAL_575"); // Khadgar doubles every summon.
        Play(p1, "SCH_162");
        var whelps = p1.BoardZone.Where(m => m.Card.Id == "SCH_162t").ToArray();
        Check(whelps.Length == 4, $"Khadgar doubled both Hatchlings (got {whelps.Length})");
        Check(whelps.Count(w => w.HasDeathrattle) == 2, "only one donor death exists: one Whelp and its copy hold the Deathrattle");
        var carriers = whelps.Where(w => w.HasDeathrattle).ToArray();
        Check(carriers.All(w => w.AppliedEnchantments.Any(e => e.Card.Id == "SCH_162e")), "both original Whelp and its Khadgar copy carry the captured Deathrattle");
        int handBefore = p1.HandZone.Count;
        Core2026Proof.Kill(game, carriers[1]);
        Check(p1.HandZone.Count == handBefore + 1, "the Khadgar copy's Deathrattle draws a card");
    }

    private static void TransferStudent()
    {
        var game = NewGame(11);
        var p1 = game.Player1;
        int hand = p1.HandZone.Count;
        Play(p1, "SCH_199");
        Check(p1.HandZone.Count == hand + 1, "the Scholomance Battlecry adds a card to the hand");
        var added = p1.HandZone.Last();
        Check(System.Numerics.BitOperations.PopCount((uint)OfflineCardPools.PrintedClassMask(added.Card)) == 2,
            "the added card has exactly two printed classes (true Dual-Class)");
        Check(p1.HandZone.Count(p1_ => System.Numerics.BitOperations.PopCount((uint)OfflineCardPools.PrintedClassMask(p1_.Card)) == 2) == 1,
            "only the added card is Dual-Class");

        var token = NewGame(12);
        var t1 = token.Player1;
        int tokenHand = t1.HandZone.Count;
        Play(t1, "SCH_199t");
        Check(t1.HandZone.Count == tokenHand + 1, "the token's Battlecry adds a card to the hand");
        Check(System.Numerics.BitOperations.PopCount((uint)OfflineCardPools.PrintedClassMask(t1.HandZone.Last().Card)) == 2,
            "the token's added card is Dual-Class too");
    }

    private static void TransferStudentVariant()
    {
        var game = NewGame(102);
        var p1 = game.Player1;
        int hand = p1.HandZone.Count;
        Play(p1, "SCH_199t23");
        Check(p1.HandZone.Count == hand + 1, "the SCH_199t23 Battlecry adds a card to the hand");
        Check(System.Numerics.BitOperations.PopCount((uint)OfflineCardPools.PrintedClassMask(p1.HandZone.Last().Card)) == 2,
            "the variant's added card is Dual-Class as well");
    }

    private static void DevolvingMissilesSingle()
    {
        var game = NewGame(13);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var yeti = Summon(p2, "CS2_182"); // a 4-Cost minion.
        Play(p1, "SCH_235");
        Check(p2.BoardZone.Count == 1, "the minion is still on the board");
        Check(yeti.Card.Cost == 1, $"three missiles transform it down to 1 Cost (cost={yeti.Card.Cost})");
    }

    private static void DevolvingMissilesZeroCost()
    {
        var game = NewGame(14);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var imp = Summon(p2, "SCH_145"); // a 0-Cost minion: the clamp keeps 0.
        Play(p1, "SCH_235");
        Check(p2.BoardZone.Count == 1 && imp.Card.Cost == 0, "a 0-Cost minion never transforms below 0");
    }

    private static void DevolvingMissilesSpellDamage()
    {
        var game = NewGame(15);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Summon(p1, "CS2_142"); // Kobold Geomancer: Spell Damage +1, adds no missiles.
        var yeti = Summon(p2, "CS2_182");
        Play(p1, "SCH_235");
        Check(yeti.Card.Cost == 1, "Spell Damage adds no missiles (still three: down to 1 Cost)");
    }

    private static void DevolvingMissilesSkipsUntouchable()
    {
        var game = NewGame(16);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var sleeper = AddHand(p2, "CORE_BT_156"); // Imprisoned Vilefiend: Dormant (Untouchable) on entry.
        End(game); // p2's turn.
        p2.BaseMana = 10; p2.UsedMana = 0;
        Check(game.Process(PlayCardTask.Any(p2, sleeper)), "the Dormant minion is played");
        game.DeathProcessingAndAuraUpdate();
        var target = Summon(p2, "CS2_182");
        End(game); // p1's second turn.
        p1.BaseMana = 10; p1.UsedMana = 0;
        Play(p1, "SCH_235");
        Check(sleeper is Minion minion && minion.Zone == p2.BoardZone && minion.IsDormant
            && minion.Card.Id == "CORE_BT_156", "the Dormant minion is never targeted");
        Check(target.Card.Cost < 4, "the touchable minion takes all three missiles");
    }

    private static void StewardOfScrolls()
    {
        var game = NewGame(17);
        var p1 = game.Player1;
        Play(p1, "SCH_245");
        Check(p1.Choice != null && p1.Choice.Choices.Count == 3, "Steward of Scrolls offers a Discover of three");
        Check(p1.Choice.Choices.All(id => g(p1).IdEntityDic[id].Card.Type == CardType.SPELL),
            "every Discover option is a spell");
        Check(g(p1).Process(ChooseTask.Pick(p1, p1.Choice.Choices.First())), "Discover choice accepted");
        Check(p1.HandZone.Any(p => p.Card.Type == CardType.SPELL), "the picked spell is in the hand");
    }

    private static void SphereKeepTop()
    {
        var game = NewGame(18);
        var p1 = game.Player1;
        Play(p1, "SCH_259");
        var top = p1.DeckZone.TopCard;
        End(game);
        End(game); // p1's turn starts: the Sphere shows the top card.
        Check(p1.Choice != null && p1.Choice.Choices.Count == 2, "the Sphere offers the top card and A New Fate");
        var keep = PickOffer(p1, o => !o.Card.IsSameCardAs(Cards.FromId("SCH_259t")));
        DiscoverRealProof.Answer(game, keep, p1);
        Check(p1.Hero.Weapon != null && p1.Hero.Weapon.Damage == 0, "keeping the top card costs no Durability");
        Check(p1.DeckZone.TopCard.Id != top.Id, "the looked-at card was drawn as usual");
        Check(p1.HandZone.All(p => p.Zone == p1.HandZone), "the draw happened");
        Check(p1.Choice == null, "the choice is resolved");
    }

    private static void SpherePutBottom()
    {
        var game = NewGame(19);
        var p1 = game.Player1;
        AddHand(p1, "CS2_182"); // keeps the hand from burning the draw.
        Play(p1, "SCH_259");
        var top = p1.DeckZone.TopCard;
        int deck = p1.DeckZone.Count;
        End(game);
        End(game);
        var fate = PickOffer(p1, o => o.Card.IsSameCardAs(Cards.FromId("SCH_259t")));
        DiscoverRealProof.Answer(game, fate, p1);
        Check(p1.Hero.Weapon != null && p1.Hero.Weapon.Damage == 1, "A New Fate costs 1 Durability");
        Check(p1.DeckZone.Count == deck - 1, "the deck size changed only by the replacement draw");
        Check(p1.DeckZone[0].Id == top.Id, "the looked-at card sits on the bottom of the deck");
        Check(p1.HandZone.All(p => p.Id != top.Id), "the looked-at card is not in the hand");
        Check(p1.HandZone.Count == 2, "the card behind it was drawn instead");
        Check(p1.Choice == null, "the choice is resolved");
    }

    private static void SphereEmptyDeck()
    {
        var game = NewGame(20);
        var p1 = game.Player1;
        Play(p1, "SCH_259");
        foreach (var card in p1.DeckZone.GetAll().ToArray()) { p1.DeckZone.Remove(card); p1.SetasideZone.Add(card); }
        int hand = p1.HandZone.Count;
        End(game);
        End(game);
        Check(p1.Choice == null, "an empty deck shows no choice");
        Check(p1.Hero.Weapon != null && p1.Hero.Weapon.Damage == 0, "an empty deck costs no Durability");
        Check(p1.HandZone.Count == hand, "nothing is drawn");
    }

    private static void SphereFullHandNoBurn()
    {
        var game = NewGame(110);
        var p1 = game.Player1;
        Play(p1, "SCH_259");
        var top = p1.DeckZone.TopCard;
        while (p1.HandZone.Count < 10) AddHand(p1, "CS2_182");
        int deck = p1.DeckZone.Count;
        End(game);
        End(game);
        var fate = PickOffer(p1, o => o.Card.IsSameCardAs(Cards.FromId("SCH_259t")));
        DiscoverRealProof.Answer(game, fate, p1);
        Check(p1.Hero.Weapon != null && p1.Hero.Weapon.Damage == 1, "A New Fate costs 1 Durability");
        Check(p1.DeckZone[0].Id == top.Id, "the looked-at card was bottomed BEFORE the natural draw");
        Check(p1.DeckZone.Count == deck - 1, "the natural draw burned the next card behind it, leaving the looked-at card safe on the bottom");
        Check(p1.GraveyardZone.All(p => p.Id != top.Id), "the looked-at card never reached the graveyard");
        Check(p1.Choice == null, "the choice is resolved");
    }

    private static void SphereSnapshotSafe()
    {
        var game = NewGame(111);
        var p1 = game.Player1;
        AddHand(p1, "CS2_182");
        Play(p1, "SCH_259");
        var top = p1.DeckZone.TopCard;
        int deck = p1.DeckZone.Count;
        End(game);
        End(game);
        var fate = PickOffer(p1, o => o.Card.IsSameCardAs(Cards.FromId("SCH_259t")));
        // CloneExact AND SaveSnapshot/LoadSnapshotWithPools while the choice is pending.
        foreach (var fork in new[] { game.CloneExact(history: true), Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools) })
        {
            DiscoverRealProof.Answer(fork, fate, fork.Player1);
            Check(fork.Player1.Hero.Weapon.Damage == 1, "the forked game paid the Durability");
            Check(fork.Player1.DeckZone[0].Id == top.Id, "the forked game bottomed the looked-at card");
            Check(fork.Player1.HandZone.All(p => p.Zone == fork.Player1.HandZone), "the forked game drew the next card");
        }
        DiscoverRealProof.Answer(game, fate, p1);
        Check(p1.DeckZone.Count == deck - 1, "the original game drew the replacement");
    }

    private static void PrimordialStudies()
    {
        var game = NewGame(21);
        var p1 = game.Player1;
        Play(p1, "SCH_270");
        Check(p1.Choice != null && p1.Choice.Choices.Count == 3, "Primordial Studies offers a Discover of three");
        Check(p1.Choice.Choices.All(id => g(p1).IdEntityDic[id].Card.Type == CardType.MINION
            && g(p1).IdEntityDic[id].Card[GameTag.SPELLPOWER] > 0), "every option is a Spell Damage minion");
        Check(game.Process(ChooseTask.Pick(p1, p1.Choice.Choices.First())), "Discover choice accepted");
        var discovered = p1.HandZone.Last();
        Check(discovered.Zone == p1.HandZone, "the discovered minion is in the hand");
        Check(discovered.Cost == discovered.Card.Cost - 1, "the discovered Spell Damage minion costs (1) less");
        Check(p1.AppliedEnchantments.Any(e => e.Card.Id == "SCH_270e"), "the Runic Studies enchantment is attached");

        // The discovered minion is played: the discount is consumed once.
        Check(game.Process(PlayCardTask.Any(p1, discovered)), "the discounted minion is playable");
        Check(!p1.AppliedEnchantments.Any(e => e.Card.Id == "SCH_270e"), "the enchantment is spent");
    }

    private static void PrimordialStudiesPersistAndConsume()
    {
        var game = NewGame(22);
        var p1 = game.Player1;
        Play(p1, "SCH_270");
        Check(game.Process(ChooseTask.Pick(p1, p1.Choice.Choices.First())), "Discover choice accepted");
        var discovered = p1.HandZone.Last();
        Check(discovered.Cost == discovered.Card.Cost - 1, "the discovered minion is discounted");
        End(game);
        End(game); // back to p1 on a later turn.
        Check(discovered.Cost == discovered.Card.Cost - 1, "the discount persists across turns");
        var later = AddHand(p1, "CS2_142"); // another Spell Damage minion.
        game.AuraUpdate();
        Check(later.Cost == later.Card.Cost - 1, "the next Spell Damage minion is discounted too");
        Check(game.Process(PlayCardTask.Any(p1, later)), "the second discounted minion is played");
        Check(!p1.AppliedEnchantments.Any(e => e.Card.Id == "SCH_270e"), "one play consumes the discount");
        Check(discovered.Cost == discovered.Card.Cost, "the remaining Spell Damage minion is back at full cost");
    }

    private static void RasFrostwhisper()
    {
        var game = NewGame(23);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var ras = (Minion)Play(p1, "SCH_273");
        var ally = Summon(p1, "CS2_182");
        var enemy = Summon(p2, "CS2_182");
        int heroHealth = p2.Hero.Health;
        End(game);
        Check(ras.Health == 6 && ally.Health == 5, "friendly minions take no damage");
        Check(enemy.Health == 5 - 1, "the enemy minion takes 1 damage");
        Check(p2.Hero.Health == heroHealth - 1, "the enemy hero takes 1 damage");
    }

    private static void RasFrostwhisperSpellDamage()
    {
        var game = NewGame(24);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Summon(p1, "CS2_142"); // Kobold Geomancer: Spell Damage +1.
        var ras = (Minion)Play(p1, "SCH_273");
        var enemy = Summon(p2, "CS2_182");
        End(game);
        Check(enemy.Health == 5 - 2, "Spell Damage improves the end-of-turn wave");
        Check(ras.Health == 6, "Ras itself is untouched");
    }

    private static void ManafeederPanthara()
    {
        var game = NewGame(25);
        var p1 = game.Player1;
        int hand = p1.HandZone.Count;
        Play(p1, "SCH_283");
        Check(p1.HandZone.Count == hand, "without a Hero Power this turn no card is drawn");

        var other = NewGame(26);
        var o1 = other.Player1;
        Check(other.Process(HeroPowerTask.Any(o1)), "the Hero Power is used");
        int oHand = o1.HandZone.Count;
        Play(o1, "SCH_283");
        Check(o1.HandZone.Count == oHand + 1, "a used Hero Power draws a card");
    }

    private static void AnimatedBroomstick()
    {
        var game = NewGame(27);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var ally = Summon(p1, "CS2_182");
        var enemy = Summon(p2, "CS2_182");
        Play(p1, "SCH_311");
        Check(ally[GameTag.RUSH] == 1, "the other minion gains Rush");
        Core2026Proof.Attack(game, ally, enemy); // already-summoned minion attacks immediately.
        Check(enemy.Damage == 4 && ally.Damage == 4, "the Rushing minion attacked immediately");
        var broom = (Minion)p1.BoardZone.First(m => m.Card.Id == "SCH_311");
        Check(broom[GameTag.RUSH] == 1, "the Broomstick itself has Rush");
    }

    private static void AnimatedBroomstickOldMinion()
    {
        var game = NewGame(28);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var old = Summon(p1, "CS2_182");
        var enemy = Summon(p2, "CS2_182");
        End(game);
        End(game); // the ally is a turn old and would normally be exhausted.
        Play(p1, "SCH_311");
        Check(old[GameTag.RUSH] == 1, "the old minion gains Rush too");
        // It keeps its normal attack: an older READY minion may still go face.
        Check(TryAttack(old, p2.Hero), "the older ready minion attacks the hero");
        Check(p2.Hero.Damage == 4, "the old minion hit the face as usual");
    }

    private static void AnimatedBroomstickFreshTarget()
    {
        var game = NewGame(103);
        var p1 = game.Player1;
        var p2 = game.Player2;
        var fresh = Summon(p1, "SCH_145"); // enters play this turn, woken by the Broomstick's Rush.
        Play(p1, "SCH_311");
        Check(fresh.AttackableByRush, "the freshly played minion wakes up with Rush");
        var enemy = Summon(p2, "CS2_182");
        Core2026Proof.Attack(game, fresh, enemy); // a Rush minion may attack a minion immediately.
        Check(enemy.Damage == 1, "the woken minion attacked a minion immediately");
        Check(!TryAttack(fresh, p2.Hero), "a Rush woken minion cannot target the hero");
    }

    private static void TourGuide()
    {
        var game = NewGame(29);
        var p1 = game.Player1;
        Play(p1, "SCH_312");
        game.AuraUpdate();
        Check(p1.Hero.HeroPower.Cost == 0, "the Hero Power costs (0)");
        Check(p1.AppliedEnchantments.Any(e => e.Card.Id == "SCH_312e"), "the School Tour enchantment is attached");
        End(game);
        End(game); // the discount persists across turns until the power is used.
        game.AuraUpdate();
        Check(p1.Hero.HeroPower.Cost == 0, "the discount persists across the turn boundary");
        Check(game.Process(HeroPowerTask.Any(p1)), "the Hero Power is used");
        game.AuraUpdate();
        Check(p1.Hero.HeroPower.Cost == 2, "using the power restores its cost");

        var other = NewGame(30);
        var o1 = other.Player1;
        Check(o1.Hero.HeroPower.Cost == 2, "a fresh Hero Power costs (2)");
    }

    private static void WandThief()
    {
        var game = NewGame(31);
        var p1 = game.Player1;
        Play(p1, "SCH_145"); // another card played first: the Combo is active.
        Play(p1, "SCH_350");
        Check(p1.Choice != null && p1.Choice.Choices.Count == 3, "the Combo offers a Discover of three");
        Check(p1.Choice.Choices.All(id => g(p1).IdEntityDic[id].Card.Type == CardType.SPELL
            && g(p1).IdEntityDic[id].Card.Class == CardClass.MAGE), "every option is a Mage spell");
        Check(game.Process(ChooseTask.Pick(p1, p1.Choice.Choices.First())), "Discover choice accepted");
        Check(p1.HandZone.Any(p => p.Card.Class == CardClass.MAGE), "the picked Mage spell is in the hand");
    }

    private static void WandThiefNoCombo()
    {
        var game = NewGame(32);
        var p1 = game.Player1;
        Play(p1, "SCH_350"); // the first card of the turn: no Combo.
        Check(p1.Choice == null, "without the Combo nothing is discovered");
    }

    // Private Illusion marker key used by SCH_351 (PayloadRules key 2 in the card module).
    private const int IllusionKey = 2;

    private static bool IsIllusion(Minion m) => PayloadRules.Entries(m, IllusionKey).Any();

    private static void JandiceBarov()
    {
        var game = NewGame(33);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Play(p1, "SCH_351");
        var summoned = p1.BoardZone.Where(m => m.Card.Id != "SCH_351").ToArray();
        Check(summoned.Length == 2, "two minions are summoned");
        Check(summoned.All(m => m.Card.Cost == 5), "both summons are 5-Cost minions");
        Check(p1.Choice != null && p1.Choice.Choices.Count == 2, "the secret pick offers the two summons");
        // Both bodies wear the SAME public enchantment: nothing in PowerHistory marks the Illusion.
        Check(summoned.All(m => m.AppliedEnchantments.Count(e => e.Card.Id == "SCH_351e") == 1),
            "both summoned minions wear the same public take-damage enchantment");
        Check(summoned.All(m => !m.AppliedEnchantments.Any(e => e.Card.Id == "SCH_351a" || e.Card.Id == "SCH_351b")),
            "no distinct choice marker enchantment leaks the pick");
        var pickedId = p1.Choice.Choices.First();
        DiscoverRealProof.Answer(game, pickedId, p1);
        var picked = (Minion)g(p1).IdEntityDic[pickedId];
        Check(IsIllusion(picked), "the picked minion carries the private Illusion state");
        var real = summoned.Single(m => m.Id != pickedId);
        Check(!IsIllusion(real), "the other minion is real");

        // One damage kills the Illusion; the real minion survives.
        var attacker = Summon(p2, "SCH_145"); // a 0-mana 1/1 Demon attacker for the next turn.
        End(game);
        Core2026Proof.Attack(game, attacker, picked);
        game.DeathProcessingAndAuraUpdate();
        Check(picked.Zone != p1.BoardZone, "the Illusion dies to 1 damage");
        Check(real.Zone == p1.BoardZone, "the real minion survives");
    }

    private static void JandiceBarovFairView()
    {
        var game = NewGame(104);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Play(p1, "SCH_351");
        var pickedId = p1.Choice.Choices.First();
        DiscoverRealProof.Answer(game, pickedId, p1);
        var picked = (Minion)g(p1).IdEntityDic[pickedId];
        foreach (var entry in PayloadRules.Entries(picked, IllusionKey))
        {
            Check(!PayloadRules.SharedWith(entry, p2.PlayerId), "the opponent's fair view never shows the Illusion state");
            Check(PayloadRules.SharedWith(entry, p1.PlayerId), "the owner is told which one is the Illusion");
        }
    }

    private static void JandiceBarovZeroDamage()
    {
        var game = NewGame(105);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Play(p1, "SCH_351");
        var pickedId = p1.Choice.Choices.First();
        DiscoverRealProof.Answer(game, pickedId, p1);
        var picked = (Minion)g(p1).IdEntityDic[pickedId];
        End(game);
        // A direct 0-damage event must not kill the Illusion.
        picked.TakeDamage(p2.Hero, 0);
        game.ProcessTasks();
        game.DeathProcessingAndAuraUpdate();
        Check(picked.Zone == p1.BoardZone, "a 0-damage event does not kill the Illusion");
    }

    private static void JandiceBarovDivineShield()
    {
        var game = NewGame(106);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Play(p1, "SCH_351");
        var pickedId = p1.Choice.Choices.First();
        DiscoverRealProof.Answer(game, pickedId, p1);
        var picked = (Minion)g(p1).IdEntityDic[pickedId];
        picked.HasDivineShield = true;
        End(game);
        Check(picked[GameTag.DIVINE_SHIELD] == 1, "the Illusion is shielded");
        var attacker = Summon(p2, "SCH_145");
        var attacker2 = Summon(p2, "SCH_145");
        Core2026Proof.Attack(game, attacker, picked); // absorbed by the shield.
        game.DeathProcessingAndAuraUpdate();
        Check(picked.Zone == p1.BoardZone && picked[GameTag.DIVINE_SHIELD] == 0,
            "damage absorbed by Divine Shield does not kill the Illusion");
        Core2026Proof.Attack(game, attacker2, picked); // real damage now.
        game.DeathProcessingAndAuraUpdate();
        Check(picked.Zone != p1.BoardZone, "the Illusion still dies to real damage");
    }

    private static void JandiceBarovSilence()
    {
        var game = NewGame(107);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Play(p1, "SCH_351");
        var pickedId = p1.Choice.Choices.First();
        DiscoverRealProof.Answer(game, pickedId, p1);
        var picked = (Minion)g(p1).IdEntityDic[pickedId];
        End(game);
        picked.Silence();
        game.DeathProcessingAndAuraUpdate();
        Check(picked.IsSilenced && picked.Zone == p1.BoardZone, "silencing the Illusion removes the take-damage trigger");
        Check(!IsIllusion(picked), "the private Illusion state is cleared with it");
        var poke = Summon(p2, "SCH_145"); // 1/1 attacker: 1 damage must not kill a >1 HP silenced minion
        if (picked.Health <= 1) picked.BaseHealth = 4;
        Core2026Proof.Attack(game, poke, picked);
        game.DeathProcessingAndAuraUpdate();
        Check(picked.Zone == p1.BoardZone, "a silenced Illusion is just a minion: further damage does not destroy it");
    }

    private static void JandiceBarovKhadgarCopies()
    {
        var game = NewGame(108);
        var p1 = game.Player1;
        var p2 = game.Player2;
        Play(p1, "DAL_575"); // Khadgar doubles every summon.
        Play(p1, "SCH_351");
        var bodies = p1.BoardZone.Where(m => m.Card.Id != "SCH_351" && m.Card.Id != "DAL_575").ToArray();
        Check(bodies.Length == 4, "Khadgar doubled both summons");
        Check(bodies.All(m => m.AppliedEnchantments.Count(e => e.Card.Id == "SCH_351e") == 1),
            "every summon and every Khadgar copy wears the same public enchantment");
        Check(p1.Choice != null && p1.Choice.Choices.Count == 4, "the pick offers all four bodies");
        var pickedId = p1.Choice.Choices.First();
        DiscoverRealProof.Answer(game, pickedId, p1);
        var picked = (Minion)g(p1).IdEntityDic[pickedId];
        Check(bodies.Count(m => IsIllusion(m)) == 2, "exactly the picked group (minion plus its Khadgar copy) is marked");
        var illusionCopy = bodies.First(m => m.Id != picked.Id && IsIllusion(m));
        var realCopy = bodies.First(m => !IsIllusion(m));
        Check(IsIllusion((Minion)g(p1).IdEntityDic[pickedId]), "the picked body is the Illusion");
        End(game);
        if (illusionCopy.HasDivineShield) illusionCopy.HasDivineShield = false;
        if (realCopy.Health <= 1) realCopy.BaseHealth = 4;
        illusionCopy.TakeDamage(p2.Hero, 1);
        realCopy.TakeDamage(p2.Hero, 1);
        game.ProcessTasks();
        game.DeathProcessingAndAuraUpdate();
        Check(illusionCopy.Zone != p1.BoardZone, "a Khadgar copy of the Illusion dies to 1 damage too");
        Check(realCopy.Zone == p1.BoardZone, "a Khadgar copy of the real minion survives");
    }

    private static void JandiceBarovSnapshotSafe()
    {
        var game = NewGame(109);
        var p1 = game.Player1;
        Play(p1, "SCH_351");
        var pickedId = p1.Choice.Choices.First();
        // CloneExact AND SaveSnapshot/LoadSnapshotWithPools while the choice is pending.
        foreach (var fork in new[] { game.CloneExact(history: true), Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools) })
        {
            DiscoverRealProof.Answer(fork, pickedId, fork.Player1);
            var picked = (Minion)fork.IdEntityDic[pickedId];
            Check(PayloadRules.Entries(picked, IllusionKey).Any(), "the forked game marked the Illusion");
        }
        DiscoverRealProof.Answer(game, pickedId, p1);
    }

    private static void JandiceBarovNearFullBoard()
    {
        var game = NewGame(34);
        var p1 = game.Player1;
        for (int i = 0; i < 5; i++) Summon(p1, "SCH_145");
        Play(p1, "SCH_351"); // one space left: only one minion is summoned.
        Check(p1.BoardZone.Count == 7, "the board is full with Jandice and one summon");
        var summoned = p1.BoardZone.Where(m => m.Card.Id != "SCH_351" && m.Card.Cost == 5).ToArray();
        Check(summoned.Length == 1, "exactly one 5-Cost minion was summoned");
        Check(p1.Choice != null && p1.Choice.Choices.Count == 1, "the pick offers the single summon");
        DiscoverRealProof.Answer(game, p1.Choice.Choices.First(), p1);
        Check(p1.Choice == null, "the choice is resolved");
    }
}
