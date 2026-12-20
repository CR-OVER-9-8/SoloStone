using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using System.Linq;

// Path of Arthas (1869) Wild mini-set: the six originals scripted in PathOfArthasCards.cs plus one gameplay case per
// Core reprint, and the 26/26 collectible registration sweep.
internal static class PathOfArthasProof
{
    // The whole collectible set: ten already registered in WildDeathKnightCards, sixteen in PathOfArthasCards.
    private static readonly string[] Collectible = {
        "RLK_015", "RLK_018", "RLK_038", "RLK_042", "RLK_056", "RLK_057", "RLK_062", "RLK_063", "RLK_066",
        "RLK_083", "RLK_086", "RLK_087", "RLK_110", "RLK_118", "RLK_122", "RLK_504", "RLK_505", "RLK_512",
        "RLK_516", "RLK_711", "RLK_712", "RLK_713", "RLK_730", "RLK_731", "RLK_740", "RLK_745" };

    [GroupProof("path-of-arthas")]
    internal static void Run()
    {
        RegisteredSet();
        UnholyFrenzy();
        YmirjarFrostbreaker();
        GlacialAdvance();
        LadyDeathwhisper();
        DarkfallenNeophyte();
        MightOfMenethil();
        CoreReprints();
        Console.WriteLine("PASS path-of-arthas: 26/26 collectible; gameplay");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "Path of Arthas: " + message);

    private static Controller Prep(out Game game)
    {
        game = NewGame();
        var player = game.Player1;
        foreach (var card in player.HandZone.ToArray()) { player.HandZone.Remove(card); player.SetasideZone.Add(card); }
        return player;
    }

