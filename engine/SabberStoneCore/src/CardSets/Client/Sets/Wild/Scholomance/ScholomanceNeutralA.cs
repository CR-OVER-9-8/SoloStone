using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Effects;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// Scholomance Academy Neutral and remaining Dual-Class Part A cards scripted as Wild effect modules.
    /// </summary>
    internal static class ScholomanceNeutralACards
    {
        private const string NewFate = "SCH_259t";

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

            Register(59590, "SCH_142", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = new CustomTask(VoraciousReader) }
            });

            Register(59595, "SCH_143"); // Divine Shield comes from the card definition.

            Register(59599, "SCH_145");

            Register(59601, "SCH_146", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD, "SCH_146e")
            });
            Register(62298, "SCH_146e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.CantBeTargetedBySpellsAndHeroPowers)
            });

            Register(59646, "SCH_160", card => card.Power = new Power { PowerTask = new CustomTask(Wandmaker) });

            Register(59658, "SCH_162", card =>
            {
                card.ConsumesHistory = true;
                card.Power = new Power { PowerTask = new CustomTask(Vectus) };
            });
            Register(59659, "SCH_162t");
            Register(61850, "SCH_162e", card => card.Power = new Power
            {
                DeathrattleTask = ActivateCapturedDeathrattleTask.Task
            });

            Register(58947, "SCH_199", card => card.Power = new Power { PowerTask = new CustomTask(DualClassCard) });
            // The Scholomance board version: the default this worktree implements.
            Register(60566, "SCH_199t", card => card.Power = new Power { PowerTask = new CustomTask(DualClassCard) });
            // The Scholomance dual-class variant (dbfId verified against facts/).
            Register(60594, "SCH_199t23", card => card.Power = new Power { PowerTask = new CustomTask(DualClassCard) });

            Register(58976, "SCH_235", card =>
            {
                card.SetPlayRequirements(new System.Collections.Generic.Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_MINIMUM_ENEMY_MINIONS] = 1
                });
                card.Power = new Power { PowerTask = new CustomTask(DevolvingMissiles) };
            });

            Register(59027, "SCH_245", card => card.Power = new Power
            {
                PowerTask = new DiscoverTask(CardType.SPELL)
            });

            Register(59151, "SCH_259", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = new CustomTask(SphereOfSapience) }
            });
            Register(62233, NewFate);
            Register(59213, "SCH_270", card => card.Power = new Power
            {
                // The discount enchantment attaches after the Discover resolves: attachments made
                // during the play itself would be cleaned up when the play commits.
                PowerTask = new DiscoverTask(CardType.MINION, CardClass.INVALID,
                    (GameTag.SPELLPOWER, RelaSign.GEQ, 1), ChoiceAction.HAND,
                    new AddEnchantmentTask("SCH_270e", EntityType.CONTROLLER))
            });
            Register(59700, "SCH_270e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1))
                {
                    Condition = new Conditions.SelfCondition(p => p is Minion && p.Card[GameTag.SPELLPOWER] > 0)
                },
                Trigger = new Trigger(TriggerType.PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new Conditions.SelfCondition(p => p is Minion && p.Card[GameTag.SPELLPOWER] > 0),
                    SingleTask = RemoveEnchantmentTask.Task
                }
            });

            Register(59216, "SCH_273", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                        new DamageTask(1 + c.CurrentSpellPower, EntityType.ENEMIES).Process(g, c, s, t, stack))
                }
            });

            Register(59259, "SCH_283", card => card.Power = new Power
            {
                PowerTask = ComplexTask.Conditional(
                    new Conditions.SelfCondition(p => p.Controller.HeroPowerActivationsThisTurn > 0),
                    new DrawTask())
            });

            Register(59029, "SCH_311", card => card.Power = new Power { PowerTask = new CustomTask(Broomstick) });

            Register(59035, "SCH_312", card => card.Power = new Power
            {
                PowerTask = new AddEnchantmentTask("SCH_312e", EntityType.CONTROLLER)
            });
            Register(60564, "SCH_312e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HEROPOWER, Effects.SetCost(0)),
                Trigger = new Trigger(TriggerType.INSPIRE)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = RemoveEnchantmentTask.Task
                }
            });

            Register(59556, "SCH_350", card => card.Power = new Power
            {
                ComboTask = new DiscoverTask(CardType.SPELL, CardClass.MAGE)
            });

            Register(59609, "SCH_351", card =>
            {
                card.ConsumesHistory = true;
                card.Power = new Power
                {
                    // The secret pick is a registered suspendable recipe step: snapshot-safe and
                    // interactive for humans (no runtime AfterChooseTask closure).
                    PowerTask = new DecisionBattlecryTask("wild/SCH_351/v1",
                        new CustomTask(Jandice),
                        new SelectEntityThenContinueTask(new SelectorSpec(
                            SelectorSource.CapturedBoard, SelectorSide.Friendly,
                            groupKey: "wild/SCH_351/pick", applyTargetingRules: false)),
                        new CustomTask(JandicePick))
                };
            });
            Register(62722, "SCH_351a", card => card.Power = new Power()); // "This is an Illusion." choice marker
            Register(62723, "SCH_351b", card => card.Power = new Power()); // "This is not an Illusion." choice marker
            // The take-damage trigger is the same public enchantment on every summoned body (and
            // its Khadgar copies): which one actually is the Illusion lives only in private
            // PayloadRules state, so PowerHistory never reveals the pick to the opponent.
            Register(59847, "SCH_351e", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        // Zero damage (or an absorbed hit) never destroys the Illusion.
                        if (g.CurrentEventData?.EventNumber > 0 && ((Enchantment)s).Target is Minion minion
                            && PayloadRules.Entries(minion, IllusionKey).Any())
                            minion.ToBeDestroyed = true;
                    })
                }
            });
        }

        // Voracious Reader: draws until the hand holds 3 cards (an empty deck just stops).
        private static void VoraciousReader(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int missing = 3 - c.HandZone.Count;
            if (missing > 0)
                new DrawTask(missing).Process(g, c, s, t, stack);
        }

        // Wandmaker: a random 1-Cost spell from the player's class (and Neutral) goes to the hand.
        private static void Wandmaker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.HandZone.IsFull) return;
            var pool = Cards.RandomPool(g, PoolDestination.Hand, s, c).ClassAndNeutral(c.HeroClass)
                .Where(x => x.Type == CardType.SPELL && x.Cost == 1).ToArray();
            if (pool.Length == 0) return;
            var pick = pool[g.Random.Next(pool.Length)];
            Generic.AddHandPhase(c, Entity.FromCard(c, pick,
                new EntityData { [GameTag.CREATOR] = ((IPlayable)s).Id, [GameTag.DISPLAYED_CREATOR] = ((IPlayable)s).Id }));
        }

        // Vectus: two 1/1 Whelps, each capturing the printed Deathrattle of one of the
        // controller's minions that died this game — sampled without replacement, so separate
        // deaths of the same card can feed both Whelps and later deaths can be picked. Any
        // Khadgar copy of a Whelp inherits the Deathrattle its original captured.
        private static void Vectus(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var deaths = g.HistoryFacts.Query.Deaths()
                .Where(f => f.ControllerId == c.Id && f.DefinitionKnown
                    && f.Definition.ReadDefinition().Power?.DeathrattleTask != null)
                .Select(f => f.Definition.ReadDefinition())
                .ToList();
            for (int i = 0; i < 2; i++)
            {
                if (c.BoardZone.IsFull) return;
                var whelp = (Minion)Entity.FromCard(c, Cards.FromId("SCH_162t"));
                var boardBefore = c.BoardZone.Interactable.Select(m => m.Id).ToHashSet();
                Generic.SummonBlock(g, whelp, -1, s);
                Card captured = null;
                if (deaths.Count > 0)
                {
                    int index = g.Random.Next(deaths.Count);
                    captured = deaths[index];
                    deaths.RemoveAt(index);
                    var effect = Enchantment.GetInstance(c, (IPlayable)s, whelp, Cards.FromId("SCH_162e"));
                    effect.CapturedCard = captured;
                    whelp.HasDeathrattle = true;
                    // Khadgar copies made during the SummonBlock carry the same captured Deathrattle.
                    foreach (var copy in c.BoardZone.Interactable.Where(m => !boardBefore.Contains(m.Id)
                            && m != whelp && m.Card.IsSameCardAs(whelp.Card)).ToArray())
                    {
                        var copyEffect = Enchantment.GetInstance(c, (IPlayable)s, copy, Cards.FromId("SCH_162e"));
                        copyEffect.CapturedCard = captured;
                        copy.HasDeathrattle = true;
                    }
                }
            }
        }

        private static int CountBits(int mask)
        {
            int count = 0;
            for (uint m = (uint)mask; m != 0; m &= m - 1) count++;
            return count;
        }

        // Transfer Student's Scholomance board version: a random Dual-Class card goes to the hand.
        // The printed class mask must have exactly 2 bits: Gadgetzan tri-class cards are out and
        // modern dual-class cards (which need the mask, not MultiClassGroup) are in.
        private static void DualClassCard(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.HandZone.IsFull) return;
            var pool = Cards.RandomPool(g, PoolDestination.Hand, s, c).All
                .Where(x => CountBits(OfflineCardPools.PrintedClassMask(x)) == 2)
                .ToArray();
            if (pool.Length == 0) return;
            var pick = pool[g.Random.Next(pool.Length)];
            Generic.AddHandPhase(c, Entity.FromCard(c, pick,
                new EntityData { [GameTag.CREATOR] = ((IPlayable)s).Id, [GameTag.DISPLAYED_CREATOR] = ((IPlayable)s).Id }));
        }

        // Devolving Missiles: three missiles, each on a random live enemy interactable minion,
        // transforming it into a random minion that costs (1) less (never below 0). Spell Damage
        // adds no missiles and the same minion can be hit twice.
        private static void DevolvingMissiles(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.RandomPool(g, PoolDestination.Transform, s, c);
            for (int i = 0; i < 3; i++)
            {
                var enemies = c.Opponent.BoardZone.Interactable
                    .Where(m => !m.IsDead && !m.ToBeDestroyed).ToArray();
                if (enemies.Length == 0) return;
                var victim = enemies[g.Random.Next(enemies.Length)];
                int cost = victim.Card.Cost;
                int desired = Math.Max(0, cost - 1);
                var minions = AtCost(desired);
                while (minions.Count == 0 && desired > 0) minions = AtCost(--desired);
                if (minions.Count > 0)
                    Generic.ChangeEntityBlock(c, victim, minions[g.Random.Next(minions.Count)], true);

                System.Collections.Generic.IReadOnlyList<Card> AtCost(int at) =>
                    pool.TryMinionsOfCost(at, out var bucket) ? pool.WithoutSource(bucket, s)
                        : (System.Collections.Generic.IReadOnlyList<Card>)System.Array.Empty<Card>();
            }
            g.OnRandomHappened(true);
        }

        // Sphere of Sapience: at the start of the turn — before the natural draw — the player looks
        // at the top card of their deck and may put it on the bottom for 1 Durability (A New Fate).
        // The turn start suspends on the choice (MainStartTriggers returns early), the pick is a
        // registered snapshot-safe recipe step, and both private offer entities end in the graveyard.
        private const int JandiceGroupKey = 1, IllusionKey = 2, SphereTurnKey = 3;

        private static readonly SuspendableTask SphereRecipe = StateTaskList.Suspendable("wild/SCH_259/v1",
            new DiscoverThenContinueTask(SphereOffers),
            new CustomTask(SphereResolve));

        private static Card[] SphereOffers(Game g, Controller c, IEntity s, TaskStack stack)
        {
            var top = ((Controller)c).DeckZone.TopCard;
            return top == null ? Array.Empty<Card>() : new[] { top.Card, Cards.FromId(NewFate) };
        }

        private static void SphereOfSapience(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.DeckZone.IsEmpty || c.Choice != null || g.Resolution.HasSuspendedEffect) return;
            var weapon = (IPlayable)s;
            if (c.Hero.Weapon != weapon) return;
            // One look per turn: the marker is private payload state on the weapon.
            if (PayloadRules.Entries(weapon, SphereTurnKey).Any(e => e[PayloadRules.Value] == g.Turn)) return;
            PayloadRules.StoreValue(weapon, SphereTurnKey, g.Turn, (PayloadPolicy)0);
            SphereRecipe.Process(g, c, weapon, null, null);
        }

        private static void SphereResolve(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            // Both offers are private bookkeeping and go to the graveyard once resolved.
            foreach (var option in c.SetasideZone.GetAll().Where(o => o[GameTag.CREATOR] == (s?.Id ?? 0)
                && o[Generic.PrivateDecisionOfferTag] == c.PlayerId).ToArray())
                c.GraveyardZone.Add(c.SetasideZone.Remove(option));
            var picked = stack.Playables?.LastOrDefault();
            if (picked == null || !picked.Card.IsSameCardAs(Cards.FromId(NewFate))) return;
            if (!(s is Weapon equipped) || c.Hero.Weapon != equipped) return;
            equipped.Damage += 1;
            // The natural draw has not happened yet (the turn start suspended): the looked-at card
            // goes to the bottom now and the draw takes the card behind it — it is never burned
            // or drawn into the hand first, so on-draw effects never trigger on it.
            var top = c.DeckZone.TopCard;
            if (top == null) return;
            c.DeckZone.Remove(top);
            c.DeckZone.Add(top, 0);
        }

        // Animated Broomstick: every other friendly interactable minion gains Rush. GrantRush
        // readies minions that entered play this turn; older ready minions keep their normal
        // attack (hero included) instead of being narrowed to Rush targeting.
        private static void Broomstick(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var minion in c.BoardZone.Interactable.Where(m => m != s).ToArray())
                SabberStoneCore.CardSets.Client.Sets.ScorchingRavager.GrantRush(minion);
        }

        // Jandice Barov: two random 5-Cost minions (each Khadgar copy included) are summoned and
        // the player secretly picks one group that dies when it takes real damage (an Illusion).
        // The pick is a registered suspendable recipe step, so it survives CloneExact and snapshots.
        private static void Jandice(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var source = (IPlayable)s;
            var pool = Cards.RandomPool(g, PoolDestination.Summon, source, c);
            var candidates = new System.Collections.Generic.List<int>();
            for (int i = 0; i < 2; i++)
            {
                if (c.BoardZone.IsFull) break;
                var fiveCosts = pool.MinionsOfCost(5);
                var choices = pool.WithoutSource(fiveCosts, source);
                if (choices.Count == 0) break;
                var minion = (Minion)Entity.FromCard(c, choices[g.Random.Next(choices.Count)]);
                var before = c.BoardZone.Interactable.Select(m => m.Id).ToHashSet();
                Generic.SummonBlock(g, minion, -1, source);
                // Every summoned body wears the same public take-damage enchantment; Khadgar
                // copies made during the summon join the same group via a private link value.
                var group = new System.Collections.Generic.List<Minion> { minion };
                foreach (var copy in c.BoardZone.Interactable.Where(m => !before.Contains(m.Id) && m != minion
                        && m.Card.IsSameCardAs(minion.Card)).ToArray())
                {
                    PayloadRules.StoreValue(copy, JandiceGroupKey, minion.Id);
                    group.Add(copy);
                }
                foreach (var body in group)
                {
                    Generic.AddEnchantmentBlock(g, Cards.FromId("SCH_351e"), source, body);
                    candidates.Add(body.Id);
                }
            }
            g.OnRandomHappened(true);
            if (candidates.Count == 0) return;
            if (c.Choice != null || g.Resolution.HasSuspendedEffect)
            {
                // An unresolved choice is already pending: the pick falls to chance.
                ApplyIllusions(g, c, source,
                    (Minion)g.IdEntityDic[candidates[g.Random.Next(candidates.Count)]], candidates);
                return;
            }
            g.Resolution.CurrentEffect.CapturedCandidateIds = candidates.ToArray();
        }

        // The recipe's final step: the picked entity id lives in the saved effect frame.
        private static void JandicePick(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int pickedId = g.Resolution.CurrentEffect?.LastSelectionEntityId ?? 0;
            var picked = (pickedId > 0 && g.IdEntityDic.TryGetValue(pickedId, out var ent) ? ent as Minion : null)
                ?? stack.Playables?.LastOrDefault() as Minion;
            var candidates = g.Resolution.CurrentEffect?.CapturedCandidateIds?.ToList()
                ?? new System.Collections.Generic.List<int>();
            ApplyIllusions(g, c, (IPlayable)s, picked, candidates);
        }

        private static void ApplyIllusions(Game g, Controller c, IPlayable s, Minion picked,
            System.Collections.Generic.List<int> candidates)
        {
            if (picked == null || picked.Zone != c.BoardZone) return;
            int root = IllusionGroupRoot(picked);
            foreach (int id in candidates)
            {
                if (!g.IdEntityDic.TryGetValue(id, out var found) || !(found is Minion minion)
                    || minion.Zone != c.BoardZone || IllusionGroupRoot(minion) != root) continue;
                // Private Illusion state: copied to further Khadgar copies, cleared on Silence,
                // and never shown to the opponent (SharedWith gates it to the owner's viewer).
                PayloadRules.StoreValue(minion, IllusionKey, 1,
                    PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.ShowOwner);
            }
        }

        private static int IllusionGroupRoot(Minion minion)
        {
            var link = PayloadRules.Entries(minion, JandiceGroupKey).FirstOrDefault();
            return link == null ? minion.Id : link[PayloadRules.Value];
        }
    }
}
