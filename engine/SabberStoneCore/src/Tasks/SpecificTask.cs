#region copyright
// SabberStone, Hearthstone Simulator in C# .NET Core
// Copyright (C) 2017-2019 SabberStone Team, darkfriend77 & rnilva
//
// SabberStone is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License as
// published by the Free Software Foundation, either version 3 of the
// License.
// SabberStone is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.
#endregion
using SabberStoneCore.Identity;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Conditions;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Model.Zones;

namespace SabberStoneCore.Tasks
{
	internal static class SpecificTask
	{
		internal static readonly Dictionary<string, string> ExtraUpgradedHeroPowers = new Dictionary<string, string>(StringComparer.Ordinal);

		public static ISimpleTask LivingMana
			=> ComplexTask.Create(
				new IncludeTask(EntityType.SOURCE),
				new FuncPlayablesTask(p =>
				{
					var result = new List<IPlayable>();
					Controller controller = p[0].Controller;
					int manaCrystal = (new[] { controller.BoardZone.FreeSpace, controller.BaseMana }).Min();
					for (int i = 0; i < manaCrystal; i++)
					{
						result.Add(Entity.FromCard(controller, Cards.FromId("UNG_111t1")));
					}
					return result;
				}),
				new CountTask(EntityType.STACK),
				new SummonCopyTask(EntityType.STACK),
				new MathMultiplyTask(-1),
				new ManaCrystalEmptyTask(0, false, true)
			);

		public static ISimpleTask PatchesThePirate
			=> ComplexTask.Create(
				new ConditionTask(EntityType.HERO, SelfCondition.IsNotBoardFull),
				new FlagTask(true, new RemoveFromDeck(EntityType.SOURCE)),
				new FlagTask(true, new SummonTask())
			);

		public static ISimpleTask TotemicCall
			=> ComplexTask.Create(
				new FuncNumberTask(p =>
				{
					ReadOnlySpan<Minion> minions = p.Controller.BoardZone.GetSpan();
					Span<int> notContained = stackalloc int[4];
					int k = 0;
					var entourage = p.Game.FormatType == FormatType.FT_CLASSIC ? p.Card.Entourage : LegacyGenerationV1.Entourage(p.Card);
					for (int i = 0; i < entourage.Length; i++)
					{
						string id = entourage[i];
						bool flag = false;
						for (int j = 0; j < minions.Length; j++)
						{
							Minion m = minions[j];
							if (id == m.Card.Id || p.Game.FormatType == FormatType.FT_CLASSIC && m.Card.Id == "VAN_" + id)
							{
								flag = true;
								break;
							}
						}
						if (!flag)
							notContained[k++] = i;
					}
					Entity.FromCard(p.Controller, Cards.FromId(entourage[notContained[
							p.Game.Random.Next(k)]]),
						null, p.Controller.BoardZone);
					p.Game.OnRandomHappened(true);
					return 0;
				}));

		public static ISimpleTask Betrayal
			=> ComplexTask.Create(
				new IncludeAdjacentTask(EntityType.TARGET),
				new CustomTask((game, controller, source, target, stack) =>
				{
					if (target is not Minion attacker) return;
					int attack = attacker.AttackDamage;
					if (attack <= 0) return;
					if (game.History) game.PowerHistory.TargetRange(stack.Playables, EntityType.STACK);
					// The whole two-neighbour wave is one Lifesteal hit batch of the targeted minion.
					bool collectLifesteal = HealingRules.BeginDamage(attacker);
					try
					{
						using var wave = game.History ? game.PowerHistory.DamageWave(stack.Playables.Count) : null;
						foreach (var neighbor in stack.Playables.OfType<Minion>())
							Generic.DamageCharFunc(attacker, neighbor, attack, false);
					}
					finally { if (collectLifesteal) HealingRules.EndDamage(attacker); }
				}));

		public static ISimpleTask JusticarTrueheart
			=> ComplexTask.Create(
				new IncludeTask(EntityType.SOURCE),
				new FuncPlayablesTask(p =>
				{
					Controller controller = p[0].Controller;
					switch (controller.Hero.HeroPower.Card.Id)
					{
						case "CS1h_001":
							return new List<IPlayable> { Entity.FromCard(controller, Cards.FromId("AT_132_PRIEST")) };
						case "CS2_017":
							return new List<IPlayable> { Entity.FromCard(controller, Cards.FromId("AT_132_DRUID")) };
						case "CS2_034":
							return new List<IPlayable> { Entity.FromCard(controller, Cards.FromId("AT_132_MAGE")) };
						case "CS2_049":
							return new List<IPlayable> { Entity.FromCard(controller, Cards.FromId("AT_132_SHAMAN")) };
						case "CS2_056":
							return new List<IPlayable> { Entity.FromCard(controller, Cards.FromId("AT_132_WARLOCK")) };
						case "CS2_083b":
							return new List<IPlayable> { Entity.FromCard(controller, Cards.FromId("AT_132_ROGUE")) };
						case "CS2_101":
							return new List<IPlayable> { Entity.FromCard(controller, Cards.FromId("AT_132_PALADIN")) };
						case "CS2_102":
							return new List<IPlayable> { Entity.FromCard(controller, Cards.FromId("AT_132_WARRIOR")) };
						case "DS1h_292":
							return new List<IPlayable> { Entity.FromCard(controller, Cards.FromId("AT_132_HUNTER")) };
						default:
							if (ExtraUpgradedHeroPowers.TryGetValue(controller.Hero.HeroPower.Card.Id, out var upgradedId))
								return new List<IPlayable> { Entity.FromCard(controller, Cards.FromId(upgradedId)) };
							break;
					}
					return new List<IPlayable>();
				}),
				new ReplaceHeroPower()
			);

		public static ISimpleTask Doppelgangster
			=> new CustomTask((game, owner, source, target, stack) => {
				if (source is not Minion minion || minion.Zone != owner.BoardZone || owner.BoardZone.IsFull) return;
				var (left, right) = minion.Card.Id switch
				{
					"CFM_668" => (Cards.FromId("CFM_668t"), Cards.FromId("CFM_668t2")),
					"CFM_668t" => (Cards.FromId("CFM_668t2"), Cards.FromId("CFM_668")),
					"CFM_668t2" => (Cards.FromId("CFM_668t"), Cards.FromId("CFM_668")),
					_ => (null, null) // Replayed Battlecries copy the current minion's definition.
				};
				int slots = owner.BoardZone.FreeSpace;
				Generic.Copy(owner, source, minion, Zone.PLAY, zonePosition: minion.ZonePosition,
					preserveBoardMinionState: true, copyDefinition: left);
				if (slots > 1 && !owner.BoardZone.IsFull)
				{
					bool sourceInPlay = minion.Zone == owner.BoardZone;
					Generic.Copy(owner, source, minion, Zone.PLAY,
						zonePosition: sourceInPlay ? minion.ZonePosition + 1 : Math.Min(minion.LastBoardPosition, owner.BoardZone.SlotCount),
						preserveBoardMinionState: sourceInPlay, copyDefinition: right);
				}
			});

