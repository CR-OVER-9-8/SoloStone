using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static DragonsProof;

internal static class DrgMageProof
{
    internal static void Run()
    {
        MageCase("DRG_102", (game, p, card) =>
        {
            Play(game, card);
            Choose(game, p);
            DragonsProof.Check(p.CurrentSpellPower == 2 && p.HandZone.Single() is Minion dragon && dragon.IsRace(Race.DRAGON),
                "Azure Explorer provides Spell Damage +2 and discovers a Dragon");
        });

        MageCase("DRG_104", (game, p, card) =>
        {
            Play(game, card);
            for (int i = 0; i < 2; i++) Play(game, AddToHand(p, "GAME_005"));
            DragonsProof.Check(!p.BoardZone.AnyInteractable(m => m.Card.Id == "DRG_104t2"), "Chenvaala waits for the third spell");
            NextFriendlyTurn(game, p);
            for (int i = 1; i <= 6; i++)
            {
                Play(game, AddToHand(p, "GAME_005"));
                DragonsProof.Check(p.BoardZone.CountInteractable(m => m.Card.Id == "DRG_104t2" && m.Health == 5 && m.AttackDamage == 5) == i / 3,
                    "Chenvaala starts a fresh count and summons a 5/5 every third spell");
            }
        });

        foreach (bool holdingDragon in new[] { false, true })
        {
            MageCase("DRG_106", (game, p, card) =>
            {
                if (holdingDragon) AddToHand(p, "DRG_270");
                var enemy = Summon(p.Opponent, "CS2_182");
                Play(game, card, enemy);
                DragonsProof.Check(enemy.Damage == 2 && (p.Choice != null) == holdingDragon,
                    "Arcane Breath damages a minion and discovers only with a Dragon");
                if (!holdingDragon) return;
                Choose(game, p);
                DragonsProof.Check(p.HandZone.Count(e => e is Spell) == 1, "Arcane Breath adds the chosen spell");
            });
        }

        MageCase("DRG_107", (game, p, card) =>
        {
            Play(game, card);
            Core2026Proof.Kill(game, (Minion)card);
            DragonsProof.Check(p.HandZone.Single().Card.Id == "EX1_277", "Violet Spellwing adds Arcane Missiles on death");
        });

        MageCase("DRG_109", (game, p, card) =>
        {
            DragonsProof.Check(card.Cost == 8, "Mana Giant starts at eight");
            var fromDeck = Generic.Draw(p);
            Play(game, fromDeck);
            DragonsProof.Check(card.Cost == 8, "Mana Giant ignores the starting-deck copy");
            Play(game, AddToHand(p, fromDeck.Card.Id));
            DragonsProof.Check(card.Cost == 7, "Mana Giant counts a generated copy with the same card ID");

            var clone = game.CloneExact(history: true);
            var restored = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
            foreach (var copy in new[] { clone, restored })
            {
                var giant = copy.Player1.HandZone.Single(e => e.Id == card.Id);
                DragonsProof.Check(giant.Cost == 7, "Mana Giant retains its historical discount");
                Play(copy, AddToHand(copy.Player1, "GAME_005"));
                DragonsProof.Check(giant.Cost == 6, "Mana Giant refreshes the discount after another play on the copy");
            }
        }, Deck("CS2_231"));

        MageCase("DRG_270", (game, p, card) =>
        {
            Play(game, card);
            DragonsProof.Check(p.Choice == null, "Malygos cannot use himself as the held Dragon");
        });
        MageCase("DRG_270", (game, p, card) =>
        {
            AddToHand(p, "DRG_102");
            Play(game, card);
            DragonsProof.Check(p.Choice != null, "Malygos discovers with a Dragon in hand");
            var offers = p.Choice.Choices.Select(id => game.IdEntityDic[id].Card.Id).ToArray();
            DragonsProof.Check(offers.Length == 3 && offers.Distinct().Count() == 3 && offers.All(MalygosSpellIds.Contains),
                "Malygos offers three distinct upgraded spells");
            VerifyCloneAndSnapshot(game, "Malygos pending Discover");
            Choose(game, p, 1);
            DragonsProof.Check(p.HandZone.Any(e => e.Card.Id == offers[1]), "Malygos adds the selected upgraded spell");
        });

        MageCase("DRG_321", (game, p, card) =>
        {
            var first = Summon(p.Opponent, "CS2_231");
            var second = Summon(p.Opponent, "CS2_231");
            var third = Summon(p.Opponent, "DRG_109");
            Summon(p, "DRG_102");
            Play(game, card, first);
            DragonsProof.Check(first.Zone.Type == Zone.GRAVEYARD && second.Zone.Type == Zone.GRAVEYARD && third.Damage == 8,
                "Rolling Fireball applies Spell Damage once and carries excess through two minions");
        });
        MageCase("DRG_321", (game, p, card) =>
        {
            var first = Summon(p.Opponent, "CS2_231");
            var shielded = Summon(p.Opponent, "EX1_008");
            var last = Summon(p.Opponent, "DRG_109");
            Play(game, card, first);
            DragonsProof.Check(first.Zone.Type == Zone.GRAVEYARD && !shielded.HasDivineShield && shielded.Damage == 0 && last.Damage == 6,
                "Rolling Fireball spends one damage breaking Argent Squire's shield and rolls six into Mana Giant");
        });
        MageCase("DRG_321", (game, p, card) =>
        {
            var left = Summon(p.Opponent, "DRG_109");
            var middle = Summon(p.Opponent, "CS2_231");
            var right = Summon(p.Opponent, "DRG_109");
            Play(game, card, middle);
            DragonsProof.Check((left.Damage == 7 && right.Damage == 0) || (left.Damage == 0 && right.Damage == 7),
                "Rolling Fireball selects one direction when both neighbors exist");
        });

        foreach (bool castSpell in new[] { false, true })
        {
            MageCase("DRG_322", (game, p, card) =>
            {
                AddToHand(p, "DRG_270");
                var first = AddToHand(p, "CS2_023");
                Play(game, card);
                var second = AddToHand(p, "CS2_023");
                game.AuraUpdate();
                DragonsProof.Check(first.Cost == 0 && second.Cost == 0, $"Dragoncaster affects current and newly acquired spells (costs {first.Cost}, {second.Cost})");
                VerifyCloneAndSnapshot(game, "Dragoncaster with discount active");
                if (castSpell) Play(game, first);
                else NextFriendlyTurn(game, p);
                DragonsProof.Check(second.Cost == 3, "Dragoncaster expires on the next spell or at end of turn");
            });
        }
        MageCase("DRG_322", (game, p, card) =>
        {
            var spell = AddToHand(p, "CS2_023");
            Play(game, card);
            DragonsProof.Check(spell.Cost == 3, "Dragoncaster requires a held Dragon");
        });

        MageCase("DRG_323", (game, p, card) =>
        {
            Play(game, card);
            Play(game, AddToHand(p, "GAME_005"));
            Play(game, AddToHand(p, "CS2_231"));
            DragonsProof.Check(((Spell)card).QuestProgress == 0, "Learn Draconic excludes itself, free spells and minions");
            Play(game, AddToHand(p, "CS2_029"), p.Opponent.Hero);
            DragonsProof.Check(((Spell)card).QuestProgress == 4 && card.Zone.Type == Zone.SECRET, "Learn Draconic tracks actual mana spent");
            VerifyCloneAndSnapshot(game, "Learn Draconic halfway to reward");
            Play(game, AddToHand(p, "CS2_029"), p.Opponent.Hero);
            DragonsProof.Check(card.Zone.Type == Zone.GRAVEYARD && p.BoardZone.AnyInteractable(m => m.Card.Id == "DRG_323t" && m.Health == 6 && m.AttackDamage == 6),
                "Learn Draconic summons a 6/6 Dragon at eight mana");
        });

        MageCase("DRG_324", (game, p, card) =>
        {
            Play(game, card);
            Play(game, AddToHand(p, "DRG_107"));
            Play(game, AddToHand(p, "DRG_107"));
            DragonsProof.Check(((Spell)card).QuestProgress == 1, "Elemental Allies counts each turn once");
            NextFriendlyTurn(game, p);
            NextFriendlyTurn(game, p);
            DragonsProof.Check(((Spell)card).QuestProgress == 0, "Elemental Allies resets after a missed turn");
            Play(game, AddToHand(p, "DRG_107"));
            VerifyCloneAndSnapshot(game, "Elemental Allies with one qualifying turn");
            Play(game, AddToHand(p, "UNG_028t"));
            DragonsProof.Check(game.Process(EndTurnTask.Any(p)) && game.CurrentPlayer == p,
                "Time Warp grants the next friendly turn immediately");
            int handBefore = p.HandZone.Count;
            Play(game, AddToHand(p, "DRG_107"));
            DragonsProof.Check(card.Zone.Type == Zone.GRAVEYARD && p.HandZone.Count == handBefore + 3 && p.HandZone.All(e => e is Spell),
                "Elemental Allies draws three spells after consecutive qualifying turns");
        }, Deck("CS2_023"));

        MageCase("DRG_324", (game, p, card) =>
        {
            Play(game, card);
            Play(game, AddToHand(p, "DRG_107"));
            NextFriendlyTurn(game, p);
            foreach (var item in p.DeckZone.ToArray())
            {
                p.DeckZone.Remove(item);
                p.SetasideZone.Add(item);
            }
            for (int i = 0; i < 2; i++)
                Entity.FromCard(p, Cards.FromId("DRG_320t"), zone: p.DeckZone);
            Play(game, AddToHand(p, "DRG_107"));
            DragonsProof.Check(p.DeckZone.Count == 0 && p.BoardZone.Count(m => m.IsRace(Race.DRAGON)) >= 2,
                "Elemental Allies tolerates a replacement draw consuming the second Portal");
        });

        UpgradedSpells();
        Console.WriteLine("PASS DRG Mage proofs (10 cards and Malygos upgrades)");
    }

