using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    internal static class UldNeutralSpecialCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Add(int dbf, string id, Power power = null, params PlayReq[] requirements)
            {
                register(dbf, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    if (power != null) card.Power = power;
                    if (requirements.Length != 0)
                        card.SetPlayRequirements(requirements.ToDictionary(r => r, r => r == PlayReq.REQ_NUM_MINION_SLOTS ? 1 : 0));
                });
            }

            Add(53413, "ULD_209", new Power { PowerTask = new DecisionBattlecryTask("client/ULD_209/v1",
                new DiscoverThenContinueTask((g, c, s, stack) =>
                {
                    var spells = Cards.RandomPool(g, PoolDestination.Hand, s, c).All
                        .Where(x => x.Type == CardType.SPELL && (x.Class == CardClass.NEUTRAL ||
                            CardClassRules.IsClassCard(x, c.HeroClass))).ToArray();
                    var offers = spells.Length <= 3 ? spells : DiscoverTask.GetChoices(new[] { spells }, 3, g.Random);
                    return offers.Append(Cards.FromId("ULD_209t")).ToArray();
                }, DiscoverRealRules.PrepareDiscover), new CustomTask((g, c, s, t, stack) =>
                {
                    var pick = stack.Playables.FirstOrDefault();
                    if (pick == null) return;
                    if (pick.Card.Id == "ULD_209t")
                    {
                        var pool = RandomCardTask.GetCardList(s, CardType.SPELL, c.HeroClass);
                        if (pool.Count != 0)
                        {
                            g.OnRandomHappened(true);
                            Generic.DrawCard(c, pool[g.Random.Next(pool.Count)]);
                        }
                    }
                    else if (Generic.RemoveFromZone(c, pick)) Generic.AddHandPhase(c, pick);
                })) });
            Add(53412, "ULD_209t");
            Add(53582, "ULD_229", new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
            {
                if (c.DeckZone.IsEmpty || c.Opponent.DeckZone.IsEmpty) return;
                var ours = c.DeckZone.Draw();
                var theirs = c.Opponent.DeckZone.Draw();
                SwapRules.TransferController(ours, c.Opponent);
                SwapRules.TransferController(theirs, c);
                c.DeckZone.PutOnTop(theirs);
                c.Opponent.DeckZone.PutOnTop(ours);
            }) });
            Add(53336, "ULD_304", new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
            {
                var pool = Cards.RandomPool(g, PoolDestination.Summon, s);
                foreach (int cost in c.HandZone.OfType<Spell>().Select(spell => spell.Cost).ToArray())
                {
                    if (c.BoardZone.IsFull) break;
                    if (!pool.TryMinionsOfCost(cost, out var bucket)) continue;
                    var options = pool.WithoutSource(bucket, s);
                    if (options.Count == 0) continue;
                    g.OnRandomHappened(true);
                    new SummonTask(card: options[g.Random.Next(options.Count)]).Process(g, c, s, null);
                }
            }) });
            register(53343, "ULD_309", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                DiscoverRealRules.RegisterCompletionListener(card);
                var discount = new AddEnchantmentTask("ULD_309e", EntityType.TARGET);
                card.Power = new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is BoardObject location) CostRules.AddModifier(location, EffectOperator.SUB, 1);
                    else discount.Process(g, c, s, t, stack);
                }) };
            });
            Add(53344, "ULD_309e", new Power { Enchant = new Enchant(Effects.ReduceCost(1)) });
            Add(54291, "ULD_705", new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
            {
                var cultists = c.BoardZone.Interactable;
                if (cultists.Length != 7 || cultists.Any(m => !m.Card.IsSameCardAs(s.Card))) return;
                foreach (var m in cultists)
                {
                    DeathContextRules.RecordDestroy(m, s);
                    m.Destroy();
                }
                g.DeathProcessingAndAuraUpdate();
                new SummonTask("ULD_705t").Process(g, c, s, null);
            }) });
            Add(54292, "ULD_705t", new Power { Trigger = new Trigger(TriggerType.TURN_END) {
                TriggerSource = TriggerSource.FRIENDLY, SingleTask = new DamageTask(20, EntityType.ENEMIES)
            } });
            register(54783, "ULD_727", card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.ConsumesHistory = true;
                card.Power = new Power { PowerTask = new DecisionBattlecryTask("client/ULD_727/v1",
                    new DiscoverThenContinueTask((g, c, s, stack) =>
                    {
                        var dead = g.HistoryFacts.Query.FriendlyDeaths(c.Id).Select(x => x.Definition.ReadDefinition())
                            .GroupBy(card => card.Identity).Select(group => group.First()).ToArray();
                        return dead.Length <= 3 ? dead : DiscoverTask.GetChoices(new[] { dead }, 3, g.Random);
                    }, DiscoverRealRules.PrepareDiscover), new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = stack.Playables.FirstOrDefault();
                        if (chosen == null || c.DeckZone.IsFull || !Generic.RemoveFromZone(c, chosen)) return;
                        Generic.ShuffleIntoDeck(c, s, chosen);
                    })) };
            });
        }
    }
}
