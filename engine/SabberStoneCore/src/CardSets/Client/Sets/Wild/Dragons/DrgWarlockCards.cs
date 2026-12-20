using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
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
    internal static class DrgWarlockCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            Register(54885, "DRG_201", card =>
            {
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(Netherwing) };
            });
            Register(54888, "DRG_202", card => card.Power = new Power { PowerTask = new CustomTask(Cultist) });
            Register(55632, "DRG_202e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(0)) { UseScriptTag = true }
            });
            Register(54890, "DRG_203", card =>
            {
                card.PoweredUpWhen(GalakrondRules.HasInvokedTwice);
                card.Power = new Power { PowerTask = new CustomTask(DrawAfterInvokes) };
            });
            Register(54891, "DRG_204", card => card.Power = new Power { PowerTask = new CustomTask(DarkSkies) });
            Register(54892, "DRG_205", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(NetherBreath) };
            });
            Register(54893, "DRG_206", card => card.Power = new Power { PowerTask = new DamageTask(1, EntityType.ALL, spellDmg: true) });
            Register(54894, "DRG_207", card => card.Power = new Power { PowerTask = new CustomTask(SummonDestroyer) });
            Register(54895, "DRG_207t");
            Register(54896, "DRG_208", card => card.Power = new Power { PowerTask = new CustomTask(IncreaseHandSize) });
            Register(54897, "DRG_209", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(IsFriendlyHero),
                    SingleTask = new SummonTask("DRG_209t")
                }
            });
            Register(56228, "DRG_209t");
            Register(55251, "DRG_250", card => card.Power = new Power { PowerTask = new CustomTask(FiendishRites) });
            Register(56306, "DRG_250e", card => DragonsModules.ConfigureEnchant(card, Effects.Attack_N(1)));
        }

        private static bool IsFriendlyHero(IPlayable damaged) => damaged == damaged.Controller.Hero;

        private static void Netherwing(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (LegacyPoweredUpRules.HoldingDragon((IPlayable)source))
                new DamageTask(3, EntityType.ALL_NOSOURCE).Process(game, c, source, null);
        }

        private static void Cultist(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            GalakrondRules.Invoke(game, c, source, 1);
            int others = c.BoardZone.CountInteractable(m => m != source && !m.IsDead && !m.ToBeDestroyed);
            if (others > 0)
                Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_202e"), (IPlayable)source, (IPlayable)source, others);
        }

        private static void DrawAfterInvokes(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (GalakrondRules.HasInvokedTwice((IPlayable)source))
                new DrawTask(3).Process(game, c, source, null);
        }

        private static void DarkSkies(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            int hits = 1 + c.HandZone.Count;
            var damage = new DamageTask(1, EntityType.TARGET, spellDmg: true);
            for (int i = 0; i < hits; i++)
            {
                var living = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                    .Where(m => m.Health > 0 && !m.IsDead && !m.ToBeDestroyed).ToArray();
                if (living.Length == 0) break;
                if (living.Length > 1) game.OnRandomHappened(true);
                damage.Process(game, c, source, living[living.Length == 1 ? 0 : game.Random.Next(living.Length)]);
            }
        }

        private static void NetherBreath(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var spell = (IPlayable)source;
            bool holdingDragon = LegacyPoweredUpRules.HoldingDragon(spell);
            bool originalLifesteal = spell.HasLifeSteal;
            if (holdingDragon) spell.HasLifeSteal = true;
            try
            {
                new DamageTask(holdingDragon ? 4 : 2, EntityType.TARGET, spellDmg: true).Process(game, c, source, target);
            }
            finally
            {
                if (holdingDragon) spell.HasLifeSteal = originalLifesteal;
            }
        }

        private static void SummonDestroyer(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (c.BoardZone.IsFull) return;
            int size = c.HandZone.Count;
            var minion = (Minion)Entity.FromCard(c, Cards.FromId("DRG_207t"));
            minion.AttackDamage = size;
            minion.BaseHealth = size;
            Generic.SummonBlock(game, minion, -1, source);
            if (minion.Health <= 0) minion.ToBeDestroyed = true;
        }

        private static void IncreaseHandSize(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            c[GameTag.MAXHANDSIZE] = 12;
            new DrawTask(4).Process(game, c, source, null);
        }

        private static void FiendishRites(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            GalakrondRules.Invoke(game, c, source, 1);
            new AddEnchantmentTask("DRG_250e", EntityType.MINIONS).Process(game, c, source, null);
        }
    }
}