		public static ISimpleTask MayorNoggenfogger =>
			new CustomTask((g, c, s, t, stack) =>
			{
				int opBoardCount = t.Controller.Opponent.BoardZone.CountExceptUntouchables;

				if (t is ICharacter ch && ch.IsAttacking)
				{
					int index = g.Random.Next(opBoardCount + 1);
					g.CurrentEventData.EventTarget =
						index == opBoardCount
							? (IPlayable)ch.Controller.Opponent.Hero
							: ch.Controller.Opponent.BoardZone.HasUntouchables
								? ch.Controller.Opponent.BoardZone.GetAll(null)[index]
								: ch.Controller.Opponent.BoardZone[index];

					g.ProposedDefender = g.CurrentEventData.EventTarget.Id;
					g.OnRandomHappened(true);
					return;
				}

                if (t.Power?.BattlecryLocationTarget == LocationTargetKind.EnemyLocation)
                {
                    var targets = LocationRules.BattlecryTargets(t.Controller);
                    if (targets.Length == 0) return;
                    t.CardTarget = targets.RandomElement(g.Random).Id;
                    g.OnRandomHappened(true);
                    return;
                }

                var playTargets = t.ValidPlayTargets.ToArray();
                if (playTargets.Length == 0) return;
				t.CardTarget = playTargets.RandomElement(g.Random).Id;
				g.OnRandomHappened(true);
				return;
			});

		/// <summary>Jeeves: at the end of each player's turn, that player (the one whose turn ends, not the owner) draws until they hold 3 cards.
		/// The number of draws is fixed when the effect starts, so an empty deck costs Fatigue per missing card and cannot loop.</summary>
		public static ISimpleTask Jeeves =>
			new CustomTask((g, c, s, t, stack) =>
			{
				var player = g.CurrentPlayer;
				int missing = 3 - player.HandZone.Count;
				for (int i = 0; i < missing; i++)
				{
					Generic.Draw(player);
					if (g.State == State.COMPLETE) break;
				}
			});

		/// <summary>Kezan Mystic: take control of a random enemy Secret that the controller does not already hold (no duplicate Secrets)
		/// while the Secret area has room. The Secret's trigger is re-armed for the new controller.</summary>
		public static ISimpleTask KezanMystic =>
			new CustomTask((g, c, s, t, stack) =>
			{
				if (c.SecretZone.IsFull) return;
				var candidates = new List<Spell>();
				foreach (var secret in c.Opponent.SecretZone)
					if (secret.IsSecret && !secret.IsQuest && !c.SecretZone.HasSameCard(secret.Card)) candidates.Add(secret);
				if (candidates.Count == 0) return;
				var stolen = candidates[g.Random.Next(candidates.Count)];
				g.OnRandomHappened(true);
				c.Opponent.SecretZone.Remove(stolen);
				stolen.Controller = c;
				stolen[GameTag.CONTROLLER] = c.PlayerId;
				c.SecretZone.Add(stolen);
				stolen.IsExhausted = g.CurrentPlayer == c; // a Secret cannot trigger on its controller's own turn
				stolen.Power?.Trigger?.Activate(stolen);
			});

		public static ISimpleTask CuriousGlimmerroot
			=> new CustomTask((g,c,s,t,stack) =>
			{
				Controller op = c.Opponent;
				if (op.BaseClass == CardClass.DEMONHUNTER || op.BaseClass == CardClass.DEATHKNIGHT)
				{
					// Keep explicit modern-class, deck-specific pools out of the legacy static memory.
					var actual = op.DeckCards.Where(card => (card.Class == op.BaseClass || op.BaseClass == CardClass.DEATHKNIGHT &&
						card[GameTag.MULTIPLE_CLASSES] != 0 && CardClassRules.IsAllowedInDeck(card, op.BaseClass)) &&
						card.Collectible && card.Implemented && card.Type != CardType.HERO).Distinct(CardIdentity.Comparer).ToArray();
					if (actual.Length == 0) return;
					// The puzzle is about the opponent's deck, so their starting deck unlocks the conditional groups.
					var glimmerPool = Cards.RandomPool(g, PoolDestination.Other, s, op);
					var decoys = (glimmerPool.Legacy ? Cards.FormatTypeClassCards(g.FormatType)[op.BaseClass]
							.Where(card => card.Class == op.BaseClass || op.BaseClass == CardClass.DEATHKNIGHT && card[GameTag.MULTIPLE_CLASSES] != 0)
						: glimmerPool.ClassOnly(op.BaseClass))
						.Where(card => !op.DeckCards.Contains(card, CardIdentity.Comparer)).ToList();
					var choices = new List<Card> { actual.Choose(g.Random) };
					while (choices.Count < 3 && decoys.Count > 0)
					{
						Card pick = decoys.Choose(g.Random);
						choices.Add(pick);
						decoys.Remove(pick);
					}
					Generic.CreateChoiceCards.Invoke(c, s, null, ChoiceType.GENERAL, ChoiceAction.GLIMMERROOT,
						choices.Shuffle(g.Random).ToArray(), null);
					g.OnRandomHappened(true);
					return;
				}
				// Per call: these pools come from this opponent's starting deck, class and format.
				var deckClassCards = new List<Card>();
				var deckClassIds = new HashSet<int>();
				var classPool = Cards.RandomPool(c.Game, PoolDestination.Other, s, op);
				IReadOnlyList<Card> classCards = (classPool.Legacy ? Cards.FormatTypeClassCards(c.Game.FormatType)[op.BaseClass]
						.Where(card => card.Class == op.BaseClass)
						: classPool.ClassOnly(op.BaseClass))
					.ToList();
				foreach (Card card in op.DeckCards)
				{
					if (card.Class != op.BaseClass)
						continue;
					if (!deckClassIds.Add(card.Identity))
						continue;
					deckClassCards.Add(card);
				}

				if (deckClassCards.Count == 0)
					return;

				//var result = new List<Card> { Util.Choose(_glimmerrootMemory1) };
				//while (result.Count < 3)
				//{
				//	Card pick = Util.Choose(_glimmerrootMemory3);
				//	if (_glimmerrootMemory2.Contains(pick.AssetId) || result.Contains(pick))
				//		continue;
				//	result.Add(pick);
				//}

				Util.DeepCloneableRandom rnd = g.Random;

				var result = new Card[3];
				result[0] = deckClassCards.Choose(rnd);
				int count = 1;
				do
				{
					Card pick = classCards.Choose(rnd);
					if (deckClassIds.Contains(pick.Identity) || result.Contains(pick, CardIdentity.Comparer)) continue;
					result[count] = pick;
					count++;
				} while (count < 3);

				for (int i = 0; i < 3; i++)
				{
					int j = rnd.Next(i, 3);
					Card temp = result[i];
					result[i] = result[j];
					result[j] = temp;
				}
				Generic.CreateChoiceCards.Invoke(c, s, null, ChoiceType.GENERAL, ChoiceAction.GLIMMERROOT,
					result, null);
				g.OnRandomHappened(true);
			});
		private static readonly object locker = new object();

