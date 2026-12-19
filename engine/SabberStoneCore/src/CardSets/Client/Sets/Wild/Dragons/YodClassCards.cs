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

namespace SabberStoneCore.CardSets.Client.Sets.Wild.Dragons
{
    /// <summary>
    /// Galakrond's Awakening (YOD, Set 1403) class cards (25 cards; YOD_009 Reno &amp; YOD_010 Shotbot are already admitted).
    /// </summary>
    internal static class YodClassCards
    {
        private static readonly string[] LackeyIds = { "DAL_613", "DAL_614", "DAL_615", "DAL_739", "DAL_741", "ULD_616", "DRG_052" };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            // --- DRUID (3) ---
            // Rising Winds — Twinspell. Choose One - Draw a card; or Summon a 3/2 Eagle.
            SabberStoneCore.Loader.ChooseOneOptions.Overrides["YOD_001"] = new[] { "YOD_001b", "YOD_001c" };
            SabberStoneCore.Loader.ChooseOneOptions.Overrides["YOD_001ts"] = new[] { "YOD_001b", "YOD_001c" };
            Register(56057, "YOD_001", card =>
            {
                card.Tags[GameTag.TWINSPELL_COPY] = 56141;
                ConfigureRisingWinds(card);
            });
            Register(56141, "YOD_001ts", ConfigureRisingWinds);
            Register(56060, "YOD_001b", card => card.Power = new Power { PowerTask = new DrawTask() });
            Register(56084, "YOD_001c", card => DragonsModules.ConfigureSummonSpell(card, new SummonTask("YOD_001t")));
            Register(56080, "YOD_001t");

            // Winged Guardian — Taunt, Reborn, Elusive (card data).
            Register(56063, "YOD_003");

            // Steel Beetle — Battlecry: If you're holding a spell that costs (5) or more, gain 5 Armor.
            Register(56262, "YOD_040", card =>
            {
                card.PoweredUpWhen(DragonsModules.HoldingFivePlusSpell);
                card.Power = new Power { PowerTask = new CustomTask(SteelBeetle) };
            });

