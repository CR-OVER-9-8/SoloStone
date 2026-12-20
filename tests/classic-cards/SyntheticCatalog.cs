using System.Xml.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class SyntheticCatalog
{
    internal static void Run()
    {
        var path = Path.GetTempFileName();
        try {
            var root = new XElement("ClassicCatalog", new XAttribute("schema", 2));
            string[] minions = "CS2_118 CS2_119 CS2_120 CS2_121 CS2_125 CS2_131 CS2_168 CS2_171 CS2_172 CS2_179 CS2_182 CS2_200 CS2_201 CS2_231 CS2_222".Split(' ');
            string[] glowCards = "EX1_539 DS1_070 EX1_085 EX1_408 EX1_409 EX1_625".Split(' ');
            string[] baneOfDoomCards = "VAN_EX1_320 VAN_CS2_059 VAN_CS2_065 VAN_EX1_319 VAN_CS2_064 VAN_EX1_306 VAN_EX1_301".Split(' ');
            for (int i = 0; i < 503; i++) {
                string id = i < minions.Length ? "VAN_" + minions[i]
                    : i < minions.Length + glowCards.Length ? "VAN_" + glowCards[i - minions.Length]
                    : i < minions.Length + glowCards.Length + baneOfDoomCards.Length ? baneOfDoomCards[i - minions.Length - glowCards.Length]
                    : i == 380 ? "VAN_EX1_158"
                    : i == 381 ? "VAN_EX1_283"
                    : i == 499 ? "VAN_EX1_158e"
                    : i == 501 ? "VAN_EX1_tk9b"
                    : i == 502 ? "VAN_EX1_tk9" : $"VAN_fixture_{i}";
                bool spell = id == "VAN_EX1_539" || id == "VAN_EX1_408" || id == "VAN_EX1_409" || id == "VAN_EX1_625" || id == "VAN_EX1_320" || id == "VAN_EX1_158";
                root.Add(new XElement("Entity", new XAttribute("CardID", id), new XAttribute("ID", 990000 + i),
                    Tag(GameTag.CARD_SET, 1646), Tag(GameTag.CARDTYPE, (int)(spell ? CardType.SPELL : id == "VAN_EX1_158e" ? CardType.ENCHANTMENT : CardType.MINION)),
                    Tag(GameTag.CLASS, (int)CardClass.NEUTRAL), Tag(GameTag.ATK, id.StartsWith("VAN_EX1_tk9") ? 2 : 1),
                    Tag(GameTag.HEALTH, id.StartsWith("VAN_EX1_tk9") ? 2 : 3), Tag(GameTag.COLLECTIBLE, i < 382 ? 1 : 0),
                    id == "VAN_EX1_320" ? new XElement("Tag", new XAttribute("enumID", (int)GameTag.CARDTEXT),
                        new XAttribute("type", "String"), "$3") : null,
                    id == "VAN_EX1_320" ? Tag(GameTag.COST, 5) : null,
                    id == "VAN_EX1_tk9b" ? Tag(GameTag.CHARGE, 1) : null,
                    id == "VAN_EX1_283" ? Tag(GameTag.FREEZE, 1) : null,
                    id == "VAN_EX1_283" ? Tag(GameTag.BATTLECRY, 1) : null,
                    baneOfDoomCards.Contains(id) && id != "VAN_EX1_320" ? Tag(GameTag.CARDRACE, (int)Race.DEMON) : null));
            }
            root.SetAttributeValue("schema", 3);
            var crocolisk = root.Elements("Entity").Single(e => (string)e.Attribute("CardID") == "VAN_CS2_120");
            crocolisk.SetAttributeValue("base", "CS2_120");
            crocolisk.Add(Tag(GameTag.CARDRACE, (int)Race.BEAST));
            crocolisk.Elements("Tag").Single(t => (int)t.Attribute("enumID") == (int)GameTag.HEALTH).Attribute("value").Remove();
            root.SetAttributeValue("factsSha256", new string('0', 64));
            root.Save(path);
            try {
                ClassicMatchCatalog.ReadCache(path);
                throw new InvalidOperationException("Classic overlay accepted a different facts hash.");
            }
            catch (InvalidDataException) { }
            root.SetAttributeValue("factsSha256", CardFacts.EmbeddedSha256.Value);
            root.Save(path);
            try {
                InstalledClassicDefinitions.InstallPinnedCache(path, (_, _) => true);
                throw new InvalidOperationException("The explicit Classic cache bypassed the pinned rules.");
            }
            catch (InvalidDataException error) when (error.Message.Contains("do not match HearthSim")) { }
            InstalledClassicDefinitions.InstallCache(path, (_, _) => true);
            var deck = minions.SelectMany(id => Enumerable.Repeat(Cards.FromId("VAN_" + id), 2)).ToList();
            var config = new GameConfig { FormatType = FormatType.FT_CLASSIC,
                Player1Deck = deck.ToList(), Player2Deck = deck.ToList(), SkipMulligan = true };
            var classic = new Game(config);
            var standard = new Game(new GameConfig { FormatType = FormatType.FT_STANDARD });
            var original = Cards.FromId("CS2_120");
            var variant = Cards.FromId("VAN_CS2_120");
            if (variant.Health != original.Health || variant.ATK != 1 || original.ATK != 2 || variant.Cost != 0)
                throw new InvalidDataException("Classic overlay did not inherit, override and omit the expected tags.");
            if (!Cards.IsFormatLegal(variant, FormatType.FT_CLASSIC) ||
                Cards.IsFormatLegal(original, FormatType.FT_CLASSIC) || Cards.IsFormatLegal(variant, FormatType.FT_STANDARD) ||
                ClassicMatchCatalog.Resolve(classic, original) != variant || ClassicMatchCatalog.Resolve(standard, original) != original ||
                !Cards.RandomPool(classic).All.Any(c => c.Id == variant.Id) || Cards.RandomPool(standard).All.Any(c => c.Id == variant.Id))
                throw new InvalidDataException("Synthetic Classic identity, admission or pool isolation failed.");
            Console.WriteLine("PASS synthetic Classic identity, legality and pools");
            classic.StartGame();
            var restored = Game.LoadSnapshot(classic.SaveSnapshot(), config);
            if (restored.PoolFormat != GenerationFormat.Classic || !Cards.RandomPool(restored).All.Contains(variant))
                throw new InvalidDataException("Restoring with the original Classic configuration changed the pool.");
            Console.WriteLine("PASS Classic snapshot with the original configuration");
            ClassicPoweredUpScenarios.Run(classic);
            var baneGame = new Game(config);
            baneGame.StartGame();
            TestBaneOfDoom(baneGame, variant);
            var rulesGame = new Game(config);
            rulesGame.StartGame();
            TestFrostAndSoul(rulesGame, variant);
        }
        finally { File.Delete(path); }
    }

    private static void TestBaneOfDoom(Game classic, Card victimDefinition)
    {
        var player = classic.CurrentPlayer;
        player.BaseMana = 10;
        player.UsedMana = 0;

        var bane = Cards.FromId("VAN_EX1_320");
        var expectedDemons = new HashSet<string>(
            "VAN_CS2_059 VAN_CS2_065 VAN_EX1_319 VAN_CS2_064 VAN_EX1_306 VAN_EX1_301".Split(' '));
        if (bane.Type != CardType.SPELL || bane.Cost != 5 || bane.Text != "$2" ||
            !expectedDemons.SetEquals(bane.Entourage))
            throw new InvalidDataException("Classic Bane of Doom has the wrong definition or Demon roster.");

        var spell = Generic.DrawCard(player, bane);
        var manaBefore = player.RemainingMana;
        if (spell.Cost != 5 ||
            !classic.Process(PlayCardTask.Any(player, spell, player.Opponent.Hero)))
            throw new InvalidDataException("Classic Bane of Doom could not be played on the enemy hero.");
        if (player.RemainingMana != manaBefore - 5 ||
            player.Opponent.Hero.Damage != 2 ||
            spell.Zone != player.GraveyardZone ||
            player.BoardZone.Count != 0)
            throw new InvalidDataException("Classic Bane of Doom did not deal two damage, spend five mana and stay off the board.");

        var victim = (Minion)Entity.FromCard(player.Opponent, victimDefinition, zone: player.Opponent.BoardZone);
        spell = Generic.DrawCard(player, bane);
        manaBefore = player.RemainingMana;
        if (!classic.Process(PlayCardTask.Any(player, spell, victim)))
            throw new InvalidDataException("Classic Bane of Doom could not be played on a minion.");
        if (player.RemainingMana != manaBefore - 5 ||
            victim.Damage != 2 ||
            !player.Opponent.BoardZone.Contains(victim) ||
            player.BoardZone.Count != 0)
            throw new InvalidDataException("Classic Bane of Doom did not deal two non-lethal damage without summoning a Demon.");

        player.UsedMana = 0;
        spell = Generic.DrawCard(player, bane);
        manaBefore = player.RemainingMana;
        if (!classic.Process(PlayCardTask.Any(player, spell, victim)))
            throw new InvalidDataException("Classic Bane of Doom could not finish off a damaged minion.");
        if (player.RemainingMana != manaBefore - 5 ||
            player.Opponent.BoardZone.Contains(victim) ||
            victim.Zone != player.Opponent.GraveyardZone ||
            player.BoardZone.Count != 1)
            throw new InvalidDataException("Classic Bane of Doom did not kill the target and summon exactly one Demon.");

        var summoned = player.BoardZone.Single();
        if (!expectedDemons.Contains(summoned.Card.Id) ||
            !summoned.Card.IsRace(Race.DEMON) ||
            summoned.Card.Type != CardType.MINION)
            throw new InvalidDataException("Classic Bane of Doom did not summon a Classic Demon minion.");

        Console.WriteLine("PASS Classic Bane of Doom damage, cost, kill and summon");
    }

    private static void TestFrostAndSoul(Game game, Card victimDefinition)
    {
        var p = game.CurrentPlayer;
        p.BaseMana = 10;
        var enemy = p.Opponent;
        var victim = (Minion)Entity.FromCard(enemy, victimDefinition, zone: enemy.BoardZone);
        var frost = (Minion)Generic.DrawCard(p, Cards.FromId("VAN_EX1_283"));
        if (!game.Process(PlayCardTask.Any(p, frost, victim)) || !victim.IsFrozen)
            throw new InvalidDataException("Classic Frost Elemental Battlecry did not freeze its target.");
        frost.IsExhausted = false;
        if (!game.Process(MinionAttackTask.Any(p, frost, enemy.Hero)))
            throw new InvalidDataException("Classic Frost Elemental attack rejected.");
        bool combatFroze = enemy.Hero.IsFrozen;

        var soul = Generic.DrawCard(p, Cards.FromId("VAN_EX1_158"));
        if (!game.Process(PlayCardTask.Any(p, soul)))
            throw new InvalidDataException("Classic Soul of the Forest play rejected.");
        frost.ToBeDestroyed = true;
        game.DeathProcessingAndAuraUpdate();
        var treant = p.BoardZone.Single();
        game.Process(EndTurnTask.Any(p));
        if (combatFroze || treant.Card.Id != "VAN_EX1_tk9" || treant.HasCharge
            || treant.AttackDamage != 2 || treant.Health != 2 || treant.Zone != p.BoardZone)
            throw new InvalidDataException($"Classic card rules: combat froze={combatFroze}, Treant={treant.Card.Id}, Charge={treant.HasCharge}, survived={treant.Zone == p.BoardZone}.");
        Console.WriteLine("PASS Classic Frost Elemental and Soul of the Forest");
    }

    private static XElement Tag(GameTag tag, int value) =>
        new XElement("Tag", new XAttribute("enumID", (int)tag), new XAttribute("value", value));
}
