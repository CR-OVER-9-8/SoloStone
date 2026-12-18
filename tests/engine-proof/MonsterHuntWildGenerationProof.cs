using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-spell-generation")]
    internal static void VerifyWildSpellGeneration()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { LeylineDeckOrigin, SpitefulDeckReveal, RandomSpellRecipients,
            RandomTriggerRecipients, LegacyManaAuras, PortalFloor })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void LeylineDeckOrigin()
    {
        var deck = Enumerable.Repeat("CS2_182", 11).Append("CS2_029").ToArray();
        var game = HeroFight("GILA_900h", p1Deck: deck, p2Deck: deck, p1Hand: new[] { "LOOT_537" }, wildPool: true);
        var player = game.Player1;
        var original = player.DeckZone.Single(card => card.Card.Id == "CS2_029");
        Generic.Draw(player, original);
        var stolen = player.Opponent.DeckZone.Single(card => card.Card.Id == "CS2_029");
        Generic.DrawFrom(player, player.Opponent, stolen);
        var created = PlayToHand(player, "CS2_029");
        var coin = PlayToHand(player, "GAME_005");
        Check(game.HistoryFacts.Query.StartedInDeck(original.Id, player.Id) &&
            game.HistoryFacts.Query.StartedInDeck(stolen.Id, player.Opponent.Id) &&
            !game.HistoryFacts.Query.StartedInDeck(stolen.Id, player.Id) &&
            !game.HistoryFacts.Query.StartedInDeck(created.Id, player.Id), "identical definitions have distinct origins");
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "LOOT_537"));
        Check(original.Cost == 4 && stolen.Cost == 2 && created.Cost == 2 && coin.Cost == 0,
            "Leyline discounts the stolen and generated Fireballs and floors a generated Coin at zero");
        Console.WriteLine("PASS M7 mechanic LOOT_537: true starting-deck origin, matching stolen and generated copies, and zero-cost floor");
    }

    private static void SpitefulDeckReveal()
    {
        foreach (bool hasSpell in new[] { false, true })
        foreach (bool roomForSummon in new[] { false, true })
        {
            var deck = Enumerable.Repeat("CS2_182", 11).Append(hasSpell ? "CS2_029" : "CS2_182").ToArray();
            var board = Enumerable.Repeat("CS2_182", roomForSummon ? 0 : 6).ToArray();
            var game = HeroFight("GILA_900h", p1Deck: deck, startingBoard: board,
                p1Hand: new[] { "LOOT_539", "CS2_024" }, wildPool: true);
            var player = game.Player1;
            var summoner = player.HandZone.Single(card => card.Card.Id == "LOOT_539");
            var spell = player.DeckZone.SingleOrDefault(card => card.Card.Type == CardType.SPELL);
            int position = spell?.ZonePosition ?? 0;
            Check((spell != null) == hasSpell, "fixture puts its only eligible spell in the deck");
            PlayCard(game, player, summoner);
            var history = game.PowerHistory.Full.ToList();
            var reveals = history.OfType<PowerHistoryBlockStart>()
                .Where(block => block.BlockType == BlockType.REVEAL_CARD && block.Source == summoner.Id).ToArray();
            Check(reveals.Length == (hasSpell ? 1 : 0), "Summoner reveals exactly one deck spell when available");
            if (hasSpell)
            {
                int reveal = history.IndexOf(reveals[0]);
                Check(reveals[0].Target == spell.Id && history[reveal + 1] is PowerHistoryShowEntity show &&
                    show.Entity.Id == spell.Id && show.Entity.Name == "CS2_029" && show.Entity.Tags[GameTag.REVEALED] == 1 &&
                    history[reveal + 2] is PowerHistoryHideEntity hide && hide.EntityID == spell.Id && hide.Zone == Zone.DECK &&
                    spell[GameTag.REVEALED] == 0, "the chosen spell is temporarily revealed and then hidden in the deck");
                Check(spell.Zone == player.DeckZone && spell.ZonePosition == position, "the revealed spell stays in position");
            }
            if (hasSpell && roomForSummon)
                Check(player.BoardZone.Count == 2 && player.BoardZone.Single(card => card.Id != summoner.Id).Card.Cost == 4,
                    "Summoner creates a minion in the revealed Fireball's four-mana tier");
            else
                Check(player.BoardZone.Count == board.Length + 1, "an empty spell pool or full board prevents the summon");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_539: exact spell reveal and rehide, four-mana summon, no deck spell, and full board");
    }

    // Arcane Flow can split on entering hand. Validate the actual pair (or single remaining slot)
    // and check the parent against the generation pool, which never contains Shattered tokens.
    private static IPlayable[] GeneratedSpellRoots(IPlayable[] cards, bool crowded)
    {
        var groups = cards.GroupBy(c => c.Card.Shatter is { } family && c.Card.Id != family.ParentId
            ? c.Game.IdEntityDic[c[GameTag.DISPLAYED_CREATOR]] : c).ToArray();
        foreach (var group in groups.Where(group => !group.Contains(group.Key)))
        {
            var family = group.Key.Card.Shatter;
            Check(family != null && group.Key.Card.Id == family.ParentId
                && group.All(c => c.Controller == group.Key.Controller)
                && group.Count() == (crowded ? 1 : 2)
                && group.Any(c => c.Card.Id == family.FirstHalfId)
                && (crowded || group.Any(c => c.Card.Id == family.SecondHalfId)), "generated complementary Shatter halves");
        }
        return groups.Select(group => group.Key).ToArray();
    }

    private static void RandomSpellRecipients()
    {
        foreach ((string id, int expected, bool anyClass) in
            new[] { ("OG_090", 3, false), ("KAR_009", 1, false), ("AT_007", 1, true) })
        foreach (bool crowded in new[] { false, true })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { id }, wildPool: true);
            var player = game.Player1;
            var enemy = player.Opponent;
            var source = player.HandZone.Single(card => card.Card.Id == id);
            if (crowded)
                while (!player.HandZone.IsFull) PlayToHand(player, "CS2_182");
            var before = player.HandZone.Select(card => card.Id).ToHashSet();
            var enemyBefore = enemy.HandZone.Select(card => card.Id).ToHashSet();
            var pool = RandomCardTask.GetCardList(source, CardType.SPELL, anyClass ? CardClass.INVALID : CardClass.MAGE);
            Check(pool.Count > 1 && (anyClass
                ? pool.Select(card => card.Class).Distinct().Count() > 1
                : pool.All(card => card.Class == CardClass.MAGE || card[GameTag.MULTIPLE_CLASSES] != 0)),
                "generation pool contains the intended class scope");
            PlayCard(game, player, source);
            var own = GeneratedSpellRoots(player.HandZone.Where(card => !before.Contains(card.Id)).ToArray(), crowded);
            var opposing = GeneratedSpellRoots(enemy.HandZone.Where(card => !enemyBefore.Contains(card.Id)).ToArray(), false);
            Check(own.Length == (crowded ? 1 : expected) && opposing.Length == (anyClass ? 1 : 0),
                id + " fills the remaining slots and gives the opposing spell only for Spellslinger");
            Check(own.All(card => card.Controller == player) && opposing.All(card => card.Controller == enemy) &&
                own.Concat(opposing).All(card => card.Card.Type == CardType.SPELL && pool.Contains(card.Card) &&
                    card.Card[GameTag.QUEST] == 0 && !game.HistoryFacts.Query.StartedInDeck(card.Id, card.Controller.Id)),
                id + " creates eligible spell instances for the correct player");
        }
        Console.WriteLine("PASS M7 mechanic OG_090 KAR_009 AT_007: generated spell count, class scope, recipients, and crowded hands");
    }

    private static void RandomTriggerRecipients()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "GIL_819", "CFM_663", "CS2_231", "CS2_231" },
            p2Board: new[] { "CS2_231" }, p1Hand: new[] { "GIL_677" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var before = player.HandZone.Select(card => card.Id).ToHashSet();
        enemy.BoardZone.Single().Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(player.HandZone.All(card => before.Contains(card.Id)), "Cauldron ignores opposing deaths");
        foreach (var wisp in player.BoardZone.Where(minion => minion.Card.Id == "CS2_231").ToArray()) wisp.Destroy();
        game.DeathProcessingAndAuraUpdate();
        var spells = player.HandZone.Where(card => !before.Contains(card.Id)).ToArray();
        Check(spells.Length == 2 && spells.All(card => card.Card.Type == CardType.SPELL &&
            (card.Card.Class == CardClass.SHAMAN || card.Card[GameTag.MULTIPLE_CLASSES] != 0)),
            "Cauldron generates an eligible Shaman spell for each simultaneous friendly death");
        Console.WriteLine("PASS M7 mechanic GIL_819: simultaneous friendly deaths each make a Shaman spell while enemy deaths create none");

        before = player.HandZone.Select(card => card.Id).ToHashSet();
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "GIL_677"));
        var rewards = player.HandZone.Where(card => !before.Contains(card.Id)).ToArray();
        var echo = rewards.Single(card => card.Card.Id == "GIL_677");
        var legendary = rewards.Single(card => card.Id != echo.Id);
        Check(legendary.Card.Type == CardType.MINION && legendary.Card.Rarity == Rarity.LEGENDARY,
            "Face Collector creates a Legendary minion and a separate Echo copy");
        before = player.HandZone.Select(card => card.Id).ToHashSet();
        Check(game.Process(EndTurnTask.Any(player)), "finish the generating player's turn");
        var demon = player.HandZone.Single(card => !before.Contains(card.Id));
        Check(demon.Card.Type == CardType.MINION && demon.Card.IsRace(Race.DEMON) && echo.Zone != player.HandZone,
            "the owner's end turn generates one Demon and clears Echo");
        before = player.HandZone.Select(card => card.Id).ToHashSet();
        Check(game.Process(EndTurnTask.Any(enemy)), "finish the opposing turn");
        var draw = player.HandZone.Single(card => !before.Contains(card.Id));
        Check(draw.Card.Id == "CS2_182" && game.HistoryFacts.Query.StartedInDeck(draw.Id, player.Id),
            "the opposing end turn gives only the normal following turn draw");
        Console.WriteLine("PASS M7 mechanic CFM_663 GIL_677: owner end-turn Demon, distinct Legendary minion, and Echo expiry");
    }

    private static void LegacyManaAuras()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "EX1_608", "OG_322" }, p2Board: new[] { "ICC_083" },
            p1Hand: new[] { "CS2_029", "CS2_008", "CS2_106", "CS2_182" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var fireball = player.HandZone.Single(card => card.Card.Id == "CS2_029");
        var moonfire = player.HandZone.Single(card => card.Card.Id == "CS2_008");
        var weapon = player.HandZone.Single(card => card.Card.Id == "CS2_106");
        var opposingSpell = PlayToHand(enemy, "CS2_029");
        var opposingWeapon = PlayToHand(enemy, "CS2_106");
        game.AuraUpdate();
        Check(fireball.Cost == 4 && moonfire.Cost == 1 && weapon.Cost == weapon.Card.Cost - 2 &&
            player.HandZone.Where(card => card.Card.Type == CardType.MINION).All(card => card.Cost == 4) &&
            opposingSpell.Cost == 4 && opposingWeapon.Cost == opposingWeapon.Card.Cost,
            $"cost auras affect the correct type and side and respect Apprentice's floor (Fireball {fireball.Cost}, Moonfire {moonfire.Cost})");
        enemy.BoardZone.Single().Silence();
        game.AuraUpdate();
        Check(fireball.Cost == 3 && moonfire.Cost == 0, "removing the opposing aura leaves Sorcerer's Apprentice while printed zero remains zero");
        foreach (var minion in player.BoardZone) minion.Silence();
        game.AuraUpdate();
        Check(fireball.Cost == 4 && weapon.Cost == weapon.Card.Cost, "silencing the discounts restores the normal prices");
        Console.WriteLine("PASS M7 mechanic EX1_608 OG_322 ICC_083: own spell and weapon discounts, opposing spell surcharge, and Silence rollback");
    }

    private static void PortalFloor()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "EX1_315", "EX1_315", "CS2_231", "CS2_171", "CS2_182", "CS2_029" });
        var player = game.Player1;
        var portals = player.HandZone.Where(card => card.Card.Id == "EX1_315").Cast<Minion>().ToArray();
        var wisp = player.HandZone.Single(card => card.Card.Id == "CS2_231");
        var boar = player.HandZone.Single(card => card.Card.Id == "CS2_171");
        var yeti = player.HandZone.First(card => card.Card.Id == "CS2_182");
        var fireball = player.HandZone.Single(card => card.Card.Id == "CS2_029");
        PlayCard(game, player, portals[0]);
        Check(wisp.Cost == 0 && boar.Cost == 1 && yeti.Cost == 2 && fireball.Cost == 4,
            $"one Portal preserves zero and one and reduces the four-cost minion by two, got {wisp.Cost}/{boar.Cost}/{yeti.Cost}/{fireball.Cost}");
        PlayCard(game, player, portals[1]);
        Check(wisp.Cost == 0 && boar.Cost == 1 && yeti.Cost == 1, "two Portals stop the stacked reduction at one");
        portals[0].Silence();
        game.AuraUpdate();
        Check(wisp.Cost == 0 && boar.Cost == 1 && yeti.Cost == 2, "silencing the older Portal leaves the other discount");
        portals[1].Silence();
        game.AuraUpdate();
        Check(wisp.Cost == 0 && boar.Cost == 1 && yeti.Cost == 4, "removing both Portals fully restores the original prices");
        Console.WriteLine("PASS M7 mechanic EX1_315: printed zero, single and stacked one-mana floor, spell exclusion, and Silence rollback");
    }
}
