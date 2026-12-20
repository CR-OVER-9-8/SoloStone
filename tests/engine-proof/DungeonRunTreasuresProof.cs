using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.DungeonRun;
using SabberStoneCore.Config;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

// Dungeon Run's passive treasures (data/runs/loot-v1.json): each resolves as Start of Game from the loadout, keeps working
// after a snapshot, and changes only what the treasure says.
internal static class DungeonRunTreasuresProof
{
    private static void Check(bool value, string message) => Core2026Proof.Check(value, "dungeon run treasures: " + message);

    private static Game Fight(string treasure, string[] deck = null, int health = 0, CardClass hero = CardClass.MAGE, int copies = 1, string[] bossDeck = null)
    {
        var config = new GameConfig {
            StartPlayer = 1, Player1HeroClass = hero, Player2HeroCard = Cards.FromId("LOOTA_BOSS_42h"), Player2HeroClass = CardClass.SHAMAN,
            Player1Deck = (deck ?? Enumerable.Repeat("CS2_182", 10).ToArray()).Select(Cards.FromId).ToList(),
            Player2Deck = (bossDeck ?? Enumerable.Repeat("CS2_120", 10).ToArray()).Select(Cards.FromId).ToList(),
            Shuffle = false, SkipMulligan = true, History = true, RandomSeed = 11, SkipCoin = true,
            Player1StartingHealth = health, Player1Loadout = treasure == null ? null : Enumerable.Repeat(treasure, copies).ToArray(),
        };
        var game = new Game(config);
        game.StartGame();
        return game;
    }

    private static Game Reload(Game game) => Game.LoadSnapshot(game.SaveSnapshot());

    private static Game[] Both(string treasure, string[] deck = null) => new[] { Fight(treasure, deck), Reload(Fight(treasure, deck)) };

    // Give an otherwise eligible printing only the future set tag: neither type nor legacy exclusions can mask a leak.
    private static void CheckTreasurePool(string releasedId, Func<Card, bool> eligible)
    {
        Card released = Cards.FromId(releasedId);
        Check(eligible(released), releasedId + " remains eligible for its treasure");
        Card future = released.Clone();
        future.Tags[GameTag.CARD_SET] = (int)Cards.FromId("BE_257").Set;
        Check(!eligible(future), releasedId + " is excluded from its treasure when printed in Black Empire");
    }