            // --- HUNTER (3) ---
            // Chopshop Copter — After a friendly Mech dies, add a random Mech to your hand.
            Register(56064, "YOD_004", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.MINIONS_EXCEPT_SELF,
                    Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.MECHANICAL)),
                    SingleTask = new CustomTask(AddRandomMech)
                }
            });

            // Fresh Scent — Twinspell. Give a Beast +2/+2.
            Register(56066, "YOD_005e", card => DragonsModules.ConfigureEnchant(card, false, Effects.AttackHealth_N(2)));
            Register(56067, "YOD_005", card =>
            {
                card.Tags[GameTag.TWINSPELL_COPY] = 56142;
                ConfigureFreshScent(card);
            });
            Register(56142, "YOD_005ts", ConfigureFreshScent);

            // Rotnest Drake — Battlecry: If you're holding a Dragon, destroy a random enemy minion.
            Register(56239, "YOD_036", card =>
            {
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(RotnestDrake) };
            });

            // --- MAGE (2) ---
            // Animated Avalanche — Battlecry: If you played an Elemental last turn, summon a copy of this.
            Register(56071, "YOD_007", card =>
            {
                card.PoweredUpWhen(LegacyPoweredUpRules.PlayedElementalLastTurn);
                card.Power = new Power { PowerTask = new CustomTask(AnimatedAvalanche) };
            });

            // Arcane Amplifier — Your Hero Power deals 2 extra damage.
            Register(56072, "YOD_008", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HERO, new Effect(GameTag.HEROPOWER_DAMAGE, EffectOperator.ADD, 2))
            });

            // --- PALADIN (2) ---
            // Air Raid — Twinspell. Summon two 1/1 Silver Hand Recruits with Taunt.
            Register(56086, "YOD_012", card =>
            {
                card.Tags[GameTag.TWINSPELL_COPY] = 56144;
                DragonsModules.ConfigureSummonSpell(card, new CustomTask(AirRaid));
            });
            Register(56144, "YOD_012ts", card => DragonsModules.ConfigureSummonSpell(card, new CustomTask(AirRaid)));

            // Scalelord — Battlecry: Give your Murlocs Divine Shield.
            Register(56438, "YOD_043", card => card.Power = new Power { PowerTask = new CustomTask(Scalelord) });

            // --- PRIEST (3) ---
            // Cleric of Scales — Battlecry: If you're holding a Dragon, Discover a spell from your deck.
            Register(56088, "YOD_013", card =>
            {
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power
                {
                    PowerTask = new DecisionBattlecryTask("wild/YOD_013/v1",
                        new DiscoverThenContinueTask(ClericOfScalesOffers),
                        new CustomTask(ClericOfScalesDraw))
                };
            });

            // Aeon Reaver — Battlecry: Deal damage to a minion equal to its Attack.
            Register(56089, "YOD_014", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(AeonReaver) };
            });

            // Dark Prophecy — Discover a 2-Cost minion. Summon it and give it +3 Health.
            Register(56314, "YOD_015e", card => DragonsModules.ConfigureEnchant(card, Effects.Health_N(3)));
            Register(56090, "YOD_015", card => DragonsModules.ConfigureSummonSpell(card,
                new DecisionSpellTask("wild/YOD_015/v1",
                    new DiscoverThenContinueTask(DarkProphecyOffers),
                    new CustomTask(DarkProphecySummon))));

            // --- ROGUE (3) ---
            // Skyvateer — Stealth. Deathrattle: Draw a card.
            Register(56091, "YOD_016", card => card.Power = new Power { DeathrattleTask = new DrawTask() });

            // Shadow Sculptor — Combo: Draw a card for each card you've played this turn.
            Register(56093, "YOD_017", card => card.Power = new Power { ComboTask = new CustomTask(ShadowSculptor) });

            // Waxmancy — Discover a Battlecry minion. Reduce its Cost by (2).
            Register(56095, "YOD_018e", card => DragonsModules.ConfigureEnchant(card, Effects.ReduceCost(2)));
            Register(56094, "YOD_018", card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("wild/YOD_018/v1",
                    new DiscoverThenContinueTask(WaxmancyOffers),
                    new CustomTask(WaxmancyAddToHand))
            });

            // --- SHAMAN (3) ---
            // Explosive Evolution — Transform a minion into a random one that costs (3) more.
            Register(56098, "YOD_020", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(ExplosiveEvolution) };
            });

            // Eye of the Storm — Summon three 5/6 Elementals with Taunt. Overload: (3).
            Register(56291, "YOD_041t");
            Register(56292, "YOD_041", card =>
            {
                card.Overload = 3;
                card.Tags[GameTag.OVERLOAD] = 3;
                DragonsModules.ConfigureSummonSpell(card, new SummonTask("YOD_041t", 3));
            });

            // The Fist of Ra-den — After you cast a spell, summon a Legendary minion of that Cost. Lose 1 Durability.
            Register(56294, "YOD_042", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = SelfCondition.IsSpell,
                    SingleTask = new CustomTask(FistOfRaden)
                }
            });

            // --- WARLOCK (3) ---
            // Twisted Knowledge — Discover 2 Warlock cards.
            Register(56109, "YOD_025", card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("wild/YOD_025/v1",
                    new DiscoverThenContinueTask(WarlockCardOffers), new CustomTask(AddChosenToHand),
                    new DiscoverThenContinueTask(WarlockCardOffers), new CustomTask(AddChosenToHand))
            });

            // Fiendish Servant — shares CORE_YOD_026 implementation verbatim.
            Register(56112, "YOD_026", FiendishServant.Configure);

            // Chaos Gazer — Battlecry: Curse a playable card in your opponent's hand. They have 1 turn to play it!
            Register(56114, "YOD_027", card => card.Power = new Power { PowerTask = new CustomTask(ChaosGazer) });
            Register(56115, "YOD_027e", card => card.Power = new Power
            {
                Enchant = new Enchant(),
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    EitherTurn = true,
                    SingleTask = new CustomTask(WitheringAwayDiscard)
                }
            });

            // --- WARRIOR (3) ---
            // Risky Skipper — After you play a minion, deal 1 damage to all minions.
            Register(56100, "YOD_022", ConfigureRiskySkipper);
            Register(104620, "YOD_022_COPY", ConfigureRiskySkipper);

            // Boom Squad — Discover a Lackey, Mech, or Dragon.
            Register(56101, "YOD_023", card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("wild/YOD_023/v1",
                    new DiscoverThenContinueTask(BoomSquadOffers),
                    new CustomTask(AddChosenToHand))
            });

            // Bomb Wrangler — Whenever this minion takes damage, summon a 1/1 Boom Bot.
            Register(56107, "YOD_024", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new SummonTask("GVG_110t")
                }
            });
        }

        private static void ConfigureRisingWinds(Card card)
        {
            card.Power = new Power();
        }

        private static void ConfigureFreshScent(Card card)
        {
            card.SetPlayRequirements(new Dictionary<PlayReq, int>
            {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 },
                { PlayReq.REQ_MINION_TARGET, 0 },
                { PlayReq.REQ_TARGET_WITH_RACE, (int)Race.BEAST }
            });
            card.Power = new Power { PowerTask = new AddEnchantmentTask("YOD_005e", EntityType.TARGET) };
        }

        private static void ConfigureRiskySkipper(Card card)
        {
            card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new DamageTask(1, EntityType.ALLMINIONS)
                }
            };
        }

        private static void SteelBeetle(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (DragonsModules.HoldingFivePlusSpell((IPlayable)source))
                new ArmorTask(5).Process(game, c, source, target, stack);
        }

        private static void AddRandomMech(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (c.HandZone.IsFull) return;
            var pool = Cards.RandomPool(game, PoolDestination.Hand, source, c).All
                .Where(card => card.Type == CardType.MINION && card.IsRace(Race.MECHANICAL))
                .ToArray();
            if (pool.Length == 0) return;
            var pick = pool.Length == 1 ? pool[0] : pool[game.Random.Next(pool.Length)];
            if (pool.Length > 1) game.OnRandomHappened(true);
            DragonsModules.AddCardToHand(c, source, pick);
        }

        private static void RotnestDrake(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!LegacyPoweredUpRules.HoldingDragon((IPlayable)source)) return;
            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !m.ToBeDestroyed).ToArray();
            if (enemies.Length == 0) return;
            var pick = enemies.Length == 1 ? enemies[0] : enemies[game.Random.Next(enemies.Length)];
            if (enemies.Length > 1) game.OnRandomHappened(true);
            pick.ToBeDestroyed = true;
        }

        private static void AnimatedAvalanche(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(source is Minion self) || !LegacyPoweredUpRules.PlayedElementalLastTurn(self) || c.BoardZone.IsFull) return;
            DragonsModules.SummonExactCopy(game, c, source, self);
        }

        private static void AirRaid(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var recruitCard = Cards.FromId("CS2_101t");
            for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
            {
                var recruit = (Minion)Entity.FromCard(c, recruitCard);
                recruit.HasTaunt = true;
                Generic.SummonBlock(game, recruit, -1, source);
            }
        }

        private static void Scalelord(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable)
                if (!m.IsDead && m.IsRace(Race.MURLOC))
                    m.HasDivineShield = true;
        }

        private static Card[] ClericOfScalesOffers(Game game, Controller c, IEntity s, TaskStack stack)
        {
            if (!LegacyPoweredUpRules.HoldingDragon((IPlayable)s)) return Array.Empty<Card>();
            var spells = c.DeckZone.OfType<Spell>().GroupBy(sp => sp.Card.Identity).Select(g => g.First().Card).ToArray();
            if (spells.Length == 0) return Array.Empty<Card>();
            if (spells.Length > 3) game.OnRandomHappened(true);
            return spells.ChooseNElements(Math.Min(3, spells.Length), game.Random).ToArray();
        }

        private static void ClericOfScalesDraw(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var chosen = stack?.Playables?.FirstOrDefault();
            if (chosen == null) return;
            var deckMatch = c.DeckZone.OfType<Spell>().FirstOrDefault(sp => sp.Card.IsSameCardAs(chosen.Card));
            if (deckMatch != null) Generic.Draw(c, deckMatch);
        }

        private static void AeonReaver(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target is Minion victim && victim.AttackDamage > 0)
                Generic.DamageCharFunc((IPlayable)source, victim, victim.AttackDamage, false);
        }

        private static Card[] DarkProphecyOffers(Game game, Controller c, IEntity s, TaskStack stack)
        {
            var pool = Cards.RandomPool(game, PoolDestination.Summon, s, c)
                .ClassAndNeutral(c.HeroClass)
                .Where(card => card.Type == CardType.MINION && card.Cost == 2)
                .ToArray();
            if (pool.Length == 0) return Array.Empty<Card>();
            if (pool.Length > 3) game.OnRandomHappened(true);
            return pool.ChooseNElements(Math.Min(3, pool.Length), game.Random).ToArray();
        }

        private static void DarkProphecySummon(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var chosen = stack?.Playables?.FirstOrDefault();
            if (chosen == null || c.BoardZone.IsFull) return;
            var minion = (Minion)Entity.FromCard(c, chosen.Card);
            Generic.SummonBlock(game, minion, -1, source);
            if (minion.Zone == c.BoardZone)
                Generic.AddEnchantmentBlock(game, Cards.FromId("YOD_015e"), (IPlayable)source, minion);
        }

        private static void ShadowSculptor(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            int count = Math.Max(0, c.NumCardsPlayedThisTurn - 1);
            if (count > 0) new DrawTask(count).Process(game, c, source, target, stack);
        }

        private static Card[] WaxmancyOffers(Game game, Controller c, IEntity s, TaskStack stack)
        {
            var pool = Cards.RandomPool(game, PoolDestination.Hand, s, c)
                .ClassAndNeutral(c.HeroClass)
                .Where(card => card.Type == CardType.MINION && card[GameTag.BATTLECRY] != 0)
                .ToArray();
            if (pool.Length == 0) return Array.Empty<Card>();
            if (pool.Length > 3) game.OnRandomHappened(true);
            return pool.ChooseNElements(Math.Min(3, pool.Length), game.Random).ToArray();
        }

        private static void WaxmancyAddToHand(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var chosen = stack?.Playables?.FirstOrDefault();
            if (chosen == null) return;
            var added = DragonsModules.AddCardToHand(c, source, chosen.Card);
            if (added != null && added.Zone == c.HandZone)
                Generic.AddEnchantmentBlock(game, Cards.FromId("YOD_018e"), (IPlayable)source, added);
        }

        private static void ExplosiveEvolution(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Minion victim) || victim.IsDead) return;
            int targetCost = victim.Card.Cost + 3;
            var allMinions = Cards.RandomPool(game, PoolDestination.Transform, source, c).All
                .Where(card => card.Type == CardType.MINION)
                .ToArray();
            var exact = allMinions.Where(card => card.Cost == targetCost).ToArray();
            if (exact.Length == 0)
            {
                int maxCost = allMinions.Where(card => card.Cost <= targetCost).Select(card => card.Cost).DefaultIfEmpty(0).Max();
                exact = allMinions.Where(card => card.Cost == maxCost).ToArray();
            }
            if (exact.Length == 0) return;
            var pick = exact.Length == 1 ? exact[0] : exact[game.Random.Next(exact.Length)];
            if (exact.Length > 1) game.OnRandomHappened(true);
            Generic.ChangeEntityBlock(victim.Controller, victim, pick, true);
        }

        private static void FistOfRaden(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(source is Weapon weapon) || c.Hero.Weapon != weapon || weapon.Durability <= 0) return;
            var spell = target as Spell ?? game.CurrentEventData?.EventSource as Spell;
            if (spell == null) return;
            int spellCost = Math.Max(0, spell[GameTag.TAG_LAST_KNOWN_COST_IN_HAND]);
            var pool = Cards.RandomPool(game, PoolDestination.Summon, source, c).All
                .Where(card => card.Type == CardType.MINION && card.Rarity == Rarity.LEGENDARY && card.Cost == spellCost)
                .ToArray();
            if (pool.Length == 0) return;
            if (!c.BoardZone.IsFull)
            {
                var pick = pool.Length == 1 ? pool[0] : pool[game.Random.Next(pool.Length)];
                if (pool.Length > 1) game.OnRandomHappened(true);
                var summoned = (Minion)Entity.FromCard(c, pick);
                Generic.SummonBlock(game, summoned, -1, source);
            }
            weapon.Damage++;
        }

        private static Card[] WarlockCardOffers(Game game, Controller c, IEntity s, TaskStack stack)
        {
            var pool = Cards.RandomPool(game, PoolDestination.Hand, s, c).ClassOnly(CardClass.WARLOCK);
            if (pool.Count == 0) return Array.Empty<Card>();
            if (pool.Count > 3) game.OnRandomHappened(true);
            return pool.ChooseNElements(Math.Min(3, pool.Count), game.Random).ToArray();
        }

        private static Card[] BoomSquadOffers(Game game, Controller c, IEntity s, TaskStack stack)
        {
            var offers = new List<Card>(3);
            var lackey = Cards.FromId(LackeyIds[game.Random.Next(LackeyIds.Length)]);
            game.OnRandomHappened(true);
            offers.Add(lackey);

            var pool = Cards.RandomPool(game, PoolDestination.Hand, s, c).ClassAndNeutral(c.HeroClass);
            var mechs = pool.Where(card => card.Type == CardType.MINION && card.IsRace(Race.MECHANICAL)).ToArray();
            if (mechs.Length > 0)
            {
                offers.Add(mechs[game.Random.Next(mechs.Length)]);
                if (mechs.Length > 1) game.OnRandomHappened(true);
            }
            var dragons = pool.Where(card => card.Type == CardType.MINION && card.IsRace(Race.DRAGON)).ToArray();
            if (dragons.Length > 0)
            {
                offers.Add(dragons[game.Random.Next(dragons.Length)]);
                if (dragons.Length > 1) game.OnRandomHappened(true);
            }
            return offers.ToArray();
        }

        private static void AddChosenToHand(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var chosen = stack?.Playables?.FirstOrDefault();
            if (chosen != null) DragonsModules.AddCardToHand(c, source, chosen.Card);
        }

        private static void ChaosGazer(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            int nextMana = Math.Min(10, c.Opponent.BaseMana + 1);
            var candidates = c.Opponent.HandZone
                .Where(card => card.Cost <= nextMana
                    && (card.AppliedEnchantments == null || !card.AppliedEnchantments.Any(e => e.Card.Id == "YOD_027e")))
                .ToArray();
            if (candidates.Length == 0) return;
            var victim = candidates.Length == 1 ? candidates[0] : candidates[game.Random.Next(candidates.Length)];
            if (candidates.Length > 1) game.OnRandomHappened(true);
            if (game.History)
            {
                game.PowerHistory.Add(new PowerHistoryMetaData
                {
                    Type = MetaDataType.TARGET,
                    Data = source.Id,
                    Info = new List<int> { victim.Id }
                });
            }
            Generic.AddEnchantmentBlock(game, Cards.FromId("YOD_027e"), (IPlayable)source, victim);
        }

        private static void WitheringAwayDiscard(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is Enchantment ench && ench.Target is IPlayable card
                && card.Zone == card.Controller.HandZone
                && game.CurrentPlayer == card.Controller)
            {
                ench.Remove();
                Generic.DiscardBlock(card.Controller, card);
            }
        }
    }
}
