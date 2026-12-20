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

using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Conditions;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;

namespace SabberStoneCore.Tasks
{
	internal static class ComplexTask
	{
		// Maximum total waves, including the first, for Defile-style damage that repeats on a kill.
		internal const int DeathTriggeredDamageWaveLimit = 14;

		public static ISimpleTask Repeat(ISimpleTask task, int times)
		{
			ISimpleTask[] list = new ISimpleTask[times];
			for (int i = 0; i < times; i++)
				list[i] = task;
			return Create(list);
		}

		public static ISimpleTask Create(params ISimpleTask[] list)
		{
			return StateTaskList.Chain(list);
		}

		internal static ISimpleTask DrawAfter(ISimpleTask effect)
		{
			var draw = new DrawTask();
			return new CustomTask((game, controller, source, target, stack) =>
			{
				effect.Process(game, controller, source, target, stack);
				// The replacement draw is independent of whether the drawn card could perform its effect.
				draw.Process(game, controller, source, target, stack);
			});
		}

		internal static ISimpleTask GetRandomEntourageCardToHand(bool opponent = false)
			=> Create(
				new RandomEntourageTask(),
				new AddStackTo(opponent ? EntityType.OP_HAND : EntityType.HAND));

		internal static ISimpleTask LifeSteal(EntityType entityType)
			=> new SetGameTagTask(GameTag.LIFESTEAL, 1, entityType);

		public static ISimpleTask Freeze(EntityType entityType)
			=> new SetGameTagTask(GameTag.FROZEN, 1, entityType);

		public static ISimpleTask WindFury(EntityType entityType)
			=> Create(
				new SetGameTagTask(GameTag.WINDFURY, 1, entityType),
				new IncludeTask(entityType),
				new FuncPlayablesTask(playables =>
				{
					foreach (IPlayable p in playables)
					{
						var m = (Minion) p;
						if (m.NumAttacksThisTurn == 1 && m.IsExhausted)
							m.IsExhausted = false;
					}

					return playables;
				}));

		public static ISimpleTask Taunt(EntityType entityType)
			=> new SetGameTagTask(GameTag.TAUNT, 1, entityType);

		public static ISimpleTask DivineShield(EntityType entityType)
			=> new SetGameTagTask(GameTag.DIVINE_SHIELD, 1, entityType);

		public static ISimpleTask Poisonous(EntityType entityType)
			=> new SetGameTagTask(GameTag.POISONOUS, 1, entityType);

		public static ISimpleTask Charge(EntityType entityType)
			=> Create(
				new SetGameTagTask(GameTag.CHARGE, 1, entityType),
				new IncludeTask(entityType),
				new FuncPlayablesTask(list =>
				{
					foreach (IPlayable p in list)
					{
						var m = (Minion) p;
						if (m.NumAttacksThisTurn == 0 && m.IsExhausted)
							m.IsExhausted = false;
					}
					return null;
				})
			);

		public static ISimpleTask Stealth(EntityType entityType)
			=> new SetGameTagTask(GameTag.STEALTH, 1, entityType);

		public static ISimpleTask ExtraAttacksThisTurn(EntityType type) =>
			Create(
				new GetGameTagTask(GameTag.EXTRA_ATTACKS_THIS_TURN, type),
				new MathAddTask(1),
				new SetGameTagNumberTask(GameTag.EXTRA_ATTACKS_THIS_TURN, type));

		public static ISimpleTask DiscardRandomCard(int amount)
			=> Create(
				new RandomTask(amount, EntityType.HAND),
				new DiscardTask(EntityType.STACK));

		public static ISimpleTask AddRandomShamanSpell
			=> Create(
				new RandomCardTask(CardType.SPELL, CardClass.SHAMAN),
				new AddStackTo(EntityType.HAND));

		public static ISimpleTask DrawCardTask()
			=> Create(
				new SplitTask(1, EntityType.DECK),
				new RandomTask(1, EntityType.STACK),
				new DrawCardTask());