    [GroupProof("dungeon-run-treasures")]
    internal static void Run()
    {
        CheckTreasurePool("LOOT_108", DungeonRunActiveTreasures.IsForgeWeapon);
        CheckTreasurePool("EX1_295", DungeonRunTreasures.IsTomeSecret);
        Game plain = Fight(null);

        // Battle Totem / Totem of the Dead: the player's Battlecries / Deathrattles trigger twice; the boss's do not.
        foreach (Game totem in Both("LOOTA_846"))
        {
            int hand = totem.Player1.HandZone.Count;
            Play(totem, totem.Player1, "EX1_015");
            Check(totem.Player1.HandZone.Count == hand + 2, "Battle Totem: Battlecry twice");
            End(totem);
            hand = totem.Player2.HandZone.Count;
            Play(totem, totem.Player2, "EX1_015");
            Check(totem.Player2.HandZone.Count == hand + 1, "Battle Totem: only the player's");
        }
        foreach (Game dead in Both("LOOTA_845"))
        {
            var hoarder = Summon(dead.Player1, "EX1_096");
            int hand = dead.Player1.HandZone.Count;
            Kill(dead, hoarder);
            Check(dead.Player1.HandZone.Count == hand + 2, "Totem of the Dead: Deathrattle twice");
        }

        // Captured Flag: the player's minions have +1/+1, the boss's do not.
        foreach (Game flag in Both("LOOTA_828"))
        {
            var yeti = Summon(flag.Player1, "CS2_182"); var croc = Summon(flag.Player2, "CS2_120");
            Check(yeti.AttackDamage == 5 && yeti.Health == 6 && croc.AttackDamage == 2, "Captured Flag: +1/+1");
            Check(flag.Player1.AppliedEnchantments?.Any(e => e.Card.Id == "LOOTA_828e2") == true, "Captured Flag: the player enchantment");
        }

        // Clone and reload a populated Cloak aura before mutating each board independently.
        Game cloaked = Fight("LOOTA_832");
        var yetiUnderCloak = Summon(cloaked.Player1, "CS2_182");
        var transformed = Summon(cloaked.Player1, "CS2_182");
        var bossMinion = Summon(cloaked.Player2, "CS2_182");
        foreach (Game cloak in new[] { cloaked, cloaked.CloneExact(history: true), Reload(cloaked) })
        {
            var yeti = (Minion)cloak.IdEntityDic[yetiUnderCloak.Id];
            var other = (Minion)cloak.IdEntityDic[transformed.Id];
            Check(yeti.HasStealth && other.HasStealth && !((Minion)cloak.IdEntityDic[bossMinion.Id]).HasStealth,
                "Cloak of Invisibility: populated friendly aura survives cloning and reloading");
            Attack(cloak, yeti, cloak.Player2.Hero);
            Check(yeti.HasStealth && cloak.Player2.Hero.Damage == 4, "Cloak of Invisibility: attacking keeps aura Stealth");
            Check(cloak.Player1.AppliedEnchantments?.Any(e => e.Card.Id == "LOOTA_832e2") == true,
                "Cloak of Invisibility: the player enchantment");

            Check(Generic.ChangeEntityBlock(cloak.Player1, other, Cards.FromId("CS2_200"), true) == other,
                "Cloak of Invisibility: transform keeps the entity");
            cloak.AuraUpdate();
            Check(other.HasStealth, "Cloak of Invisibility: a transformed minion keeps Stealth");
            Play(cloak, cloak.Player1, "EX1_332", yeti);
            Check(yeti.IsSilenced && yeti.HasStealth, "Cloak of Invisibility: a silenced minion keeps aura Stealth");

            new SabberStoneCore.Tasks.SimpleTasks.ControlTask(SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET)
                .Process(cloak, cloak.Player2, cloak.Player2.Hero, yeti);
            cloak.DeathProcessingAndAuraUpdate();
            Check(yeti.Controller == cloak.Player2 && !yeti.HasStealth,
                "Cloak of Invisibility: a minion stolen to the boss board loses Stealth");
            Check(other.HasStealth, "Cloak of Invisibility: the rest of the board keeps Stealth");
        }
        var bare = Summon(plain.Player1, "CS2_182");
        Check(!bare.HasStealth, "no treasure, no Stealth");

        // Crystal Gem: one more Mana Crystal than usual on the first turn.
        Check(Fight("LOOTA_801").Player1.BaseMana == plain.Player1.BaseMana + 1, "Crystal Gem: an extra Mana Crystal");

        CostPassives();

        // Justicar's Ring: the Hero Power is the upgraded one and costs (1).
        foreach (var (cls, upgraded) in new[] { (CardClass.MAGE, "AT_132_MAGE"), (CardClass.WARRIOR, "AT_132_WARRIOR"), (CardClass.PRIEST, "AT_132_PRIEST") })
        {
            Game ring = Fight("LOOTA_802", hero: cls);
            Check(ring.Player1.Hero.HeroPower.Card.Id == upgraded && ring.Player1.Hero.HeroPower.Cost == 1, "Justicar's Ring: " + upgraded + " for (1)");
        }

        // Mysterious Tome: three different Secrets in play.
        foreach (Game tome in Both("LOOTA_833"))
            Check(tome.Player1.SecretZone.Count == 3 && tome.Player1.SecretZone.Select(s => s.Card.Id).Distinct().Count() == 3, "Mysterious Tome: 3 Secrets");

        // Potion of Vitality: double the starting Health, a run's too.
        Check(Fight("LOOTA_800").Player1.Hero.Health == 60, "Potion of Vitality: 60 Health");
        Game potion = Fight("LOOTA_800", health: 25);
        Check(potion.Player1.Hero.Health == 50 && potion.Player1.Hero.BaseHealth == 50, "Potion of Vitality: a run's 25 becomes 50");

        // Robe of the Magi: Spell Damage +3.
        Game robe = Fight("LOOTA_825");
        Play(robe, robe.Player1, "CS2_008", robe.Player2.Hero);
        Check(robe.Player2.Hero.Damage == 4, "Robe of the Magi: Moonfire deals 4");

        // Small Backpacks: two more cards at the start.
        Check(Fight("LOOTA_804").Player1.HandZone.Count == plain.Player1.HandZone.Count + 2, "Small Backpacks: 2 cards");

        Game twoPotions = Reload(Fight("LOOTA_800", health: 50, copies: 2));
        Check(twoPotions.Player1.Hero.Health == 200 && twoPotions.Player1.Hero.BaseHealth == 200,
            "two Potions of Vitality: final boss starting Health goes from 50 to 200");
        var flagged = Summon(Reload(Fight("LOOTA_828", copies: 2)).Player1, "CS2_182");
        Check(flagged.AttackDamage == 6 && flagged.Health == 7, "two Captured Flags: +2/+2");
        Game twoGlyphs = Reload(Fight("LOOTA_831", copies: 2));
        Check(twoGlyphs.Player2.HandZone.Concat(twoGlyphs.Player2.DeckZone).All(p => p.Cost == 4),
            "two Glyphs of Warding: enemy minions cost (2) more");
        Game twoRobes = Reload(Fight("LOOTA_825", copies: 2));
        Play(twoRobes, twoRobes.Player1, "CS2_008", twoRobes.Player2.Hero);
        Check(twoRobes.Player2.Hero.Damage == 7, "two Robes of the Magi: Moonfire deals 7");
        Check(Fight("LOOTA_804", copies: 2).Player1.HandZone.Count == plain.Player1.HandZone.Count + 4,
            "two Small Backpacks: 4 cards");
    }
    private static void CostPassives()
    {
        foreach (var (treasure, id, cost, opponent) in new[] {
            ("LOOTA_831", "CS2_120", 3, true), ("LOOTA_818", "CS2_106", 1, false),
            ("LOOTA_824", "CS2_029", 3, false), ("LOOTA_803", "CS2_200", 5, false)
        })
        {
            var deck = Enumerable.Repeat(id, 12).ToArray();
            var original = Fight(treasure, deck, bossDeck: deck);
            foreach (var game in new[] { original, original.CloneExact(), Reload(original) })
            {
                var p = opponent ? game.Player2 : game.Player1;
                var card = Cards.FromId(id);
                Check(p.HandZone.Any() && p.DeckZone.Any() && p.HandZone.Concat(p.DeckZone).All(c => c.Cost == cost),
                    $"{treasure}: opening hand and starting deck receive cost {cost}");
                Check(p.Opponent.HandZone.Concat(p.Opponent.DeckZone).All(c => c.Cost == card.Cost),
                    $"{treasure}: other player unaffected");

                var starting = p.DeckZone.TopCard;
                var drawn = Generic.Draw(p, starting);
                game.AuraUpdate();
                Check(drawn == starting && drawn.Cost == cost, $"{treasure}: drawing applies the aura once");

                var generated = Add(p, id);
                game.AuraUpdate();
                Check(generated.Cost == cost, $"{treasure}: generated hand card receives its cost");
                var newDeck = p.DeckZone.AddGenerated(card, p.Hero);
                game.AuraUpdate();
                Check(newDeck.Cost == cost, $"{treasure}: generated deck card receives its cost");
                Check(Generic.Draw(p, newDeck) == newDeck, $"{treasure}: generated deck card drawn");
                game.AuraUpdate();
                Check(newDeck.Cost == cost, $"{treasure}: generated draw keeps the same cost");

                if (opponent) End(game);
                PlayEntity(game, p, generated, generated is Spell ? p.Opponent.Hero : null);
                Check(p.UsedMana == cost && generated.Cost == card.Cost,
                    $"{treasure}: pays discounted or increased cost and leaves the aura on play");
                if (generated is Minion minion)
                {
                    Check(Generic.ReturnToHandBlock(p, minion), $"{treasure}: minion returned to hand");
                    game.AuraUpdate();
                    Check(minion.Cost == cost, $"{treasure}: bounced minion receives its cost once");
                }
            }
        }

        var scepter = Fight("LOOTA_803");
        var cheap = Add(scepter.Player1, "CS2_182");
        var exact = Add(scepter.Player1, "CS2_155");
        scepter.AuraUpdate();
        Check(cheap.Cost == 4 && exact.Cost == 5, "Scepter distinguishes minions below and at the threshold");
        Effects.AddCost(4).ApplyTo(cheap);
        Check(cheap.Cost == 5, "Scepter caps the same Yeti when its cost rises from 4 to 8");
        Effects.SetCost(1).ApplyTo(cheap);
        Check(cheap.Cost == 1, "Scepter leaves that Yeti at 1 after a downward crossing");
        PlayEntity(scepter, scepter.Player1, cheap);
        Check(scepter.Player1.UsedMana == 1, "Scepter pays the new lower cost");

        var p1 = scepter.Player1;
        var yeti = Cards.FromId("CS2_182");
        var ogre = Cards.FromId("CS2_200");
        foreach (bool inDeck in new[] { false, true })
        {
            var held = inDeck ? p1.DeckZone.AddGenerated(yeti, p1.Hero) : Add(p1, yeti.Id);
            scepter.AuraUpdate();
            Check(held.Cost == 4, "Yeti cost cached before transform");
            Check(Generic.ChangeEntityBlock(p1, held, ogre, false) == held, "same-type transform keeps the entity");
            scepter.AuraUpdate();
            Check(held.Card == ogre && held.Cost == 5, $"Scepter caps transformed Ogre (in deck={inDeck})");
            Effects.ReduceCost(1).ApplyTo(held);
            Generic.ChangeEntityBlock(p1, held, yeti, false);
            scepter.AuraUpdate();
            Check(held.Card == yeti && held.Cost == 3, $"transform back preserves -1 cost modifier (in deck={inDeck})");
        }

        var orb = Fight("LOOTA_824");
        var fireball = orb.Player1.DeckZone.AddGenerated(Cards.FromId("CS2_029"), orb.Player1.Hero);
        var clone = orb.CloneExact();
        foreach (var game in new[] { clone, orb })
        {
            var owner = game.Player1;
            var generated = owner.DeckZone.Single(card => card.Id == fireball.Id);
            game.AuraUpdate();
            Check(generated.Cost == 3, "Orb preserves pending deck aura work across CloneExact");
            Generic.Draw(owner, generated);
            game.AuraUpdate();
            PlayEntity(game, owner, generated, owner.Opponent.Hero);
            Check(owner.UsedMana == 3, "pending deck aura charges 3 for Fireball after draw in both games");
        }

        foreach (string id in new[] { "CS1_112", "CORE_CS1_112" })
        {
            orb = Fight("LOOTA_824", Enumerable.Repeat(id, 12).ToArray(), hero: CardClass.PRIEST);
            var owner = orb.Player1;
            var nova = owner.DeckZone.TopCard;
            int deckCost = nova.Cost;
            Check(Generic.Draw(owner, nova) == nova, "Holy Nova draws from the discounted deck list");
            orb.AuraUpdate();
            int drawnCost = nova.Cost;
            PlayEntity(orb, owner, nova);
            int paid = orb.HistoryFacts.Query.LatestPlay(nova.Id).PaidCost;
            Check(deckCost == nova.Card.Cost - 1 && drawnCost == deckCost && paid == deckCost && owner.UsedMana == paid,
                $"{id}: deck-list cost {deckCost}, drawn cost {drawnCost}, mana paid {paid}");
            Console.WriteLine($"PASS Orb Holy Nova {id}: deck-list {deckCost}, drawn {drawnCost}, paid {paid}");
        }
    }

