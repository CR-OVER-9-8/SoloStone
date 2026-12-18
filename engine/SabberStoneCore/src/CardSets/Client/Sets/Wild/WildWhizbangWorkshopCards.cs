using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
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
    internal static class WildWhizbangWorkshopCards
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

            Register(104853, "MIS_027", DominoEffect);
            Register(109662, "TOY_714", FlyOffTheShelves);
            Register(103186, "TOY_359", JungleGym);
            Register(104507, "TOY_640", WorkshopMishap);
            Register(103352, "TOY_377", FrostLichCrossStitch);
            Register(104938, "TOY_529", WheelOfDeath);
            Register(109229, "TOY_529e1", WheelOfDeathCounter);
        }

        private static void DominoEffect(Card card)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
            card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(t is Minion first) || first.Controller == null)
                        return;

                    var board = first.Controller.BoardZone.Interactable.ToList();
                    int idx = board.IndexOf(first);
                    if (idx < 0)
                        return;

                    bool hasLeft = idx > 0;
                    bool hasRight = idx < board.Count - 1;
                    int dir = 0;
                    if (hasLeft && hasRight)
                    {
                        g.OnRandomHappened(true);
                        dir = g.Random.Next(2) == 0 ? -1 : 1;
                    }
                    else if (hasRight)
                    {
                        dir = 1;
                    }
                    else if (hasLeft)
                    {
                        dir = -1;
                    }

                    int step = 0;
                    int curIdx = idx;
                    while (curIdx >= 0 && curIdx < board.Count)
                    {
                        Minion cur = board[curIdx];
                        if (cur.Zone != first.Controller.BoardZone || cur.ToBeDestroyed || cur.Untouchable)
                            break;

                        int dmg = s is IPlayable sp ? SpellDamageRules.Amount(sp, 2 + step) : 2 + step;
                        IPlayable cp = cur;
                        new DamageTask(dmg, EntityType.TARGET, spellDmg: false).Process(g, c, s, cp, stack);
                        g.DeathProcessingAndAuraUpdate();

                        if (dir == 0)
                            break;

                        curIdx += dir;
                        step++;
                    }
                })
            };
        }

        private static void FlyOffTheShelves(Card card)
        {
            card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int dragons = c.HandZone.Count(h => h.Id != s.Id && h.Card.IsRace(Race.DRAGON));
                    int repeats = 1 + dragons;
                    int dmg = s is IPlayable sp ? SpellDamageRules.Amount(sp, 1) : 1;
                    for (int i = 0; i < repeats; i++)
                    {
                        new DamageTask(dmg, EntityType.OP_MINIONS, spellDmg: false).Process(g, c, s, t, stack);
                        g.DeathProcessingAndAuraUpdate();
                    }
                })
            };
        }

        private static void JungleGym(Card card)
        {
            card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.None,
                    Task = new CustomTask((g, c, s, t, stack) =>
                    {
                        int beasts = c.BoardZone.Interactable.Count(m => m.IsRace(Race.BEAST));
                        int hits = 1 + beasts;
                        for (int i = 0; i < hits; i++)
                        {
                            var targets = new List<ICharacter>();
                            foreach (var m in c.Opponent.BoardZone.Interactable)
                            {
                                if (!m.ToBeDestroyed && m.Health > 0)
                                    targets.Add(m);
                            }
                            if (c.Opponent.Hero != null && !c.Opponent.Hero.ToBeDestroyed && c.Opponent.Hero.Health > 0)
                                targets.Add(c.Opponent.Hero);

                            if (targets.Count == 0)
                                break;

                            if (targets.Count > 1)
                                g.OnRandomHappened(true);

                            IPlayable chosen = targets[g.Random.Next(targets.Count)];
                            new DamageTask(1, EntityType.TARGET, spellDmg: false).Process(g, c, s, chosen, stack);
                            g.DeathProcessingAndAuraUpdate();
                        }
                    })
                }
            };
        }

        private static void WorkshopMishap(Card card)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
            card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(t is Minion main) || main.Controller == null)
                        return;

                    var sp = s as IPlayable;
                    int totalDmg = sp != null ? SpellDamageRules.Amount(sp, 5) : 5;
                    int beforeHp = Math.Max(0, main.Health);
                    bool shield = main.HasDivineShield;
                    var neighbors = main.GetAdjacentMinions(false)
                        .Where(nb => nb != null && !nb.Untouchable && !nb.ToBeDestroyed)
                        .ToArray();

                    bool outcast = sp != null && OutcastRules.PlayedFromEdge(sp);
                    if (outcast && !sp.HasLifeSteal)
                        sp.HasLifeSteal = true;

                    bool collectLifesteal = sp != null && HealingRules.BeginDamage(sp);
                    try
                    {
                        IPlayable mp = main;
                        new DamageTask(totalDmg, EntityType.TARGET, spellDmg: false).Process(g, c, s, mp, stack);
                        int excess = (!shield && totalDmg > beforeHp) ? (totalDmg - beforeHp) : 0;
                        if (excess > 0)
                        {
                            foreach (var nb in neighbors)
                            {
                                IPlayable np = nb;
                                new DamageTask(excess, EntityType.TARGET, spellDmg: false).Process(g, c, s, np, stack);
                            }
                        }
                    }
                    finally
                    {
                        if (collectLifesteal)
                            HealingRules.EndDamage(sp);
                    }
                })
            };
        }

        private static void FrostLichCrossStitch(Card card)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
            card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(t is ICharacter target))
                        return;

                    int dmg = s is IPlayable sp ? SpellDamageRules.Amount(sp, 3) : 3;
                    IPlayable tp = target;
                    new DamageTask(dmg, EntityType.TARGET, spellDmg: false).Process(g, c, s, tp, stack);
                    g.DeathProcessingAndAuraUpdate();

                    if (target.ToBeDestroyed || target.Health <= 0 || target.Zone == target.Controller.GraveyardZone)
                        new SummonTask("CS2_033").Process(g, c, s, null, stack);
                })
            };
        }

        private static void WheelOfDeath(Card card)
        {
            card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var deckCards = c.DeckZone.GetAll();
                    for (int i = 0; i < deckCards.Length; i++)
                    {
                        var dc = deckCards[i];
                        c.DeckZone.Remove(dc);
                        c.SetasideZone.Add(dc);
                        if (g.History)
                            g.PowerHistory.Add(PowerHistoryBuilder.HideEntity(dc));
                        dc[GameTag.ZONE] = (int)Zone.REMOVEDFROMGAME;
                    }

                    var srcPlayable = s as IPlayable ?? c.Hero;
                    QuestRules.AddPlayerEffect(c, srcPlayable, "TOY_529e1");
                    var counter = c.AppliedEnchantments?.FirstOrDefault(e => e.Card?.Id == "TOY_529e1");
                    if (counter != null)
                        counter[GameTag.TAG_SCRIPT_DATA_NUM_1] = 5;
                })
            };
        }

        private static void WheelOfDeathCounter(Card card)
        {
            card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerActivation = TriggerActivation.PLAY,
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentPlayer != c || !(s is Enchantment ench))
                            return;

                        var oppHero = c.Opponent?.Hero;
                        if (oppHero == null)
                            return;

                        int remaining = ench[GameTag.TAG_SCRIPT_DATA_NUM_1];
                        if (remaining <= 0)
                            remaining = 5;
                        remaining--;
                        ench[GameTag.TAG_SCRIPT_DATA_NUM_1] = remaining;

                        if (remaining <= 0)
                        {
                            DeathContextRules.RecordDestroy(oppHero, ench);
                            oppHero.Destroy();
                            ench.Remove();
                            g.DeathProcessingAndAuraUpdate();
                        }
                    })
                }
            };
        }
    }
}
