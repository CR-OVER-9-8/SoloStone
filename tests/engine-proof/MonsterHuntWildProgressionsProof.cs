using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-progressions")]
    internal static void VerifyWildProgressions()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { RubySpellstoneProgress, MithrilSpellstoneProgress, MurlocQuestProgress, JungleGiantsProgress })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void RubySpellstoneProgress()
    {
        string[] levels = { "LOOT_103", "LOOT_103t1", "LOOT_103t2" };
        for (int level = 0; level < levels.Length; level++)
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { levels[0] }, wildPool: true);
            var player = game.Player1;
            var enemy = player.Opponent;
            int stoneId = player.HandZone.Single(card => card.Card.Id == levels[0]).Id;
            IPlayable Spellstone() => player.HandZone.Single(card => card.Id == stoneId);
            Check(game.Process(EndTurnTask.Any(player)), "let the opponent play an Elemental");
            PlayCard(game, enemy, PlayToHand(enemy, "UNG_809"));
            Check(Spellstone().Card.Id == levels[0] && Spellstone()[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0,
                "Ruby Spellstone ignores opposing Elemental plays");
            Check(game.Process(EndTurnTask.Any(enemy)), "return to the holder's turn");
            PlayCard(game, player, PlayToHand(player, "CS2_231"));
            Check(Spellstone()[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0, "Ruby Spellstone ignores a friendly non-Elemental");
            for (int i = 1; i <= 2 * level; i++)
            {
                var before = Spellstone().Card.Id;
                PlayCard(game, player, PlayToHand(player, "UNG_809"));
                Check(Spellstone().Card.Id == levels[i / 2] &&
                    (i % 2 == 0 || Spellstone()[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1 && Spellstone().Card.Id == before),
                    "each two friendly Elemental plays upgrades the held actor by one level");
            }
            foreach (var card in player.HandZone.Where(card => card.Id != stoneId).ToArray())
                player.SetasideZone.Add(player.HandZone.Remove(card));
            var hand = player.HandZone.Select(card => card.Id).ToHashSet();
            PlayCard(game, player, Spellstone());
            var created = player.HandZone.Where(card => !hand.Contains(card.Id)).ToArray();
            var spells = GeneratedSpellRoots(created, false);
            Check(spells.Length == level + 1 && spells.All(card => card.Card.Type == CardType.SPELL &&
                (card.Card.Class == CardClass.MAGE || card.Card[GameTag.MULTIPLE_CLASSES] != 0)),
                $"Ruby level {level} expected {level + 1} Mage spells, got " + string.Join(", ", created.Select(c => c.Card.Id)));
        }
        Console.WriteLine("PASS M7 mechanic LOOT_103 LOOT_103t1 LOOT_103t2: two friendly Elemental plays per rank, opposing control, retained actor and spell counts");
    }

    private static void MithrilSpellstoneProgress()
    {
        string[] levels = { "LOOT_203", "LOOT_203t2", "LOOT_203t3" };
        for (int level = 0; level < levels.Length; level++)
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { levels[0] }, wildPool: true,
                startingBoard: level == 2 ? Enumerable.Repeat("CS2_182", 4).ToArray() : null);
            var player = game.Player1;
            var enemy = player.Opponent;
            int stoneId = player.HandZone.Single(card => card.Card.Id == levels[0]).Id;
            IPlayable Spellstone() => player.HandZone.Single(card => card.Id == stoneId);
            Check(game.Process(EndTurnTask.Any(player)), "let the opponent equip a weapon");
            PlayCard(game, enemy, PlayToHand(enemy, "CS2_106"));
            Check(Spellstone().Card.Id == levels[0], "Mithril Spellstone ignores an opponent equip");
            Check(game.Process(EndTurnTask.Any(enemy)), "return to the holder's turn");
            if (level > 0)
            {
                PlayCard(game, player, PlayToHand(player, "OG_312"));
                var hook = player.Hero.Weapon;
                Check(hook.Card.Id == "OG_058" && hook.AttackDamage == 1 && hook.Durability == 3 &&
                    Spellstone().Card.Id == levels[1], "the First Mate equips its exact Hook and upgrades Mithril once");
                Check(game.Process(HeroAttackTask.Any(player, enemy.Hero)) && Spellstone().Card.Id == levels[1],
                    "attacking with the Hook does not count as another equip");
            }
            if (level == 2)
            {
                PlayCard(game, player, PlayToHand(player, "CS2_106"));
                Check(Spellstone().Card.Id == levels[2], "replacing the weapon upgrades Mithril to its final rank");
            }
            int capacity = player.BoardZone.FreeSpace;
            PlayCard(game, player, Spellstone());
            var golems = player.BoardZone.Where(card => card.Card.Id == "LOOT_203t4").ToArray();
            Check(golems.Length == Math.Min(capacity, level + 1) &&
                golems.All(card => card.AttackDamage == 5 && card.Health == 5), "Mithril summons the correct 5/5s up to board capacity");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_203 LOOT_203t2 LOOT_203t3 LOOT_203t4 OG_312 OG_058: equip-triggered upgrades, exact Rusty Hook and Golems, enemy and swing controls, and capacity");
    }

    private static void MurlocQuestProgress()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "UNG_942" }, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var quest = (Spell)player.HandZone.Single(card => card.Card.Id == "UNG_942");
        PlayCard(game, player, quest);
        Check(game.Process(EndTurnTask.Any(player)), "give the opposing Murlocs a real turn");
        PlayCard(game, enemy, PlayToHand(enemy, "CFM_310"));
        Check(enemy.BoardZone.Count == 4 && quest.QuestProgress == 0, "Unite the Murlocs ignores enemy summons");
        Check(game.Process(EndTurnTask.Any(enemy)), "return to the quest owner's turn");
        for (int wave = 1; wave <= 2; wave++)
        {
            PlayCard(game, player, PlayToHand(player, "CFM_310"));
            Check(player.BoardZone.Count == 4 && player.BoardZone.All(minion => minion.Card.Id == "CFM_310t" &&
                minion.Card.IsRace(Race.MURLOC) && minion.AttackDamage == 1 && minion.Health == 1),
                "Call in the Finishers summons four exact 1/1 Murlocs");
            Check(wave < 2 ? quest.QuestProgress == 4 * wave && player.SecretZone.Quest == quest
                : quest.Zone == player.GraveyardZone && player.SecretZone.Quest == null &&
                    player.HandZone.Count(card => card.Card.Id == "UNG_942t") == 1,
                $"friendly Murlocs advance the quest by one each (wave {wave}, progress {quest.QuestProgress})");
            foreach (var minion in player.BoardZone.ToArray()) minion.Destroy();
            game.DeathProcessingAndAuraUpdate();
        }
        var before = player.HandZone.Select(card => card.Id).ToHashSet();
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "UNG_942t"));
        Check(player.SecretZone.Quest == null && player.HandZone.IsFull &&
            player.HandZone.Where(card => !before.Contains(card.Id)).All(card => card.Card.Type == CardType.MINION && card.Card.IsRace(Race.MURLOC)),
            "Megafin fills only available spaces with Murlocs after the single quest completion");
        Console.WriteLine("PASS M7 mechanic UNG_942 UNG_942t CFM_310 CFM_310t: friendly-only quest progress, exact summons, single reward and Murloc hand fill");
    }

    private static void JungleGiantsProgress()
    {
        var deck = Enumerable.Repeat("CS2_182", 11).Append("CS2_029").ToArray();
        var game = HeroFight("GILA_400h", p1Hand: new[] { "UNG_116" }, p1Deck: deck, wildPool: true);
        var player = game.Player1;
        var enemy = player.Opponent;
        var quest = (Spell)player.HandZone.Single(card => card.Card.Id == "UNG_116");
        PlayCard(game, player, quest);
        Check(game.Process(EndTurnTask.Any(player)), "allow an opposing giant");
        PlayCard(game, enemy, PlayToHand(enemy, "CS2_200"));
        Check(quest.QuestProgress == 0 && game.Process(EndTurnTask.Any(enemy)), "Jungle Giants ignores the opponent");
        PlayCard(game, player, PlayToHand(player, "CS2_182"));
        Check(quest.QuestProgress == 0, "Jungle Giants ignores a friendly four-Attack minion");
        for (int i = 1; i <= 5; i++)
        {
            PlayCard(game, player, PlayToHand(player, "CS2_200"));
            Check(quest.QuestProgress == i && player.HandZone.Any(card => card.Card.Id == "UNG_116t") == (i == 5),
                "Jungle Giants counts each qualifying summon and grants Barnabus only after five");
        }
        PlayCard(game, player, player.HandZone.Single(card => card.Card.Id == "UNG_116t"));
        Check(player.DeckZone.Any(card => card.Card.Id == "CS2_029" && card.Cost == 4) &&
            player.DeckZone.Where(card => card.Card.Type == CardType.MINION)
                .All(card => card.Cost == 0 && HasAttachment(card, "UNG_116te")) &&
            player.HandZone.Where(card => card.Card.Type == CardType.MINION).All(card => card.Cost > 0),
            "Barnabus sets only the cost of the minions still in the owner's deck to zero");
        Console.WriteLine("PASS M7 mechanic UNG_116 UNG_116t UNG_116te: qualifying friendly summons, exact reward threshold and deck-only minion pricing");
    }
}
