using System;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Enchants
{
	internal readonly struct GenericEffect<TAttr, T> : IEffect where TAttr : Attr<T> where T : Playable
	{
		private readonly TAttr _attr;
		private readonly EffectOperator _operator;
		private readonly int _value;

		internal GenericEffect(TAttr attr, EffectOperator @operator, int value)
		{
			_attr = attr;
			_operator = @operator;
			_value = value;
		}

		public void ApplyTo(T entity)
		{
            using var statGain = _attr.Tag == GameTag.ATK || _attr.Tag == GameTag.HEALTH
                ? Actions.StatGainRules.Begin(entity) : default;
			_attr.Apply(entity, _operator, _value);
		}

		public void ApplyAuraTo(T playable, int sourceId = 0)
		{
            if (_operator == EffectOperator.SET)
            {
                // Numeric attribute auras replace the native base (e.g. Crystal Core's 5/5).
                if (playable is Character character)
                {
                    if (_attr.Tag == GameTag.ATK) character._modifiedATK = 0;
                    if (_attr.Tag == GameTag.HEALTH) character._modifiedHealth = 0;
                }
                new Effect(_attr.Tag, _operator, _value).ApplyAuraTo(playable, sourceId);
            }
            else _attr.ApplyAura(playable, _operator, _value);
		}

		public void RemoveFrom(T entity)
		{
			_attr.Remove(entity, _operator, _value);
		}

		public void RemoveAuraFrom(T playable, int sourceId = 0)
		{
            if (_operator == EffectOperator.SET)
            {
                bool hadStatSet = (_attr.Tag == GameTag.ATK || _attr.Tag == GameTag.HEALTH)
                    && playable.AuraEffects?.HasSet(_attr.Tag) == true;
                new Effect(_attr.Tag, _operator, _value).RemoveAuraFrom(playable, sourceId);
                // Only the last SET releases the printed base. Keep subsequent local buffs.
                if (hadStatSet && playable is Character character && !character.AuraEffects.HasSet(_attr.Tag))
                {
                    if (_attr.Tag == GameTag.ATK) character._modifiedATK += character.Card.ATK;
                    if (_attr.Tag == GameTag.HEALTH) character._modifiedHealth += character.Card.Health;
                }
            }
            else _attr.RemoveAura(playable, _operator, _value);
		}

		void IEffect.ApplyTo(IEntity entity, bool oneTurnEffect)
		{
			// An effect typed for Characters/Minions can reach a Spell, Location or Hero Power through a stale
			// enchantment or a transform; the attribute has no meaning there, so skip instead of crashing the game.
			if (!(entity is T playable))
				return;

            if (oneTurnEffect && _attr.Tag == GameTag.COST)
            {
                Actions.CostRules.AddModifier(playable, _operator, _value, playable.Game.Turn);
                return;
            }
            if (oneTurnEffect && _attr.Tag == GameTag.ATK
                && (_operator == EffectOperator.ADD || _operator == EffectOperator.SUB))
            {
                // Saturated growth must expire by its realized amount, not its requested amount.
                if (playable is Character character)
                {
                    int before = character._modifiedATK ?? character.Card.ATK;
                    ApplyTo(playable);
                    long delta = (long)character._modifiedATK.Value - before;
                    int realized = (int)(_operator == EffectOperator.ADD ? delta : -delta);
                    playable.Game.OneTurnEffects.Add((playable.Id, ChangeValue(realized)));
                    return;
                }
                if (playable is Weapon weapon)
                {
                    int before = Actions.InfinityRules.WeaponAttackAfterExpiry(weapon);
                    ApplyTo(playable);
                    long delta = (long)Actions.InfinityRules.WeaponAttackAfterExpiry(weapon) - before;
                    int realized = (int)(_operator == EffectOperator.ADD ? delta : -delta);
                    playable.Game.OneTurnEffects.Add((playable.Id, ChangeValue(realized)));
                    return;
                }
            }
			if (oneTurnEffect)
				playable.Game.OneTurnEffects.Add((playable.Id, this));

			ApplyTo(playable);
		}

		void IEffect.ApplyAuraTo(IPlayable playable, int sourceId)
		{
			// Same type mismatch tolerance as IEffect.ApplyTo: the aura has no effect on a non-matching entity.
			if (!(playable is T p))
				return;

			ApplyAuraTo(p, sourceId);
		}

		void IEffect.RemoveFrom(IEntity entity)
		{
			// Removal is symmetric with ApplyTo: an effect that never landed also has nothing to remove.
			if (!(entity is T playable))
				return;

			RemoveFrom(playable);
		}

		void IEffect.RemoveAuraFrom(IPlayable playable, int sourceId)
		{
			if (!(playable is T p))
				return;

			RemoveAuraFrom(p, sourceId);
		}

		public IEffect ChangeValue(int newValue)
		{
			return new GenericEffect<TAttr, T>(_attr, _operator, newValue);
		}

		GameTag IEffect.Tag => _attr.Tag;
		EffectOperator IEffect.Operator => _operator;
		int IEffect.Value => _value;

		public override string ToString()
		{
			return $"{_operator} {_attr} {_value}";
		}
	}

	internal abstract class Attr<T> where T : Playable
	{
		public abstract void Apply(T entity, EffectOperator @operator, int value);
		public abstract void ApplyAura(T entity, EffectOperator @operator, int value);
		public abstract void Remove(T entity, EffectOperator @operator, int value);
		public abstract void RemoveAura(T entity, EffectOperator @operator, int value);
		public abstract GameTag Tag { get; }

		protected abstract ref int GetAuraRef(AuraEffects auraEffects);
	}

	internal abstract class IntAttr<T> : Attr<T> where T : Playable
	{
		protected abstract ref int? GetRef(T entity);

		protected abstract int GetCardValue(T entity);

		public override void Apply(T entity, EffectOperator @operator, int value)
		{
			ref int? target = ref GetRef(entity);

			if (@operator == EffectOperator.SET)
			{
				target = value;
				return;
			}

			int baseValue = target ?? GetCardValue(entity);
            if (Tag == GameTag.ATK || Tag == GameTag.HEALTH || Tag == GameTag.COST)
            {
                target = Actions.AttributeArithmetic.Apply(baseValue, @operator, value);
                return;
            }


			switch (@operator)
			{
				case EffectOperator.ADD:
					target = baseValue + value;
					break;
				case EffectOperator.SUB:
					target = baseValue - value;
					break;
				case EffectOperator.MUL:
					target = baseValue * value;
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(@operator), @operator, null);
			}
		}

		public override void Remove(T entity, EffectOperator @operator, int value)
		{
			ref int? target = ref GetRef(entity);

			if (!target.HasValue)
				return;

			switch (@operator)
			{
				case EffectOperator.ADD:
					target -= value;
					break;
				case EffectOperator.SUB:
					target += value;
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(@operator), @operator, null);
			}
		}

		public override void ApplyAura(T entity, EffectOperator @operator, int value)
		{
			AuraEffects auraEffects = entity.AuraEffects;
			if (auraEffects == null)
			{
				auraEffects = new AuraEffects(entity.Card.Type);
				entity.AuraEffects = auraEffects;
			}

			ref int target = ref GetAuraRef(auraEffects);

			switch (@operator)
			{
				case EffectOperator.ADD:
					target += value;
					break;
				case EffectOperator.SUB:
					target -= value;
					break;
				case EffectOperator.MUL:
					target *= value;
					break;
				case EffectOperator.SET:
					GetRef(entity) = 0;
					target = value;
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(@operator), @operator, null);
			}
		}

		public override void RemoveAura(T entity, EffectOperator @operator, int value)
		{
			ref int target = ref GetAuraRef(entity.AuraEffects);

			switch (@operator)
			{
				case EffectOperator.ADD:
					target -= value;
					return;
				case EffectOperator.SUB:
					target += value;
					return;
				case EffectOperator.SET:
					target -= value;
					return;
				default:
					throw new NotImplementedException();
			}
		}
	}

	internal abstract class BoolAttr<T> : Attr<T> where T : Playable
	{
		protected abstract ref bool? GetRef(T entity);

		public override void Apply(T entity, EffectOperator @operator, int value)
		{
			ref bool? target = ref GetRef(entity);

			if (@operator != EffectOperator.SET)
				throw new ArgumentOutOfRangeException(nameof(@operator), @operator, null);

			target = value > 0;
		}

		public override void Remove(T entity, EffectOperator @operator, int value)
		{
			ref bool? target = ref GetRef(entity);

			target = false;
		}

		public override void ApplyAura(T entity, EffectOperator @operator, int value)
		{
			AuraEffects auraEffects = entity.AuraEffects;
			if (auraEffects == null)
			{
				auraEffects = new AuraEffects(entity.Card.Type);
				entity.AuraEffects = auraEffects;
			}

			GetAuraRef(auraEffects)++;
		}

		public override void RemoveAura(T entity, EffectOperator @operator, int value)
		{
			GetAuraRef(entity.AuraEffects)--;
		}
	}

	internal abstract class SelfContainedIntAttr<TSelf, TTarget> : IntAttr<TTarget>
		where TSelf : SelfContainedIntAttr<TSelf, TTarget>, new() where TTarget : Playable
	{
		private static readonly TSelf _singleton = new TSelf();

		public static GenericEffect<TSelf, TTarget> Effect(EffectOperator @operator, int value)
		{
			return new GenericEffect<TSelf, TTarget>(_singleton, @operator, value);
		}
	}

	internal abstract class SelfContainedBoolAttr<TSelf, TTarget> : BoolAttr<TTarget>
		where TSelf : SelfContainedBoolAttr<TSelf, TTarget>, new() where TTarget : Playable
	{
		private static readonly TSelf _singleton = new TSelf();

		public static GenericEffect<TSelf, TTarget> Effect(bool value = true)
		{
			return new GenericEffect<TSelf, TTarget>(_singleton, EffectOperator.SET, value ? 1 : 0);
		}
	}

	internal class Cost : SelfContainedIntAttr<Cost, Playable>
	{
		public override GameTag Tag => GameTag.COST;

		protected override ref int? GetRef(Playable entity)
		{
			return ref entity._modifiedCost;
		}

		protected override int GetCardValue(Playable entity)
		{
			return entity.Card.Cost;
		}

		protected override ref int GetAuraRef(AuraEffects auraEffects)
		{
			throw new NotImplementedException();
		}

		public override void Apply(Playable entity, EffectOperator @operator, int value)
		{
			base.Apply(entity, @operator, value);

            Actions.InfinityRules.RecordCost(entity, @operator, value);
            Actions.CostRules.RememberScalarModifier(entity, @operator, value);
            if (entity._explicitCost is int assignedCost)
                entity._explicitCost = Model.Costs.EntityCostState.ApplyOperation(@operator, assignedCost, value);
            // A later aura/retained transform must still see effects applied before any cost manager existed.
			Actions.CostRules.Manager(entity).AddCostEnchantment(@operator, value);
            if (entity.Card.Shatter != null) entity._costManager?.QueueUpdate();
		}

		public override void ApplyAura(Playable entity, EffectOperator @operator, int value)
		{
			if (@operator == EffectOperator.SUB_TO_ONE && entity.Game.HistoricalCardReplay)
				@operator = EffectOperator.SUB;
			Playable.CostManager costManager = entity._costManager;
			if (costManager == null)
			{
				costManager = new Playable.CostManager();
				entity._costManager = costManager;
			}

			costManager.AddCostAura(@operator, value);
		}

        public override void Remove(Playable entity, EffectOperator @operator, int value)
        {
            if (!entity._modifiedCost.HasValue) return;
            if (@operator != EffectOperator.ADD && @operator != EffectOperator.SUB)
                throw new ArgumentOutOfRangeException(nameof(@operator), @operator, null);
            // Removal must update the cost cache and retained-transform memory with the scalar.
            Apply(entity, @operator == EffectOperator.ADD ? EffectOperator.SUB : EffectOperator.ADD, value);
        }

		public override void RemoveAura(Playable entity, EffectOperator @operator, int value)
		{
			if (@operator == EffectOperator.SUB_TO_ONE && entity.Game.HistoricalCardReplay)
				@operator = EffectOperator.SUB;
			entity._costManager?.RemoveCostAura(@operator, value);
		}
	}

	internal class ATK : SelfContainedIntAttr<ATK, Playable>
	{
		public override GameTag Tag => GameTag.ATK;

		protected override ref int? GetRef(Playable entity)
		{
			if (entity is Character c)
				return ref c._modifiedATK;
			// Non-characters keep ATK in tags (ATK.Apply routes there); a stale removal or a SET aura reaching the
			// numeric slot is a no-op, so hand back an empty scratch value instead of throwing mid-resolution.
			_nonCharacterSlot = null;
			return ref _nonCharacterSlot;
		}

		[ThreadStatic]
		private static int? _nonCharacterSlot;

		protected override int GetCardValue(Playable entity)
		{
			return entity.Card.ATK;
		}

		protected override ref int GetAuraRef(AuraEffects auraEffects)
		{
            // Grow only for an actual weapon Attack aura; old games/decoded arrays retain their original size.
            if (auraEffects.Type == CardType.WEAPON && auraEffects._data.Length <= 3) Array.Resize(ref auraEffects._data, 4);
			return ref auraEffects._data[3];
		}

		public override void Apply(Playable entity, EffectOperator @operator, int value)
		{
			if (@operator == EffectOperator.SET)
			{
				for (int i = entity.Game.OneTurnEffects.Count - 1; i >= 0; i--)
				{
					(int id, IEffect eff) = entity.Game.OneTurnEffects[i];
					if (id != entity.Id || !(eff is GenericEffect<ATK, Playable>)) continue;
					entity.Game.OneTurnEffects.RemoveAt(i);
				}
			}

			if (entity is Character)
				base.Apply(entity, @operator, value);
			else
				new Effect(Enums.GameTag.ATK, @operator, value).ApplyTo(entity);
		}

		public override void Remove(Playable entity, EffectOperator @operator, int value)
		{
			// Apply routes a non-character ATK (a weapon) into its ATK tag, so removal must mirror that; the
			// numeric slot has no weapon backing and would read the empty scratch slot, leaving a one-turn
			// weapon buff in place forever.
			if (entity is Character)
				base.Remove(entity, @operator, value);
			else if (@operator == EffectOperator.ADD || @operator == EffectOperator.SUB)
			{
				// Mirror Effect.ApplyTo's ADD/SUB, which write the raw base tag. The entity indexer adds the
				// active weapon aura and floors at zero, so routing removal through it would bake the aura
				// into base ATK and mangle a buff that saturated at an int bound. Effect.RemoveFrom gets the
				// same math wrong for plain weapons, so do both halves here: tag math and the setter mirror.
				EffectOperator inverse = @operator == EffectOperator.ADD ? EffectOperator.SUB : EffectOperator.ADD;
				entity.NativeTags[GameTag.ATK] = Actions.AttributeArithmetic.Apply(
					entity.GetNativeGameTag(GameTag.ATK), inverse, value);
				Actions.InfinityRules.WeaponModified(entity, inverse, value);
			}
			else
				new Effect(Enums.GameTag.ATK, @operator, value).RemoveFrom(entity);
		}

		public override void ApplyAura(Playable entity, EffectOperator @operator, int value)
		{
			// An ATK aura has a slot only on characters and weapons; a spell or Location's AuraEffects has no
			// ATK index, so skip instead of indexing past it.
			if (entity is Character || entity is Weapon)
				base.ApplyAura(entity, @operator, value);
		}

		public override void RemoveAura(Playable entity, EffectOperator @operator, int value)
		{
			// Symmetric with ApplyAura: an aura that never landed also has nothing to remove.
			if (entity is Character || entity is Weapon)
				base.RemoveAura(entity, @operator, value);
		}

		//public override void ApplyAura(Playable entity, EffectOperator @operator, int value)
		//{
		//	if (entity is Weapon)
		//		entity = entity.Controller.Hero;

		//	base.ApplyAura(entity, @operator, value);
		//}

		//public override void RemoveAura(Playable entity, EffectOperator @operator, int value)
		//{
		//	if (entity is Weapon)
		//		entity = entity.Controller.Hero;

		//	base.RemoveAura(entity, @operator, value);
		//}
	}

	internal class Health : SelfContainedIntAttr<Health, Character>
	{
		public override GameTag Tag => GameTag.HEALTH;

		protected override ref int? GetRef(Character entity)
		{
			return ref entity._modifiedHealth;
		}

		protected override int GetCardValue(Character entity)
		{
			return entity.Card.Health;
		}

		protected override ref int GetAuraRef(AuraEffects auraEffects)
		{
			return ref auraEffects._data[4];
		}

		public override void Apply(Character entity, EffectOperator @operator, int value)
		{
			if (@operator == EffectOperator.SET)
			{
				if (entity is Hero h)
				{
					int hbh = h.BaseHealth;
					if (hbh > value)
						h.Damage = hbh - value;
					else
						h.Health = value;
					return;
				}

				if (entity is Minion m)
				{
					m.Health = value;
					return;
				}
			}

			int oldHealth=entity is Hero && ReferenceEquals(entity.Controller.Hero,entity)?entity.Health:0;
			base.Apply(entity, @operator, value);
			entity.Game.Facts.HealthSet(entity,oldHealth);
		}

        public override void Remove(Character entity,EffectOperator @operator,int value)
        {
            if(!entity._modifiedHealth.HasValue) return;
            int oldHealth=entity is Hero && ReferenceEquals(entity.Controller.Hero,entity)?entity.Health:0;
            base.Remove(entity,@operator,value);
            entity.Game.Facts.HealthSet(entity,oldHealth);
        }

		public override void RemoveAura(Character entity, EffectOperator @operator, int value)
		{
			base.RemoveAura(entity, @operator, value);

			if (@operator == EffectOperator.ADD)
				entity.Damage -= value;
		}
	}

	internal class Stealth : SelfContainedBoolAttr<Stealth, Character>
	{
		public override GameTag Tag => GameTag.STEALTH;

		protected override ref bool? GetRef(Character entity)
		{
			return ref entity._modifiedStealth;
		}

		protected override ref int GetAuraRef(AuraEffects auraEffects)
		{
			// A minion-only slot; heroes keep their printed Stealth only.
			if (auraEffects.Type != CardType.MINION) throw new NotImplementedException();
			return ref auraEffects.StealthSlot;
		}
	}

	internal class Taunt : SelfContainedBoolAttr<Taunt, Minion>
	{
		public override GameTag Tag => GameTag.TAUNT;

		protected override ref bool? GetRef(Minion entity)
		{
			return ref entity._modifiedTaunt;
		}

		protected override ref int GetAuraRef(AuraEffects auraEffects)
		{
			return ref auraEffects._data[6];
		}
	}

	internal class CantBeTargetedBySpells : SelfContainedBoolAttr<CantBeTargetedBySpells, Character>
	{
		public override GameTag Tag => GameTag.CANT_BE_TARGETED_BY_SPELLS;

		protected override ref int GetAuraRef(AuraEffects auraEffects)
		{
			return ref auraEffects._data[2];
		}

		protected override ref bool? GetRef(Character entity)
		{
			return ref entity._modifiedCantBeTargetedBySpells;
		}
	}
}