		public static ISimpleTask UngoroPack
			=> new CustomTask((g,c,s,t,stack) =>
			{
				int space = c.HandZone.FreeSpace;
				if (space >= 5)
					space = 5;
				else if (space == 0)
					return;
				//var pack = new List<IPlayable>(space);

				if (_ungoroPackMemory == null)
				{
					lock (locker)
					{
						if (_ungoroPackMemory == null)
						{
							var dic = new Dictionary<Rarity, Card[]>(4);
							dic.Add(Rarity.COMMON, LegacyGenerationV1.Get("Ungoro/COMMON").ToArray());
							dic.Add(Rarity.RARE, LegacyGenerationV1.Get("Ungoro/RARE").ToArray());
							dic.Add(Rarity.EPIC, LegacyGenerationV1.Get("Ungoro/EPIC").ToArray());
							dic.Add(Rarity.LEGENDARY, LegacyGenerationV1.Get("Ungoro/LEGENDARY").ToArray());
							_ungoroPackMemory = new ReadOnlyDictionary<Rarity, Card[]>(dic);
						}
					}
				}

				for (int i = 0; i < space; ++i)
				{
					var tags = new EntityData
					{
						{GameTag.CREATOR, s.Id}
					};
					Rarity rarity;
					double rnd = g.Random.NextDouble();

					// empirical result
					if (rnd < 0.19)
						rarity = Rarity.LEGENDARY;
					else if (rnd < 0.43)
						rarity = Rarity.EPIC;
					else if (rnd < 0.71)
						rarity = Rarity.RARE;
					else
						rarity = Rarity.COMMON;

					Card[] cards = _ungoroPackMemory[rarity];
					Card pick = cards[g.Random.Next(cards.Length)];
					IPlayable entity = Entity.FromCard(c, pick, tags, c.HandZone);
					entity.NativeTags.Add(GameTag.DISPLAYED_CREATOR, s.Id);
					//pack.Add(entity);
				}

				g.OnRandomHappened(true);
			});
		private static volatile ReadOnlyDictionary<Rarity, Card[]> _ungoroPackMemory;

		public static ISimpleTask BuildABeast
			=> ComplexTask.Create(
				new IncludeTask(EntityType.SOURCE),
				new FuncPlayablesTask(p =>
				{
					Controller controller = p[0].Controller;

					// LegacyGenerationV1 memoizes by pool name, so this game's format selects its own pools.
					string format = LegacyGenerationV1.Format(controller.Game.FormatType);
					Util.DeepCloneableRandom rnd = controller.Game.Random;

					// Two printings of one beast are one choice in a pinned match pool (#225); a legacy pool keeps its frozen draws.
					bool differentCards = !Cards.RandomPool(controller.Game).Legacy;
					IReadOnlyList<Card> Beasts(string name) => differentCards ? CardIdentity.Distinct(LegacyGenerationV1.Get(format + name).ToArray()) : LegacyGenerationV1.Get(format + name);
					Card[] first = Beasts("/Beasts/First").ChooseNElements(3, rnd);
					Card[] second = Beasts("/Beasts/Second").ChooseNElements(3, rnd);


					Generic.CreateChoiceCards.Invoke(controller, p[0], null, ChoiceType.GENERAL,
						ChoiceAction.BUILDABEAST, first, null);
					controller.Game.Facts.MarkDiscover(controller);
					Generic.CreateChoiceCards.Invoke(controller, p[0], null, ChoiceType.GENERAL,
						ChoiceAction.BUILDABEAST, second, null);
					controller.Game.Facts.MarkDiscover(controller);

					return p;
				}));

		//public static ISimpleTask RandomHunterSecretPlay
		//	=> ComplexTask.Create(
		//		new IncludeTask(EntityType.TARGET),
		//		new FuncPlayablesTask(p =>
		//		{
		//			Controller controller = p[0].Controller;
		//			var activeSecrets = controller.SecretZone.Select(secret => secret.Card.Id).ToList();
		//			//activeSecrets.Add(p[0].Card.Id);
		//			IEnumerable<Card> cards = controller.Game.FormatType == FormatType.FT_STANDARD ? Cards.Standard[CardClass.HUNTER] : Cards.Wild[CardClass.HUNTER];
		//			IEnumerable<Card> cardsList = cards.Where(card => card.Type == CardType.SPELL && card.Tags.ContainsKey(GameTag.SECRET) && !activeSecrets.Contains(card.Id));
		//			var spell = (Spell)Entity.FromCard(controller, Util.Choose(cardsList.ToList()));
		//			Generic.CastSpell(controller, controller.Game, spell, null, 0);
		//			controller.Game.OnRandomHappened(true);
		//			return new List<IPlayable>();
		//		})
		//	);

		public static ISimpleTask Simulacrum
			=> ComplexTask.Create(
				new IncludeTask(EntityType.HAND),
				new FilterStackTask(SelfCondition.IsMinion),
				new FuncPlayablesTask(list =>
				{
					if (!list.Any())
						return new List<IPlayable>();
					int minCost = list.Min(p => p.Cost);
					return list.Where(p => p.Cost == minCost).ToArray();
				}),
				new RandomTask(1, EntityType.STACK),
				new CopyTask(EntityType.STACK, Zone.HAND));

		public static ISimpleTask DeathsShadow
			=> ComplexTask.Create(
				new IncludeTask(EntityType.SOURCE),
				new FuncPlayablesTask(list =>
				{
					IPlayable p = list[0];
					if (p.Controller.HandZone.IsFull)
						return new List<IPlayable>(0);
					IPlayable entity = Entity.FromCard(p.Controller, Cards.FromId("ICC_827t"),
						new EntityData
						{
							{GameTag.CREATOR, p.Id}
						}, p.Controller.HandZone);
					return new List<IPlayable> {entity};
				}),
				new AddEnchantmentTask("ICC_827e", EntityType.STACK));

