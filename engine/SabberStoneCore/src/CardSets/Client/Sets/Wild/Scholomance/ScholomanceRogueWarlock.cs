using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// Non-Spellburst Scholomance Academy Rogue and Warlock cards scripted as Wild effect modules,
    /// including the Soul Fragment package.
    /// </summary>
    internal static class ScholomanceRogueWarlockCards
    {
        internal const string SoulFragment = "SCH_307t";

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // Rogue
            Register(58794, "SCH_305", card => card.Power = new Power { PowerTask = new CustomTask(SecretPassage) });
            Register(58932, "SCH_305e", card =>
            {
                EscrowRules.Mark(card); // marks an escrowed original hand card (batch id + restore order)
                card.Power = new Power();
            });
            Register(58933, "SCH_305e2", card =>
            {
                EscrowRules.Mark(card); // marks a temporary hand card to shuffle back at the end of the turn
                card.Power = new Power();
            });
            Register(63154, "SCH_305e3", card =>
            {
                EscrowRules.RegisterReturn(card, UnwindPassageBatch);
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = new CustomTask(ExitPassage) }
                };
            });
            Register(63155, "SCH_305d"); // dummy that only hooks the player enchantment up

            Register(59691, "SCH_426", card => card.Power = new Power { DeathrattleTask = new CustomTask(ForsakenLilianAttacks) });
            Register(60409, "SCH_426t");

            Register(59400, "SCH_519", card => card.Power = new Power { Aura = new Aura(AuraType.WEAPON, "SCH_519e") });
            Register(59412, "SCH_519e", card => card.Power = new Power
            {
                Enchant = new Enchant(new Effect(GameTag.ATK, EffectOperator.ADD, 2))
            });

            Register(59989, "SCH_622", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new AddEnchantmentTask("SCH_622e", EntityType.SOURCE)
                }
            });
            Register(59988, "SCH_622e", card => card.Power = new Power
            {
                Enchant = new Enchant(new Effect(GameTag.ATK, EffectOperator.ADD, 1))
            });

            Register(59877, "SCH_706", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    EitherTurn = true,
                    OwnerCondition = new Conditions.SelfCondition(p =>
                        p.Game.CurrentPlayer == p.Controller.Opponent
                        && p.Controller.Opponent.CardsPlayedThisTurn.Count > 0),
                    SingleTask = ComplexTask.Secret(new CustomTask(PlagiarizeCards))
                }
            });

            // Warlock
            Register(59605, "SCH_147", card => card.Power = new Power
            {
                DeathrattleTask = new SummonTask("SCH_147t", 2, SummonSide.DEATHRATTLE),
                Trigger = new Trigger(TriggerType.DISCARD)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new ActivateDeathrattleTask(EntityType.SOURCE)
                }
            });
            Register(60256, "SCH_147t");

            Register(59628, "SCH_158", card => card.Power = new Power
            {
                // The discount enchantment is attached after the Discover resolves: attachments made
                // during the play itself would be cleaned up when the play commits.
                PowerTask = new DiscoverTask(DiscoverType.DEMON,
                    new AddEnchantmentTask("SCH_158e", EntityType.CONTROLLER))
            });
            Register(60182, "SCH_158e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1))
                {
                    Condition = new Conditions.SelfCondition(p => p.Card.IsRace(Race.DEMON))
                },
                Trigger = new Trigger(TriggerType.PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new Conditions.SelfCondition(p => p.Card.IsRace(Race.DEMON)),
                    SingleTask = RemoveEnchantmentTask.Task
                }
            });

            Register(59252, "SCH_181", card => card.Power = new Power { PowerTask = new CustomTask(SummonHandAndDeckDemon) });

            Register(58796, "SCH_307", card => card.Power = new Power
            {
                PowerTask = ComplexTask.Create(
                    new DamageTask(2, EntityType.ALLMINIONS, spellDmg: true),
                    new CustomTask((g, c, s, t, stack) => ShuffleSoulFragments(g, c, s, 2)))
            });
            Register(59723, SoulFragment, card =>
            {
                ISimpleTask heal = new HealTask(2, EntityType.HERO);
                card.Power = new Power
                {
                    PowerTask = heal,
                    TopdeckTask = ComplexTask.Create(heal, new DrawTask())
                };
            });

            Register(59192, "SCH_343", card =>
            {
                // Untargeted Battlecry: it consumes a Soul Fragment from the deck and buffs itself,
                // so it must not ask for a minion target.
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (DestroySoulFragment(c))
                            new AddEnchantmentTask("SCH_343e", EntityType.SOURCE).Process(g, c, s, t, stack);
                    })
                };
            });
            Register(59729, "SCH_343e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(3))
            });

            Register(59263, "SCH_517", card =>
            {
                card.SetPlayRequirements(new System.Collections.Generic.Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0
                });
                // With a Soul Fragment in the deck it may target ANY character, minions and heroes.
                card.TargetingAvailabilityPredicate = (c, _) => c.DeckZone.Any(p => p.Card.IsSameCardAs(Cards.FromId(SoulFragment)));
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (DestroySoulFragment(c))
                            new DamageTask(3, EntityType.TARGET, spellDmg: true).Process(g, c, s, t, stack);
                    })
                };
            });

            Register(59724, "SCH_700", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => ShuffleSoulFragments(g, c, s, 2))
            });

            Register(59725, "SCH_701", card =>
            {
                card.SetPlayRequirements(new System.Collections.Generic.Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_TO_PLAY] = 0,
                    [PlayReq.REQ_MINION_TARGET] = 0
                });
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new DamageTask(3, EntityType.TARGET, spellDmg: true),
                        new CustomTask((g, c, s, t, stack) => ShuffleSoulFragments(g, c, s, 2)))
                };
            });

            Register(59726, "SCH_702", card => card.Power = new Power { PowerTask = new CustomTask(Felosophy) });
            Register(60209, "SCH_702e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1))
            });

            Register(59727, "SCH_703", card => card.Power = new Power { PowerTask = new CustomTask(ReleaseSouls) });
            Register(59890, "SCH_703t");
        }

        // Shuffle `count` Soul Fragments into the controller's deck.
        internal static void ShuffleSoulFragments(Game g, Controller c, IEntity s, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (c.DeckZone.IsFull) return;
                Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, Cards.FromId(SoulFragment)), revealGenerated: true);
            }
        }

        // Destroy a random Soul Fragment in the controller's deck; false when there is none.
        internal static bool DestroySoulFragment(Controller c)
        {
            var fragments = c.DeckZone.Where(p => p.Card.IsSameCardAs(Cards.FromId(SoulFragment))).ToArray();
            if (fragments.Length == 0) return false;
            var fragment = fragments[c.Game.Random.Next(fragments.Length)];
            c.GraveyardZone.Add(c.DeckZone.Remove(fragment));
            return true;
        }

        // Secret Passage: the hand is escrowed (each card marked with the cast's batch id and its
        // restore order) and 4 random deck cards (not drawn; no fatigue or draw triggers) fill the
        // hand until the end of the turn.
        private static void SecretPassage(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var source = (IPlayable)s;
            int batch = EscrowRules.NewBatch(c, Cards.FromId("SCH_305e3"), source);
            if (batch == 0) return;
            using var mutation = c.HandZone.BeginCardStateMutation();
            int order = 0;
            foreach (var playable in c.HandZone.ToArray())
            {
                Generic.AddEnchantmentBlock(g, Cards.FromId("SCH_305e"), source, playable,
                    num1: batch, num2: order++);
                c.SetasideZone.Add(c.HandZone.DetachForEscrow(playable));
            }
            for (int i = 0; i < 4 && c.DeckZone.Count > 0 && !c.HandZone.IsFull; i++)
            {
                var pick = c.DeckZone[g.Random.Next(c.DeckZone.Count)];
                c.DeckZone.Remove(pick);
                Generic.AddHandPhase(c, pick);
                Generic.AddEnchantmentBlock(g, Cards.FromId("SCH_305e2"), source, pick, num1: batch);
            }
        }

        // The end-of-turn half: each armed cast unwinds newest-first (LIFO), so with two casts in the
        // same turn the second batch shuffles back before the first batch restores the original hand.
        private static void ExitPassage(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) =>
            EscrowRules.UnwindNewestFirst(g, c, (Enchantment)s);

        private static void UnwindPassageBatch(Game g, Controller c, Enchantment exit)
        {
            int batch = exit.Id;
            foreach (var playable in c.HandZone.ToArray())
            {
                var temp = playable.AppliedEnchantments?.FirstOrDefault(e =>
                    e.Card.Id == "SCH_305e2"
                    && e[GameTag.TAG_SCRIPT_DATA_NUM_1] == batch);
                if (temp == null) continue;
                temp.Remove();
                Generic.ShuffleIntoDeck(c, exit, c.HandZone.Remove(playable));
            }
            foreach (var pair in EscrowRules.Batch(c, Cards.FromId("SCH_305e"), batch))
            {
                pair.Mark.Remove();
                Generic.AddHandPhase(c, c.SetasideZone.Remove(pair.Playable));
            }
        }

        // Infiltrator Lilian's Deathrattle: the Forsaken Lilian is summoned and attacks a random
        // enemy character. A forced attack bypasses Taunt, so every enemy interactable minion and
        // the enemy Hero are candidates.
        private static void ForsakenLilianAttacks(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.BoardZone.IsFull) return;
            var lilian = (Minion)Entity.FromCard(c, Cards.FromId("SCH_426t"));
            Generic.SummonBlock(g, lilian, -1, s);
            var enemy = c.Opponent;
            var minions = enemy.BoardZone.Interactable.Where(m => !m.Untouchable).ToArray();
            int roll = g.Random.Next(minions.Length + 1);
            ICharacter target = roll == minions.Length ? (ICharacter)enemy.Hero : minions[roll];
            var context = g.CurrentEventData;
            if (Generic.AttackBlock(lilian.Controller, lilian, target, true, false))
                lilian.Controller.NumOptionsPlayedThisTurn--;
            g.CurrentEventData = context;
        }

        // Archwitch Willow: a random Demon is summoned out of the hand, then one out of the deck.
        private static void SummonHandAndDeckDemon(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var zone in new Model.Zones.IZone[] { c.HandZone, c.DeckZone })
            {
                if (c.BoardZone.IsFull) return;
                var demons = zone.GetAll.OfType<Minion>().Where(m => m.Card.IsRace(Race.DEMON)).ToArray();
                if (demons.Length == 0) continue;
                var demon = demons[g.Random.Next(demons.Length)];
                zone.Remove(demon);
                Generic.SummonBlock(g, demon, -1, s);
            }
        }

        // Plagiarize: copies of every card the opponent played that turn go to the secret's owner;
        // a full hand still trips the secret but burns the copies. A doubled end-of-turn trigger
        // (Drakkari Enchanter) does nothing once the Secret has left the SecretZone.
        private static void PlagiarizeCards(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var source = (IPlayable)s;
            if (source.Zone != c.SecretZone) return;
            foreach (var played in c.Opponent.CardsPlayedThisTurn)
            {
                if (c.HandZone.IsFull) break;
                Generic.AddHandPhase(c, Entity.FromCard(c, played,
                    new EntityData { [GameTag.CREATOR] = source.Id }));
            }
        }

        // Felosophy: the lowest-Cost Demon in the hand is copied; as an Outcast both the original
        // and the copy get +1/+1.
        private static void Felosophy(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var source = (IPlayable)s;
            var demons = c.HandZone.Where(p => p.Card.IsRace(Race.DEMON)).ToArray();
            if (demons.Length == 0 || c.HandZone.IsFull) return;
            int lowest = demons.Min(p => p.Cost);
            var picks = demons.Where(p => p.Cost == lowest).ToArray();
            var original = picks[g.Random.Next(picks.Length)];
            var copy = Generic.Copy(c, source, original, Zone.HAND);
            if (!OutcastRules.PlayedFromEdge(source)) return;
            new AddEnchantmentTask("SCH_702e", EntityType.TARGET).Process(g, c, s, original, stack);
            if (copy != null && copy.Zone == c.HandZone)
                new AddEnchantmentTask("SCH_702e", EntityType.TARGET).Process(g, c, s, copy, stack);
        }

        // Soulciologist Malicia: one 3/3 Soul with Rush per Soul Fragment in the deck, limited by
        // the board space.
        private static void ReleaseSouls(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int count = Math.Min(c.BoardZone.FreeSpace,
                c.DeckZone.Count(p => p.Card.IsSameCardAs(Cards.FromId(SoulFragment))));
            for (int i = 0; i < count; i++)
                new SummonTask("SCH_703t").Process(g, c, s, t, stack);
        }
    }
}
