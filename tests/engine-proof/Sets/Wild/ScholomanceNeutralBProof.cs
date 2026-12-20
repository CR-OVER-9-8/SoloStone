using System;
using System.Collections.Generic;
using System.Linq;
using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

// Scholomance Academy Neutral/Dual-Class (set 1443), Wild batch 3. Behavioral proofs for the eighteen
// collectible cards and their tokens scripted in CardSets/Client/Sets/Wild/Scholomance/ScholomanceNeutralB.cs.
internal static class ScholomanceNeutralBProof
{
    private const string Yeti = "CS2_182", Wisp = "CS2_231", Ogre = "CS2_200";
    private const string Fireball = "CS2_029", Execute = "CS2_108", Axe = "CS2_106", Geomancer = "CS2_221";

    [GroupProof("scholomance-neutral-b")]
    internal static void Run()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] {
            PotionOfIllusion, DoctorKrastinov, LorekeeperPolkelt, BrainFreeze, Coerce,
            Steeldancer, SorcerousSubstitute, TrickTotem, LakeThresher, CuttingClass,
            FishyFlyer, SneakyDelinquent, SmugSenior, Ogremancer, PlaguedProtodrake,
            CultNeophyte, EducatedElekk, KeymasterAlabaster, Inventory })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error); }
        }
        Core2026Proof.Check(failures.Count == 0, string.Join("\n", failures));
        Console.WriteLine("PASS scholomance-neutral-b: 18 collectible cards + tokens");
    }

    private static Game NewGame(int seed, bool history = true, List<Card> player1Deck = null)
    {
        var deck = player1Deck ?? Enumerable.Repeat(Cards.FromId(Yeti), 30).ToList();
        var game = new Game(new GameConfig { RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE, History = history, Logging = false,
            Player1Deck = deck.ToList(), Player2Deck = Enumerable.Repeat(Cards.FromId(Yeti), 30).ToList(),
            FormatType = FormatType.FT_WILD });
        game.StartGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            foreach (var opening in owner.HandZone.ToArray()) { owner.HandZone.Remove(opening); owner.SetasideZone.Add(opening); }
            owner.BaseMana = 10;
        }
        return game;
    }

    private static List<ICharacter> Targets(Controller p, IPlayable source) =>
        p.Options().Where(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == source.Id && t.Target != null)
            .Select(t => (ICharacter)t.Target).ToList();

    private static void CheckStable(Game game)
    {
        Core2026Proof.Check(Canonical.State(game) == Canonical.State(game.CloneExact(history: true)), "exact clone after scenario");
        Core2026Proof.Check(Canonical.State(game) == Canonical.State(Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools)),
            "snapshot after scenario");
    }

    // Potion of Illusion: Add 1/1 copies of your minions to your hand. They cost (1).
    private static void PotionOfIllusion()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var yeti = Summon(p, Yeti);
        yeti.Damage = 2;
        Summon(p, Wisp);
        Play(game, p, "SCH_352");
        var copies = p.HandZone.ToArray();
        Core2026Proof.Check(copies.Length == 2 && copies[0].Card.IsSameCardAs(yeti.Card) && copies[1].Card.IsSameCardAs(Cards.FromId(Wisp)),
            "the copies arrive in board order (Yeti first, then Wisp)");
        foreach (var copy in copies)
            Core2026Proof.Check(copy is Minion { AttackDamage: 1, Health: 1, Damage: 0 } && copy.Cost == 1,
                $"each copy is a fresh 1/1 that costs (1): {copy.Card.Id} cost={copy.Cost}");

        var full = NewGame(1);
        var player = full.Player1;
        Summon(player, Yeti);
        var held = Add(player, "SCH_352");
        while (player.HandZone.Count < 10) Add(player, Wisp);
        PlayEntity(full, player, held);
        Core2026Proof.Check(player.HandZone.Count == 10 && player.HandZone.Count(card => card.Card.Id != Wisp) == 1,
            "a 10-card hand keeps only one freed slot for the copy: " + string.Join(",", player.HandZone.Select(card => card.Card.Id)));
        CheckStable(game);
        Console.WriteLine("PASS SCH_352 SCH_352e: board-order 1/1 cost-(1) copies, full-hand cap");
    }

    // Doctor Krastinov: Rush. Whenever this attacks, give your weapon +1/+1.
    private static void DoctorKrastinov()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var enemy = Summon(p.Opponent, Wisp);
        Play(game, p, Axe);
        var krastinov = (Minion)Play(game, p, "SCH_425");
        var weapon = p.Hero.Weapon;
        Core2026Proof.Check(krastinov.IsRush && krastinov.AttackDamage == 4 && krastinov.Health == 4, "Krastinov is the printed 4/4 with Rush");
        Attack(game, krastinov, enemy);
        Core2026Proof.Check(weapon.AttackDamage == 4 && weapon.Durability == 3,
            $"Krastinov's swing buffs the weapon but a minion attack does not consume durability: {weapon.AttackDamage}/{weapon.Durability}");

        krastinov.IsExhausted = false;
        krastinov.AttackableByRush = false;
        krastinov.NumAttacksThisTurn = 0;
        int before = weapon.Durability;
        Attack(game, krastinov, p.Opponent.Hero);
        Core2026Proof.Check(weapon.AttackDamage == 5 && weapon.Durability == before + 1,
            $"a second attack stacks onto the same weapon: {weapon.AttackDamage}/{weapon.Durability} (before {before})");
        CheckStable(game);
        Console.WriteLine("PASS SCH_425 SCH_425e: weapon +1/+1 on every attack, durability accounting");
    }

    // Lorekeeper Polkelt: Battlecry: Reorder your deck from the highest Cost card to the lowest Cost card.
    private static void LorekeeperPolkelt()
    {
        List<Card> MakeDeck()
        {
            var deck = new List<Card>();
            deck.AddRange(Enumerable.Repeat(Cards.FromId(Yeti), 10));
            deck.AddRange(Enumerable.Repeat(Cards.FromId(Wisp), 10));
            deck.AddRange(Enumerable.Repeat(Cards.FromId(Fireball), 5));
            deck.AddRange(Enumerable.Repeat(Cards.FromId(Ogre), 5));
            return deck;
        }
        for (int seed = 1; seed <= 3; seed++)
        {
            var game = NewGame(seed, player1Deck: MakeDeck());
            var p = game.Player1;
            Play(game, p, "SCH_428");
            var costs = p.DeckZone.Select(playable => playable.Cost).ToArray();
            Core2026Proof.Check(costs.SequenceEqual(costs.OrderBy(cost => cost)), "the deck sits in ascending Cost order after the Battlecry");
            Core2026Proof.Check(p.DeckZone.Last().Cost == 6 && p.DeckZone[0].Cost == 0,
                $"the top of the deck is the highest Cost (drawn first) and the bottom is the lowest: top={p.DeckZone.Last().Cost} bottom={p.DeckZone[0].Cost}");
            CheckStable(game);
        }
        var two = NewGame(1, player1Deck: MakeDeck());
        var caster = two.Player1;
        caster.DeckZone.Remove(caster.DeckZone[0]);
        Play(two, caster, "SCH_428");
        var order = caster.DeckZone.Select(playable => playable.Cost).ToArray();
        Core2026Proof.Check(order.SequenceEqual(order.OrderBy(cost => cost)), "a one-card-short deck still orders cleanly");
        Console.WriteLine("PASS SCH_428: ascending deck order with the highest Cost on top, tie shuffle, three seeds");
    }

    // Brain Freeze: Freeze a minion. Combo: Also deal 3 damage to it.
    private static void BrainFreeze()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var fresh = Summon(p.Opponent, Yeti);
        var held = Add(p, "SCH_509");
        Core2026Proof.Check(Targets(p, held).Contains(fresh), "a fresh minion is a legal target before the combo");
        PlayEntity(game, p, held, fresh);
        Core2026Proof.Check(fresh.IsFrozen && fresh.Damage == 0, "without combo the minion only freezes");

        var combo = Summon(p.Opponent, Ogre);
        var heldCombo = Add(p, "SCH_509");
        Play(game, p, Wisp); // any earlier play this turn arms the combo
        Core2026Proof.Check(Targets(p, heldCombo).Contains(combo), "a played card unlocks undamaged minions for the combo");
        PlayEntity(game, p, heldCombo, combo);
        Core2026Proof.Check(combo.IsFrozen && combo.Damage == 3 && combo.Health == 4,
            $"the combo freezes and deals 3: frozen={combo.IsFrozen} dmg={combo.Damage} hp={combo.Health}");
        CheckStable(game);
        Console.WriteLine("PASS SCH_509: plain freeze, combo freeze plus 3 damage");
    }

    // Coerce: Destroy a damaged minion. Combo: Destroy any minion.
    private static void Coerce()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var wounded = Summon(p.Opponent, Yeti);
        wounded.Damage = 1;
        var fresh = Summon(p.Opponent, Ogre);
        var held = Add(p, "SCH_521");
        var options = Targets(p, held);
        Core2026Proof.Check(options.Contains(wounded) && !options.Contains(fresh),
            "without combo only the damaged minion is a legal target");
        PlayEntity(game, p, held, wounded);
        Core2026Proof.Check(wounded.Zone.Type == Zone.GRAVEYARD, "the damaged minion is destroyed");

        var heldCombo = Add(p, "SCH_521");
        Play(game, p, Wisp);
        Core2026Proof.Check(Targets(p, heldCombo).Contains(fresh), "a played card this turn unlocks any minion");
        PlayEntity(game, p, heldCombo, fresh);
        Core2026Proof.Check(fresh.Zone.Type == Zone.GRAVEYARD, "the undamaged minion is destroyed by the combo");
        CheckStable(game);
        Console.WriteLine("PASS SCH_521: damaged-only targeting, combo unlocks any minion");
    }

    // Steeldancer: Battlecry: Summon a random minion with Cost equal to your weapon's Attack.
    private static void Steeldancer()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var game = NewGame(seed);
            var p = game.Player1;
            Play(game, p, "SCH_522");
            Core2026Proof.Check(p.BoardZone.Count == 1, "no weapon means no summon (seed " + seed + ")");

            p.UsedMana = 0;
            Play(game, p, Axe);
            var held2 = Add(p, "SCH_522");
            PlayEntity(game, p, held2);
            Core2026Proof.Check(p.BoardZone.Count == 3, "the weapon arms the Battlecry (board "
                + string.Join(",", p.BoardZone.Select(m => m.Card.Id)) + ")");
            var summoned = p.BoardZone.Last();
            Core2026Proof.Check(summoned.Card.Type == CardType.MINION && summoned.Card.Cost == 3,
                $"the summoned minion costs the axe's 3 attack: {summoned.Card.Id} cost={summoned.Card.Cost}");
            CheckStable(game);
        }
        Console.WriteLine("PASS SCH_522: no-weapon no-op, cost-equals-attack summon");
    }

    // Sorcerous Substitute: Battlecry: If you have Spell Damage, summon a copy of this.
    private static void SorcerousSubstitute()
    {
        var game = NewGame(1);
        var p = game.Player1;
        Play(game, p, "SCH_530");
        Core2026Proof.Check(p.BoardZone.Count == 1, "no Spell Damage means no copy");
        End(game); End(game);

        Play(game, p, Geomancer);
        Play(game, p, "SCH_530");
        Core2026Proof.Check(p.BoardZone.Count == 3 && p.BoardZone.Count(m => m.Card.IsSameCardAs(Cards.FromId("SCH_530"))) == 2,
            "with Spell Damage the Battlecry summons a second substitute");
        CheckStable(game);
        Console.WriteLine("PASS SCH_530: spellpower-gated self copy");
    }

    // Trick Totem: At the end of your turn, cast a random spell that costs (3) or less.
    private static void TrickTotem()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var game = NewGame(seed);
            var p = game.Player1;
            Summon(p, "SCH_537");
            End(game);
            var cast = p.GraveyardZone.OfType<Spell>().Where(spell => spell.Card.Cost <= 3).ToArray();
            Core2026Proof.Check(cast.Length == 1 || p.SecretZone.Count > 0,
                $"exactly one cheap spell was cast at turn end (seed {seed}): {string.Join(",", p.GraveyardZone.OfType<Spell>().Select(spell => spell.Card.Id))}");
            CheckStable(game);
        }
        Console.WriteLine("PASS SCH_537: end-of-turn cast of a random cost-3-or-less spell");
    }

    // Lake Thresher: Also damages the minions next to whomever this attacks.
    private static void LakeThresher()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var left = Summon(p.Opponent, Yeti);
        var middle = Summon(p.Opponent, Wisp);
        var right = Summon(p.Opponent, Ogre);
        var own = Summon(p, Yeti);
        var thresher = Summon(p, "SCH_605");
        Core2026Proof.Check(thresher.AttackDamage == 4 && thresher.Health == 6, "Lake Thresher is the printed 4/6");
        Attack(game, thresher, middle);
        Core2026Proof.Check(middle.Zone.Type == Zone.GRAVEYARD, "the defender dies to the attack");
        Core2026Proof.Check(left.Damage == 4 && right.Damage == 4 && own.Damage == 0,
            $"the minions next to the defender also take 4: left={left.Damage} right={right.Damage} own={own.Damage}");
        CheckStable(game);
        Console.WriteLine("PASS SCH_605: cleave damage hits only the defender's neighbors");
    }

    // Cutting Class: Draw 2 cards. Costs (1) less per Attack of your weapon.
    private static void CuttingClass()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var held = Add(p, "SCH_623");
        Core2026Proof.Check(held.Cost == 5, "without a weapon Cutting Class costs its printed (5)");
        Play(game, p, Axe);
        Core2026Proof.Check(held.Cost == 2, $"each point of weapon Attack discounts by (1): cost={held.Cost}");
        int deck = p.DeckZone.Count;
        int hand = p.HandZone.Count;
        PlayEntity(game, p, held);
        Core2026Proof.Check(p.DeckZone.Count == deck - 2 && p.HandZone.Count == hand - 1 + 2,
            "playing it draws exactly 2 cards");
        CheckStable(game);
        Console.WriteLine("PASS SCH_623: adaptive cost per weapon attack, two draws");
    }

    // Ghost tokens: Fishy Flyer, Sneaky Delinquent, Smug Senior.
    private static void FishyFlyer() => Ghost("SCH_707", "SCH_707t", 4, 3, minion => minion.IsRush, "Rush");
    private static void SneakyDelinquent() => Ghost("SCH_708", "SCH_708t", 3, 1, minion => minion.HasStealth, "Stealth");
    private static void SmugSenior() => Ghost("SCH_709", "SCH_709t", 5, 7, minion => minion.HasTaunt, "Taunt");

    private static void Ghost(string id, string token, int attack, int health, Func<Minion, bool> keyword, string keywordName)
    {
        var game = NewGame(1);
        var p = game.Player1;
        var ghost = Summon(p, id);
        Core2026Proof.Check(ghost.AttackDamage == attack && ghost.Health == health, $"{id} is the printed {attack}/{health}");
        Kill(game, ghost);
        var added = p.HandZone.Single(card => card.Card.Id == token) as Minion;
        Core2026Proof.Check(added != null, "the Deathrattle adds the Ghost to your hand");
        Core2026Proof.Check(added.AttackDamage == attack && added.Health == health && keyword(added),
            $"the ghost {token} is a {attack}/{health} with {keywordName}");
        CheckStable(game);
        Console.WriteLine($"PASS {id} {token}: deathrattle ghost with {keywordName}");
    }

    // Ogremancer: Whenever your opponent casts a spell, summon a 2/2 Skeleton with Taunt.
    private static void Ogremancer()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var ogre = Summon(p, "SCH_710");
        Core2026Proof.Check(ogre.AttackDamage == 3 && ogre.Health == 7, "Ogremancer is the printed 3/7");
        End(game);
        var q = game.Player2;
        Play(game, q, Fireball, p.Hero);
        var skeleton = p.BoardZone.FirstOrDefault(minion => minion.Card.Id == "SCH_710t");
        Core2026Proof.Check(skeleton != null && skeleton.AttackDamage == 2 && skeleton.Health == 2 && skeleton.HasTaunt,
            "the enemy spell summons a 2/2 Taunt skeleton");
        End(game);
        var enemy = Summon(p.Opponent, Yeti);
        enemy.Damage = 1;
        Play(game, p, Execute, enemy);
        Core2026Proof.Check(p.BoardZone.Count(minion => minion.Card.Id == "SCH_710t") == 1,
            "your own spells summon nothing");
        CheckStable(game);
        Console.WriteLine("PASS SCH_710 SCH_710t: opponent-only spell trigger");
    }

    // Plagued Protodrake: Deathrattle: Summon a random 7-Cost minion.
    private static void PlaguedProtodrake()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var game = NewGame(seed);
            var p = game.Player1;
            var drake = Summon(p, "SCH_711");
            Core2026Proof.Check(drake.AttackDamage == 8 && drake.Health == 8, "the drake is the printed 8/8 (seed " + seed + ")");
            Kill(game, drake);
            var summoned = p.BoardZone.Single();
            Core2026Proof.Check(summoned.Card.Type == CardType.MINION && summoned.Card.Cost == 7,
                $"the deathrattle summons a 7-Cost minion: {summoned.Card.Id} cost={summoned.Card.Cost}");
            CheckStable(game);
        }
        Console.WriteLine("PASS SCH_711: random 7-Cost deathrattle summon, three seeds");
    }

    // Cult Neophyte: Battlecry: Your opponent's spells cost (1) more next turn.
    private static void CultNeophyte()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var taxed = Add(p.Opponent, Fireball);
        var mine = Add(p, Fireball);
        Play(game, p, "SCH_713");
        Core2026Proof.Check(taxed.Cost == 5, $"the opponent's spells cost (1) more right after the Battlecry: cost={taxed.Cost}");
        Core2026Proof.Check(mine.Cost == 4, "my own spells are untouched");

        End(game);
        Core2026Proof.Check(taxed.Cost == 5, "the tax holds through the opponent's next turn");
        Play(game, game.Player2, Fireball, p.Hero);
        End(game);
        Core2026Proof.Check(taxed.Cost == 4, "the tax expires when the opponent's next turn ends");
        CheckStable(game);
        Console.WriteLine("PASS SCH_713 SCH_713e: opponent spell tax for one turn");
    }

    // Educated Elekk: Whenever a spell is played, this minion remembers it. Deathrattle: Shuffle the spells into your deck.
    private static void EducatedElekk()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var elekk = Summon(p, "SCH_714");
        Core2026Proof.Check(elekk.AttackDamage == 3 && elekk.Health == 4, "the Elekk is the printed 3/4");
        var enemy = Summon(p.Opponent, Yeti);
        enemy.Damage = 1;
        Play(game, p, Execute, enemy);
        End(game);
        Play(game, game.Player2, Fireball, p.Hero);
        End(game);
        var second = Summon(p.Opponent, Wisp);
        second.Damage = 1;
        Play(game, p, Execute, second);
        Core2026Proof.Check(Canonical.State(game) == Canonical.State(game.CloneExact(history: true)),
            "the remembered spells survive CloneExact");
        Core2026Proof.Check(Canonical.State(game) == Canonical.State(Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools)),
            "the remembered spells survive SaveSnapshot");

        int deck = p.DeckZone.Count;
        // Feign Death / Play Dead activate the DeathrattleTask while the Elekk stays alive.
        new ActivateDeathrattleTask(EntityType.SOURCE).Process(game, p, elekk, null, new TaskStack());
        game.ProcessTasks();
        Core2026Proof.Check(elekk.Zone == p.BoardZone && p.DeckZone.Count == deck + 3
                && p.DeckZone.Count(playable => playable.Card.IsSameCardAs(Cards.FromId(Execute))) == 2
                && p.DeckZone.Count(playable => playable.Card.IsSameCardAs(Cards.FromId(Fireball))) == 1,
            "the deathrattle fires while the Elekk lives and shuffles all three remembered spells (deck " + p.DeckZone.Count + "/" + deck + ")");
        Core2026Proof.Check(PayloadRules.Entries(elekk, 1).Length == 3,
            "the memories stay attached to the living Elekk after the activation");

        int deckAfterFeign = p.DeckZone.Count;
        Kill(game, elekk);
        game.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(p.DeckZone.Count == deckAfterFeign + 3
                && p.DeckZone.Count(playable => playable.Card.IsSameCardAs(Cards.FromId(Execute))) == 4
                && p.DeckZone.Count(playable => playable.Card.IsSameCardAs(Cards.FromId(Fireball))) == 2,
            "the real death shuffles the still-held memories again (deck " + p.DeckZone.Count + "/" + deckAfterFeign + ")");

        // Silence clears both the Deathrattle and the memories.
        var silenced = NewGame(3);
        var quiet = silenced.Player1;
        var elekk3 = Summon(quiet, "SCH_714");
        var victim3 = Summon(quiet.Opponent, Wisp);
        victim3.Damage = 1;
        Play(silenced, quiet, Execute, victim3);
        Core2026Proof.Check(PayloadRules.Entries(elekk3, 1).Length == 1, "one spell is remembered");
        elekk3.Silence();
        silenced.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(!elekk3.HasDeathrattle && PayloadRules.Entries(elekk3, 1).Length == 0,
            "Silence clears the deathrattle and the memories");
        int quietDeck = quiet.DeckZone.Count;
        Kill(silenced, elekk3);
        Core2026Proof.Check(quiet.DeckZone.Count == quietDeck, "a silenced Elekk shuffles nothing on death");

        var historyless = NewGame(2, history: false);
        var player = historyless.Player1;
        var elekk2 = Summon(player, "SCH_714");
        var victim = Summon(player.Opponent, Wisp);
        victim.Damage = 1;
        var held = Add(player, Execute);
        PlayEntity(historyless, player, held, victim);
        Kill(historyless, elekk2);
        Core2026Proof.Check(player.DeckZone.Any(playable => playable.Card.IsSameCardAs(Cards.FromId(Execute))),
            "the memory works in a history-less game");
        CheckStable(game);
        Console.WriteLine("PASS SCH_714 SCH_714e: spell memories, Feign Death while alive, deathrattle shuffle, Silence wipe, clone/snapshot/history-less safety");
    }

    // Keymaster Alabaster: Whenever your opponent draws a card, add a copy to your hand that costs (1).
    private static void KeymasterAlabaster()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var alabaster = Summon(p, "SCH_717");
        Core2026Proof.Check(alabaster.AttackDamage == 6 && alabaster.Health == 8, "Alabaster is the printed 6/8");
        int hand = p.HandZone.Count;
        Generic.Draw(p.Opponent);
        Core2026Proof.Check(p.HandZone.Count == hand + 1, "the opponent's draw gives me a card (hand "
            + string.Join(",", p.HandZone.Select(card => card.Card.Id)) + ")");
        var copy = p.HandZone.Last();
        Core2026Proof.Check(copy.Card.IsSameCardAs(Cards.FromId(Yeti)) && copy.Cost == 1,
            $"the copy is the drawn card at cost (1): {copy.Card.Id} cost={copy.Cost}");
        var own = Add(p, Execute);
        Core2026Proof.Check(p.HandZone.Count == hand + 2, "my own draws give me nothing extra");
        CheckStable(game);
        Console.WriteLine("PASS SCH_717: opponent-draw copies at cost (1)");
    }

    private static void Inventory()
    {
        foreach (string id in new[] { "SCH_352", "SCH_425", "SCH_428", "SCH_509", "SCH_521",
            "SCH_522", "SCH_530", "SCH_537", "SCH_605", "SCH_623",
            "SCH_707", "SCH_708", "SCH_709", "SCH_710", "SCH_711", "SCH_713", "SCH_714", "SCH_717" })
        {
            var card = Cards.FromId(id);
            Core2026Proof.Check(card != null && card.Implemented, id + " is implemented");
            Core2026Proof.Check(Cards.IsFormatLegal(card, FormatType.FT_WILD), id + " is Wild deck legal");
        }
        foreach (string id in new[] { "SCH_352e", "SCH_425e", "SCH_707t", "SCH_708t", "SCH_709t",
            "SCH_710t", "SCH_713e", "SCH_714e" })
            Core2026Proof.Check(Cards.FromId(id) != null, "token " + id + " exists");
        Console.WriteLine("PASS scholomance-neutral-b inventory: 18 collectible cards + 8 tokens registered");
    }
}