		public static ISimpleTask ShadowReflection
			=> ComplexTask.Create(
				new IncludeTask(EntityType.SOURCE),
				new IncludeTask(EntityType.TARGET, null, true),
				new FuncPlayablesTask(pList =>
				{
					Enchantment e = (Enchantment) pList[0];
					IPlayable previous = (IPlayable) e.Target;
					e.Remove();

					IPlayable newEntity = Generic.ChangeEntityBlock.Invoke(e.Controller, previous, pList[1].Card, false);

					if (newEntity[GameTag.DISPLAYED_CREATOR] == 0)
						newEntity[GameTag.DISPLAYED_CREATOR] = e.Creator.Id;

					Generic.AddEnchantmentBlock(e.Game, e.Card, e, newEntity, 0, 0, 0);

					// TODO choose ones

					return null;
				}));

		public static ISimpleTask ExplosiveRunes
			=> ComplexTask.Create(
				new ConditionTask(EntityType.EVENT_SOURCE, SelfCondition.IsStillInPlay),
				new FlagTask(true, ComplexTask.Secret(
					new IncludeTask(EntityType.SOURCE),
					new IncludeTask(EntityType.EVENT_SOURCE, null, true),
					new FuncPlayablesTask(list =>
					{
						var target = (Minion) list[1];
						int health = target.Health;
						int amount = SpellDamageRules.Amount(list[0], 6);
						target.TakeDamage(list[0], Math.Min(health, amount));
						if (amount > health) target.Controller.Hero.TakeDamage(list[0], amount - health);
						return null;
					}))));

		public static ISimpleTask DiamondSpellstone(int i)
		{
			// Keep the callback path used by archived task lists.
			return ComplexTask.Create(
				new CustomTask((game, controller, source, target, stack) =>
				{
					var pool = game.HistoryFacts.Query.FriendlyDeaths(controller.Id)
						.Select(death => (death, card: death.Definition.ReadDefinition()))
						.GroupBy(x => x.card, CardIdentity.Comparer) // A reprint is the same card (#225).
						.Select(group => group.First())
						.ToArray();
					game.OnRandomHappened(true);
					Util.DeepCloneableRandom rnd = game.Random;
					var selected = pool.OrderBy(_ => rnd.Next()).Take(i).ToArray();
					stack.Playables = Array.Empty<IPlayable>(); // Archived lists still run SummonStackTask after this callback.
					foreach (var (death, card) in selected)
					{
						if (controller.BoardZone.IsFull) break;
						var minion = (Minion)Entity.FromCard(controller, card);
						HeraldRules.PreserveTier(death, minion);
						Generic.SummonBlock(game, minion, -1, source);
					}
				}));
		}

		public static ISimpleTask Kingsbane
			=> ComplexTask.Create(
				new FuncNumberTask(p =>
				{
					var tags = new EntityData
					{
						{GameTag.ATK, p[GameTag.ATK]},
						{GameTag.DURABILITY, p[GameTag.DURABILITY]},
						{GameTag.POISONOUS, p[GameTag.POISONOUS]},
						{GameTag.LIFESTEAL, p[GameTag.LIFESTEAL]}
					};
					IPlayable newWeapon = Entity.FromCard(p.Controller, p.Card, tags);
					var expiringEffects = p.Game.OneTurnEffects.Where(entry => entry.entityId == p.Id).ToArray();
					foreach (var entry in expiringEffects)
						p.Game.OneTurnEffects.Add((newWeapon.Id, entry.effect));
					p.AppliedEnchantments?.ForEach(e =>
					{
						Enchantment instance = Enchantment.CopyAttachment(p.Controller, newWeapon, newWeapon, e);
						if (e.IsOneTurnActive)
							instance.ExpireAtEndOfTurn();
						if (e[GameTag.TAG_SCRIPT_DATA_NUM_1] > 0)
						{
							instance[GameTag.TAG_SCRIPT_DATA_NUM_1] = e[GameTag.TAG_SCRIPT_DATA_NUM_1];
							if (e[GameTag.TAG_SCRIPT_DATA_NUM_2] > 0)
								instance[GameTag.TAG_SCRIPT_DATA_NUM_2] = e[GameTag.TAG_SCRIPT_DATA_NUM_2];
						}
					});

					Generic.ShuffleIntoDeck(p.Controller, newWeapon, newWeapon, revealGenerated: true);
					return 0;
				}));

		public static ISimpleTask DarknessCandle
			=> ComplexTask.Create(
				new FuncNumberTask(p =>
				{
					Minion[] targets = p.Controller.Opponent.BoardZone.Where(m => m.Card.Id == "LOOT_526d").ToArray();
					if (targets.Length == 0) return 0;
					for (int i = 0; i < targets.Length; i++)
					{
						ISimpleTask task = DarknessCandleInternal;
						p.Game.TaskQueue.Execute(task, p.Controller, targets[i], null);
					}
					return 0;
				}),
				new DrawTask());
		private static ISimpleTask DarknessCandleInternal
			=> ComplexTask.Create(
				new GetGameTagTask(GameTag.TAG_SCRIPT_DATA_NUM_1, EntityType.SOURCE),
				new MathAddTask(1),
				new SetGameTagNumberTask(GameTag.TAG_SCRIPT_DATA_NUM_1, EntityType.SOURCE),
				new SetGameTagNumberTask(GameTag.SCORE_VALUE_2, EntityType.SOURCE),
				new GetGameTagTask(GameTag.TAG_SCRIPT_DATA_NUM_2, EntityType.SOURCE, 0, 1),
				new NumberConditionTask(RelaSign.EQ),
				new FlagTask(true, new FuncNumberTask(q =>
				{
					q.Card = Cards.FromId("LOOT_526");
					// Awakening changes identity in place; publish it without reactivating the dormant trigger.
					if (q.Game.History)
						q.Game.PowerHistory.Add(new SabberStoneCore.Kettle.PowerHistoryChangeEntity {
							CardId = q.Card.Id, Entity = SabberStoneCore.Kettle.PowerHistoryBuilder.FullEntity(q).Entity
						});
					q.Controller.BoardZone.DecrementUntouchablesCount();
					return 0;
				})));

