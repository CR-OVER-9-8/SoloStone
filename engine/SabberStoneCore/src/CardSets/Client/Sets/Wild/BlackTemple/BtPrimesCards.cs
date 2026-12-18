using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT) Primes for Wild Wave 7: the nine legendary Primes and the Prime tokens
    /// their Deathrattles generate. The keywords ride the card data (Taunt, Rush, Spell Damage,
    /// Divine Shield, Lifesteal, Stealth), and every base Prime shuffles its exact Prime token into
    /// the deck on death through the shared add-card-to-deck task, so the client shows the shuffle.
    /// Msshi'fn Prime's Choose One summons a Fungal Guardian or a Fungal Bruiser, and with Choose
    /// Both active (Fandral Staghelm) the pair resolves into the single Fungal Gargantuan. Zixor
    /// Prime's Battlecry summons three copies of itself through the summon-copy task, which
    /// preserves hand buffs and enchantments and stops at the board cap. Solarian Prime casts five
    /// random Mage spells from the match Wild pool, preferring enemy targets. Murgurgle Prime
    /// summons four random Murlocs while the board has room and shields each of them. Reliquary
    /// Prime is Elusive on the opponent's turn through a restless self-aura that flips with the
    /// turn. Akama Prime is Permanently Stealthed: the after-attack trigger restores the Stealth the
    /// moment an attack resolves, so attacking never strips it for good. Vashj Prime draws up to
    /// three random deck spells and discounts each drawn spell by (3). Kanrethad discounts the hand
    /// Demons by (1), and Kanrethad Prime resummons three random friendly Demons that died this game
    /// through the shared graveyard helper. Kargath Prime gains 10 Armor whenever its attack kills a
    /// minion, including when the trade kills Kargath too, and never for a face attack.
    /// </summary>
    internal static class BtPrimesCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card => {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // Archspore Msshi'fn — Taunt (card data). Deathrattle: shuffle Msshi'fn Prime into your deck.
            Register(56689, "BT_136", card => card.Power = new Power {
                DeathrattleTask = new AddCardTo("BT_136t", EntityType.DECK)
            });
            // Msshi'fn Prime — Taunt (card data) and Choose One (card data). Each option summons its own
            // 9/9; with Choose Both active the first option summons the combined Fungal Gargantuan and
            // the second stays silent, so the pair resolves into exactly one Gargantuan.
            Register(57782, "BT_136t");
            Register(57783, "BT_136ta", card => card.Power = new Power { PowerTask = new CustomTask(GuardianOrGargantuan) });
            Register(57784, "BT_136tb", card => card.Power = new Power { PowerTask = new CustomTask(BruiserUnlessCombined) });
            Register(57986, "BT_136tt");  // Fungal Guardian, 9/9 Taunt (card data).
            Register(57987, "BT_136tt2"); // Fungal Bruiser, 9/9 Rush (card data).
            Register(57988, "BT_136tt3"); // Fungal Gargantuan, 9/9 Rush Taunt (card data).

            // Zixor, Apex Predator — Rush (card data). Deathrattle: shuffle Zixor Prime into your deck.
            Register(56451, "BT_210", card => card.Power = new Power {
                DeathrattleTask = new AddCardTo("BT_210t", EntityType.DECK)
            });
            // Zixor Prime — Rush (card data). Battlecry: summon three copies of itself. The summon-copy
            // task preserves hand buffs and enchantments, and each copy stops at the full board.
            Register(57631, "BT_210t", card => card.Power = new Power {
                PowerTask = ComplexTask.Repeat(new SummonCopyTask(EntityType.SOURCE), 3)
            });

            // Astromancer Solarian — Spell Damage +1 (card data). Deathrattle: shuffle Solarian Prime
            // into your deck.
            Register(56717, "BT_028", card => card.Power = new Power {
                DeathrattleTask = new AddCardTo("BT_028t", EntityType.DECK)
            });
            // Solarian Prime — Spell Damage +1 (card data). Battlecry: cast five random Mage spells from
            // the match Wild pool, targeting enemies whenever the spell can target enemies.
            Register(56718, "BT_028t", card => card.Power = new Power { PowerTask = new CustomTask(CastFiveMageSpells) });

            // Murgur Murgurgle — Divine Shield (card data). Deathrattle: shuffle Murgurgle Prime into
            // your deck.
            Register(56444, "BT_019", card => card.Power = new Power {
                DeathrattleTask = new AddCardTo("BT_019t", EntityType.DECK)
            });
            // Murgurgle Prime — Divine Shield (card data). Battlecry: summon four random Murlocs from
            // the match Wild pool while the board has room, and give each summoned Murloc Divine Shield.
            Register(57478, "BT_019t", card => card.Power = new Power { PowerTask = new CustomTask(SummonFourMurlocs) });

            // Reliquary of Souls — Lifesteal (card data). Deathrattle: shuffle Reliquary Prime into
            // your deck.
            Register(57166, "BT_197", card => card.Power = new Power {
                DeathrattleTask = new AddCardTo("BT_197t", EntityType.DECK)
            });
            // Reliquary Prime — Taunt and Lifesteal (card data). Elusive on your opponent's turn: a
            // restless self-aura flips with the turn, so the Prime stays targetable on your own turn.
            Register(57172, "BT_197t", card => card.Power = new Power {
                Aura = new Aura(AuraType.SELF, Effects.CantBeTargetedBySpellsAndHeroPowers) {
                    Condition = SelfCondition.IsOpTurn,
                    Restless = true
                }
            });

            // Akama — Stealth (card data). Deathrattle: shuffle Akama Prime into your deck.
            Register(56530, "BT_713", card => card.Power = new Power {
                DeathrattleTask = new AddCardTo("BT_713t", EntityType.DECK)
            });
            // Akama Prime — Permanently Stealthed via PermanentStealthRules (keeps Stealth through attacks and damage unless Silenced).
            Register(57156, "BT_713t", PermanentStealthRules.MarkMinion);

            // Lady Vashj — Spell Damage +1 (card data). Deathrattle: shuffle Vashj Prime into your deck.
            Register(56420, "BT_109", card => card.Power = new Power {
                DeathrattleTask = new AddCardTo("BT_109t", EntityType.DECK)
            });
            // Vashj Prime — Spell Damage +1 (card data). Battlecry: draw up to three random spells from
            // your deck and reduce each drawn spell's Cost by (3).
            Register(56626, "BT_109t", card => card.Power = new Power { PowerTask = new CustomTask(DrawAndDiscountSpells) });
            Register(57554, "BT_109te", card => BlackTempleCards.ConfigureEnchant(card, Effects.ReduceCost(3)));

            // Kanrethad Ebonlocke — your Demons cost (1) less: a hand aura over the Demon cards, so
            // Demons that arrive in hand later take the discount too. Deathrattle: shuffle Kanrethad
            // Prime into your deck.
            Register(56534, "BT_309", card => card.Power = new Power {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1)) {
                    Condition = new SelfCondition(p => p.Card.IsRace(Race.DEMON))
                },
                DeathrattleTask = new AddCardTo("BT_309t", EntityType.DECK)
            });
            Register(60544, "BT_309e", card => BlackTempleCards.ConfigureEnchant(card, Effects.ReduceCost(1)));
            // Kanrethad Prime — Battlecry: summon three random friendly Demons that died this game. The
            // shared graveyard helper picks without replacement and stops at a full board.
            Register(57155, "BT_309t", card => {
                card.ConsumesHistory = true;
                card.Power = new Power { PowerTask = ComplexTask.SummonRandomMinionThatDied(Race.DEMON, 3) };
            });

            // Kargath Bladefist — Rush (card data). Deathrattle: shuffle Kargath Prime into your deck.
            Register(56510, "BT_123", card => card.Power = new Power {
                DeathrattleTask = new AddCardTo("BT_123t", EntityType.DECK)
            });
            // Kargath Prime — Rush (card data). Whenever this attacks and kills a minion, gain 10 Armor:
            // the after-attack trigger gates on a minion defender that dies (never a hero attack) and
            // still fires when the trade kills Kargath too.
            Register(56656, "BT_123t", card => card.Power = new Power {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion
                        && SelfCondition.IsDefenderDead.Eval(p)),
                    SingleTask = new ArmorTask(10)
                }
            });
        }

        // Msshi'fn Prime's Choose One options: each option summons its own 9/9, but with Choose Both
        // active (Fandral Staghelm) the engine activates the pair together and the combined result is
        // the single Fungal Gargantuan — the first option summons it and the second stays silent.
        private static void GuardianOrGargantuan(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var combined = source is Minion prime && Generic.UsesChooseBoth(prime);
            SummonToken(game, c, source, combined ? "BT_136tt3" : "BT_136tt");
        }

        private static void BruiserUnlessCombined(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is Minion prime && Generic.UsesChooseBoth(prime)) return;
            SummonToken(game, c, source, "BT_136tt2");
        }

        private static void SummonToken(Game game, Controller c, IEntity source, string cardId)
        {
            if (c.BoardZone.IsFull) return;
            var minion = (Minion)Entity.FromCard(c, Cards.FromId(cardId),
                new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.SummonBlock(game, minion, -1, source);
        }

        // Solarian Prime's Battlecry: five random Mage spells from the match Wild pool. The auto-cast
        // follows the shared spell-cast recipe: enemies are preferred as targets whenever a legal enemy
        // target exists, the chosen modes and choices resolve inline, and a finished game stops the loop.
        private static void CastFiveMageSpells(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var spells = RandomCardTask.GetCardList(source, CardType.SPELL, CardClass.MAGE, controller: c)
                .Where(card => card.Implemented && !card.HideStat).ToArray();
            if (spells.Length == 0) return;
            for (int i = 0; i < 5 && game.State != State.COMPLETE; i++)
            {
                var card = spells.Length == 1 ? spells[0] : spells[game.Random.Next(spells.Length)];
                if (spells.Length > 1) game.OnRandomHappened(true);
                var spell = (Spell)Entity.FromCard(c, card, new EntityData {
                    [GameTag.CREATOR] = source.Id, [GameTag.DISPLAYED_CREATOR] = source.Id });
                int mode = spell.ChooseOne && !Generic.UsesChooseBoth(spell)
                    ? game.Random.Next(1, spell.ChooseOnePlayables.Length + 1) : 0;
                var profile = Generic.SpellTargetingProfile(spell, mode);
                var legal = profile.ValidPlayTargets.Where(profile.IsValidPlayTarget).ToArray();
                var enemies = legal.Where(e => e.Controller != c).ToArray();
                var targets = enemies.Length > 0 ? enemies : legal;
                ICharacter defender = targets.Length == 0 ? null : targets[game.Random.Next(targets.Length)];
                if (defender != null) spell.CardTarget = defender.Id;
                // An unlocked automatic cast preserves required-target fizzle semantics.
                Generic.CastAutomaticSpell(c, game, spell, defender, mode);
                while (c.Choice != null) Generic.ChoicePick(c, game, c.Choice.Choices[game.Random.Next(c.Choice.Choices.Count)]);
                game.DeathProcessingAndAuraUpdate();
            }
        }

        // Murgurgle Prime's Battlecry: four random Murlocs from the match Wild pool, captured while the
        // board has room, and every captured Murloc takes the Divine Shield through the shared tag task.
        private static void SummonFourMurlocs(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var pool = Cards.RandomPool(game, PoolDestination.Summon, source, c);
            var murlocs = pool.WithoutSource(pool.All.Where(card => card.Type == CardType.MINION
                && card.IsRace(Race.MURLOC) && card.Implemented && !card.HideStat).ToArray(), source);
            if (murlocs.Count == 0) return;
            var summoned = new List<IPlayable>();
            for (int i = 0; i < 4 && !c.BoardZone.IsFull; i++)
            {
                var card = murlocs.Count == 1 ? murlocs[0] : murlocs[game.Random.Next(murlocs.Count)];
                if (murlocs.Count > 1) game.OnRandomHappened(true);
                var minion = (Minion)Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
                Generic.SummonBlock(game, minion, -1, source);
                summoned.Add(minion);
            }
            if (summoned.Count > 0)
                ComplexTask.DivineShield(EntityType.STACK).Process(game, c, source, null,
                    new TaskStack { Playables = summoned });
        }

        // Vashj Prime's Battlecry: up to three random spells leave the deck one at a time, and each
        // spell that lands in hand takes the (3) discount.
        private static void DrawAndDiscountSpells(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var discount = Cards.FromId("BT_109te");
            for (int i = 0; i < 3; i++)
            {
                var spells = c.DeckZone.OfType<Spell>().ToArray();
                if (spells.Length == 0) return;
                var chosen = spells.Length == 1 ? spells[0] : spells[game.Random.Next(spells.Length)];
                if (spells.Length > 1) game.OnRandomHappened(true);
                var drawn = Generic.Draw(c, chosen);
                if (drawn is Spell spell && spell.Zone == c.HandZone)
                    Generic.AddEnchantmentBlock(game, discount, (IPlayable)source, spell);
            }
        }
    }
}