    private static Game NewGame()
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig {
            RandomSeed = 42, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Logging = false, History = true, FormatType = FormatType.FT_WILD, PoolFormat = GenerationFormat.Wild,
            EnableCorpses = true, Player1HeroClass = CardClass.DEATHKNIGHT, Player2HeroClass = CardClass.MAGE,
            Player1Deck = deck.ToList(), Player2Deck = deck.ToList() });
        game.StartGame();
        return game;
    }

    private static void RegisteredSet()
    {
        foreach (string id in Collectible)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Implemented && card.Collectible && (int)card.Set == 1869,
                id + " is an implemented collectible Path of Arthas card");
            Check(Cards.IsFormatLegal(card, FormatType.FT_WILD), id + " is legal in Wild decks");
        }
    }

    // [RLK_056] Unholy Frenzy: every minion attacks the prey in summon order; the fallen ones return as fresh copies.
    private static void UnholyFrenzy()
    {
        var player = Prep(out var game);
        var prey = Core2026Proof.Summon(player.Opponent, "RLK_062"); // 1/3 Taunt Swarmguard: dies to the third 1/1 Wisp hit
        var attackers = new[] { Core2026Proof.Summon(player, "CS2_231"), Core2026Proof.Summon(player, "CS2_231"),
            Core2026Proof.Summon(player, "CS2_231") };
        Core2026Proof.Play(game, player, "RLK_056", prey);
        Check(player.BoardZone.Count == 3 && player.BoardZone.All(minion => minion.Card.Id == "CS2_231")
            && attackers.All(minion => player.BoardZone.All(other => other.Id != minion.Id)),
            "Unholy Frenzy resummons all three fallen attackers as fresh copies");
        Check(prey.Zone == player.Opponent.GraveyardZone, "Unholy Frenzy's prey dies to the third hit");

        // Attack order follows summon order, not board order: with the positions swapped, the earlier-summoned
        // Wisp still attacks first and dies to the prey before the later Ogre's lethal hit lands.
        player = Prep(out game);
        var orderPrey = Core2026Proof.Summon(player.Opponent, "RLK_062"); // 1/3 Taunt
        var wisp = Core2026Proof.Summon(player, "CS2_231"); // 1/1, first summon
        var ogre = Core2026Proof.Summon(player, "CS2_200"); // 6/7, second summon
        player.BoardZone.Swap(wisp, ogre); // board order is now Ogre, Wisp
        Core2026Proof.Play(game, player, "RLK_056", orderPrey);
        Check(wisp.Zone == player.GraveyardZone && orderPrey.Zone == player.Opponent.GraveyardZone,
            "Unholy Frenzy attacks in summon order: the Wisp swings before the Ogre despite the reversed positions");
        Check(player.BoardZone.Count == 2 && player.BoardZone.Any(minion => minion.Id == ogre.Id)
            && player.BoardZone.Count(minion => minion.Card.Id == "CS2_231") == 1
            && player.BoardZone.All(minion => minion.Id != wisp.Id),
            "the dead Wisp is resummoned while the surviving Ogre keeps its own body");

        // A bounced attacker never died: Freezing Trap returns it to hand and the frenzy does not resummon it.
        player = Prep(out game);
        var trapPrey = Core2026Proof.Summon(player.Opponent, "RLK_062");
        var trapped = Core2026Proof.Summon(player, "CS2_231");
        var watcher = Core2026Proof.Summon(player, "CS2_231");
        var trap = (Spell)Entity.FromCard(player.Opponent, Cards.FromId("EX1_611"));
        player.Opponent.SecretZone.Add(trap);
        trap.Power.Trigger.Activate(trap);
        Core2026Proof.Play(game, player, "RLK_056", trapPrey);
        Check(player.HandZone.Any(card => card.Id == trapped.Id && card.Cost == 2),
            "Freezing Trap bounces the first attacker to hand at +2 cost");
        Check(player.BoardZone.Count == 1 && player.BoardZone.Single().Card.Id == "CS2_231"
            && player.BoardZone.All(minion => minion.Id != trapped.Id && minion.Id != watcher.Id),
            "the bounced attacker is not resummoned; only the fallen watcher returns fresh");
        Check(trapPrey.Damage == 1, "the remaining attacker still strikes the prey once the bounce skips it");
    }

    // [RLK_110] Ymirjar Frostbreaker: +1 Attack per Frost spell in hand — schools count, other cards do not.
    private static void YmirjarFrostbreaker()
    {
        var player = Prep(out var game);
        Core2026Proof.Add(player, "RLK_038"); // Frost
        var breaker = Core2026Proof.Add(player, "RLK_110");
        Core2026Proof.Add(player, "RLK_087"); // Shadow
        Core2026Proof.Add(player, "CS2_182"); // minion
        Core2026Proof.Add(player, "RLK_038"); // Frost
        Core2026Proof.PlayEntity(game, player, breaker);
        Check(player.BoardZone.Single(minion => minion.Id == breaker.Id).AttackDamage == 3,
            "Ymirjar Frostbreaker gains +2 Attack from two Frost spells");

        foreach (var spell in player.HandZone.Where(card => card.Card.Id == "RLK_038").ToArray())
            player.HandZone.Remove(spell);
        var next = Core2026Proof.Add(player, "RLK_110");
        Core2026Proof.PlayEntity(game, player, next);
        Check(player.BoardZone.Single(minion => minion.Id == next.Id).AttackDamage == 1,
            "Ymirjar Frostbreaker gains nothing without a Frost spell");
    }

    // [RLK_512] Glacial Advance: 4 damage, then one spell costs (2) less this turn.
    private static void GlacialAdvance()
    {
        var player = Prep(out var game);
        var prey = Core2026Proof.Summon(player.Opponent, "CS2_121"); // 2/2 dies to the 4 damage hit
        var shadow = Core2026Proof.Add(player, "RLK_087");
        var frost = Core2026Proof.Add(player, "RLK_038");
        Core2026Proof.Play(game, player, "RLK_512", prey);
        Check(prey.Zone == player.Opponent.GraveyardZone, "Glacial Advance deals 4 damage");
        Check(shadow.Cost == 1 && frost.Cost == 0, "Glacial Advance discounts the next spell by (2)");
        Core2026Proof.PlayEntity(game, player, shadow);
        Check(player.UsedMana == 1, "the discounted spell is paid at its reduced cost");
        Check(Core2026Proof.Add(player, "RLK_087").Cost == 3, "the discount is spent after one spell");

        // An unused discount does not survive the turn.
        player = Prep(out game);
        Core2026Proof.Play(game, player, "RLK_512", player.Opponent.Hero);
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        Check(Core2026Proof.Add(player, "RLK_087").Cost == 3, "the unused Glacial Advance discount expires at end of turn");

        // Spell Damage boosts the hit.
        player = Prep(out game);
        Core2026Proof.Summon(player, "EX1_012"); // Azure Drake: Spell Damage +1
        Core2026Proof.Play(game, player, "RLK_512", player.Opponent.Hero);
        Check(player.Opponent.Hero.Damage == 5, "Glacial Advance deals 5 damage with one Spell Damage");
    }

    // [RLK_713] Lady Deathwhisper: deathrattle copies only the Frost spells in hand.
    private static void LadyDeathwhisper()
    {
        var player = Prep(out var game);
        Core2026Proof.Add(player, "RLK_015"); // Frost
        Core2026Proof.Add(player, "RLK_087"); // Shadow
        Core2026Proof.Add(player, "CS2_182");
        Core2026Proof.Kill(game, Core2026Proof.Summon(player, "RLK_713"));
        Check(player.HandZone.Count(card => card.Card.Id == "RLK_015") == 2, "Lady Deathwhisper copies the Frost spell");
        Check(player.HandZone.Count(card => card.Card.Id == "RLK_087") == 1, "Lady Deathwhisper ignores the Shadow spell");
        Check(player.HandZone.Count(card => card.Card.Id == "CS2_182") == 1, "Lady Deathwhisper ignores minions");

        // The hand cap holds: no copy beyond ten cards.
        player = Prep(out game);
        for (int i = 0; i < 9; i++) Core2026Proof.Add(player, "CS2_182");
        Core2026Proof.Add(player, "RLK_038");
        Core2026Proof.Kill(game, Core2026Proof.Summon(player, "RLK_713"));
        Check(player.HandZone.Count == 10 && player.HandZone.Count(card => card.Card.Id == "RLK_038") == 1,
            "Lady Deathwhisper cannot copy into a full hand");

        // The copy of a discounted Frost spell keeps the hand discount while it lasts.
        player = Prep(out game);
        Core2026Proof.Add(player, "RLK_038"); // Icy Touch, cost 2
        Core2026Proof.Play(game, player, "RLK_512", player.Opponent.Hero);
        Core2026Proof.Kill(game, Core2026Proof.Summon(player, "RLK_713"));
        Check(player.HandZone.Count(card => card.Card.Id == "RLK_038") == 2, "Lady Deathwhisper copies the discounted Frost spell");
        Check(player.HandZone.Where(card => card.Card.Id == "RLK_038").All(card => card.Cost == 0),
            "the copy keeps the Glacial Advance hand discount");
    }

    // [RLK_731] Darkfallen Neophyte: +2 Attack to hand minions only after spending 2 Corpses.
    private static void DarkfallenNeophyte()
    {
        var player = Prep(out var game);
        var inHand = (Minion)Core2026Proof.Add(player, "CS2_182");
        Core2026Proof.Play(game, player, "RLK_731");
        Check(inHand.AttackDamage == 4, "Darkfallen Neophyte without Corpses leaves the hand untouched");
        CorpseRules.Gain(player, 2);
        Core2026Proof.Play(game, player, "RLK_731");
        Check(inHand.AttackDamage == 6, "Darkfallen Neophyte spends 2 Corpses for +2 Attack");
        Check(player[GameTag.CORPSES_SPENT_THIS_GAME] == 2, "Darkfallen Neophyte spends exactly 2 Corpses");
    }

    // [RLK_740] Might of Menethil: equips a 4/2 weapon and freezes one enemy minion per spent Corpse.
    private static void MightOfMenethil()
    {
        var player = Prep(out var game);
        for (int i = 0; i < 3; i++) Core2026Proof.Summon(player.Opponent, "CS2_121");
        var alreadyFrozen = Core2026Proof.Summon(player.Opponent, "CS2_121");
        alreadyFrozen.IsFrozen = true;
        CorpseRules.Gain(player, 2);
        Core2026Proof.Play(game, player, "RLK_740");
        Check(player.Hero.Weapon?.Card.Id == "RLK_740" && player.Hero.Weapon.AttackDamage == 4
            && player.Hero.Weapon.Durability == 2, "Might of Menethil equips a 4/2 weapon");
        Check(player.Opponent.BoardZone.Count(minion => minion.IsFrozen) == 3,
            "Might of Menethil freezes 2 unfrozen minions for 2 Corpses, keeping the frozen one");
        Check(player[GameTag.CORPSES_SPENT_THIS_GAME] == 2, "Might of Menethil spends only what it can use");

        Core2026Proof.Summon(player.Opponent, "CS2_121");
        Core2026Proof.Play(game, player, "RLK_740");
        Check(player.Opponent.BoardZone.Count(minion => minion.IsFrozen) == 3,
            "Might of Menethil without Corpses freezes nothing");

        // One enemy caps the spend even with three Corpses available.
        player = Prep(out game);
        var lone = Core2026Proof.Summon(player.Opponent, "CS2_121");
        CorpseRules.Gain(player, 3);
        Core2026Proof.Play(game, player, "RLK_740");
        Check(lone.IsFrozen, "Might of Menethil freezes the only enemy minion");
        Check(player[GameTag.CORPSES_SPENT_THIS_GAME] == 1,
            "Might of Menethil spends one Corpse for one target despite three available");

        // An all-frozen board spends nothing.
        player = Prep(out game);
        for (int i = 0; i < 2; i++) Core2026Proof.Summon(player.Opponent, "CS2_121").IsFrozen = true;
        CorpseRules.Gain(player, 3);
        Core2026Proof.Play(game, player, "RLK_740");
        Check(player.Opponent.BoardZone.Count == 2 && player.Opponent.BoardZone.All(minion => minion.IsFrozen),
            "Might of Menethil leaves an all-frozen board frozen");
        Check(player[GameTag.CORPSES_SPENT_THIS_GAME] == 0,
            "Might of Menethil spends no Corpses when every enemy is already frozen");
    }

    private static void CoreReprints()
    {
        // [RLK_062] Nerubian Swarmguard: battlecry summons two copies beside itself.
        var player = Prep(out var game);
        Core2026Proof.Play(game, player, "RLK_062");
        Check(player.BoardZone.Count == 3 && player.BoardZone.All(minion => minion.Card.Id == "RLK_062"
            && minion.AttackDamage == 1 && minion.Health == 3 && minion.HasTaunt),
            "Nerubian Swarmguard summons two 1/3 Taunt copies");

        // [RLK_063] Frostwyrm's Fury: 5 damage to any target, freezes enemy minions, summons a 5/5 Frostwyrm.
        player = Prep(out game);
        var enemies = new[] { Core2026Proof.Summon(player.Opponent, "CS2_121"), Core2026Proof.Summon(player.Opponent, "CS2_121") };
        Core2026Proof.Play(game, player, "RLK_063", player.Opponent.Hero);
        Check(player.Opponent.Hero.Damage == 5, "Frostwyrm's Fury deals 5 to the enemy hero");
        Check(enemies.All(minion => minion.IsFrozen), "Frostwyrm's Fury freezes all enemy minions");
        var frostwyrm = player.BoardZone.Single();
        Check(frostwyrm.Card.Id == "RLK_063t" && frostwyrm.AttackDamage == 5 && frostwyrm.Health == 5,
            "Frostwyrm's Fury summons a 5/5 Frostwyrm");

        // [RLK_066] Hematurge: spends one Corpse and Discoveres a Blood Rune card into the hand.
        player = Prep(out game);
        PinnedPoolFixture.Use(game); // the Discover pool comes from the accepted golden pool manifest
        CorpseRules.Gain(player, 3);
        Core2026Proof.Play(game, player, "RLK_066");
        while (game.GetPendingDecisions().Count > 0) CoreCostProof.Answer(game);
        Check(player[GameTag.CORPSES_SPENT_THIS_GAME] == 1, "Hematurge spends one Corpse");
        Check(player.HandZone.Any(card => card.Card[GameTag.COST_BLOOD] > 0), "Hematurge Discovers a Blood Rune card");

        // [RLK_083] Deathchiller: after each friendly spell, two random enemies take 1 damage.
        player = Prep(out game);
        var chillerTargets = new[] { Core2026Proof.Summon(player.Opponent, "CS2_121"), Core2026Proof.Summon(player.Opponent, "CS2_121") };
        Core2026Proof.Summon(player, "RLK_083");
        int before = player.Opponent.Hero.Damage + chillerTargets.Sum(minion => minion.Damage);
        Core2026Proof.Play(game, player, "RLK_038", player.Opponent.Hero);
        Check(player.Opponent.Hero.Damage + chillerTargets.Sum(minion => minion.Damage) == before + 4,
            "Deathchiller deals 1 damage to two random enemies on top of Icy Touch's 2");

        // [RLK_086] Frostmourne: records the minions the weapon killed and summons them when it breaks.
        player = Prep(out game);
        var grunt = Core2026Proof.Summon(player.Opponent, "CS2_121"); // 2/2 dies to the 4-attack weapon
        var wisp = Core2026Proof.Summon(player.Opponent, "CS2_231");
        var secondWisp = Core2026Proof.Summon(player.Opponent, "CS2_231");
        Core2026Proof.Play(game, player, "RLK_086");
        Check(game.Process(HeroAttackTask.Any(player, grunt)) && grunt.Zone == player.Opponent.GraveyardZone,
            "Frostmourne's first swing kills the Grunt");
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        Check(game.Process(HeroAttackTask.Any(player, wisp)) && wisp.Zone == player.Opponent.GraveyardZone,
            "Frostmourne's second swing kills the first Wisp");
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        Check(game.Process(HeroAttackTask.Any(player, secondWisp)) && secondWisp.Zone == player.Opponent.GraveyardZone,
            "Frostmourne's third swing kills the second Wisp and breaks the weapon");
        Check(player.Hero.Weapon == null, "Frostmourne is spent after three swings");
        Check(player.BoardZone.Count == 3
            && player.BoardZone.Count(minion => minion.Card.Id == "CS2_231") == 2
            && player.BoardZone.Any(minion => minion.Card.Id == "CS2_121" && minion.Health == 2),
            "Frostmourne's deathrattle summons every minion it killed");
        Check(player.Opponent.BoardZone.Count == 0, "the summoned minions are fresh bodies on Frostmourne's side");

        // [RLK_087] Asphyxiate: destroys the highest Attack enemy minion.
        player = Prep(out game);
        var ogre = Core2026Proof.Summon(player.Opponent, "CS2_200"); // 6/7
        var shieldmasta = Core2026Proof.Summon(player.Opponent, "CS2_179"); // 3/5
        Core2026Proof.Play(game, player, "RLK_087");
        Check(ogre.Zone == player.Opponent.GraveyardZone && shieldmasta.Zone == player.Opponent.BoardZone,
            "Asphyxiate destroys the highest Attack enemy minion");

        // [RLK_118] Tomb Guardians: two 2/2 Taunt Zombies; 4 Corpses give them Reborn.
        player = Prep(out game);
        Core2026Proof.Play(game, player, "RLK_118");
        Check(player.BoardZone.Count(minion => minion.Card.Id == "RLK_118t3" && minion.HasTaunt && minion[GameTag.REBORN] == 0) == 2,
            "Tomb Guardians summons two 2/2 Taunt Zombies without Corpses");
        CorpseRules.Gain(player, 4);
        Core2026Proof.Play(game, player, "RLK_118");
        Check(player.BoardZone.Count(minion => minion.Card.Id == "RLK_118t3" && minion[GameTag.REBORN] == 1) == 2,
            "Tomb Guardians spends 4 Corpses to give the new Zombies Reborn");
        Check(player[GameTag.CORPSES_SPENT_THIS_GAME] == 4, "Tomb Guardians spends exactly 4 Corpses");

        // [RLK_505] Marrow Manipulator: spends up to 5 Corpses, 2 damage to a random enemy per Corpse.
        player = Prep(out game);
        var manipulatorTargets = new[] { Core2026Proof.Summon(player.Opponent, "CS2_200"), Core2026Proof.Summon(player.Opponent, "CS2_179") };
        CorpseRules.Gain(player, 5);
        Core2026Proof.Play(game, player, "RLK_505");
        Check(player[GameTag.CORPSES_SPENT_THIS_GAME] == 5, "Marrow Manipulator spends 5 Corpses");
        Check(manipulatorTargets.Sum(minion => minion.Damage) + (player.Opponent.Hero.Damage) == 10,
            "Marrow Manipulator deals 2 damage to a random enemy per Corpse");

        // [RLK_712] Blood Tap: +1/+1 to hand minions, +1/+1 more for 2 Corpses.
        player = Prep(out game);
        var firstHand = (Minion)Core2026Proof.Add(player, "CS2_182"); // 4/5 Yeti
        Core2026Proof.Play(game, player, "RLK_712");
        Check(firstHand.AttackDamage == 5 && firstHand.Health == 6, "Blood Tap gives hand minions +1/+1");
        CorpseRules.Gain(player, 2);
        Core2026Proof.Play(game, player, "RLK_712");
        Check(firstHand.AttackDamage == 7 && firstHand.Health == 8, "Blood Tap spends 2 Corpses for +1/+1 more");

        // [RLK_745] Malignant Horror: end of turn, 4 Corpses summon a copy.
        player = Prep(out game);
        Core2026Proof.Summon(player, "RLK_745");
        CorpseRules.Gain(player, 4);
        Core2026Proof.End(game);
        Check(player.BoardZone.Count(minion => minion.Card.Id == "RLK_745") == 2,
            "Malignant Horror spends 4 Corpses at end of turn to summon a copy");
        Check(player[GameTag.CORPSES_SPENT_THIS_GAME] == 4, "Malignant Horror spends exactly 4 Corpses");
    }
}