    [GroupProof("scepter-molten-giant")]
    internal static void ScepterMoltenGiant()
    {
        var game = Fight("LOOTA_803");
        var giant = Add(game.Player1, "EX1_620");
        game.AuraUpdate();
        Check(giant.Cost == 5, "#439 Scepter sets an undamaged hero's Molten Giant to five");
        game.Player1.Hero.Damage = 2;
        game.AuraUpdate();

        foreach (var position in new[] { game, game.CloneExact(), Reload(game) })
        {
            var owner = position.Player1;
            var held = owner.HandZone.Single(c => c.Id == giant.Id);
            owner.Hero.Damage = 5;
            position.AuraUpdate();
            Check(held.Cost == 0, "#439 the adaptive discount floors at zero");
            owner.Hero.Damage = 2;
            position.AuraUpdate();
            Check(held.Cost == 3 && CostRules.Quote(owner, held).Amount == 3,
                "#439 two damage reduces Scepter's five to three");
            owner.BaseMana = 3;
            var play = owner.Options().FirstOrDefault(t => t.Source?.Id == held.Id);
            Check(play != null && position.Process(play) && owner.UsedMana == 3,
                "#439 Molten Giant can be played with exactly three mana");
        }
        Console.WriteLine("PASS #439 Scepter/Molten Giant: cap first, damage discount, zero floor, and three-mana payment after clone and reload");
    }

}
