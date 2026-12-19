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
    /// <summary>
    /// Descent of Dragons (DRG) Shaman cards (9 cards; DRG_620 Galakrond lives in GalakrondCards).
    /// </summary>
    internal static class DrgShamanCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            // Bandersmosh — Each turn this is in your hand, transform it into a 5/5 copy of a random Legendary minion.
            Register(55643, "DRG_096", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    TriggerActivation = TriggerActivation.HAND,
                    SingleTask = new CustomTask(BandersmoshShift)
                }
            });
            Register(56019, "DRG_096e", card =>
            {
                card.CopyHandTrigger = true;
                card.ExpiresOnHandExit = true;
                card.Power = new Power
                {
                    RetainInHeldForm = true,
                    Enchant = new Enchant(GameTag.SHIFTING_MINION, EffectOperator.SET, 1),
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        TriggerActivation = TriggerActivation.PLAY,
                        SingleTask = new CustomTask(BandersmoshShift)
                    }
                };
            });
            Register(57460, "DRG_096e2", card => DragonsModules.ConfigureEnchant(card, false,
                Effects.SetCost(5), Effects.SetAttack(5), Effects.SetMaxHealth(5)));

            // Squallhunter — Spell Damage +2, Overload (2) from card data.
            Register(54956, "DRG_211");

            // Storm's Wrath — Give your minions +1/+1. Overload (1).
            Register(54965, "DRG_215", card => card.Power = new Power { PowerTask = new CustomTask(StormsWrath) });
            Register(55985, "DRG_215e", card => DragonsModules.ConfigureEnchant(card, false, Effects.AttackHealth_N(1)));

            // Surging Tempest — Has +1 Attack while you have Overloaded Mana Crystals.
            Register(54966, "DRG_216", card => card.Power = new Power
            {
                Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD,
                    p => (p.Controller.OverloadLocked > 0 || p.Controller.OverloadOwed > 0) ? 1 : 0)
            });
            Register(55601, "DRG_216e", card => DragonsModules.ConfigureEnchant(card, Effects.Attack_N(1)));

            // Dragon's Pack — Summon two 2/3 Spirit Wolves with Taunt. If you've Invoked twice, give them +3/+3.
            Register(56375, "DRG_217t");
            Register(58551, "DRG_217e", card => DragonsModules.ConfigureEnchant(card, false, Effects.AttackHealth_N(3)));
            Register(54967, "DRG_217", card =>
            {
                card.PoweredUpWhen(GalakrondRules.HasInvokedTwice);
                DragonsModules.ConfigureSummonSpell(card, new CustomTask(DragonsPack));
            });

            // Corrupt Elementalist — Battlecry: Invoke Galakrond twice.
            Register(54969, "DRG_218", card => card.Power = new Power { PowerTask = new CustomTask(InvokeTwice) });

            // Cumulo-Maximus — Battlecry: If you have Overloaded Mana Crystals, deal 5 damage.
            Register(55021, "DRG_223", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE_AND_HAS_OVERLOADED_MANA, 0 }
                });
                card.PoweredUpWhen(DragonsModules.HasOverloadedMana);
                card.Power = new Power { PowerTask = new CustomTask(CumuloMaximus) };
            });

            // Nithogg — Battlecry: Summon two 0/3 Storm Eggs. Next turn they hatch into 4/4 Storm Drakes with Rush.
            Register(55024, "DRG_224", card => card.Power = new Power { PowerTask = new SummonTask("DRG_224t", 2) });
            Register(55025, "DRG_224t", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new TransformTask("DRG_224t2", EntityType.SOURCE)
                }
            });
            Register(55026, "DRG_224t2");

            // Invocation of Frost — Freeze an enemy. Invoke Galakrond.
            Register(55248, "DRG_248", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new CustomTask(FreezeTarget),
                        new CustomTask(InvokeOnce))
                };
            });
        }

        private static void BandersmoshShift(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var recurrence = source as Enchantment;
            var card = (recurrence == null ? source : recurrence.Target) as IPlayable;
            if (card?.Zone != c.HandZone ||
                (recurrence == null && card.AppliedEnchantments?.Any(e => e.Card.Id == "DRG_096e") == true)) return;

            var pool = Cards.RandomPool(game, PoolDestination.Hand, card, c).All
                .Where(x => x.Type == CardType.MINION && x.Rarity == Rarity.LEGENDARY && x.Id != "DRG_096")
                .ToArray();
            if (pool.Length == 0) return;
            var pick = pool.Length == 1 ? pool[0] : pool[game.Random.Next(pool.Length)];
            if (pool.Length > 1) game.OnRandomHappened(true);
            var changed = HandProgressRules.TransformHeld(card, pick, recurrence);
            if (changed == null) return;
            if (recurrence == null) HandProgressRules.EnrollHeldForm(changed, "DRG_096e");
            Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_096e2"), changed, changed);
        }

        private static void StormsWrath(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var buff = Cards.FromId("DRG_215e");
            foreach (var m in c.BoardZone.Interactable)
            {
                if (!m.IsDead)
                    Generic.AddEnchantmentBlock(game, buff, (IPlayable)source, m);
            }
        }

        private static void DragonsPack(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            bool invokedTwice = GalakrondRules.HasInvokedTwice(c);
            var wolfCard = Cards.FromId("DRG_217t");
            var buff = invokedTwice ? Cards.FromId("DRG_217e") : null;
            for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
            {
                var wolf = (Minion)Entity.FromCard(c, wolfCard);
                Generic.SummonBlock(game, wolf, -1, source);
                if (buff != null && wolf.Zone == c.BoardZone)
                    Generic.AddEnchantmentBlock(game, buff, (IPlayable)source, wolf);
            }
        }

        private static void InvokeOnce(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            GalakrondRules.Invoke(game, c, source, 1);

        private static void FreezeTarget(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target is ICharacter ch) ch.IsFrozen = true;
        }

        private static void InvokeTwice(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            GalakrondRules.Invoke(game, c, source, 2);

        private static void CumuloMaximus(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target is ICharacter ch && DragonsModules.HasOverloadedMana((IPlayable)source))
                Generic.DamageCharFunc((IPlayable)source, ch, 5, false);
        }
    }
}
