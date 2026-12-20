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
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.Tasks.SimpleTasks
{
	public class MagneticTask : SimpleTask
	{
		internal static bool CanAttach(Minion source) => source.Card.Modular && source.Power?.PowerTask is MagneticTask
			&& source.Controller.BoardZone.AnyInteractable(IsMech);

		internal static Minion HostAt(Minion source, int slot)
		{
			var board = source.Controller.BoardZone;
			return source.Card.Modular && slot >= 0 && slot < board.SlotCount
				&& board.GetSlot(slot) is Minion host && IsMech(host) ? host : null;
		}

		private static bool IsMech(Minion minion) => !minion.Untouchable && !minion.ToBeDestroyed
			&& minion.IsRace(Race.MECHANICAL);

		public override TaskState Process(in Game game, in Controller controller, in IEntity source,
			in IPlayable target,
			in TaskStack stack = null)
		{
			var s = (Minion) source;

			if (s == null || !s.Card.Modular)
			{
				game.Log(LogLevel.ERROR, BlockType.POWER, "Magnetic", $"{source}'s not a Magnetic Minion");
				return TaskState.STOP;
			}

			var host = HostAt(s, s.ZonePosition + 1);
			if (host == null) return TaskState.STOP;
			Attach(game, s, host);
			return TaskState.COMPLETE;
		}

		internal static void Attach(Game game, Minion s, Minion t)
		{
			if (game.History)
				s[GameTag.TAG_SCRIPT_DATA_NUM_1] = t.Id;

			Generic.AddEnchantmentBlock(game, Cards.FromId(s.Card.Id + "e"), s, t, s.AttackDamage,
				s.BaseHealth, 0);

			// Aggregate triggers
			if (s.Power.Trigger != null)
			{
				if (t.ActivatedTrigger != null)
				{
					var aggregatedTrigger = new MultiTrigger(t.ActivatedTrigger, s.Power.Trigger);
					t.ActivatedTrigger.Remove();
					t.ActivatedTrigger = null;
					aggregatedTrigger.Activate(t);
				}
				else
				{
					s.Power.Trigger.Activate(t);
				}
			}

			// Tag 871 ??
			// Tag 1037 ??

			// Moves source to Setaside
			if (s.Zone != null) s.Zone.Remove(s);
			s.Controller.SetasideZone.Add(s);
		}
	}
}