		public static ISimpleTask LynessaSunsorrow
			=> new FuncNumberTask(p =>
			{
				int original = p.Card.AssetId;
				Controller c = p.Controller;
				Game g = c.Game;
				List<PlayHistoryEntry> history = c.PlayHistory;

				List<PlayHistoryEntry> spellCards = history
					.Where(current => current.SourceController == current.TargetController &&
					                  current.SourceCard.Type == CardType.SPELL)
					.ToList();

				spellCards.Shuffle(g.Random);
				for (int i = 0; i < spellCards.Count; i++)
				{
					IPlayable spell = Entity.FromCard(c, spellCards[i].SourceCard);
					using (var historyCast = g.Facts.Cast((Spell)spell, HistoryCastKind.Repeat))
					{
						historyCast.AllowBodyClaim = true;
						Generic.CastSpell(c, g, (Spell)spell, (ICharacter)p, spellCards[i].SubOption);
						historyCast.Complete();
					}
					while (c.Choice != null)
						Generic.ChoicePick(c, g, c.Choice.Choices.Choose(g.Random));
					if (p.Zone?.Type != Zone.PLAY || p.Card.AssetId != original)
						break;
				}

				c.Game.OnRandomHappened(true);

				return 0;
			});

		public static ISimpleTask SwapDecks
			=> new FuncNumberTask(p =>
			{
				Controller c = p.Controller;
				Controller op = c.Opponent;

				// A held-cost aura rides the zone object it registered on and the entities it discounted; swapping
				// the zone objects alone would hand both to the other controller. Detach the deck auras (and their
				// discounts) first, swap, then rebind each aura to its controller's new deck and re-apply it there.
				DeckZone temp = c.DeckZone;
				DeckZone other = op.DeckZone;
				Auras.Aura[] deckAuras = temp.Auras.Concat(other.Auras).Distinct().ToArray();
				foreach (var aura in deckAuras)
					foreach (var card in temp.Concat(other))
						aura.DeApply(card);
				temp.Auras.Clear();
				other.Auras.Clear();

				temp.ForEach(x =>
				{
					x.Controller = op;
					x[GameTag.CONTROLLER] = op.PlayerId;
				});
				op.DeckZone.ForEach(x =>
				{
					x.Controller = c;
					x[GameTag.CONTROLLER] = c.PlayerId;
				});
				c.DeckZone = op.DeckZone;
				c.DeckZone.Controller = c;
				op.DeckZone = temp;
				temp.Controller = op;

				// The swapped decks are re-registered per target controller; queue re-application for the new decks.
				foreach (var aura in deckAuras)
				{
					DeckZone deck = aura.Type == Auras.AuraType.OP_HAND_AND_DECK
						? aura.Owner.Controller.Opponent.DeckZone : aura.Owner.Controller.DeckZone;
					deck.Auras.Add(aura);
					deck.ForEach(aura.EntityAdded);
				}

				return 0;
			});

		public static ISimpleTask TessGreymane
			=> new FuncNumberTask(p =>
			{
				Controller c = p.Controller;
				Game g = c.Game;

				IList<Card> playedCards = c.PlayHistory
					.Select(e => e.SourceCard)
					.Where(card => card.Class != CardClass.NEUTRAL && card.Class != c.HeroClass)
					.ToArray()
					.Shuffle(g.Random).ToArray();

				foreach (Card card in playedCards)
				{
                    // Legacy replay has no location placement semantics.
                    if (card.Type == CardType.LOCATION) continue;
					Playable entity = (Playable)Entity.FromCard(c, card);

					ICharacter randTarget = entity.GetRandomValidTarget();

					if (card.MustHaveTargetToPlay && randTarget == null)
						continue;

					int randChooseOne = g.Random.Next(1, 3);

					c.Game.TaskQueue.StartEvent();
					switch (card.Type)
					{
						case CardType.MINION:
							if (c.BoardZone.IsFull) break;
							Generic.SummonBlock.Invoke(g, entity as Minion, -1, p);
							c.Game.DeathProcessingAndAuraUpdate();
							break;
						case CardType.WEAPON:
							var weapon = entity as Weapon;
							weapon.Card.Power?.Aura?.Activate(weapon);
							weapon.Card.Power?.Trigger?.Activate(weapon);
							c.Hero.AddWeapon(weapon);
							break;
						case CardType.HERO:
							Generic.PlayHero.Invoke(c, g, entity as Hero, randTarget, randChooseOne);
							break;
						case CardType.SPELL:
							using (var historyCast = g.Facts.Cast((Spell)entity, HistoryCastKind.Repeat))
							{
								historyCast.AllowBodyClaim = true;
								Generic.CastSpell.Invoke(c, g, entity as Spell, randTarget, randChooseOne);
								historyCast.Complete();
							}
							c.Game.DeathProcessingAndAuraUpdate();
							break;
						default:
							throw new NotImplementedException();
					}

					g.TaskQueue.EndEvent();

					while (c.Choice != null)
					{
						g.TaskQueue.StartEvent();
						Generic.ChoicePick.Invoke(c, g, c.Choice.Choices.Choose(g.Random));
						g.ProcessTasks();
						g.TaskQueue.EndEvent();
						g.DeathProcessingAndAuraUpdate();
					}
				}
				return 0;
			});

		public static ISimpleTask Shudderwock
			=> new FuncNumberTask(p =>
			{
				int original = p.Card.AssetId;
				Game game = p.Game;
				Controller c = p.Controller;

				IList<Card> playedCards = c.PlayHistory
					.Select(e => e.SourceCard)
					.Where(card => card[GameTag.BATTLECRY] == 1 && card.AssetId != 48111)
					.ToArray()
					.Shuffle(game.Random).ToArray();

				int count = 0;
				foreach (Card card in playedCards)
				{
					var entity = (Playable)Entity.FromCard(c, card);
					ICharacter randTarget = entity.GetRandomValidTarget(p as ICharacter);

					if (card.MustHaveTargetToPlay && randTarget == null)
						continue;

					game.TaskQueue.StartEvent();
					entity.ActivateTask(PowerActivation.POWER, randTarget, 0, p);
					game.ProcessTasks();
					game.TaskQueue.EndEvent();
					game.DeathProcessingAndAuraUpdate();

					while (c.Choice != null)
					{
						game.TaskQueue.StartEvent();
						Generic.ChoicePick.Invoke(c, game, c.Choice.Choices.Choose(game.Random));
						game.ProcessTasks();
						game.TaskQueue.EndEvent();
						game.DeathProcessingAndAuraUpdate();
					}

					if (++count == 30) break;

					if (p.ToBeDestroyed || p.Zone.Type != Zone.PLAY || p.Card.AssetId != original)
						break;
				}

				return 0;
			});

