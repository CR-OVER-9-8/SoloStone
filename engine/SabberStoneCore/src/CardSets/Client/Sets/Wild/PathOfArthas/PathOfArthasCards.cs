using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>Path of Arthas (1869), the Wild mini-set. Ten cards reprint Core Death Knight cards whose facts rows carry
    /// identical text, stats and gameplay tags, so both printings share one module; the six originals are scripted here.</summary>
    internal static class PathOfArthasCards
    {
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

            // Core reprints.
            Register(78354, "RLK_062", NerubianSwarmguard.Configure);
            Register(78355, "RLK_063", FrostwyrmsFury.Configure);
            Register(78356, "RLK_066", Hematurge.Configure);
            Register(78649, "RLK_083", Deathchiller.Configure);
            Register(78169, "RLK_086", Frostmourne.Configure);
            Register(79503, "RLK_087", Asphyxiate.Configure);
            Register(80085, "RLK_118", TombGuardians.Configure);
            Register(80822, "RLK_505", MarrowManipulator.Configure);
            Register(80664, "RLK_712", BloodTap.Configure);
            Register(82073, "RLK_745", MalignantHorror.Configure);

            // [RLK_056] Unholy Frenzy (2) — Choose an enemy minion. Your minions attack it. Resummon any that die.
            Register(78348, "RLK_056", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                card.Power = new Power { PowerTask = new CustomTask(UnholyFrenzy) };
            });
            // [RLK_110] Ymirjar Frostbreaker (1) — Battlecry: Gain +1 Attack for each Frost spell in your hand.
            Register(80014, "RLK_110", card => card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                int frost = c.HandZone.Count(HarbingerOfWinter.FrostSpell);
                var buff = Cards.FromId("RLK_110e");
                for (int i = 0; i < frost; i++)
                    Generic.AddEnchantmentBlock(g, buff, (IPlayable)s, s);
            }) });
            Register(91603, "RLK_110e", card => card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(1)) });
            // [RLK_512] Glacial Advance (3) — Deal $4 damage. Your next spell this turn costs (2) less.
            Register(81973, "RLK_512", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new DamageTask(4, EntityType.TARGET, true),
                    new AddEnchantmentTask("RLK_025o", EntityType.CONTROLLER)) };
            });
            Register(79453, "RLK_025o", card => {
                card.Tags[GameTag.CANT_BE_SILENCED] = 1;
                card.Power = new Power {
                    Aura = new Aura(AuraType.HAND, Effects.ReduceCost(2)) {
                        Condition = SelfCondition.IsSpell,
                        RemoveTrigger = (TriggerType.CAST_SPELL, null) } };
            });
            // [RLK_713] Lady Deathwhisper (4) — Deathrattle: Copy all Frost spells in your hand.
            Register(80708, "RLK_713", card => card.Power = new Power { DeathrattleTask = ComplexTask.Create(
                new IncludeTask(EntityType.HAND),
                new FilterStackTask(HarbingerOfWinter.IsFrostSpell),
                new CopyTask(EntityType.STACK, Zone.HAND)) });
            // [RLK_731] Darkfallen Neophyte (3) — Battlecry: Spend 2 Corpses to give all minions in your hand +2 Attack.
            Register(81849, "RLK_731", card => {
                card.PoweredUpWhen(CanSpend2);
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                    if (!CorpseRules.TrySpend(c, 2, s)) return;
                    var fallen = Cards.FromId("RLK_731e");
                    foreach (var minion in c.HandZone.OfType<Minion>())
                        Generic.AddEnchantmentBlock(g, fallen, (IPlayable)s, minion);
                }) };
            });
            Register(82087, "RLK_731e", card => card.Power = new Power { Enchant = new Enchant(Effects.Attack_N(2)) });
            // [RLK_740] Might of Menethil (4) — Battlecry: Spend up to 3 Corpses. Freeze that many enemy minions.
            Register(81961, "RLK_740", card => {
                card.PoweredUpWhen(CanSpend1);
                card.Power = new Power { PowerTask = new CustomTask(MightOfMenethil) };
            });
        }

        private static bool CanSpend1(IPlayable source) => CanSpend(source, 1);
        private static bool CanSpend2(IPlayable source) => CanSpend(source, 2);
        private static bool CanSpend(IPlayable source, int amount) =>
            source.Game.EnableCorpses && CorpseRules.Available(source.Controller) >= amount;

        // Unholy Frenzy: each friendly minion in summon order (OrderOfPlay) attacks the prey while it lives; only the
        // attackers that actually die come back as fresh copies of their recorded death, so a Freezing-Trap bounce
        // (attacker returned to hand) is not resummoned.
        private static void UnholyFrenzy(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Minion prey)) return;
            long deathsBefore = game.HistoryFacts.Sequence;
            var attackers = controller.BoardZone.Interactable
                .Where(m => !m.Untouchable && !m.IsDead)
                .OrderBy(m => m.OrderOfPlay).ToArray();
            foreach (var attacker in attackers)
            {
                if (prey.IsDead || prey.ToBeDestroyed || prey.Zone == null || prey.Zone.Type != Zone.PLAY) break;
                if (attacker.Zone != controller.BoardZone || attacker.IsDead || attacker.Untouchable) continue;
                new AttackTask(EntityType.SOURCE, EntityType.TARGET).Process(game, controller, attacker, prey);
            }
            game.DeathProcessingAndAuraUpdate();
            var attackerIds = new HashSet<int>(attackers.Select(m => m.Id));
            var died = game.HistoryFacts.Query.FriendlyDeaths(controller.Id,
                    new HistoryWindow(deathsBefore, long.MaxValue))
                .Where(death => attackerIds.Contains(death.EntityId));
            foreach (var death in died)
            {
                if (controller.BoardZone.IsFull) break;
                ComplexTask.SummonRecordedDeath(controller, source, death);
            }
        }

        // Might of Menethil: freezes only living, unfrozen enemy minions, so spent Corpses never waste a freeze.
        private static void MightOfMenethil(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var enemies = controller.Opponent.BoardZone.Interactable
                .Where(m => !m.Untouchable && !m.IsDead && !m.IsFrozen).ToArray();
            int spent = CorpseRules.SpendUpTo(controller, Math.Min(enemies.Length, 3));
            if (spent == 0) return;
            var ctx = new EffectContext(game, controller.Id, source.Id, stack: stack);
            var chosen = ctx.SampleDistinct(enemies, spent);
            // The freeze goes through the tag task so history records it and the trigger fires after the tag change.
            ComplexTask.Freeze(EntityType.STACK).Process(game, controller, source, null,
                new TaskStack { Playables = chosen.Cast<IPlayable>().ToList() });
        }
    }
}
