using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class DrgNeutralProofB
{
    internal static void Run()
    {
        // DRG_076 Faceless Corruptor
        DragonsProof.Case("DRG_076", CardClass.MAGE, (game, p, card) =>
        {
            var wisp = DragonsProof.Summon(p, "CS2_231");
            DragonsProof.Play(game, card, wisp);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "DRG_076") == 2,
                "Faceless Corruptor transforms friendly minion into copy of self");
        });
        DragonsProof.Case("DRG_315", CardClass.DRUID, (game, p, embiggen) =>
        {
            var wisp = DragonsProof.Summon(p, "CS2_231");
            var corruptor = Entity.FromCard(p, Cards.FromId("DRG_076"), zone: p.DeckZone);
            DragonsProof.Play(game, embiggen);
            Generic.Draw(p, corruptor);
            DragonsProof.Play(game, corruptor, wisp);
            DragonsProof.Check(p.BoardZone.Count == 2 && p.BoardZone.All(m => m.Card.Id == "DRG_076"
                && m.AttackDamage == 7 && m.Health == 6 && m.IsRush),
                "Faceless Corruptor copies Embiggen's stat buff onto the transformed minion");
        });

        // DRG_077 Utgarde Grapplesniper
        DragonsProof.Case("DRG_077", CardClass.MAGE, (game, p, card) =>
        {
            p.DeckZone.Add(Entity.FromCard(p, Cards.FromId("DRG_073")));
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "DRG_073"), "Utgarde Grapplesniper summons drawn Dragon");
        });

        // DRG_078 Depth Charge
        DragonsProof.Case("DRG_078", CardClass.MAGE, (game, p, card) =>
        {
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            DragonsProof.Check(enemy.Zone.Type == Zone.GRAVEYARD && !p.BoardZone.Any(m => m.Card.Id == "DRG_078"),
                "Depth Charge deals 5 to all minions at start of turn");
        });

        // DRG_079 Evasive Wyrm & DRG_310 Evasive Drakonid & DRG_239 Blazing Battlemage
        DragonsProof.Case("DRG_079", CardClass.MAGE, (game, p, card) => { DragonsProof.Play(game, card); });
        DragonsProof.Case("DRG_239", CardClass.MAGE, (game, p, card) => { DragonsProof.Play(game, card); });
        DragonsProof.Case("DRG_310", CardClass.MAGE, (game, p, card) => { DragonsProof.Play(game, card); });

        // DRG_081 Scalerider
        DragonsProof.Case("DRG_081", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "DRG_073");
            DragonsProof.Play(game, card, p.Opponent.Hero);
            DragonsProof.Check(p.Opponent.Hero.Damage == 2, "Scalerider deals 2 while holding a Dragon");
        });

        // DRG_082 Kobold Stickyfinger
        DragonsProof.Case("DRG_082", CardClass.MAGE, (game, p, card) =>
        {
            var weapon = (Weapon)Entity.FromCard(p.Opponent, Cards.FromId("CS2_106"));
            p.Opponent.Hero.AddWeapon(weapon);
            weapon.Damage = 1;
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Hero.Weapon == weapon && p.Hero.EquippedWeapon == weapon.Id && weapon.Controller == p
                && weapon.Damage == 1 && p.Opponent.Hero.Weapon == null && p.Opponent.Hero.EquippedWeapon == 0,
                "Stickyfinger transfers the damaged weapon and clears the old hero's weapon tag");
            DragonsProof.VerifyCloneAndSnapshot(game, "Stolen weapon equipped");
            p.Hero.RemoveWeapon();
            DragonsProof.Check(weapon.Zone == p.GraveyardZone && p.Hero.EquippedWeapon == 0 && p.Opponent.Hero.EquippedWeapon == 0,
                "Neither hero references the stolen weapon after it breaks");
        });

        // DRG_084 Tentacled Menace
        DragonsProof.Case("DRG_084", CardClass.MAGE, (game, p, card) =>
        {
            p.DeckZone.Add(Entity.FromCard(p, Cards.FromId("CS2_231"))); // 0-cost Wisp
            p.Opponent.DeckZone.Add(Entity.FromCard(p.Opponent, Cards.FromId("CS2_182"))); // 4-cost Yeti
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Single(e => e.Card.Id == "CS2_231").Cost == 4
                && p.Opponent.HandZone.Single(e => e.Card.Id == "CS2_182").Cost == 0,
                "Tentacled Menace swaps costs of both drawn cards");
        });

        // DRG_086 Chromatic Egg
        DragonsProof.Case("DRG_086", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Choose(game, p, 0);
            var egg = p.BoardZone.First(m => m.Card.Id == "DRG_086");
            Core2026Proof.Kill(game, egg);
            DragonsProof.Check(p.BoardZone.Any(m => m.IsRace(Race.DRAGON)), "Chromatic Egg hatches into secretly Discovered Dragon");
        });
        DragonsProof.Case("DRG_086", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var dragon = game.IdEntityDic[p.Choice.Choices[0]].Card;
            DragonsProof.Choose(game, p);
            p.UsedMana = 0;
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_402"), (Minion)card);
            var restored = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
            var eggs = restored.Player1.BoardZone.Where(m => m.Card.Id == "DRG_086").ToArray();
            DragonsProof.Check(eggs.Length == 2, "Sathrovarr copies the Egg");
            foreach (var egg in eggs) Core2026Proof.Kill(restored, egg);
            DragonsProof.Check(restored.Player1.BoardZone.Count(m => m.Card.IsSameCardAs(dragon)) == 2,
                "Both Eggs hatch the selected Dragon after restore");
        });
        foreach (bool baron in new[] { false, true })
        {
            DragonsProof.Case("DRG_086", CardClass.HUNTER, (game, p, card) =>
            {
                if (baron) DragonsProof.Play(game, DragonsProof.AddToHand(p, "FP1_031"));
                DragonsProof.Play(game, card);
                var dragon = game.IdEntityDic[p.Choice.Choices[0]].Card;
                DragonsProof.Choose(game, p);
                if (!baron)
                {
                    DragonsProof.Play(game, DragonsProof.AddToHand(p, "ICC_052"), (Minion)card);
                    DragonsProof.Check(p.BoardZone.Count(m => m.Card.IsSameCardAs(dragon)) == 1, "Play Dead hatches the selected Dragon");
                    DragonsProof.VerifyCloneAndSnapshot(game, "Chromatic Egg after Play Dead");
                }
                Core2026Proof.Kill(game, (Minion)card);
                DragonsProof.Check(p.BoardZone.Count(m => m.Card.IsSameCardAs(dragon)) == 2,
                    baron ? "Baron hatches the selected Dragon twice" : "The Egg hatches again after Play Dead");
            });
        }

        // DRG_088 Dread Raven
        DragonsProof.Case("DRG_088", CardClass.MAGE, (game, p, card) =>
        {
            var r1 = DragonsProof.Summon(p, "DRG_088");
            DragonsProof.Play(game, card);
            var r2 = p.BoardZone.Last(m => m.Card.Id == "DRG_088");
            DragonsProof.Check(r1.AttackDamage == 6 && r2.AttackDamage == 6, "Two Dread Ravens each get +3 Attack");
        });

        // DRG_089 Dragonqueen Alexstrasza
        var hlDeck = new[]
        {
            "CS2_182", "CS2_120", "CS2_172", "CS2_231", "CS2_179", "CS2_186", "CS2_200", "CS2_201", "CS2_118", "CS2_119",
            "CS2_121", "CS2_122", "CS2_124", "CS2_125", "CS2_127", "CS2_131", "CS2_141", "CS2_142", "CS2_146", "CS2_147",
            "CS2_150", "CS2_151", "CS2_155", "CS2_161", "CS2_162", "CS2_168", "CS2_169", "CS2_171", "CS2_173", "CS2_187"
        }.Select(Cards.FromId).ToList();
        DragonsProof.Case("DRG_089", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 2 && p.HandZone.All(e => e.Card.IsRace(Race.DRAGON) && e.Cost == 0 && e.Card.Id != "DRG_089"),
                "Dragonqueen Alexstrasza adds two 0-Cost Dragons (never herself)");
        }, deck: hlDeck);

        // DRG_091 Shu'ma
        DragonsProof.Case("DRG_091", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            Core2026Proof.End(game);
            DragonsProof.Check(p.BoardZone.Count == 7 && p.BoardZone.Count(m => m.Card.Id == "DRG_091t") == 6,
                "Shu'ma fills board with 1/1 Tentacles at end of turn");
        });

        // DRG_092 Transmogrifier
        DragonsProof.Case("DRG_092", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var drawn = Generic.Draw(p);
            DragonsProof.Check(drawn != null && p.HandZone.Any(e => e.Id == drawn.Id && e.Card.Rarity == Rarity.LEGENDARY && e is Minion),
                "Transmogrifier transforms drawn card into random Legendary minion");
        });

        // DRG_213 Twin Tyrant
        DragonsProof.Case("DRG_213", CardClass.MAGE, (game, p, card) =>
        {
            var e1 = DragonsProof.Summon(p.Opponent, "CS2_182");
            var e2 = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(e1.Damage == 4 && e2.Damage == 4, "Twin Tyrant deals 4 damage to two enemy minions");
        });

        // DRG_242 Shield of Galakrond
        DragonsProof.Case("DRG_242", CardClass.WARRIOR, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("DRG_650"), zone: p.DeckZone);
            DragonsProof.Play(game, card);
            DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 1 && p.Hero.AttackDamage == 3, "Shield of Galakrond Invokes");
        });

        // DRG_257 Frizz Kindleroost
        DragonsProof.Case("DRG_257", CardClass.MAGE, (game, p, card) =>
        {
            var deckDragon = Entity.FromCard(p, Cards.FromId("DRG_073"), zone: p.DeckZone);
            DragonsProof.Play(game, card);
            DragonsProof.Check(deckDragon.Cost == 2, "Frizz Kindleroost reduces Dragon cost in deck by 2");
        });

        // DRG_401 Grizzled Wizard
        DragonsProof.Case("DRG_401", CardClass.WARRIOR, (game, p, card) =>
        {
            DragonsProof.Summon(p, "AT_085");
            game.DeathProcessingAndAuraUpdate();
            void CheckCosts() => DragonsProof.Check(p.Hero.HeroPower.Cost == 1 && p.Opponent.Hero.HeroPower.Cost == 2,
                "Maiden discounts only her controller's current power");
            CheckCosts();
            string myOrig = p.Hero.HeroPower.Card.Id;
            string oppOrig = p.Opponent.Hero.HeroPower.Card.Id;
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Hero.HeroPower.Card.Id == oppOrig && p.Opponent.Hero.HeroPower.Card.Id == myOrig,
                "Grizzled Wizard swaps Hero Powers");
            CheckCosts();
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            DragonsProof.Check(p.Hero.HeroPower.Card.Id == myOrig && p.Opponent.Hero.HeroPower.Card.Id == oppOrig,
                "Grizzled Wizard reverts Hero Powers next turn");
            CheckCosts();
        });
        DragonsProof.Case("DRG_401", CardClass.WARRIOR, (game, p, card) =>
        {
            DragonsProof.Summon(p, "LOE_077");
            DragonsProof.Summon(p, "AT_085");
            game.DeathProcessingAndAuraUpdate();
            var friendlyPower = p.Hero.HeroPower;
            var enemyPower = p.Opponent.Hero.HeroPower;
            void CheckPowers() => DragonsProof.Check(p.Hero.HeroPower == friendlyPower
                && p.Opponent.Hero.HeroPower == enemyPower && friendlyPower.Cost == 1 && enemyPower.Cost == 2,
                "Both Wizard swaps cancel out and Maiden discounts only the friendly power");
            CheckPowers();
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.AppliedEnchantments.Count(e => e.Card.Id == "DRG_401e") == 2,
                "Brann schedules both Wizard reversals");
            CheckPowers();
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            CheckPowers();
            DragonsProof.Check(p.AppliedEnchantments.All(e => e.Card.Id != "DRG_401e"),
                "Both Wizard reversals resolve");
        });
        foreach (string halfId in new[] { "CATA_133", "TIME_100" })
        {
            DragonsProof.Case("DRG_401", CardClass.WARRIOR, (game, p, card) =>
            {
                var rajh = DragonsProof.Summon(p, "BE_004");
                var half = Cards.FromId(halfId);
                var definition = Card.CreateAssembledCard(half, half, Cards.FromId("CATA_999"));
                var passive = BasicHeroPowerRules.InstallPassive(p, rajh, definition);
                bool HasKeyword(Hero hero) => half.DivineShield ? hero.HasDivineShield : hero.CantBeTargetedBySpells;
                void CheckGrant(Controller owner) => DragonsProof.Check(owner.Hero.HeroPower == passive
                    && passive.Controller == owner && passive.ActivatedTrigger != null && HasKeyword(owner.Hero)
                    && owner.Hero.AppliedEnchantments.Count(e => e.Card.Id == "BE_044e" && e.Creator == passive) == 1
                    && !HasKeyword(owner.Opponent.Hero)
                    && owner.Opponent.Hero.AppliedEnchantments?.Any(e => e.Card.Id == "BE_044e") != true,
                    "Rajh's passive grant follows the active power");
                CheckGrant(p);
                DragonsProof.Play(game, card);
                CheckGrant(p.Opponent);
                Core2026Proof.End(game);
                Core2026Proof.End(game);
                CheckGrant(p);
                if (halfId == "CATA_133")
                    DragonsProof.Check(p.Hero.Damage == 4 && p.Opponent.Hero.Damage == 0,
                        "Rajh's end-turn payload fires once for the temporary owner");
            });
        }

        // DRG_402 Sathrovarr
        DragonsProof.Case("DRG_402", CardClass.MAGE, (game, p, card) =>
        {
            var yeti = DragonsProof.Summon(p, "CS2_182");
            int deckBefore = p.DeckZone.Count;
            DragonsProof.Play(game, card, yeti);
            DragonsProof.Check(p.HandZone.Any(e => e.Card.Id == "CS2_182")
                && p.DeckZone.Count == deckBefore + 1
                && p.BoardZone.Count(m => m.Card.Id == "CS2_182") == 2,
                "Sathrovarr adds copy to hand, deck, and battlefield");
        });

        // DRG_403 Blowtorch Saboteur (Wild)
        DragonsProof.Case("DRG_403", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Opponent.Hero.HeroPower.Cost == 3, "Wild Blowtorch Saboteur sets the next Hero Power cost to three");
        });

        Console.WriteLine("PASS DRG Neutral B proofs (20 cards)");
    }
}