    private static readonly string[] MalygosSpellIds =
    {
        "DRG_270t1", "DRG_270t2", "DRG_270t4", "DRG_270t5", "DRG_270t6",
        "DRG_270t7", "DRG_270t8", "DRG_270t9", "DRG_270t11"
    };

    private static void UpgradedSpells()
    {
        MageCase("DRG_270t1", (game, p, card) =>
        {
            Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 4, "Malygos's Intellect draws four cards");
        });
        MageCase("DRG_270t2", (game, p, card) =>
        {
            Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 3 && p.HandZone.All(e => e is Spell && SabberStoneCore.Actions.CardClassRules.IsClassCard(e.Card, CardClass.MAGE)),
                "Malygos's Tome adds three Mage spells");
        });
        MageCase("DRG_270t4", (game, p, card) =>
        {
            var first = Summon(p.Opponent, "CS2_182");
            var second = Summon(p.Opponent, "CS2_182");
            var friendly = Summon(p, "CS2_182");
            Play(game, card);
            DragonsProof.Check(first.Damage == 2 && second.Damage == 2 && friendly.Damage == 0, "Malygos's Explosion hits only enemy minions");
        });
        MageCase("DRG_270t5", (game, p, card) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            var friendly = Summon(p, "CS2_182");
            Play(game, card);
            DragonsProof.Check(enemy[GameTag.FROZEN] == 1 && friendly[GameTag.FROZEN] == 0, "Malygos's Nova freezes only enemy minions");
        });
        MageCase("DRG_270t6", (game, p, card) =>
        {
            Play(game, card, Summon(p.Opponent, "CS2_182"));
            DragonsProof.Check(p.Opponent.BoardZone.AnyInteractable(m => m.Card.Id == "DRG_270t6t" && m.Health == 1 && m.AttackDamage == 1),
                "Malygos's Polymorph transforms its target into the upgraded Sheep");
        });
        MageCase("DRG_270t7", (game, p, card) =>
        {
            var enemy = Summon(p.Opponent, "DRG_109");
            var friendly = Summon(p, "CS2_182");
            Play(game, card);
            DragonsProof.Check(enemy.Zone.Type == Zone.GRAVEYARD && friendly.Damage == 0, "Malygos's Flamestrike deals eight to enemy minions");
        });
        MageCase("DRG_270t8", (game, p, card) =>
        {
            Play(game, card, p.Opponent.Hero);
            DragonsProof.Check(p.Opponent.Hero.Damage == 3 && p.Opponent.Hero[GameTag.FROZEN] == 1,
                "Malygos's Frostbolt damages and freezes a character");
        });
        MageCase("DRG_270t9", (game, p, card) =>
        {
            Play(game, card, p.Opponent.Hero);
            DragonsProof.Check(p.Opponent.Hero.Damage == 8, "Malygos's Fireball deals eight damage");
        });
        MageCase("DRG_270t11", (game, p, card) =>
        {
            var enemy = Summon(p.Opponent, "DRG_109");
            Summon(p, "DRG_102");
            Play(game, card);
            DragonsProof.Check(enemy.Damage + p.Opponent.Hero.Damage == 8, "Malygos's Missiles split six damage plus Spell Damage");
        });
    }

    private static void NextFriendlyTurn(Game game, Controller p)
    {
        DragonsProof.Check(game.Process(EndTurnTask.Any(p)) && game.Process(EndTurnTask.Any(p.Opponent)), "advance to next Mage turn");
    }

    private static void MageCase(string id, Action<Game, Controller, IPlayable> scenario, List<Card> deck = null) =>
        Case(id, CardClass.MAGE, scenario, deck);
}
