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

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    internal static class UldNeutralMoreCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Add(int dbf, string id, Power power) => register(dbf, id, card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.Power = power;
            });

            Add(54154, "ULD_180", new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        g.OnRandomHappened(true);
                        if (g.Random.Next(2) == 0) ((Minion)s).IsExhausted = true;
                    })
                }
            });

            Add(54280, "ULD_198", new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new MoveToDeck(EntityType.SOURCE)
                }
            });

            Add(54013, "ULD_282", new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = Cards.RandomPool(g, PoolDestination.Hand, s, c);
                    var candidates = pool.WithoutSource(pool.MinionsOfCost(1), s);
                    if (candidates.Count == 0) return;
                    var chosen = candidates[g.Random.Next(candidates.Count)];
                    g.OnRandomHappened(true);
                    Generic.DrawCard(c, chosen);
                })
            });

            Add(54191, "ULD_289", new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = Cards.RandomPool(g, PoolDestination.Hand, s, c);
                    var murlocs = pool.All
                        .Where(card => card.Type == CardType.MINION && card.IsRace(Race.MURLOC)).ToArray();
                    var candidates = pool.WithoutSource(murlocs, s);
                    if (candidates.Count == 0) return;
                    foreach (var player in new[] { c, c.Opponent })
                    {
                        if (player.HandZone.IsFull) continue;
                        var chosen = candidates[g.Random.Next(candidates.Count)];
                        g.OnRandomHappened(true);
                        Generic.DrawCard(player, chosen);
                    }
                })
            });

            Add(54284, "ULD_702", new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && m.Zone == c.Opponent.BoardZone && !m.IsDead && !m.Untouchable) m[GameTag.REBORN] = 1;
                    })
                }
            });

            Add(54288, "ULD_703", new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = ComplexTask.Create(
                        new ConditionTask(EntityType.SOURCE, new SelfCondition(me =>
                            me.Controller.BoardZone.CountInteractable(other => other.Card.IsSameCardAs(me.Card)) >= 3)),
                        ComplexTask.True(ComplexTask.Create(RandomTask.Harmful(1, EntityType.ENEMIES),
                            new DamageTask(5, EntityType.STACK))))
                }
            });

            Add(54296, "ULD_706", new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var player in new[] { c, c.Opponent })
                    {
                        if (player.BoardZone.IsFull) continue;
                        var minions = player.HandZone.OfType<Minion>().ToArray();
                        if (minions.Length == 0) continue;
                        int lowest = minions.Min(m => m.Cost);
                        var candidates = minions.Where(m => m.Cost == lowest).ToArray();
                        if (candidates.Length > 1) g.OnRandomHappened(true);
                        var chosen = candidates.Length == 1 ? candidates[0] : candidates[g.Random.Next(candidates.Length)];
                        player.HandZone.Remove(chosen);
                        Generic.SummonBlock(g, chosen, -1, s);
                    }
                })
            });

            Add(54411, "ULD_712", new Power
            {
                PowerTask = new SummonTask("ULD_430t")
            });
        }
    }
}