		public static ISimpleTask ArcaneKeysmith =>
			new FuncNumberTask(source =>
			{
				if (source.Controller.SecretZone.IsFull) return 0;

				CardClass[] secretClasses = {CardClass.HUNTER, CardClass.PALADIN, CardClass.ROGUE};
				SecretZone existing = source.Controller.SecretZone;

				CardClass cls = source.Controller.HeroClass;

				if (!secretClasses.Contains(cls))
					cls = CardClass.MAGE;

				var classSecrets = ClassSecrets(source.Game, cls, source);
				if (classSecrets.Length == 0 && cls != CardClass.MAGE)
					classSecrets = ClassSecrets(source.Game, CardClass.MAGE, source);
				Card[] candidates = classSecrets
					.Where(c => !existing.HasSameCard(c)).ToArray();

				Card[] choices = CardIdentity.Distinct(candidates).ChooseNElements(3, source.Game.Random); // three different Secrets (#225)

				if (candidates.Length == 0) return 0;

				Generic.CreateChoiceCards(source.Controller, source, null, ChoiceType.GENERAL, ChoiceAction.PUT_SECRET,
					choices, null);
				source.Game.Facts.MarkDiscover(source.Controller);
				return 0;
			});

		public static ISimpleTask CastRandomSecret(CardClass cardClass) =>
			new CustomTask((g,c,s,t,stack) =>
			{
				if (c.SecretZone.IsFull) return;
				Card[] cardsList = ClassSecrets(g, cardClass, s)
					.Where(card => !c.SecretZone.HasSameCard(card)).ToArray();
				// A match pool can hold no secret for a class (frozen lists always did); nothing to cast then.
				if (cardsList.Length == 0) return;
				Spell spell = (Spell)Entity.FromCard(c, cardsList.Choose(g.Random));
				Generic.CastSpell(c, g, spell, null, 0);
				g.OnRandomHappened(true);
			});

		public static ISimpleTask PutRandomSecret(CardClass cardClass) =>
			new CustomTask((g, c, s, t, stack) =>
			{
				if (c.SecretZone.IsFull) return;
				var candidates = CardIdentity.Distinct(ClassSecrets(g, cardClass, s)
					.Where(card => !c.SecretZone.HasSameCard(card)).ToArray());
				if (candidates.Length == 0) return;
				var secret = (Spell)Entity.FromCard(c, candidates.Choose(g.Random),
					new EntityData { [GameTag.CREATOR] = s.Id });
				ComplexTask.PlaceSecret(secret);
				g.OnRandomHappened(true);
			});

		// The match's secret pool: cached on the pool instance (per manifest), or in the frozen format memo for legacy replays.
		private static Card[] ClassSecrets(Game game, CardClass cardClass, IEntity source)
		{
			var pool = Cards.RandomPool(game, PoolDestination.Other, source);
			if (pool.Legacy) return GetFormatTypeClassSecrets(game.FormatType, cardClass);
			return pool.WithoutSource(pool.Secrets(cardClass), source).ToArray();
		}

		private static Card[] GetFormatTypeClassSecrets(FormatType format, CardClass cardClass)
		{
			lock (locker)
			{
				if (_cachedSecrets == null || !_cachedSecrets.ContainsKey((format, cardClass)))
				{
					if (_cachedSecrets == null)
						_cachedSecrets = new Dictionary<(FormatType, CardClass), Card[]>();

					_cachedSecrets.Add((format, cardClass), Cards.FormatTypeClassCards(format)[cardClass]
						.Where(card => card.IsSecret)
						.ToArray());
				}

				return _cachedSecrets[(format, cardClass)];
			}
		}

		private static Dictionary<(FormatType, CardClass), Card[]> _cachedSecrets;

		public static ISimpleTask AzalinaSoulthief =>
			new FuncNumberTask(source =>
			{
				Controller c = source.Controller;
				SetasideZone setaside = c.SetasideZone;
				HandZone hand = c.HandZone, opHand = c.Opponent.HandZone;

				// Move hand cards to setaside.
				for (int i = hand.Count - 1; i >= 0; i--)
					setaside.Add(hand.Remove(hand[i]));

				// Create copies of opponent cards and add them to the hand
				// and move them to the opponent's setaside zone.
				for (int i = opHand.Count - 1; i >= 0; i--)
					Generic.Copy(in c, source, opHand[i], Zone.HAND);

				return 0;
			});

		public static ISimpleTask GetRandomDrBoomHeroPower =>
			new FuncNumberTask(source =>
			{
				string[] drBoomHeroPowerIds = LegacyGenerationV1.Entourage(DrBoomHeroPowerCard);
				string nextId;
				Controller c = source.Controller;
				Util.DeepCloneableRandom rnd = source.Game.Random;

				if (source is HeroPower currentPower)
				{
					do
					{
						nextId = drBoomHeroPowerIds.Choose(rnd);
					} while (nextId == currentPower.Card.Id);
				}
				else
				{
					nextId = drBoomHeroPowerIds.Choose(rnd);
					currentPower = c.Hero.HeroPower;
				}
				c.SetasideZone.Add(currentPower);
				HeroPower nextPower = (HeroPower)Entity.FromCard(in c, Cards.FromId(nextId));
				c.Hero.HeroPower = nextPower;
				BasicHeroPowerRules.EnrollPowerAuras(c, nextPower);

				return 0;
			});
		private static readonly Card DrBoomHeroPowerCard = Cards.FromId("BOT_238p");

		public static readonly ISimpleTask Zuljin = new FuncNumberTask(ZuljinInternal);
		private static int ZuljinInternal(IPlayable source)
		{
			Controller c = source.Controller;
			Game g = c.Game;
			Util.DeepCloneableRandom rnd = g.Random;
			// Iterate through the play history of the controller.
			foreach (PlayHistoryEntry history in c.PlayHistory.ToArray())
			{
				if (history.SourceCard.Type != CardType.SPELL)
					continue;

				Spell entity = (Spell) Entity.FromCard(in c, in history.SourceCard);
				ICharacter randTarget = entity.GetRandomValidTarget();

				if (history.SourceCard.MustHaveTargetToPlay && randTarget == null)
					continue;

				using (var historyCast = g.Facts.Cast(entity, HistoryCastKind.Repeat))
				{
					historyCast.AllowBodyClaim = true;
					Generic.CastSpell(c, g, entity, randTarget, history.SourceCard.ChooseOne ? rnd.Next(1, 3) : -1);
					historyCast.Complete();
				}
			}
			return 0;
		}