		public static ISimpleTask DamageRandomTargets(int targets, EntityType type, int amount, bool spellDmg = false)
			=> Create(
				new SplitTask(targets, type),
				new FilterStackTask(SelfCondition.IsNotDead),
				new RandomTask(targets, EntityType.STACK),
				//new RandomTask(targets, type),
				new DamageTask(amount, EntityType.STACK, spellDmg));

		public static ISimpleTask DestroyRandomTargets(int targets, EntityType type)
			=> Create(
				new IncludeTask(type),
				new FilterStackTask(SelfCondition.IsNotDead),
				new RandomTask(targets, EntityType.STACK),
				new DestroyTask(EntityType.STACK));

		public static ISimpleTask RandomCardCopyToHandFrom(EntityType entityType)
			//=> Create(
			//	new RandomTask(1, entityType),
			//	new CopyTask(EntityType.STACK, 1),
			//	new AddStackTo(EntityType.HAND));
			=> Create(
				new RandomTask(1, entityType),
				new CopyTask(EntityType.STACK, Zone.HAND));

		public static ISimpleTask IfComboElse(ISimpleTask combo)
			=> Create(
				new ConditionTask(EntityType.SOURCE, SelfCondition.IsComboActive),
				new FlagTask(true, combo));

		public static ISimpleTask IfComboElse(ISimpleTask combo, ISimpleTask noCombo)
			=> Create(
				new ConditionTask(EntityType.SOURCE, SelfCondition.IsComboActive),
				new FlagTask(true, combo),
				new FlagTask(false, noCombo));

		public static ISimpleTask True(ISimpleTask task)
			=> new FlagTask(true, task);

		public static ISimpleTask False(ISimpleTask task)
			=> new FlagTask(false, task);

		public static ISimpleTask RemoveFromGameTag(GameTag tag, int amount, EntityType type)
			=> Create(
				new GetGameTagTask(tag, type),
				new MathSubstractionTask(amount),
				new SetGameTagNumberTask(tag, type));

		public static ISimpleTask ExcessManaCheck
			=> Create(
				new ConditionTask(EntityType.SOURCE, new SelfCondition(me => me.Controller.BaseMana == me.Controller[GameTag.MAXRESOURCES])),
				new FlagTask(true, new AddCardTo("CS2_013t", EntityType.HAND)));

		public static ISimpleTask SpendAllManaTask(ISimpleTask task)
		{
			return Create(
				new GetControllerManaTask(),
				task,
				new IncludeTask(EntityType.SOURCE),
				new FuncPlayablesTask(p =>
				{
					Controller controller = p[0].Controller;
					if (controller != null)
					{
						controller.UsedMana =
							controller.BaseMana
							+ controller.TemporaryMana
							- controller.OverloadLocked;
					}
					return null;
				}));
		}

		public static ISimpleTask BuffRandomMinion(EntityType type, string enchantmentId, params SelfCondition[] list)
		{
			return Create(
				new IncludeTask(type),
				new FilterStackTask(SelfCondition.IsMinion),
				new FilterStackTask(list),
				new RandomTask(1, EntityType.STACK),
				new AddEnchantmentTask(enchantmentId, EntityType.STACK));
		}

		public static ISimpleTask SummonRandomMinion(EntityType type, params RelaCondition[] list)
		{
			return Create(
				new IncludeTask(type),
				new FilterStackTask(EntityType.SOURCE, list),
				new RandomTask(1, EntityType.STACK),
				new ConditionTask(EntityType.HERO, SelfCondition.IsNotBoardFull),
				new FlagTask(true, new RemoveFromDeck(EntityType.STACK)),
				new FlagTask(true, new SummonTask()));
		}

		public static ISimpleTask SummonOpRandomMinion(EntityType type, params RelaCondition[] list)
		{
			return Create(
				new IncludeTask(type),
				new FilterStackTask(EntityType.SOURCE, list),
				new RandomTask(1, EntityType.STACK),
				new ConditionTask(EntityType.OP_HERO, SelfCondition.IsNotBoardFull),
				new FlagTask(true, new RemoveFromDeck(EntityType.STACK)),
				new FlagTask(true, new SummonOpTask()));
		}

