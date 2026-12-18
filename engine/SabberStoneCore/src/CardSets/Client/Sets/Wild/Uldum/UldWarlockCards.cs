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

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    internal static class UldWarlockCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Add(int dbf, string id, Power power = null, Action<Card> configure = null) => register(dbf, id, card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                if (power != null) card.Power = power;
                configure?.Invoke(card);
            });

            // ULD_160 Sinister Deal - Discover a Lackey. The offers are drawn at cast
            // time from the current Lackey pool, not a fixed list of token ids.
            Add(53882, "ULD_160", new Power
            {
                PowerTask = new DecisionSpellTask("client/ULD_160/v1", new DiscoverThenContinueTask((g, c, s, k) =>
                {
                    var pool = AddLackeyTask.Lackeys.ToList();
                    var offers = new List<Card>();
                    while (offers.Count < 3 && pool.Count > 0)
                    {
                        int i = g.Random.Next(pool.Count);
                        offers.Add(pool[i]);
                        pool.RemoveAt(i);
                    }
                    g.OnRandomHappened(true);
                    return offers.ToArray();
                }, DiscoverRealRules.PrepareDiscover),
                new CustomTask((g, c, s, t, k) =>
                {
                    var chosen = k.Playables.FirstOrDefault();
                    if (chosen != null && Generic.RemoveFromZone(c, chosen)) Generic.AddHandPhase(c, chosen);
                }))
            });

            // ULD_161 Neferset Thrasher - Whenever this attacks, deal 3 damage to your hero.
            Add(53883, "ULD_161", new Power
            {
                Trigger = new Trigger(TriggerType.ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new DamageTask(3, EntityType.HERO)
                }
            });

            // ULD_162 EVIL Recruiter - Battlecry: destroy a friendly Lackey to summon a 5/5 Demon.
            Add(53884, "ULD_162", new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(t is Minion target) || target.Card[GameTag.MARK_OF_EVIL] != 1 || target.IsDead ||
                        target.Zone?.Type != Zone.PLAY) return;
                    DeathContextRules.RecordDestroy(target, s);
                    target.Destroy();
                    g.DeathProcessingAndAuraUpdate();
                    new SummonTask("ULD_162t").Process(g, c, s, t, stack);
                })
            }, card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0,
                    [PlayReq.REQ_MINION_TARGET] = 0,
                    [PlayReq.REQ_FRIENDLY_TARGET] = 0
                });
                card.SourceTargetingPredicate = (source, target) => target.Card[GameTag.MARK_OF_EVIL] == 1;
            });
            Add(54076, "ULD_162t");

            // ULD_163 Expired Merchant - Battlecry: discard your highest Cost card.
            // Deathrattle: add 2 copies of it to your hand.
            Add(53885, "ULD_163", new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var hand = c.HandZone.GetAll();
                    if (hand.Length == 0) return;
                    int highest = hand.Max(card => card.Cost);
                    var ties = hand.Where(card => card.Cost == highest).ToArray();
                    var chosen = ties.Length == 1 ? ties[0] : ties[g.Random.Next(ties.Length)];
                    g.OnRandomHappened(true);
                    PayloadRules.Store(s, 1, chosen, PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.ShowAll);
                    Generic.DiscardBlock(c, chosen);
                    Enchantment.GetInstance(c, (IPlayable)s, s, Cards.FromId("ULD_163e"), chosen.Id);
                }),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var stored in PayloadRules.Entries(s, 1))
                        for (int i = 0; i < 2 && !c.HandZone.IsFull; i++)
                            Generic.Copy(c, s, stored, Zone.HAND, preserveCapturedState: true);
                })
            });
            Add(55235, "ULD_163e");

            // ULD_165 Riftcleaver - reuses the shared Riftcleaver setup.
            register(53887, "ULD_165", Riftcleaver.Configure);

            // ULD_167 Diseased Vulture - After your hero takes damage on your turn,
            // summon a random 3-Cost minion.
            Add(53889, "ULD_167", new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.HERO,
                    Condition = new SelfCondition(p => p.Controller == p.Game.CurrentPlayer && !p.Controller.BoardZone.IsFull),
                    SingleTask = ComplexTask.Create(new RandomMinionTask(GameTag.COST, 3), new SummonTask())
                }
            });

            // ULD_168 Dark Pharaoh Tekahn - Battlecry: for the rest of the game, your Lackeys are 4/4.
            // The aura lives on the controller, so the 4/4 persists after Tekahn leaves.
            Add(53890, "ULD_168", new Power { PowerTask = new AddEnchantmentTask("ULD_168e", EntityType.CONTROLLER) });
            Add(54075, "ULD_168e", new Power
            {
                Aura = new Aura(AuraType.HAND_AND_BOARD, "ULD_168e2")
                {
                    Condition = new SelfCondition(p => p.Card[GameTag.MARK_OF_EVIL] == 1)
                }
            });
            Add(56997, "ULD_168e2", new Power { Enchant = new Enchant(Effects.SetAttackHealth(4)) });
            Add(56998, "ULD_168e3", new Power { Enchant = new Enchant(Effects.SetAttackHealth(4)) });

            // ULD_324 Impbalming - Destroy a minion. Shuffle 3 Worthless Imps into your deck.
            Add(53938, "ULD_324", new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(t is Minion target) || target.IsDead) return;
                    DeathContextRules.RecordDestroy(target, s);
                    target.Destroy();
                    g.DeathProcessingAndAuraUpdate();
                    for (int i = 0; i < 3 && !c.DeckZone.IsFull; i++)
                        Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, Cards.FromId("ULD_324t")));
                })
            }, card => card.SetPlayRequirements(new Dictionary<PlayReq, int>
            {
                [PlayReq.REQ_TARGET_TO_PLAY] = 0,
                [PlayReq.REQ_MINION_TARGET] = 0
            }));
            Add(56265, "ULD_324t");

            // ULD_717 Plague of Flames - Destroy all your minions. For each one,
            // destroy a random enemy minion.
            Add(54429, "ULD_717", new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var friendly = c.BoardZone.Interactable.Where(m => !m.ToBeDestroyed).ToArray();
                    if (friendly.Length == 0) return;
                    foreach (Minion m in friendly)
                    {
                        DeathContextRules.RecordDestroy(m, s);
                        m.Destroy();
                    }
                    var enemies = new List<Minion>(c.Opponent.BoardZone.Interactable.Where(m => !m.ToBeDestroyed));
                    g.OnRandomHappened(true);
                    for (int i = 0; i < friendly.Length && enemies.Count > 0; i++)
                    {
                        int index = g.Random.Next(enemies.Count);
                        var victim = enemies[index];
                        enemies.RemoveAt(index);
                        DeathContextRules.RecordDestroy(victim, s);
                        victim.Destroy();
                    }
                    g.DeathProcessingAndAuraUpdate();
                })
            });
        }
    }
}