		public static readonly ISimpleTask PrismaticLens =
			new FuncNumberTask(p =>
			{
				Controller c = p.Controller;
				var deck = c.DeckZone.GetSpan();
				List<int> minions = new List<int>();
				List<int> spells = new List<int>();
				for (int i = 0; i < deck.Length; i++)
				{
					if (deck[i] is Minion)
						minions.Add(i);
					else if
						(deck[i] is Spell)
						spells.Add(i);
				}

				Util.DeepCloneableRandom rnd = c.Game.Random;
				IPlayable minionToDraw = minions.Count == 0 ? null : deck[minions[rnd.Next(minions.Count)]];
				IPlayable spellToDraw = spells.Count == 0 ? null : deck[spells[rnd.Next(spells.Count)]];

				if (minionToDraw == null)
				{
					Generic.Draw(c, spellToDraw);
					return 0;
				}
				if (spellToDraw == null)
				{
					Generic.Draw(c, minionToDraw);
					return 0;
				}

				Generic.Draw(c, minionToDraw);
				Generic.Draw(c, spellToDraw);

				int temp = minionToDraw.Cost;
				minionToDraw.Cost = spellToDraw.Cost;
				spellToDraw.Cost = temp;

				// TODO Enchantment BOT_436e

				return 0;
			});

		public static readonly ISimpleTask MastersCall =
			new FuncNumberTask(p =>
			{
				Controller c = p.Controller;
				var deck = c.DeckZone.GetSpan();
				List<IPlayable> minions = new List<IPlayable>();
				List<int> indices = new List<int>();
				for (int i = 0; i < deck.Length; i++)
				{
					if (deck[i].Card.Type == CardType.MINION)
					{
						bool contained = false;
						int id = deck[i].Card.AssetId;
						for (int j = 0; j < minions.Count; j++)
						{
							if (minions[j].Card.AssetId != id) continue;
							contained = true;
							break;
						}

						if (contained)
							continue;
						minions.Add(deck[i]);
						indices.Add(i);
					}
				}

				int count = minions.Count;

				if (count == 0) return 0;

				if (count <= 3)
				{
					minions.InsertionSort(indices);

					if (count == 3 && minions.TrueForAll(e => e.Card.IsRace(Race.BEAST)))
					{
						DiscoverRealRules.CompletedAll(c, p, minions.Select(e => e.Card).ToArray());
                        foreach (var selected in minions) DiscoverRealRules.Completed(c, selected);
						for (int i = count - 1; i >= 0; i--)
						{
							IPlayable playable = c.DeckZone.Remove(indices[i]);
							Generic.AddHandPhase(c, playable);
						}
					}
					else
					{
						for (int i = count - 1; i >= 0; i--)
							c.SetasideZone.Add(c.DeckZone.Remove(indices[i]));
						Generic.CreateChoice(c, p, ChoiceType.GENERAL, ChoiceAction.HAND,
							minions.Select(q => q.Id).ToList());
						c.Game.Facts.MarkDiscover(c);
					}

					return 0;
				}

				IPlayable[] choices = new IPlayable[3];
				int[] choiceIndices = new int[3];
				int[] range = new int[count];
				for (int i = 0; i < range.Length; i++)
					range[i] = i;
				Util.DeepCloneableRandom rnd = p.Game.Random;
				for (int i = 0; i < 3; i++)
				{
					int j = rnd.Next(i, count);
					int temp = range[i];
					range[i] = range[j];
					range[j] = temp;
					choices[i] = minions[range[i]];
					choiceIndices[i] = indices[range[i]];
				}

				Array.Sort(choiceIndices, choices);
				if (Array.TrueForAll(choices, e => e.Card.IsRace(Race.BEAST)))
				{
					DiscoverRealRules.CompletedAll(c, p, choices.Select(e => e.Card).ToArray());
                    foreach (var selected in choices) DiscoverRealRules.Completed(c, selected);
					for (int i = choiceIndices.Length - 1; i >= 0; i--)
					{
						IPlayable playable = c.DeckZone.Remove(choiceIndices[i]);
						Generic.AddHandPhase(c, playable);
					}
				}
				else
				{
					for (int i = choiceIndices.Length - 1; i >= 0; i--)
						c.SetasideZone.Add(c.DeckZone.Remove(choiceIndices[i]));
					Generic.CreateChoice(c, p, ChoiceType.GENERAL, ChoiceAction.HAND,
						minions.Select(q => q.Id).ToList());
					c.Game.Facts.MarkDiscover(c);
				}

				return 0;
			});

		public static readonly ISimpleTask ArchmageVargoth =
			new CustomTask((g, c, s, t, stack) =>
			{
				List<Card> spellsPlayedThisTurn = new List<Card>();
				foreach (Card card in c.CardsPlayedThisTurn)
					if (card.Type == CardType.SPELL)
						spellsPlayedThisTurn.Add(card);
				if (spellsPlayedThisTurn.Count == 0) return;
				Util.DeepCloneableRandom rnd = g.Random;
				g.OnRandomHappened(true);

				Card randSpellCard = spellsPlayedThisTurn.Count == 1
					? spellsPlayedThisTurn[0]
					: spellsPlayedThisTurn[rnd.Next(spellsPlayedThisTurn.Count)];

				// TODO: Reveal card for history
				if (!randSpellCard.IsPlayableByCardReq(in c) ||
				    randSpellCard.IsSecret && c.SecretZone.IsFull ||
				    randSpellCard.IsQuest && !QuestRules.CanInstall(c, randSpellCard))
				{
					return;
				}

				ICharacter randTarget;
				{
					List<ICharacter> validTargets = randSpellCard.GetValidPlayTargets(in c);
					randTarget = validTargets.Count == 0 ? null : validTargets[rnd.Next(validTargets.Count)];
				}
				if (randSpellCard.MustHaveTargetToPlay && randTarget == null)
				{
					return;
				}

				Spell spellToCast = (Spell)Entity.FromCard(in c, in randSpellCard);

				int randChooseOne = rnd.Next(1, 3);

				using (var historyCast = g.Facts.Cast(spellToCast, HistoryCastKind.Repeat))
				{
					historyCast.AllowBodyClaim = true;
					Generic.CastSpell(c, g, spellToCast, randTarget, randChooseOne);
					historyCast.Complete();
				}

				while (c.Choice != null)
					Generic.ChoicePick(c, g, c.Choice.Choices[rnd.Next(c.Choice.Choices.Count)]);
			});