		public static ISimpleTask SummonRandomMinionThatDied(Race? race = null, int amount = 1, bool excludeSourceCard = false)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				var deaths = game.HistoryFacts.Query.FriendlyDeaths(controller.Id, race: race)
					.Where(death => !excludeSourceCard || source?.Card == null || !death.Definition.ReadDefinition().IsSameCardAs(source.Card))
					.ToArray();
				if (deaths.Length > amount)
				{
					deaths = amount == 1 ? new[] { deaths[game.Random.Next(deaths.Length)] }
						: deaths.ChooseNElements(amount, game.Random);
					game.OnRandomHappened(true);
				}

				var bodies = deaths.Select(death => game.IdEntityDic.TryGetValue(death.EntityId, out var body)
					&& body.Zone == controller.GraveyardZone && death.Definition.Matches(body.Card) ? body : null).ToArray();
				if (game.History) game.PowerHistory.SelectTargets(bodies.Where(body => body != null));
				using var historyShuffle = game.Facts.Shuffle(controller.Id);
				for (int i = 0; i < deaths.Length && !controller.BoardZone.IsFull; i++)
				{
					var death = deaths[i];
					if (death.HeraldFactor > 0)
						SummonRecordedDeath(controller, source, death);
					else if (bodies[i] is IPlayable body)
						Generic.Copy(controller, source, body, Zone.PLAY);
					else
					{
						var minion = (Minion)Entity.FromCard(controller, death.Definition.ReadDefinition(),
							new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
						PayloadRules.MarkCopy(controller, minion);
						Generic.SummonBlock(game, minion, -1, source);
					}
				}
			});
		}

        internal static Minion RecordedDeathBody(Controller owner, MinionDiedFact death)
        {
            var game = owner.Game;
            return game.IdEntityDic.TryGetValue(death.EntityId, out IPlayable entity)
                && entity is Minion body && body.Zone == owner.GraveyardZone && death.Definition.Matches(body.Card)
                && !game.HistoryFacts.Query.Deaths(new HistoryWindow(death.Sequence + 1, long.MaxValue))
                    .Any(later => later.EntityId == death.EntityId) ? body : null;
        }

        internal static Minion SummonRecordedDeath(Controller owner, IEntity source, MinionDiedFact death, int position = -1)
        {
            var body = RecordedDeathBody(owner, death);
            var minion = (Minion)Entity.FromCard(owner, death.Definition.ReadDefinition(),
                new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            PayloadRules.MarkCopy(owner, minion);
            if (body != null)
                PayloadRules.CopyState(body, minion, resummon: true);
            HeraldRules.PreserveTier(death, minion);
            Generic.SummonBlock(owner.Game, minion, position, source);
            return minion;
        }

        internal static MinionDiedFact[] PickDeathrattles(Controller owner, int count, Func<MinionDiedFact, bool> eligible = null)
        {
            var game = owner.Game;
            var pool = game.HistoryFacts.Query.FriendlyDeathrattles(owner.Id);
            var deaths = (eligible == null ? pool : pool.Where(eligible)).ToArray();
            if (deaths.Length > count)
            {
                deaths = count == 1 ? new[] { deaths[game.Random.Next(deaths.Length)] }
                    : deaths.ChooseNElements(count, game.Random);
                game.OnRandomHappened(true);
            }
            if (game.History && deaths.Length != 0)
                game.PowerHistory.SelectTargets(deaths.Select(death => RecordedDeathBody(owner, death)).OfType<Minion>());
            return deaths;
        }

        internal static ISimpleTask SummonFriendlyDeathrattles(bool twilight = false) => new CustomTask((g, c, s, t, stack) =>
        {
            MinionDiedFact[] deaths;
            if (twilight)
                deaths = PickDeathrattles(c, 2);
            else
            {
                if (c.BoardZone.IsFull) return;
                deaths = g.HistoryFacts.Query.FriendlyDeathrattles(c.Id).ToArray();
                if (deaths.Length == 0) return;
                deaths.Shuffle(g.Random);
                g.OnRandomHappened(true);
            }

            var summoned = new List<IPlayable>();
            foreach (var death in deaths)
            {
                if (c.BoardZone.IsFull) break;
                summoned.Add(SummonRecordedDeath(c, s, death));
            }
            if (twilight)
                new AddEnchantmentTask("LOOT_187e", EntityType.STACK).Process(g, c, s, t,
                    new TaskStack { Playables = summoned });
        });

		// Keep the original callback paths for archived Witching Hour and Abominable Bowman definitions.
		internal static ISimpleTask LegacySummonRandomDeadMinionChain() => Create(
			new IncludeTask(EntityType.GRAVEYARD),
			new FilterStackTask(SelfCondition.IsDead, SelfCondition.IsRace(Race.BEAST)),
			new RandomTask(1, EntityType.STACK),
			new CopyTask(EntityType.STACK, Zone.PLAY));

		public static ISimpleTask SummonRandomMinion(GameTag tag, int value)
		{
			return Create(
				new RandomMinionTask(tag, value),
				new SummonTask());
		}

		public static ISimpleTask DrawFromDeck(int amount, params SelfCondition[] list)
		{
			return Create(
				new IncludeTask(EntityType.DECK),
				new FilterStackTask(list),
				new RandomTask(amount, EntityType.STACK),
				new DrawStackTask());
		}

		// A multi-keyword card can fill only one slot. Keep the choices that leave the most later slots fillable.
		public static ISimpleTask DrawOneFromEachCategory(params SelfCondition[] categories)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				for (int slot = 0; slot < categories.Length; slot++)
				{
					var candidates = controller.DeckZone.Where(card => categories[slot].Eval(card)).ToArray();
					if (candidates.Length == 0) continue;

					if (candidates.Length > 1 && slot + 1 < categories.Length)
					{
						var later = categories.Skip(slot + 1)
							.Select(condition => controller.DeckZone.Where(card => condition.Eval(card)).ToArray()).ToArray();
						var ranked = candidates.Select(card => (Card: card, Slots: FillableSlots(later, 0, new HashSet<IPlayable> { card }))).ToArray();
						int best = ranked.Max(pick => pick.Slots);
						candidates = ranked.Where(pick => pick.Slots == best).Select(pick => pick.Card).ToArray();
					}

					var chosen = candidates.Length == 1 ? candidates[0] : candidates[game.Random.Next(candidates.Length)];
					if (game.History) game.PowerHistory.SelectTargets(new[] { chosen });
					if (candidates.Length > 1) game.OnRandomHappened(true);
					Generic.Draw(controller, chosen);
				}
			});
		}

		private static int FillableSlots(IPlayable[][] categories, int slot, HashSet<IPlayable> reserved)
		{
			if (slot == categories.Length) return 0;
			int best = FillableSlots(categories, slot + 1, reserved);
			foreach (var card in categories[slot])
			{
				if (!reserved.Add(card)) continue;
				best = Math.Max(best, 1 + FillableSlots(categories, slot + 1, reserved));
				reserved.Remove(card);
				if (best == categories.Length - slot) break;
			}
			return best;
		}

		public static ISimpleTask PutSecretFromDeck =>
			Create(
				new ConditionTask(EntityType.SOURCE, new SelfCondition(p => p.Controller.SecretZone.IsFull)),
				new FlagTask(false, Create(
					new IncludeTask(EntityType.DECK),
					new FilterStackTask(SelfCondition.IsSecret),
					new FuncPlayablesTask(stack =>
					{
						if (stack.Count == 0)
							return null;

						Controller c = stack[0].Controller;
						do
						{
							IPlayable pick = ((List<IPlayable>)stack).Choose(c.Game.Random);
							if (c.SecretZone.HasSameCard(pick.Card))
							{
								stack.Remove(pick);
								continue;
							}

							PlaceSecretFromDeck((Spell)pick);
							break;

						} while (stack.Count > 0);

						return null;
					}))));

		internal static void PlaceSecretFromDeck(Spell secret) => PlaceSecret(secret);

		internal static void PlaceSecret(Spell secret)
		{
			Controller owner = secret.Controller;
			if (owner.SecretZone.IsFull) return;
			if (secret.Zone == owner.DeckZone) owner.DeckZone.Remove(secret);
			secret.Power.Trigger?.Activate(secret);
			owner.SecretZone.Add(secret);
			if (owner == owner.Game.CurrentPlayer)
				secret.IsExhausted = true;
		}

		public static ISimpleTask AddRandomOpClassCardToHand =>
			Create(
				new RandomCardTask(EntityType.OP_HERO),
				new AddStackTo(EntityType.HAND));

		public static ISimpleTask AddRandomMageSpellToHand =>
			Create(
				new RandomCardTask(CardType.SPELL, CardClass.MAGE),
				new AddStackTo(EntityType.HAND));

		public static ISimpleTask SummonRandomBasicTotem =>
			Create(
				new IncludeTask(EntityType.SOURCE),
				new FuncPlayablesTask(list =>
				{
					list[0].Game.OnRandomHappened(true);
					return new[]
					{
						Entity.FromCard(list[0].Controller, Cards.BasicTotems[list[0].Game.Random.Next(4)])
					};
				}),
				new SummonTask());

        private static readonly IReadOnlyList<string> JadeGolemStr = LegacyGenerationV1.Ids("JadeGolems");

		public static ISimpleTask SummonJadeGolem(SummonSide side)
		{
			return Create(
				new IncludeTask(EntityType.SOURCE),
				new FuncPlayablesTask(p =>
				{
					Controller controller = p[0].Controller;
					int jadeGolem = controller.JadeGolem;
					controller.JadeGolem = jadeGolem + 1;
					
					return new List<IPlayable> { Entity.FromCard(controller, Cards.FromId(jadeGolem < 30 ? JadeGolemStr[jadeGolem] : JadeGolemStr[29])) };
				}),
				new SummonTask(side));
		}

		public static ISimpleTask SecretWithHandSpace(params ISimpleTask[] tasks) =>
			Create(new ConditionTask(EntityType.SOURCE, SelfCondition.IsHandFull),
				new FlagTask(false, Secret(tasks)));

		public static ISimpleTask Secret(params ISimpleTask[] list)
		{
			var secretList = list.ToList();
			secretList.Add(new SetGameTagTask(GameTag.REVEALED, 1, EntityType.SOURCE));
			secretList.Add(new MoveToGraveYard(EntityType.SOURCE));
			return StateTaskList.Chain(secretList.ToArray());
		}

		public static ISimpleTask SummonRandomMinionNumberTag(GameTag tag)
		{
			return Create(
				new RandomMinionNumberTask(tag),
				new SummonTask());
		}

		public static ISimpleTask ProgressSpellStoneUpdate(string cardId)
		{
			return Create(
				new GetGameTagTask(GameTag.TAG_SCRIPT_DATA_NUM_1, EntityType.SOURCE),
				new MathAddTask(1),
				new SetGameTagNumberTask(GameTag.TAG_SCRIPT_DATA_NUM_1, EntityType.SOURCE),
				new GetGameTagTask(GameTag.TAG_SCRIPT_DATA_NUM_2, EntityType.SOURCE, 0, 1),
				new NumberConditionTask(RelaSign.GEQ),
				new FlagTask(true, Create(
					new SetGameTagTask(GameTag.TAG_SCRIPT_DATA_NUM_1, 0, EntityType.SOURCE),
					new ChangeEntityTask(cardId))));
		}

		public static ISimpleTask ProgressSpellStoneUpdateUsingEventNumber(string cardId)
		{
			return Create(
				new GetGameTagTask(GameTag.TAG_SCRIPT_DATA_NUM_1, EntityType.SOURCE),
				new GetEventNumberTask(1),
				new MathNumberIndexTask(0, 1, MathOperation.ADD),
				new SetGameTagNumberTask(GameTag.TAG_SCRIPT_DATA_NUM_1, EntityType.SOURCE),
				new GetGameTagTask(GameTag.TAG_SCRIPT_DATA_NUM_2, EntityType.SOURCE, 0, 1),
				new NumberConditionTask(RelaSign.GEQ),
				new FlagTask(true, Create(
					new SetGameTagTask(GameTag.TAG_SCRIPT_DATA_NUM_1, 0, EntityType.SOURCE),
					new ChangeEntityTask(cardId))));
		}

		public static ISimpleTask Scheme(ISimpleTask taskWithNumber)
		{
			return Create(
				new GetGameTagTask(GameTag.TAG_SCRIPT_DATA_NUM_1, EntityType.SOURCE),
				taskWithNumber);
		}

		public static readonly ISimpleTask DiscardLowestCostCard
			= Create(
				new IncludeTask(EntityType.HAND),
				new FuncPlayablesTask(list =>
				{
					if (list.Count == 0)
						return list;
					list[0].Game.OnRandomHappened(true);
					list.Shuffle(list[0].Game.Random);
					int min = int.MaxValue;
					int minArg = -1;
					for (int i = 0; i < list.Count; i++)
					{
						int cost = list[i].Cost;
						if (cost < min)
						{
							min = list[i].Cost;
							minArg = i;
						}
					}

					return new[] {list[minArg]};
				}),
				new DiscardTask(EntityType.STACK));

		/// <summary>Summons this turn's recorded friendly deaths in death order.</summary>
		public static ISimpleTask SummonAllFriendlyDiedThisTurn(Race? race = null)
		{
			return new CustomTask((g, c, s, t, stack) =>
			{
				BoardZone board = c.BoardZone;
				if (board.IsFull) return;

				var history = g.HistoryFacts.Query;
				var deaths = history.FriendlyDeaths(c.Id, history.ThisTurn, race).ToArray();
				foreach (var death in deaths)
				{
					if (board.IsFull) return;
					var card = death.Definition.ReadDefinition();
					if (HeraldRules.IsSoldier(card))
					{
						var minion = (Minion)Entity.FromCard(c, card);
						HeraldRules.PreserveTier(death, minion);
						Generic.SummonBlock(g, minion, -1, s);
					}
					else
						Entity.FromCard(c, card, zone: board, creator: s);
				}
			});
		}

		public static ISimpleTask RecursiveTask(ConditionTask repeatCondition, params ISimpleTask[] tasks)
		{
			ISimpleTask[] taskList = new ISimpleTask[tasks.Length + 2];
			tasks.CopyTo(taskList, 0);
			taskList[tasks.Length] = repeatCondition;
			taskList[tasks.Length + 1] = 
				new FlagTask(true,
				new FuncNumberTask(p =>
				{
					using var historyRepeat = p.Game.Facts.RepeatActivation(p);
					p.ActivateTask(PowerActivation.POWER);
					return 0;
				}
				));
			return StateTaskList.Chain(taskList);
		}

		public static ISimpleTask Conditional(SelfCondition condition, ISimpleTask trueTask,
			ISimpleTask falseTask = null)
		{
			var tasks = new List<ISimpleTask>
			{
				new ConditionTask(EntityType.SOURCE, condition),
				new FlagTask(true, trueTask)
			};

			if (falseTask != null)
				tasks.Add(new FlagTask(false, falseTask));

			return Create(tasks.ToArray());
		}

		/// <summary>
		/// Repeat the given task for each entity in the stack.
		/// </summary>
		/// <returns></returns>
		//public static ISimpleTask ForEach(ISimpleTask task)
		//{
		//	return new FuncPlayablesTask(stack =>
		//	{
		//		if (stack.Count == 0) return stack;

		//		TaskQueue queue = stack[0].Game.TaskQueue;

		//		foreach (IPlayable p in stack)
		//		{
		//			queue.Enqueue(in task, )
		//		}
		//	})
		//}
	}
}
