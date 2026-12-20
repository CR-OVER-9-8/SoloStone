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

namespace SabberStoneCore.CardSets.Client.Sets.Wild.Dragons
{
    internal static class DrgMageCards
    {
        private static readonly string[] MalygosSpells =
        {
            "DRG_270t1", "DRG_270t2", "DRG_270t4", "DRG_270t5", "DRG_270t6",
            "DRG_270t7", "DRG_270t8", "DRG_270t9", "DRG_270t11"
        };

        private static bool InSecretZone(IPlayable source) => source.Zone.Type == Zone.SECRET;

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            Register(54901, "DRG_102", card => card.Power = new Power { PowerTask = new DiscoverTask(DiscoverType.DRAGON) });
            Register(54904, "DRG_104", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(Chenvaala)
                }
            });
            Register(55314, "DRG_104t2");

            Register(54906, "DRG_106", card =>
            {
                RequireTarget(card, minion: true);
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(ArcaneBreath) };
            });
            Register(54907, "DRG_107", VioletSpellwing.Configure);
            Register(54909, "DRG_109", card =>
            {
                card.ConsumesHistory = true;
                card.Power = new Power { Aura = new AdaptiveCostEffect(ManaGiantDiscount) };
            });

            Register(56161, "DRG_270", card =>
            {
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power
                {
                    PowerTask = new DecisionBattlecryTask("wild/DRG_270/v1",
                        new DiscoverThenContinueTask(MalygosOffers), new CustomTask(MalygosAddToHand))
                };
            });
            Register(56164, "DRG_270t1", card => card.Power = new Power { PowerTask = new DrawTask(4) });
            Register(56165, "DRG_270t2", card => card.Power = new Power { PowerTask = new CustomTask(MalygosTome) });
            Register(56167, "DRG_270t4", card => card.Power = new Power { PowerTask = new DamageTask(2, EntityType.OP_MINIONS, spellDmg: true) });
            Register(56168, "DRG_270t5", card => card.Power = new Power { PowerTask = ComplexTask.Freeze(EntityType.OP_MINIONS) });
            Register(56169, "DRG_270t6", card =>
            {
                RequireTarget(card, minion: true);
                card.Power = new Power { PowerTask = new TransformTask("DRG_270t6t", EntityType.TARGET) };
            });
            Register(56373, "DRG_270t6t");
            Register(56170, "DRG_270t7", card => card.Power = new Power { PowerTask = new DamageTask(8, EntityType.OP_MINIONS, spellDmg: true) });
            Register(56171, "DRG_270t8", card =>
            {
                RequireTarget(card);
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(new DamageTask(3, EntityType.TARGET, spellDmg: true), ComplexTask.Freeze(EntityType.TARGET))
                };
            });
            Register(56173, "DRG_270t9", card =>
            {
                RequireTarget(card);
                card.Power = new Power { PowerTask = new DamageTask(8, EntityType.TARGET, spellDmg: true) };
            });
            Register(56175, "DRG_270t11", card => card.Power = new Power
            {
                PowerTask = new EnqueueTask(6, ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1), spellDmg: true)
            });

            Register(55276, "DRG_321", card =>
            {
                RequireTarget(card, minion: true);
                card.Power = new Power { PowerTask = new CustomTask(RollingFireball) };
            });

            Register(55280, "DRG_322", card =>
            {
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(Dragoncaster) };
            });
            Register(55278, "DRG_322e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.SetCost(0)) { Condition = SelfCondition.IsSpell },
                Trigger = new Trigger(TriggerType.CAST_SPELL)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = RemoveEnchantmentTask.Task
                }
            });

            Register(55281, "DRG_323", card =>
            {
                card.ConsumesHistory = true;
                DragonsModules.ConfigureSidequest(card, 8, SummonEmissary, new Trigger(TriggerType.PLAY_CARD)
                {
                    OwnerCondition = new SelfCondition(InSecretZone),
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(LearnDraconic)
                });
            });
            Register(55282, "DRG_323t");

            Register(55283, "DRG_324", card => DragonsModules.ConfigureSidequest(card, 2, DrawSpells,
                new MultiTrigger(
                    new Trigger(TriggerType.AFTER_PLAY_CARD)
                    {
                        OwnerCondition = new SelfCondition(InSecretZone),
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask(ElementalPlayed)
                    },
                    new Trigger(TriggerType.TURN_END)
                    {
                        OwnerCondition = new SelfCondition(InSecretZone),
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask(ResetElementalStreak)
                    })));
        }

        private static void RequireTarget(Card card, bool minion = false)
        {
            var requirements = new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } };
            if (minion) requirements.Add(PlayReq.REQ_MINION_TARGET, 0);
            card.SetPlayRequirements(requirements);
        }

        private static void Chenvaala(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Spell) || target.Controller != c) return;
            if (source[GameTag.TAG_SCRIPT_DATA_NUM_2] != game.Turn)
            {
                source[GameTag.TAG_SCRIPT_DATA_NUM_2] = game.Turn;
                source[GameTag.TAG_SCRIPT_DATA_NUM_1] = 0;
            }

            int count = source[GameTag.TAG_SCRIPT_DATA_NUM_1] + 1;
            source[GameTag.TAG_SCRIPT_DATA_NUM_1] = count % 3;
            if (count == 3) DragonsModules.SummonMinion(game, c, source, "DRG_104t2");
        }

        private static void ArcaneBreath(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            bool holdingDragon = LegacyPoweredUpRules.HoldingDragon((IPlayable)source);
            new DamageTask(2, EntityType.TARGET, spellDmg: true).Process(game, c, source, target, stack);
            if (holdingDragon) new DiscoverTask(DiscoverType.SPELL).Process(game, c, source, target, stack);
        }

        private static int ManaGiantDiscount(IPlayable source) => source.Game.HistoryFacts.Query.Plays()
            .Count(play => play.ControllerId == source.Controller.Id && !play.StartedInDeck);

        private static Card[] MalygosOffers(Game game, Controller c, IEntity source, TaskStack stack)
        {
            if (!LegacyPoweredUpRules.HoldingDragon((IPlayable)source)) return Array.Empty<Card>();

            var remaining = MalygosSpells.ToList();
            var offers = new Card[3];
            for (int i = 0; i < offers.Length; i++)
            {
                int index = game.Random.Next(remaining.Count);
                offers[i] = Cards.FromId(remaining[index]);
                remaining.RemoveAt(index);
            }
            game.OnRandomHappened(true);
            return offers;
        }

        private static void MalygosAddToHand(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var chosen = stack?.Playables?.FirstOrDefault();
            if (chosen != null) DragonsModules.AddCardToHand(c, source, chosen.Card);
        }

        private static void MalygosTome(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var spells = RandomCardTask.GetCardList(source, CardType.SPELL, CardClass.MAGE, controller: c);
            for (int i = 0; i < 3 && spells.Count > 0 && !c.HandZone.IsFull; i++)
            {
                DragonsModules.AddCardToHand(c, source, spells[game.Random.Next(spells.Count)]);
                game.OnRandomHappened(true);
            }
        }

        internal const string RollingFireballIntroPrefab = "RollingFireball_Intro_FX:e356cb4871f4bc1408c3106661e79b65";
        internal const string RollingFireballRollPrefab = "Fireball_NoIdle_FX:161d5760bd9de1e41baf4c5611e61eed";

        private static void RollingFireball(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Minion first) || first.IsDead || first.Untouchable) return;

            var neighbors = first.Controller.BoardZone.Interactable.Where(m => !m.IsDead).ToDictionary(m => m.ZonePosition);
            int position = first.ZonePosition;
            int remaining;
            using (DragonsModules.SubSpell(game, c.Hero.Id, first.Id, RollingFireballIntroPrefab))
                remaining = Hit(first, SpellDamageRules.Amount((IPlayable)source, 8), game, c, source, stack);
            if (remaining <= 0) return;

            bool left = neighbors.ContainsKey(position - 1);
            bool right = neighbors.ContainsKey(position + 1);
            if (!left && !right) return;
            int direction = left ? -1 : 1;
            if (left && right)
            {
                direction = game.Random.Next(2) == 0 ? -1 : 1;
                game.OnRandomHappened(true);
            }

            Minion previous = first;
            while (remaining > 0 && neighbors.TryGetValue(position += direction, out var next))
            {
                if (next.Zone?.Type != Zone.PLAY || next.IsDead || next.Untouchable) break;
                using (DragonsModules.SubSpell(game, previous.Id, next.Id, RollingFireballRollPrefab))
                    remaining = Hit(next, remaining, game, c, source, stack);
                previous = next;
            }
        }

        private static int Hit(Minion minion, int damage, Game game, Controller c, IEntity source, TaskStack stack)
        {
            int health = minion.Health;
            // Divine Shield prevents the hit, but only the minion's Health is spent from the roll.
            bool immune = minion.IsImmune;
            new DamageTask(damage, EntityType.TARGET).Process(game, c, source, minion, stack);
            return immune ? 0 : damage - health;
        }

        private static void Dragoncaster(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (LegacyPoweredUpRules.HoldingDragon((IPlayable)source))
                new AddEnchantmentTask("DRG_322e", EntityType.CONTROLLER).Process(game, c, source, target, stack);
        }

        private static void LearnDraconic(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Spell) || target == source || target.Controller != c) return;
            var query = game.HistoryFacts.Query;
            var play = query.LatestPlay(target.Id);
            var payment = query.Payments(query.ThisTurn).LastOrDefault(f => f.RelatedPlayId == play?.PlayId);
            if (payment?.Mana > 0) QuestRules.Advance((Spell)source, payment.Mana);
        }

        private static void SummonEmissary(Spell quest) =>
            DragonsModules.SummonMinion(quest.Game, quest.Controller, quest, "DRG_323t");

        private static void ElementalPlayed(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Minion minion) || minion.Controller != c || !minion.IsRace(Race.ELEMENTAL)
                || game.CurrentPlayer != c || source[GameTag.TAG_SCRIPT_DATA_NUM_1] == game.Turn) return;

            source[GameTag.TAG_SCRIPT_DATA_NUM_1] = game.Turn;
            QuestRules.Advance((Spell)source);
        }

        private static void ResetElementalStreak(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source[GameTag.TAG_SCRIPT_DATA_NUM_1] != game.Turn)
                ((Spell)source).QuestProgress = 0;
        }

        private static void DrawSpells(Spell quest)
        {
            var c = quest.Controller;
            for (int i = 0; i < 3; i++)
            {
                var spells = c.DeckZone.OfType<Spell>().ToList();
                if (spells.Count == 0) break;
                int index = spells.Count == 1 ? 0 : quest.Game.Random.Next(spells.Count);
                if (spells.Count > 1) quest.Game.OnRandomHappened(true);
                var chosen = spells[index];
                Generic.Draw(c, chosen);
            }
        }
    }
}
