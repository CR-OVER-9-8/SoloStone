using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT) and Demon Hunter Initiate (DHI) Demon Hunter cards for Wild Wave 7.
    /// The CORE reprints (CORE_BT_321/351/416/480/491/493/510/801) own their own modules; these are the
    /// original printings, wired by <see cref="BlackTempleCards"/> so they stay out of Standard and legacy pools.
    /// </summary>
    internal static class BtDemonHunterCards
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

            // Flamereaper — also damages the minions next to whomever your hero attacks.
            Register(56905, "BT_271", card => card.Tags[CombatRules.Cleave] = 1);

            // Netherwalker — Discover a Demon. Its own recipe key: CORE_BT_321 already owns
            // "client/CORE_BT_321/v1", but the CORE declaration (dbf 129167) still resolves the pool.
            Register(56985, "BT_321", card => card.Power = new Power { PowerTask = new DecisionBattlecryTask("client/BT_321/v1",
                new DiscoverThenContinueTask(CoreCostPools.Demon(), recipeDbfId: Netherwalker.DbfId),
                new CustomTask((g, c, s, t, stack) => {
                    var chosen = stack.Playables.SingleOrDefault();
                    if (chosen != null && Generic.RemoveFromZone(c, chosen))
                        Generic.AddHandPhase(c, chosen);
                })) });

            // Battlefiend — after your hero attacks, gain +1 Attack. BT_351e lives in the CORE module.
            Register(58487, "BT_351", Battlefiend.Configure);

            // Blade Dance — deal damage equal to your hero's Attack to 3 random enemy minions.
            Register(58492, "BT_354", card => card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                int dmg = c.Hero.AttackDamage;
                if (dmg > 0) ComplexTask.DamageRandomTargets(3, EntityType.OP_MINIONS, dmg).Process(g, c, s, t, stack);
            }) });

            // Wrathscale Naga — after a friendly minion dies, deal 3 damage to a random enemy.
            Register(59710, "BT_355", card => card.Power = new Power { Trigger = new Trigger(TriggerType.DEATH) {
                TriggerSource = TriggerSource.MINIONS,
                SingleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 3)
            } });

            // Ur'zul Horror — Deathrattle: add a 2/1 Lost Soul to your hand.
            Register(56739, "BT_407", card => card.Power = new Power { DeathrattleTask = new AddCardTo("BT_407t", EntityType.HAND) });
            Register(59518, "BT_407t");

            // Raging Felscreamer — the next Demon you play costs (2) less. BT_416e lives in the CORE module.
            Register(56765, "BT_416", RagingFelscreamer.Configure);

            // Ashtongue Battlelord — Taunt, Lifesteal (keywords from card data).
            Register(56860, "BT_423");

            // Crimson Sigil Runner — Outcast: draw a card.
            Register(58170, "BT_480", CrimsonSigilRunner.Configure);

            // Nethrandamus — summon two random @-Cost minions; upgrades while in hand each time a friendly minion dies.
            Register(58172, "BT_481", card => card.Power = new Power {
                PowerTask = new CustomTask(SummonNethrandamus),
                Trigger = new Trigger(TriggerType.DEATH) {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.MINIONS,
                    SingleTask = new CustomTask((g, c, s, t, stack) => {
                        if (s is IPlayable handCard && handCard[GameTag.TAG_SCRIPT_DATA_NUM_1] < 10)
                            handCard[GameTag.TAG_SCRIPT_DATA_NUM_1] += 1;
                    })
                }
            });

            // Pit Commander — at the end of your turn, summon a Demon from your deck.
            Register(58243, "BT_486", card => card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_END) {
                SingleTask = new CustomTask(SummonDemonFromDeck)
            } });

            // Hulking Overfiend — Rush; after this attacks and kills a minion, it may attack again.
            Register(58244, "BT_487", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                TriggerSource = TriggerSource.SELF,
                Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion && SelfCondition.IsDefenderDead.Eval(p)),
                SingleTask = new CustomTask((g, c, s, t, stack) => {
                    if (s is Minion overfiend && !overfiend.IsDead && overfiend.Zone == c.BoardZone)
                        overfiend.IsExhausted = false;
                })
            } });

            // Soul Split — choose a friendly Demon, summon a copy of it.
            Register(58246, "BT_488", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 },
                    { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_TARGET_WITH_RACE, (int)Race.DEMON }
                });
                card.Power = new Power { PowerTask = new SummonCopyTask(EntityType.TARGET) };
            });

            // Spectral Sight — draw a card; Outcast: draw another.
            Register(58453, "BT_491", SpectralSight.Configure);

            // Priestess of Fury — at the end of your turn, deal 6 damage randomly split among all enemies.
            Register(58455, "BT_493", PriestessOfFury.Configure);

            // Furious Felfin — Battlecry: if your hero attacked this turn, gain +1 Attack and Rush.
            Register(58495, "BT_496", card => {
                card.ConsumesHistory = true;
                card.PoweredUpWhen(HeroAttackedThisTurn);
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                    if (s is Minion felfin && SelfCondition.HasMyHeroAttackedThisTurn.Eval(felfin))
                        Generic.AddEnchantmentBlock(g, Cards.FromId("BT_496e"), felfin, felfin);
                }) };
            });
            Register(61164, "BT_496e", card => BlackTempleCards.ConfigureEnchant(card, false, Effects.Attack_N(1), Effects.Rush));

            // Fel Summoner — Deathrattle: summon a random Demon from your hand.
            Register(59864, "BT_509", card => card.Power = new Power { DeathrattleTask = new CustomTask(SummonDemonFromHand) });

            // Wrathspike Brute — Taunt; after this is attacked, deal 1 damage to all enemies.
            Register(59865, "BT_510", WrathspikeBrute.Configure);

            // Immolation Aura — deal 1 damage to all minions twice.
            Register(59869, "BT_514", card => card.Power = new Power {
                PowerTask = ComplexTask.Repeat(new CustomTask(ImmolationPulse), 2)
            });

            // Blur — your hero can't take damage this turn. BT_752e's data tag 338 makes it a one-turn enchantment.
            Register(58607, "BT_752", card => card.Power = new Power { PowerTask = new AddEnchantmentTask("BT_752e", EntityType.HERO) });
            Register(58606, "BT_752e", card => {
                card.Power = new Power();
                card.Tags[CombatRules.PreventHeroDamage] = 1;
            });

            // Coilfang Warlord — Rush; Deathrattle: summon a 5/9 Warlord with Taunt.
            Register(60280, "BT_761", card => card.Power = new Power { DeathrattleTask = new SummonTask("BT_761t", SummonSide.DEATHRATTLE) });
            Register(60281, "BT_761t");

            // Eye Beam — Lifesteal, deal 3 damage to a minion; Outcast: this costs (1).
            Register(58183, "BT_801", EyeBeam.Configure);

            // Umberwing — Battlecry: summon two 1/1 Felwings. BT_922t lives in the Wild module.
            Register(56587, "BT_922", card => card.Power = new Power { PowerTask = new SummonTask("BT_922t", 2) });

            // Imprisoned Antaen — Dormant for 2 turns; when this awakens, deal 10 damage randomly split among all enemies.
            Register(56649, "BT_934", card => card.Dormant = new DormantDefinition(2, null,
                onAwaken: ComplexTask.Create(
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.History) g.PowerHistory.CardSubSpell("BT_934", s.Id, new[] { s.Id }, 1)?.Dispose();
                    }),
                    ComplexTask.Repeat(ComplexTask.Create(
                        new SplitTask(1, EntityType.ENEMIES),
                        new FilterStackTask(SelfCondition.IsNotDead),
                        new RandomTask(1, EntityType.STACK),
                        new CustomTask(AntaenBeam)), 10))));
        }

        private static void ImmolationPulse(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            using (game.History ? game.PowerHistory.CardSubSpell("BT_514", c.Hero.Id) : null)
                new DamageTask(1, EntityType.ALLMINIONS, spellDmg: true).Process(game, c, source, target, stack);
        }

        private static void AntaenBeam(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (stack.Playables.Count == 0) return;
            using (game.History ? game.PowerHistory.CardSubSpell("BT_934", source.Id, new[] { stack.Playables[0].Id }) : null)
                new DamageTask(1, EntityType.STACK).Process(game, c, source, target, stack);
        }

        private static bool HeroAttackedThisTurn(IPlayable source) =>
            SelfCondition.HasMyHeroAttackedThisTurn.Eval(source);

        private static void SummonNethrandamus(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (c.BoardZone.IsFull) return;
            int cost = source is IPlayable p ? Math.Clamp(p[GameTag.TAG_SCRIPT_DATA_NUM_1], 0, 10) : 0;
            ComplexTask.Repeat(ComplexTask.SummonRandomMinion(GameTag.COST, cost), 2).Process(game, c, source, target, stack);
        }

        private static void SummonDemonFromDeck(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (c.BoardZone.IsFull) return;
            var demons = c.DeckZone.OfType<Minion>().Where(m => m.IsRace(Race.DEMON)).ToArray();
            if (demons.Length == 0) return;
            var demon = demons.Length == 1 ? demons[0] : demons[game.Random.Next(demons.Length)];
            if (demons.Length > 1) game.OnRandomHappened(true);
            c.DeckZone.Remove(demon);
            Generic.SummonBlock(game, demon, c.BoardZone.SlotCount, source);
        }

        private static void SummonDemonFromHand(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (c.BoardZone.IsFull) return;
            var demons = c.HandZone.OfType<Minion>().Where(m => m.IsRace(Race.DEMON)).ToArray();
            if (demons.Length == 0) return;
            var demon = demons.Length == 1 ? demons[0] : demons[game.Random.Next(demons.Length)];
            if (demons.Length > 1) game.OnRandomHappened(true);
            c.HandZone.Remove(demon);
            Generic.SummonBlock(game, demon, EffectContext.DeathrattlePosition(c, source), source);
        }
    }
}
