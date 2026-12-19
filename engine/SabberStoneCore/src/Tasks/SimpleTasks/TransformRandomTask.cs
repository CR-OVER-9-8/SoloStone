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
using SabberStoneCore.Actions;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Tasks.SimpleTasks
{
	public class TransformMinionTask : SimpleTask
	{
		public TransformMinionTask(EntityType type, int costChange)
		{
			Type = type;
			CostChange = costChange;
		}

		public EntityType Type { get; set; }
		public int CostChange { get; set; }

		public override TaskState Process(in Game game, in Controller controller, in IEntity source,
			in IPlayable target,
			in TaskStack stack = null)
		{
			IEntity effectSource = source;
			var pool = Cards.RandomPool(game, PoolDestination.Transform, effectSource, controller);
			foreach (IPlayable p in IncludeTask.GetEntities(Type, in controller, source, target, stack?.Playables))
			{
				var minions = Candidates(pool, effectSource, p, CostChange);
				if (minions.Count > 0)
					Generic.ChangeEntityBlock(controller, p, minions.RandomElement(game.Random), true);
			}

			game.OnRandomHappened(true);

			return TaskState.COMPLETE;
		}

		internal static IReadOnlyList<Card> Candidates(Model.RandomPools.MatchRandomPool pool,
			IEntity effectSource, IPlayable p, int costChange)
		{
			// TierCost: board transforms read the printed Cost (never live hand discounts), scaled 1/2/4 for a
			// Herald Soldier so evolve bands follow its realized tier (#192).
			int cost = p is Minion minion ? HeraldRules.TierCost(minion) : p.Card.Cost;
			var minions = AtCost(cost + costChange);
			if (!pool.Legacy && costChange > 0)
			{
				int desired = cost > 10 ? cost : Math.Min(10, cost + costChange);
				minions = AtCost(desired);
				for (int gap = 1; cost <= 10 && gap <= 10 && minions.Count == 0; gap++)
				{
					if (desired + gap <= 10) minions = AtCost(desired + gap);
					if (minions.Count == 0 && desired >= gap) minions = AtCost(desired - gap);
				}
			}
			else if (!pool.Legacy && costChange < 0)
			{
				int desired = Math.Max(0, cost + costChange);
				minions = AtCost(desired);
				while (minions.Count == 0 && desired > 0) minions = AtCost(--desired);
			}
			return minions;

			IReadOnlyList<Card> AtCost(int cost) => pool.TryMinionsOfCost(cost, out var bucket)
				? pool.WithoutSource(bucket, effectSource) : Array.Empty<Card>();
		}
	}
}