		public static readonly ISimpleTask ImmortalPrelate =
			new CustomTask((g, c, s, t, stack) =>
			{
				Minion source = (Minion)s;

				Minion newEntity = (Minion) Entity.FromCard(in c, source.Card,
					zone: c.DeckZone, zonePos: g.Random.Next(c.DeckZone.Count));
				g.Facts.Shuffled(newEntity);
				source.CopyInternalAttributes(newEntity);
				newEntity.Damage = 0;

				if (source.AppliedEnchantments != null)
				{
					foreach (Enchantment e in source.AppliedEnchantments)
					{
						Enchantment instance = Enchantment.CopyAttachment(in c, e.Creator, newEntity, e);
						if (e[GameTag.TAG_SCRIPT_DATA_NUM_1] > 0)
						{
							instance[GameTag.TAG_SCRIPT_DATA_NUM_1] = e[GameTag.TAG_SCRIPT_DATA_NUM_1];
							if (e[GameTag.TAG_SCRIPT_DATA_NUM_2] > 0)
								instance[GameTag.TAG_SCRIPT_DATA_NUM_2] = e[GameTag.TAG_SCRIPT_DATA_NUM_2];
						}
						instance.CapturedCard = e.CapturedCard;

						if (e.IsOneTurnActive)
							instance.Game.OneTurnEffectEnchantments.Add(instance);
					}
				}

				if (source.HasDivineShield)
					newEntity.HasDivineShield = true;
				if (source.HasWindfury)
					newEntity.HasWindfury = true;
				if (source.HasLifeSteal)
					newEntity.HasLifeSteal = true;
				if (source.CantBeTargetedByOpponents)
					newEntity.CantBeTargetedByOpponents = true;
				if (source.Poisonous)
					newEntity.Poisonous = true;
				if (source.IsRush)
					newEntity.IsRush = true;
				if (source.SpellPower > 0)
					newEntity.SpellPower = source.SpellPower;

				List<(int entityId, IEffect effect)> oneTurnEffects = g.OneTurnEffects;
				for (int i = oneTurnEffects.Count - 1; i >= 0; i--)
				{
					(int id, IEffect effect) = oneTurnEffects[i];
					if (id == source.Id)
						oneTurnEffects.Add((newEntity.Id, effect));
				}
			});

		public class RenonunceDarkness : SimpleTask
		{
			private static readonly Card EnchantmentCard = Cards.FromId("OG_118e");

			public override TaskState Process(in Game game, in Controller controller, in IEntity source,
				in IPlayable target,
				in TaskStack stack = null)
			{
				Util.DeepCloneableRandom rnd = game.Random;

				// get a new class
				CardClass randClass;
				do
				{
					randClass = (CardClass) rnd.Next(2, 11);
				} while (randClass == CardClass.WARLOCK);
					
				// replace Hero Power
				Card heroPowerCard = null;
				switch (randClass)
				{
					case CardClass.DRUID:
						heroPowerCard = Cards.FromId("CS2_017");
						break;
					case CardClass.HUNTER:
						heroPowerCard = Cards.FromId("DS1h_292");
						break;
					case CardClass.MAGE:
						heroPowerCard = Cards.FromId("CS2_034");
						break;
					case CardClass.PALADIN:
						heroPowerCard = Cards.FromId("CS2_101");
						break;
					case CardClass.PRIEST:
						heroPowerCard = Cards.FromId("CS1h_001");
						break;
					case CardClass.ROGUE:
						heroPowerCard = Cards.FromId("CS2_083b");
						break;
					case CardClass.SHAMAN:
						heroPowerCard = Cards.FromId("CS2_049");
						break;
					case CardClass.WARRIOR:
						heroPowerCard = Cards.FromId("CS2_102");
						break;
				}
				HeroPower heroPower =
					(HeroPower) Entity.FromCard(in controller, heroPowerCard, new EntityData
					{
						{GameTag.CREATOR, source.Id},
						{GameTag.ZONE, (int)Zone.PLAY}
					});
				controller.SetasideZone.Add(controller.Hero.HeroPower);
				controller.Hero.HeroPower = heroPower;
				BasicHeroPowerRules.EnrollPowerAuras(controller, heroPower);

				var renouncePool = Cards.RandomPool(game, PoolDestination.Hand, source, controller);
				var cards = (renouncePool.Legacy ? Cards.FormatTypeClassCards(game.FormatType)[randClass].Where(p => p.Class == randClass && !p.IsQuest)
					: renouncePool.ClassOnly(randClass)).ToArray();

				using (controller.HandZone.BeginCardStateMutation())
				{
					foreach (var entity in controller.HandZone.Where(e => CardClassRules.IsClassCard(e.Card, CardClass.WARLOCK)).ToArray())
					{
						int position = entity.ZonePosition;
						controller.SetasideZone.Add(controller.HandZone.Remove(entity));
						var replacement = Entity.FromCard(controller, cards.Choose(rnd), new EntityData {
							[GameTag.ZONE] = (int)Zone.HAND, [GameTag.ZONE_POSITION] = position + 1,
							[GameTag.CREATOR] = source.Id, [GameTag.DISPLAYED_CREATOR] = source.Id
						});
						replacement.Cost = replacement.Card.Cost - 1;
						controller.HandZone.Add(replacement, position);
					}
				}

				for (int i = controller.DeckZone.Count - 1; i >= 0; i--)
				{
					IPlayable entity = controller.DeckZone[i];
					if (!CardClassRules.IsClassCard(entity.Card, CardClass.WARLOCK)) continue;
					controller.SetasideZone.Add(controller.DeckZone.Remove(entity));
					// Deck order lives in the zone array. Do not publish a hidden card's index.
					var replacement = Entity.FromCard(controller, cards.Choose(rnd), zone: controller.DeckZone, zonePos: i);
					replacement.NativeTags.Add(GameTag.DISPLAYED_CREATOR, source.Id);
					replacement.Cost = replacement.Card.Cost - 1;
				}

				game.OnRandomHappened(true);

				return TaskState.COMPLETE;
			}
		}

		public class GetRandomPastLegendary : SimpleTask
		{
            private static readonly Card[] PastLegendaryMinions = LegacyGenerationV1.Get("PastLegendary").ToArray();
            private static readonly System.Collections.Concurrent.ConcurrentDictionary<GenerationBans.Groups, Card[]> FilteredByUnlock =
                new System.Collections.Concurrent.ConcurrentDictionary<GenerationBans.Groups, Card[]>();

            internal static Card[] Candidates(GenerationBans.Groups unlocked) =>
                FilteredByUnlock.GetOrAdd(unlocked, u => PastLegendaryMinions.Where(c => !GenerationBans.Banned(c, u)).ToArray());

			public override TaskState Process(in Game game, in Controller controller, in IEntity source,
				in IPlayable target,
				in TaskStack stack = null)
			{
				bool legacy = Cards.RandomPool(game, PoolDestination.Hand, source, controller).Legacy;
				Card[] pool = legacy ? PastLegendaryMinions : Candidates(GenerationBans.Unlocked(controller));
				if (pool.Length == 0) return TaskState.COMPLETE;
				Card pick = pool.Choose(game.Random);
				Entity.FromCard(in controller, in pick, null, controller.HandZone);
				return TaskState.COMPLETE;
			}
		}
	}
}


