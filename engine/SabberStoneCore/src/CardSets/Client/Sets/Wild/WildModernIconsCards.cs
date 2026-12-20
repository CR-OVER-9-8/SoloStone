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
    internal static class WildModernIconsCards
    {
        private const int ShadowSchool = 6;

        internal static readonly string[] CollectibleIds = new[]
        {
            "REV_018", "AV_205", "AV_206", "AV_203", "AV_202", "AV_316", "AV_200", "WW_0700", "YOD_009",
            "RLK_222", "WC_030", "TSC_908", "SW_448", "SCH_514", "BT_307", "DMF_002", "BT_002", "BT_003", "DED_002"
        };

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

            Register(79767, "REV_018");
            Register(118246, "REV_018e", card => card.Power = new Power { Enchant = new Enchant(Effects.SetMaxHealth(40)) });

            Register(66953, "AV_205", card => Hero(card, 66954, ComplexTask.Create(
                new CustomTask((g, c, s, t, stack) => c[GameTag.MAXRESOURCES] = 20),
                new ManaCrystalEmptyTask(1), new DrawTask())));
            // ChooseOneOptions maps Nurture to AV_205a and AV_205pb.
            SabberStoneCore.Loader.ChooseOneOptions.Overrides["AV_205p"] = new[] { "AV_205a", "AV_205pb" };
            Register(66954, "AV_205p");
            Register(72839, "AV_205a", card => SetPower(card, new ManaCrystalEmptyTask(1)));
            Register(72840, "AV_205pb", card => SetPower(card, new DrawTask()));

            Register(67040, "AV_206", card => Hero(card, 67041, ComplexTask.Create(
                new DamageTask(2, EntityType.ENEMIES), new WeaponTask("AV_146"))));
            Register(67041, "AV_206p", card => SetPower(card, new CustomTask(BlessingOfQueens)));
            Register(74945, "AV_206pe", card => card.Power = new Power { Enchant = new Enchant(Effects.AttackHealth_N(4)) });
            Register(70495, "AV_146", ImmovableObject);

            Register(66939, "AV_203", card => Hero(card, 66940, ComplexTask.Create(
                new CustomTask(ReturnAllMinions), new SummonTask("AV_203t", 2))));
            Register(66940, "AV_203p", card => SetPower(card, new AddEnchantmentTask("AV_203po", EntityType.CONTROLLER)));
            Register(76047, "AV_203pe", card => card.Power = new Power { Enchant = new Enchant(Effects.ReduceCost(2)) });
            Register(76049, "AV_203po", SleightOfHand);
            Register(66941, "AV_203t");

            Register(66876, "AV_202", card => Hero(card, 66877, new WeaponTask("AV_202t2")));
            Register(66877, "AV_202p", card => TargetedPower(card, new CustomTask(GrandSlam)));
            Register(72683, "AV_202t2", UnstoppableForce);

            Register(67760, "AV_316", card => Hero(card, 67837, ComplexTask.Create(
                new DamageTask(3, EntityType.ALLMINIONS), new AddCardTo("AV_316t4", EntityType.DECK, 3), new DrawTask(3))));
            Register(67837, "AV_316hp", card => SetPower(card, ComplexTask.Create(
                new AddCardTo("AV_316t4", EntityType.DECK), new DrawTask())));
            Register(67773, "AV_316t");
            Register(69987, "AV_316t4", FelRift);

            Register(66848, "AV_200", card =>
            {
                card.ConsumesHistory = true;
                Hero(card, 67047, new CustomTask(RecastSpellSchools));
            });
            Register(67047, "AV_200p2", card => TargetedPower(card, new CustomTask(ArcaneBurst)));

            Register(103471, "WW_0700", card =>
            {
                card.PoweredUpWhen(IsHighlanderReady);
                HeroSwapRules.DeclareInitialPower(card, g => Cards.FromId(Pick(g, RenoBullets)));
                Hero(card, 103472, new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.StartedWithoutDuplicates)
                        foreach (var minion in c.Opponent.BoardZone.Interactable)
                            Generic.RemoveMinionFromGame(minion);
                }));
            });
            // The pinned Battlecry omits the old one-slot board restriction.
            Register(103612, "WW_0700e1");
            Register(103472, "WW_0700p", card => RenoBullet(card));
            Register(103473, "WW_0700p1", card => RenoBullet(card, new CustomTask(RefreshTwoMana)));
            Register(103474, "WW_0700p2", card => RenoBullet(card, new ArmorTask(4)));
            Register(103475, "WW_0700p3", card => RenoBullet(card, new DamageTask(1, EntityType.OP_MINIONS)));
            Register(103476, "WW_0700p4", card => RenoBullet(card, new CustomTask(HolyBullet)));
            Register(103481, "WW_0700p4e1", card => card.Power = new Power { Enchant = new Enchant(Effects.AttackHealth_N(2)) });
            Register(103478, "WW_0700p5", card => RenoBullet(card, new DiscoverTask(CardType.SPELL)));
            Register(103479, "WW_0700p6", card => RenoBullet(card, new CustomTask(SummonThreeCostMinion)));
            Register(104455, "WW_0700p7", card => RenoBullet(card, new DrawTask()));

            Register(56076, "YOD_009", card => Hero(card, 56075, new CustomTask(PoofAllMinions)));
            Register(56075, "YOD_009h", card =>
            {
                PassiveHeroPowerRules.Mark(card);
                card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = new CustomTask(CastAmazingRenoSpell) } };
            });

            Register(86626, "RLK_222", AstalorBloodsworn);
            Register(90947, "RLK_222t1", AstalorProtector);
            Register(90948, "RLK_222t2", AstalorFlamebringer);
            Register(63398, "WC_030", card => SetPower(card, new CustomTask(DevourMinion)));
            Register(63401, "WC_030e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(0)) { UseScriptTag = true }
            });
            Register(71781, "TSC_908", card => SetPower(card, new CustomTask(SwapHandWithDeckBottom)));
            Register(64443, "SW_448", Benedictus);
            Register(59223, "SCH_514", card =>
            {
                card.ConsumesHistory = true;
                SetPower(card, ComplexTask.Create(new DamageTask(3, EntityType.HERO, true), new CustomTask(ReturnFriendlyDead)));
            });
            Register(56523, "BT_307", card =>
            {
                card.ConsumesHistory = true;
                SetPower(card, new CustomTask(Darkglare));
            });
            Register(60443, "DMF_002", card =>
            {
                card.ConsumesHistory = true;
                SetPower(card, new CustomTask(ResurrectMinionTypes));
            });
            Register(56385, "BT_002", card => SetPower(card, new CustomTask(DiscountDeckSpells)));
            Register(58547, "BT_002e", card => card.Power = new Power { Enchant = new Enchant(Effects.ReduceCost(1)) });
            Register(56386, "BT_003", NetherwindPortal);
            Register(65583, "DED_002", card =>
            {
                DiscoverRealRules.RegisterCopyListener(card, TrackMoonlitCard);
                SetPower(card, new DecisionSpellTask("wild/DED_002/v1",
                    new DiscoverThenContinueTask(DiscoverEntitySource.Deck, DiscoverEntityAction.CopyToHand)));
            });
            Register(66624, "DED_002e", PathOfTheMoon);
        }

        internal static void PrepareDecks(Game game)
        {
            foreach (var owner in new[] { game.Player1, game.Player2 })
            {
                if (owner.DeckZone.Any(entity => entity.Card.Id == "REV_018"))
                    owner.Hero.BaseHealth = 40;
            }
            GalakrondRules.PrepareDecks(game);
        }

        private static bool IsHighlanderReady(IPlayable source) => source.Controller.StartedWithoutDuplicates;

        private static void Hero(Card card, int powerDbfId, ISimpleTask task)
        {
            card.Tags[GameTag.HERO_POWER] = powerDbfId;
            SetPower(card, task);
        }

        private static void SetPower(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };

        private static void TargetedPower(Card card, ISimpleTask task)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_TARGET_TO_PLAY] = 0 });
            SetPower(card, task);
        }

        private static void BlessingOfQueens(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var minions = c.HandZone.OfType<Minion>().ToArray();
            if (minions.Length != 0)
                Generic.AddEnchantmentBlock(g, Cards.FromId("AV_206pe"), (IPlayable)s, Pick(g, minions));
        }

        private static void ImmovableObject(Card card)
        {
            card.Tags[GameTag.IMMUNE] = 1;
            card.Tags[CombatRules.HalveHeroDamage] = 1;
        }

        private static void ReturnAllMinions(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var minion in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).OrderBy(m => m.OrderOfPlay))
                Generic.ReturnToHandBlock(minion.Controller, minion);
        }

        private static void SleightOfHand(Card card)
        {
            card.Tags[GameTag.TAG_ONE_TURN_EFFECT] = 1;
            card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(2)),
                Trigger = new Trigger(TriggerType.PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = RemoveEnchantmentTask.Task
                }
            };
        }

        private static void GrandSlam(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (TryDamageAndKill((IPlayable)s, t, 2))
                c.Hero.GainArmor((IPlayable)s, 4);
        }

        private static void UnstoppableForce(Card card)
        {
            card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK)
            {
                TriggerSource = TriggerSource.HERO,
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (g.CurrentEventData?.EventTarget is Minion defender)
                        c.Opponent.Hero.TakeDamage((IPlayable)s, defender.AttackDamage);
                })
            } };
        }

        private static void FelRift(Card card)
        {
            card.Tags[GameTag.CASTSWHENDRAWN] = 1;
            card.Power = new Power
            {
                PowerTask = new SummonTask("AV_316t", SummonSide.SPELL),
                TopdeckTask = new CustomTask((g, c, s, t, stack) =>
                {
                    new PlayTask(PlayType.SPELL).Process(g, c, s, null, new TaskStack { Playables = new[] { (IPlayable)s } });
                    Generic.Draw(c);
                })
            };
        }

        private static void RecastSpellSchools(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var schools = g.HistoryFacts.Query.Casts()
                .Where(f => f.ControllerId == c.Id && f.CasterKind == HistoryCastKind.Player && f.DefinitionKnown && f.Outcome == HistoryCastOutcome.Completed && f.SpellSchool != 0)
                .GroupBy(f => f.SpellSchool).OrderBy(group => group.Key).ToArray();
            var recast = new PlayTask(PlayType.SPELL, randTarget: true);
            foreach (var school in schools)
            {
                if (g.State == State.COMPLETE) break;
                var definition = Pick(g, school.Select(f => f.Definition.ReadDefinition()).ToArray());
                var spell = Entity.FromCard(c, definition, new EntityData
                {
                    [GameTag.CREATOR] = s.Id,
                    [GameTag.DISPLAYED_CREATOR] = s.Id
                });
                recast.Process(g, c, s, null, new TaskStack { Playables = new[] { spell } });
                g.DeathProcessingAndAuraUpdate();
            }
        }

        private static void ArcaneBurst(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int damage = Math.Max(2, s[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            if (TryDamageAndKill((IPlayable)s, t, damage))
                s[GameTag.TAG_SCRIPT_DATA_NUM_1] = damage + 2;
        }

        private static bool TryDamageAndKill(IPlayable source, IPlayable target, int damage)
        {
            if (!(target is Minion minion) || minion.IsDead)
            {
                if (target is ICharacter character) Generic.DamageCharFunc(source, character, damage, false);
                return false;
            }
            int healthBefore = minion.Health;
            int dealt = Generic.DamageCharFunc(source, minion, damage, false);
            return dealt == healthBefore && minion.IsDead;
        }

        private static void RenoBullet(Card card, ISimpleTask bonus = null)
        {
            var shot = new DamageTask(2, EntityType.TARGET);
            TargetedPower(card, bonus == null ? shot : ComplexTask.Create(shot, bonus));
            card.Power.Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = new CustomTask(RotateRenoBullet) };
        }

        private static void CastAmazingRenoSpell(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.Hero?.HeroPower != s)
            {
                (s as HeroPower)?.ActivatedTrigger?.Remove();
                return;
            }
            new CastRandomSpellTask().Process(g, c, s, t, stack);
        }

        private static void RotateRenoBullet(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.Hero?.HeroPower != s)
            {
                (s as HeroPower)?.ActivatedTrigger?.Remove();
                return;
            }
            var next = Pick(g, RenoBullets.Where(id => !s.Card.IsSameCardAs(Cards.FromId(id))).ToArray());
            new ReplaceHeroPower(Cards.FromId(next)).Process(g, c, s, null, stack);
        }

        private static readonly string[] RenoBullets = new[]
        {
            "WW_0700p1", "WW_0700p2", "WW_0700p3", "WW_0700p4", "WW_0700p5", "WW_0700p6", "WW_0700p7"
        };

        private static void RefreshTwoMana(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) =>
            c.UsedMana = Math.Max(0, c.UsedMana - 2);

        private static void HolyBullet(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var minions = c.BoardZone.Interactable;
            if (minions.Length != 0)
                Generic.AddEnchantmentBlock(g, Cards.FromId("WW_0700p4e1"), (IPlayable)s, Pick(g, minions));
        }

        private static void PoofAllMinions(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var minion in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).OrderBy(m => m.OrderOfPlay))
                Generic.RemoveMinionFromGame(minion);
        }

        private static void AstalorBloodsworn(Card card)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0 });
            card.TargetingAvailabilityPredicate += ManathirstRules.Active;
            card.PoweredUpWhen(ManathirstRules.Active);
            SetPower(card, new AddCardTo("RLK_222t1", EntityType.HAND));
            ManathirstRules.Declare(card, new DamageTask(2, EntityType.TARGET));
        }

        private static void AstalorProtector(Card card)
        {
            card.PoweredUpWhen(ManathirstRules.Active);
            SetPower(card, new AddCardTo("RLK_222t2", EntityType.HAND));
            ManathirstRules.Declare(card, new ArmorTask(5));
        }

        private static void AstalorFlamebringer(Card card)
        {
            var hit = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1);
            card.PoweredUpWhen(ManathirstRules.Active);
            SetPower(card, new CustomTask((g, c, s, t, stack) =>
                SplitHits.Inline(g, c, s, ManathirstRules.Active((IPlayable)s) ? 14 : 7, hit, deathProcessing: false)));
        }

        private static void DevourMinion(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var minions = c.Opponent.HandZone.OfType<Minion>().ToArray();
            if (minions.Length == 0) return;
            var eaten = Pick(g, minions);
            int attack = eaten.AttackDamage;
            int health = eaten.Health;
            var opponent = c.Opponent;
            opponent.GraveyardZone.Add(opponent.HandZone.Remove(eaten));
            Generic.AddEnchantmentBlock(g, Cards.FromId("WC_030e"), (IPlayable)s, s, attack, health);
        }

        private static void SwapHandWithDeckBottom(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var hand = c.HandZone.ToArray();
            var bottom = c.DeckZone.Take(hand.Length).ToArray();
            using var mutation = c.HandZone.BeginCardStateMutation();
            foreach (var card in bottom) c.DeckZone.Remove(card);
            foreach (var card in hand) c.HandZone.Remove(card);
            for (int i = 0; i < hand.Length; i++)
            {
                if (g.History) g.PowerHistory.Add(PowerHistoryBuilder.HideEntity(hand[i].Id, Zone.DECK));
                Generic.InsertIntoDeck(c, hand[i], i);
            }
            foreach (var card in bottom)
            {
                using var entry = g.Facts.HandEntry(card, HistoryHandEntryKind.Other, Zone.DECK);
                Generic.AddHandPhase(c, card);
            }
        }

        private static void Benedictus(Card card)
        {
            StartOfGameRules.Declare(card, s =>
                new ReplaceHeroPower(Cards.FromId("EX1_625t")).Process(s.Game, s.Controller, s, null),
                eligible: c => c.DeckZone.All(p => p.Card.Type != CardType.SPELL || p.Card[GameTag.SPELL_SCHOOL] == ShadowSchool));
        }

        private static void ReturnFriendlyDead(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = g.HistoryFacts.Query.FriendlyDeaths(c.Id).Select(f => f.Definition.ReadDefinition()).ToList();
            for (int i = 0; i < 2 && pool.Count > 0 && !c.HandZone.IsFull; i++)
            {
                int index = PickIndex(g, pool.Count);
                new AddCardTo(pool[index], EntityType.HAND).Process(g, c, s, t, stack);
                pool.RemoveAt(index);
            }
        }

        private static void Darkglare(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var history = g.HistoryFacts.Query;
            if (history.HeroTookDamage(c.Id, history.ThisTurn))
                c.UsedMana = Math.Max(0, c.UsedMana - 3);
        }

        private static void ResurrectMinionTypes(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var dead = g.HistoryFacts.Query.FriendlyDeaths(c.Id).Select(f => f.Definition.ReadDefinition()).ToArray();
            var pools = Enum.GetValues(typeof(Race)).Cast<Race>()
                .Where(race => race != Race.ALL)
                .Select(race => Enumerable.Range(0, dead.Length).Where(i => dead[i].IsRace(race)).ToArray())
                .Where(pool => pool.Length != 0).OrderBy(pool => pool.Length).ToArray();
            int slots = c.BoardZone.FreeSpace;
            var matches = new Dictionary<int, int>();
            for (int raceIndex = 0; raceIndex < pools.Length && matches.Count < slots; raceIndex++)
                AssignResurrection(g, raceIndex, pools, matches, new HashSet<int>());

            foreach (var match in matches.OrderBy(pair => pair.Value))
            {
                if (c.BoardZone.IsFull) break;
                new SummonTask(card: dead[match.Key]).Process(g, c, s, t, stack);
            }
        }

        private static bool AssignResurrection(Game game, int raceIndex, int[][] pools,
            Dictionary<int, int> matches, HashSet<int> visited)
        {
            var candidates = pools[raceIndex].Where(index => !visited.Contains(index)).ToList();
            while (candidates.Count != 0)
            {
                int position = PickIndex(game, candidates.Count);
                int death = candidates[position];
                candidates.RemoveAt(position);
                // A dual-type minion can move to another slot to make room for a different death.
                if (!visited.Add(death)) continue;
                if (matches.TryGetValue(death, out int occupiedRace) &&
                    !AssignResurrection(game, occupiedRace, pools, matches, visited)) continue;
                matches[death] = raceIndex;
                return true;
            }
            return false;
        }

        private static void DiscountDeckSpells(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var discount = Cards.FromId("BT_002e");
            foreach (var spell in c.DeckZone.OfType<Spell>().ToArray())
                Generic.AddEnchantmentBlock(g, discount, (IPlayable)s, spell);
        }

        private static void NetherwindPortal(Card card)
        {
            card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_CAST)
            {
                TriggerSource = TriggerSource.ENEMY,
                OwnerCondition = new SelfCondition(p => !p.Controller.BoardZone.IsFull),
                SingleTask = ComplexTask.Secret(new CustomTask(SummonFourCostMinion))
            } };
        }

        private static void SummonThreeCostMinion(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) =>
            SummonRandomMinion(g, c, s, 3);

        private static void SummonFourCostMinion(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) =>
            SummonRandomMinion(g, c, s, 4);

        private static void SummonRandomMinion(Game g, Controller c, IEntity source, int cost)
        {
            if (c.BoardZone.IsFull) return;
            var pool = Cards.RandomPool(g, PoolDestination.Summon, source);
            if (!pool.TryMinionsOfCost(cost, out var bucket)) return;
            var candidates = pool.WithoutSource(bucket, source);
            if (candidates.Count != 0)
                new SummonTask(card: Pick(g, candidates)).Process(g, c, source, null);
        }

        private static void TrackMoonlitCard(Controller c, IEntity source, IPlayable original, IPlayable copy)
        {
            // A controller attachment survives the hand exit that commits the play.
            Generic.AddEnchantmentBlock(c.Game, Cards.FromId("DED_002e"), (IPlayable)source, c, num1: copy.Id, num2: original.Id);
        }

        private static void PathOfTheMoon(Card card)
        {
            card.Tags[GameTag.TAG_ONE_TURN_EFFECT] = 1;
            card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (t?.Id != s[GameTag.TAG_SCRIPT_DATA_NUM_1]) return;
                    int originalId = s[GameTag.TAG_SCRIPT_DATA_NUM_2];
                    ((Enchantment)s).Remove();
                    if (g.IdEntityDic.TryGetValue(originalId, out var original) && original.Zone == c.DeckZone)
                        Generic.Draw(c, original);
                })
            } };
        }

        private static T Pick<T>(Game game, IReadOnlyList<T> candidates) => candidates[PickIndex(game, candidates.Count)];

        private static int PickIndex(Game game, int count)
        {
            if (count == 1) return 0;
            game.OnRandomHappened(true);
            return game.Random.Next(count);
        }
    }
}
