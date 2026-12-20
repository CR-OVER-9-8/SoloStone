using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    public static class CombatRules
    {
        public const GameTag BonusRace = (GameTag)31360;
        public const GameTag BonusAmount = (GameTag)31361;
        public const GameTag DoubleRace = (GameTag)31362;
        public const GameTag OwnerTurnOnly = (GameTag)31364;
        public const GameTag IgnoreTauntAura = (GameTag)31365;
        public const GameTag Cleave = (GameTag)31366;
        public const GameTag ReplaceHeroDamage = (GameTag)31367;
        internal const GameTag DeathPasses = (GameTag)31368;
        internal const GameTag PreparationDepth = (GameTag)31369;
        public const GameTag HalveHeroDamage = (GameTag)31370;
        internal const GameTag PreventHeroDamage = (GameTag)31371;
        internal const GameTag AttackEntryDepth = (GameTag)31373;
        // Unnamed client tag. The card data puts it on Fyrakk the Blazing, Captain Crowley, Tortolla, The Great Dracorex, Razidir and
        // some spells and locations; its meaning is unknown and it is not fire immunity, so no rule reads it. Silence still clears it.
        public const GameTag Tag4128 = (GameTag)4128;
        public static bool IsInternalTag(GameTag tag) => (int)tag >= 31360 && (int)tag <= 31373;

        private static bool Active(Minion minion) => !minion.IsSilenced && !minion.Untouchable;
        public static bool IgnoresTaunt(ICharacter source) => IgnoresTaunt(source.Controller);
        public static bool IgnoresTaunt(Controller controller) => controller.BoardZone
            .Any(m => Active(m) && m[IgnoreTauntAura] > 0);

        // The client draws an enemy Taunt minion translucent when the opposing player entity carries IGNORE_TAUNT, so the
        // player tag mirrors IgnoresTaunt. Every aura update, so it flips in the block where the source enters or leaves.
        internal static void RefreshIgnoreTaunt(Game game)
        {
            foreach (var controller in new[] { game.Player1, game.Player2 })
            {
                int wanted = IgnoresTaunt(controller) ? 1 : 0;
                if (controller[GameTag.IGNORE_TAUNT] != wanted) controller[GameTag.IGNORE_TAUNT] = wanted;
            }
        }

        // A hero's weapon with Mega-Windfury (Dungeon Run's Vorpal Dagger) counts like its Windfury does.
        public static int AttackLimit(ICharacter source) => source[GameTag.MEGA_WINDFURY] > 0
            || source is Hero { Weapon: not null } hero && hero.Weapon[GameTag.MEGA_WINDFURY] > 0 ? 4 : source.HasWindfury ? 2 : 1;

        // An attack's own pre-hit spends its allowance if it kills the defender before contact.
        internal static void HitBeforeCombat(Game game, IPlayable source, int damage)
        {
            var attack = game.CurrentEventData;
            if (attack?.EventTarget is ICharacter defender && defender.TakeDamage(source, damage) > 0
                && defender.Health <= 0)
                attack.LethalPreAttackHit = true;
            game.DeathProcessingAndAuraUpdate();
        }

        // Fyrakk the Blazing: "Immune to Fire spells." It is his text, not a tag, so silence switches it off.
        public static bool PreventsFire(CardType sourceType, int school, ICharacter target) =>
            sourceType == CardType.SPELL && school == 2
            && target is Minion minion && minion.Card.AssetId == CardSets.Client.Sets.FyrakkTheBlazing.DbfId && !minion.IsSilenced;

        internal static int Outgoing(IPlayable source, int damage)
        {
            if (damage <= 0) return damage;
            long addition = source[GameTag.OUTGOING_DAMAGE_ADJUSTMENT];
            long multiplier = Math.Max(1, source[GameTag.OUTGOING_DAMAGE_MULTIPLIER]);
            foreach (var provider in source.Controller.BoardZone)
            {
                if (!Active(provider) || provider[OwnerTurnOnly] > 0 && source.Game.CurrentPlayer != source.Controller) continue;
                if (provider[BonusRace] > 0 && source.Card.IsRace((Race)provider[BonusRace])) addition += provider[BonusAmount];
                if (provider[DoubleRace] > 0 && source.Card.IsRace((Race)provider[DoubleRace])) multiplier = Math.Min(int.MaxValue, multiplier * 2);
            }
            return (int)Math.Min(int.MaxValue, Math.Min(int.MaxValue, Math.Max(0L, damage + addition)) * multiplier);
        }

        // Blur prevents the whole hit, including Armor, without granting Immune.
        internal static bool PreventsHeroDamage(Hero hero) =>
            hero?.AppliedEnchantments?.Any(e => e.Card[PreventHeroDamage] != 0) == true;

        // The prevention rides on the enchantment actor itself (no Enchant effects), so headless games must keep it.
        internal static bool RetainActor(Card card) => card[PreventHeroDamage] != 0;

        // Bolf redirects the remaining hit in PREDAMAGE. Leave its amount intact, regardless of the minions' play order.
        // Otherwise Animated Armor caps the whole hit, including the portion absorbed by Armor.
        internal static int CapHeroDamage(Hero target, int damage)
        {
            if (target == null || damage <= 1) return damage;
            if (target.Weapon != null && target.Weapon[HalveHeroDamage] > 0)
                damage = (int)(((long)damage + 1) / 2);
            if (damage <= 1) return damage;
            var board = target.Controller.BoardZone;
            return board.AnyInteractable(m => m.Card.Id == "LOE_119" && !m.IsSilenced && !m.IsDead)
                && !board.AnyInteractable(m => m.Card.Id == "AT_124" && m.ActivatedTrigger?.IsActive == true) ? 1 : damage;
        }

        internal static bool ReplaceDamage(Hero target, int damage)
        {
            var weapon = target?.Weapon;
            if (damage <= 0 || weapon == null || weapon.Durability <= 0 || weapon[GameTag.SILENCED] != 0
                || weapon[ReplaceHeroDamage] == 0) return false;
            weapon.Damage++;
            return true;
        }

        internal static Minion[] CleaveTargets(ICharacter source, ICharacter target)
        {
            bool cleaves = source[Cleave] != 0 || source is Hero hero && hero.Weapon != null && hero.Weapon[Cleave] != 0;
            if (!(target is Minion defender) || !cleaves || source[GameTag.SILENCED] > 0)
                return Array.Empty<Minion>();
            return defender.GetAdjacentMinions();
        }
    }
}
