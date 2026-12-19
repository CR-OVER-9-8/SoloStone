using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
#if ENGINE_SOURCE
using SabberStoneCore.Actions;
using SabberStoneCore.Model;
#endif
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineGame = SabberStoneCore.Model.Game;
using EngineZone = SabberStoneCore.Enums.Zone;

public static class NpcConcession
{
    public const double DefaultTiltConcessionChance = 0.06;

    public static double TiltConcessionChance(Personality personality)
    {
        if (personality == null || personality.ConcessionWillingness <= 0 || personality.Emotes?.Rules == null) return 0;
        var rules = personality.Emotes.Rules;
        return rules.Any(r => r.Emote == "Threaten") && rules.Any(r => r.Mock) ? DefaultTiltConcessionChance : 0;
    }

    public static bool ShouldTiltConcede(EngineGame game, int botPlayerId, NpcProfile profile, string matchId,
        int publicEventIndex, bool usefulSequenceFinished, bool humanBigTurn, bool botLethalFound, int maxNodes = 32)
    {
        if (!usefulSequenceFinished || !humanBigTurn || botLethalFound || game == null || profile == null) return false;
        double chance = TiltConcessionChance(profile.Personality);
        return chance > 0 && game.Turn >= Math.Max(12, profile.Personality.ConcedeFromTurn)
            && MatchRecorder.PersonalityRoll(profile.Version, matchId, publicEventIndex, "tilt-concede") < chance
            && IsTiltBlowout(game, botPlayerId, maxNodes);
    }

    public static bool ShouldConcede(EngineGame game, int botPlayerId, NpcProfile profile, string matchId,
        int publicEventIndex, bool usefulSequenceFinished, int maxNodes = 32)
    {
        return usefulSequenceFinished && game != null && profile != null && game.Turn >= Math.Max(8, profile.Personality.ConcedeFromTurn)
            && MatchRecorder.PersonalityRoll(profile.Version, matchId, publicEventIndex, "concede") < profile.Personality.ConcessionWillingness
            && IsClearLoss(game, botPlayerId, maxNodes);
    }

    public static bool IsClearLoss(EngineGame game, int botPlayerId, int maxNodes = 32) =>
        ProvesPublicBoardLethal(game, botPlayerId, maxNodes) || ProvesExhaustedLoss(game, botPlayerId, maxNodes);

    public static bool IsTiltBlowout(EngineGame game, int botPlayerId, int maxNodes = 32)
    {
#if ENGINE_SOURCE
        var bot = CurrentBot(game, botPlayerId, maxNodes);
        if (bot == null || bot.SecretZone.OccupiedSecretSlots != 0 || bot.BoardZone.SlotCount != 0
            || bot.Hero.Weapon != null || bot.HandZone.Count > 2 || HasPendingBotHandDiscard(bot)
            || HasStealth(bot.Hero) || bot.Hero.IsImmune || HasDivineShield(bot.Hero)
            || bot.Hero[GameTag.HEALTH_MINIMUM] > 0 || bot.Hero[GameTag.CANT_BE_ATTACKED] != 0
            || HasIncomingDamageModifier(bot.Hero) || HasUnsafeSideEffects(bot)) return false;

        var human = bot == game.Player1 ? game.Player2 : game.Player1;
        long botHp = EffectiveHealth(bot.Hero);
        long humanHp = EffectiveHealth(human.Hero);
        if (humanHp < 15 || human.SecretZone.OccupiedSecretSlots != 0
            || HasPossibleDrawHazards(human) || HasUnsafeSideEffects(human)
            || human.Hero.Weapon is Weapon weapon && HasUnsafeEntityEffects(weapon, false)
            || human.BoardZone.SlotCount > maxNodes) return false;
        humanHp -= PossibleCurseDamage(bot, human);
        if (humanHp < 15) return false;
        if (human.DeckZone.Count == 0 && (HasIncomingDamageModifier(human.Hero) || HasOutgoingDamageModifier(human.Hero)
            || humanHp < ((long)human.Hero.Fatigue + 1) * 3 + 6)) return false;

        // Dormant minions can still have effects at the turn boundary.
        if (human.BoardZone.Any(minion => HasUnsafeEntityEffects(minion, false))
            || human.BoardZone.GetLocations().Any(location => HasUnsafeEntityEffects(location, true))) return false;

        int humanBoardCount = 0;
        long humanBoardAttack = 0;
        foreach (var minion in human.BoardZone.Interactable)
        {
            minion.PeekStats(out int attack, out int maxHealth, out int damage);
            int health = maxHealth - damage;
            if (health > 0 && !minion.ToBeDestroyed) humanBoardCount++;
            if (CanAttackNextTurn(minion, attack, health) && CanHitHero(minion)
                && !HasOutgoingDamageModifier(minion) && !HasUnmodelledCombat(minion))
                humanBoardAttack += (long)attack * AttackCount(minion);
        }
        return humanBoardCount >= 2 && humanBoardAttack >= 10
            && (botHp <= 15 && humanBoardAttack >= botHp - 4 || humanHp - botHp >= 10 && humanBoardAttack >= 12);
#else
        return false;
#endif
    }

    public static bool ProvesPublicBoardLethal(EngineGame game, int botPlayerId, int maxNodes = 32)
    {
#if ENGINE_SOURCE
        var bot = CurrentBot(game, botPlayerId, maxNodes);
        if (bot == null) return false;
        var human = bot == game.Player1 ? game.Player2 : game.Player1;
        if (bot.SecretZone.OccupiedSecretSlots != 0 || human.SecretZone.OccupiedSecretSlots != 0
            || HasPossibleDrawHazards(human) || HasPendingBotHandDiscard(bot)) return false;
        long curseDamage = PossibleCurseDamage(bot, human);
        long fatigueDamage = human.DeckZone.Count == 0 ? (long)human.Hero.Fatigue + 1 : 0;
        if (!human.Hero.IsImmune && (curseDamage > 0 || fatigueDamage > 0)
            && (HasIncomingDamageModifier(human.Hero) || HasOutgoingDamageModifier(human.Hero)
                || EffectiveHealth(human.Hero) <= curseDamage + fatigueDamage)) return false;
        if (HasUnsafeSideEffects(bot) || HasUnsafeSideEffects(human)) return false;

        // The weapon contributes attack now and is sheathed on the human turn. Other hero attack can retaliate.
        bot.Hero.PeekStats(out int unarmedAttack, out _, out _);
        if (HasStealth(bot.Hero) || bot.Hero.IsImmune || HasDivineShield(bot.Hero)
            || unarmedAttack > 0
            || bot.Hero[GameTag.HEALTH_MINIMUM] > 0 || bot.Hero[GameTag.CANT_BE_ATTACKED] != 0
            || HasIncomingDamageModifier(bot.Hero)) return false;
        if (bot.Hero.Weapon is Weapon botWeapon && (HasUnsafeEntityEffects(botWeapon, true)
            || botWeapon[CombatRules.HalveHeroDamage] != 0 || botWeapon[CombatRules.ReplaceHeroDamage] != 0)) return false;

        var weapon = human.Hero.Weapon;
        if (weapon != null && HasWeaponTurnEffects(weapon)) return false;
        long weaponFaceDamage = WeaponFaceDamage(human.Hero, weapon);

        foreach (var minion in bot.BoardZone)
        {
            if (HasUnsafeEntityEffects(minion, true) || HasUnmodelledCombat(minion) || ProvidesBoardDamageModifier(minion)
                || !minion.IsSilenced && (minion.Card.Id == "LOE_119" || minion.Card.Id == "AT_124"
                    || minion.Card.ColossalAppendageIds?.Count > 0
                    || minion[GameTag.DEATHRATTLE] != 0)) return false;
        }
        if (bot.BoardZone.GetLocations().Any(location => HasUnsafeEntityEffects(location, true))
            || human.BoardZone.GetLocations().Any(location => HasUnsafeEntityEffects(location, true))) return false;
        var defenders = new List<Defender>();
        foreach (var minion in bot.BoardZone.Interactable)
        {
            if (!minion.HasTaunt || HasStealth(minion) || minion.IsImmune) continue;
            minion.PeekStats(out int attack, out int maxHealth, out int damage);
            int health = maxHealth - damage;
            if (minion[GameTag.CANT_BE_ATTACKED] != 0 || HasIncomingDamageModifier(minion)
                || minion[GameTag.HEALTH_MINIMUM] > 0 || HasOutgoingDamageModifier(minion)
                || minion.HasLifeSteal || health <= 0) return false;

            var defender = new Defender
            {
                Health = health, Attack = Math.Max(0, attack), DivineShield = minion.HasDivineShield,
                Poisonous = minion.Poisonous, Freezes = minion.Freeze
            };
            if (minion[GameTag.REBORN] != 0 && minion[GameTag.HAS_BEEN_REBORN] == 0)
            {
                // Reborn uses the original card at one health, including its original keywords.
                var card = minion.Card;
                if (HasUnsafePower(card.Power, true) || card[GameTag.LIFESTEAL] != 0 || card.Id == "CAP_800"
                    || card.ColossalAppendageIds?.Count > 0
                    || bot.AppliedEnchantments?.Count > 0
                    || bot.BoardZone.Any(m => !m.IsSilenced && (m.Card.Id == "CORE_DAL_575" || m.Card.Id == "DAL_575"))
                    || minion.AppliedEnchantments?.Any(e => e.Card.Id == "CAP_800e" || e.Card.Id == "EDR_100t9e") == true)
                    return false;
                if (card.Taunt && !card.Stealth && !card.Untouchable)
                {
                    defender.Reborn = true;
                    defender.RebornAttack = Math.Max(0, card.ATK);
                    defender.RebornShield = card.DivineShield;
                    defender.RebornPoisonous = card.Poisonous;
                    defender.RebornFreezes = card.Freeze;
                }
            }
            defenders.Add(defender);
        }

        int nodes = 0;
        var attackers = new List<Attacker>();
        foreach (var minion in human.BoardZone)
        {
            if (++nodes > maxNodes || HasUnsafeAttackerEffects(minion)) return false;
            minion.PeekStats(out int attack, out int maxHealth, out int damage);
            int health = maxHealth - damage;
            if (!CanAttackNextTurn(minion, attack, health)) continue;
            attackers.Add(new Attacker
            {
                Attack = attack, Health = health, DivineShield = minion.HasDivineShield,
                Poisonous = minion.Poisonous,
                // Both copies carry the marker. Which copy dies on damage is private.
                DiesOnDamage = minion.AppliedEnchantments?.Any(e => e.Card.Id == "EDR_780e1") == true,
                Immune = minion.IsImmune || minion[GameTag.IMMUNE_WHILE_ATTACKING] > 0,
                Attacks = AttackCount(minion), CanHitHero = CanHitHero(minion),
                CanTrade = !HasDeathrattle(minion) && !HasIncomingDamageModifier(minion) && minion[GameTag.HEALTH_MINIMUM] <= 0
            });
        }

        long targetDamage = EffectiveHealth(bot.Hero) - weaponFaceDamage;
        if (defenders.Count == 0) return attackers.Sum(attacker => attacker.FaceDamage) >= targetDamage;
        // Killing a Taunt on a full bot board frees a slot that can release a deferred summon (e.g. Warptooth).
        if (bot.BoardZone.IsFull && HasPendingBotSummon(bot)) return false;

        long combatBudget = (long)maxNodes * 4;
        return CanClearTaunts(attackers.ToArray(), defenders.ToArray(), targetDamage, ref combatBudget);
#else
        return false;
#endif
    }

    public static bool ProvesExhaustedLoss(EngineGame game, int botPlayerId, int maxNodes = 32)
    {
#if ENGINE_SOURCE
        var bot = CurrentBot(game, botPlayerId, maxNodes);
        if (bot == null || bot.HandZone.Count != 0 || bot.DeckZone.Count != 0 || bot.SecretZone.OccupiedSecretSlots != 0
            || bot.BoardZone.Count != 0 || bot.Hero.Weapon != null) return false;
        if (bot.BoardZone.GetLocations().Length != 0
            || BossRules.DrawsNothing(bot)) return false;
        var hero = bot.Hero;
        if (hero.Card.Id.Length != 7 || !hero.Card.Id.StartsWith("HERO_", StringComparison.Ordinal)
            || !HasBasicHeroPower(hero)
            || hero.IsImmune || HasDivineShield(hero) || hero[GameTag.HEALTH_MINIMUM] > 0
            || HasIncomingDamageModifier(hero) || HasOutgoingDamageModifier(hero)
            || HasOutgoingDamageModifier(hero.HeroPower) || HasUnsafeSideEffects(bot)) return false;

        var human = bot == game.Player1 ? game.Player2 : game.Player1;
        long humanHp = EffectiveHealth(human.Hero);
        long botHp = EffectiveHealth(hero);
        long nextBotFatigue = (long)hero.Fatigue + 1;
        long nextHumanFatigue = (long)human.Hero.Fatigue + 1;
        int humanDeckRemaining = human.DeckZone.Count;
        bool humanDeckWasEmpty = humanDeckRemaining == 0;
        if (humanHp < 10 || human.SecretZone.OccupiedSecretSlots != 0
            || HasPossibleDrawHazards(human) || HasUnsafeSideEffects(human)
            || human.Hero.Weapon is Weapon weapon && (HasWeaponTurnEffects(weapon) || HasUnsafeWeaponEffects(weapon))
            || HasIncomingDamageModifier(human.Hero) || HasOutgoingDamageModifier(human.Hero)) return false;
        long curseDamage = PossibleCurseDamage(bot, human);
        if (humanHp <= curseDamage || humanDeckWasEmpty && humanHp - curseDamage < nextHumanFatigue * 3 + 6)
            return false;

        int nodes = 0;
        foreach (var location in human.BoardZone.GetLocations())
            if (++nodes > maxNodes || HasUnsafeEntityEffects(location, true)) return false;
        long humanPublicAttack = 0;
        foreach (var minion in human.BoardZone)
        {
            if (++nodes > maxNodes || HasUnsafeAttackerEffects(minion) || HasDeathrattle(minion)
                || minion[GameTag.DEATHRATTLE] != 0 && !minion.IsSilenced) return false;
            minion.PeekStats(out int attack, out int maxHealth, out int damage);
            if (CanAttackNextTurn(minion, attack, maxHealth - damage) && CanHitHero(minion))
                humanPublicAttack += (long)attack * AttackCount(minion);
        }
        if (botHp <= nextBotFatigue) return true;

        bool boardPressure = humanPublicAttack >= 6 && (botHp <= 15 || humanHp >= botHp);
        bool cardLead = (long)humanDeckRemaining + human.HandZone.Count >= 4
            && botHp <= nextBotFatigue * 2 + 2 && humanHp >= botHp + 8;
        if (!humanDeckWasEmpty && !boardPressure && !cardLead) return false;

        hero.PeekStats(out int unarmedAttack, out _, out _);
        // Verify resource leads without relying on board damage. An empty-deck proof can use the first swing.
        if (!humanDeckWasEmpty || unarmedAttack > 0 || HasStealth(hero) || hero[GameTag.CANT_BE_ATTACKED] != 0)
            humanPublicAttack = 0;
        var heroClass = hero.Card.Class;
        bool priestCanHeal = heroClass == CardClass.PRIEST && !bot.RestoreToDamage
            && bot.AppliedEnchantments?.Any(e => e.Card.Id == "CATA_301e") != true;
        bool recoveryOnly = heroClass == CardClass.WARRIOR || priestCanHeal;
        int recovery = priestCanHeal ? HealingRules.Amount(hero.HeroPower, 2)
            : heroClass == CardClass.WARRIOR ? 2 : heroClass == CardClass.DRUID ? 1 : 0;
        int powerDamage = recoveryOnly ? 0
            : heroClass == CardClass.PRIEST ? Math.Max(2, HealingRules.Amount(hero.HeroPower, 2)) : 2;
        for (int botTurns = 0; nodes < maxNodes; nodes++, botTurns++)
        {
            humanHp -= curseDamage;
            if (humanDeckRemaining > 0) humanDeckRemaining--;
            else humanHp -= nextHumanFatigue++;
            if (humanHp <= 0) return false;
            botHp -= humanPublicAttack;
            if (botHp <= 0 || (botHp -= nextBotFatigue++) <= 0) return true;
            if (unarmedAttack > 0 || humanDeckWasEmpty && !recoveryOnly) return false;
            botHp += recovery;
            // Reinforce can accumulate one attacker per prior bot turn, up to a full board.
            humanHp -= heroClass == CardClass.PALADIN ? Math.Max(powerDamage, Math.Min(botTurns, 7)) : powerDamage;
            humanPublicAttack = 0;
        }
        return false;
#else
        return false;
#endif
    }

#if ENGINE_SOURCE
    private const GameTag ShieldAura = (GameTag)31414;
    private static readonly FieldInfo ModifiedStealth = typeof(Character).GetField("_modifiedStealth",
        BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo EnchantmentTargetId = typeof(Enchantment).GetField("_targetId",
        BindingFlags.Instance | BindingFlags.NonPublic);

    private static Controller CurrentBot(EngineGame game, int botPlayerId, int maxNodes)
    {
        if (game == null || game.State == State.COMPLETE || game.Step != Step.MAIN_ACTION || maxNodes <= 0
            || ModifiedStealth == null || EnchantmentTargetId == null) return null;
        var bot = game.Player1.PlayerId == botPlayerId ? game.Player1 : game.Player2.PlayerId == botPlayerId ? game.Player2 : null;
        if (bot == null || game.CurrentPlayer != bot) return null;
        var human = bot == game.Player1 ? game.Player2 : game.Player1;
        if (bot.Choice != null || human.Choice != null
            || ReadHealth(bot.Hero) <= 0 || ReadHealth(human.Hero) <= 0
            || bot.NumTurnsLeft > 1 || bot.TemporusFlag || human.TemporusFlag) return null;
        if (TurnQueueRules.Active(game) || BossRules.CanSwapPartner(bot) || BossRules.CanSwapPartner(human)) return null;
        return bot;
    }

    private static bool HasPendingBotHandDiscard(Controller bot) => bot.HandZone.Any(card =>
        TemporaryRules.IsTemporary(card) || HandTimelineRules.IsBurning(card));

    private static bool HasPendingBotSummon(Controller bot) =>
        bot.DeckZone.Count > 0 || bot.HandZone.Any(card => card[SwapRules.PendingSummon] != 0);

    private static bool HasPossibleDrawHazards(Controller human)
    {
        if (human.DeckZone.Count == 0) return false;
        // Assumes starting decks contain no unannounced on-draw self-damage cards (e.g. GVG_007/AT_130, outside the
        // admitted pools); overdraws (IMPFERNAL!) and post-turn-start insertions into the human deck are guarded below.
        // Overdrawing an unknown card from a nonempty deck can burn IMPFERNAL! (3 damage to all characters).
        if (human.HandZone.IsFull) return true;
        // The fair history projection retains deck destinations and zone entries without hidden identities.
        // Ignore pre-turn setup/Start-of-Game shuffles (e.g. Chainbreaker Hogger); treat any in-game
        // insertion into the human deck as unresolved while cards remain. Records avoids initializing the query index.
        bool turnStarted = false;
        foreach (var fact in human.Game.HistoryFacts.Records)
        {
            if (!turnStarted)
            {
                turnStarted = fact is TurnStartedFact;
                continue;
            }
            if (fact is ShuffleOperationFact shuffle && shuffle.DestinationControllerId == human.Id
                || fact is ResidenceChangedFact entry && entry.Zone == EngineZone.DECK && entry.Entered && entry.ControllerId == human.Id)
                return true;
        }
        return false;
    }

    private static long PossibleCurseDamage(Controller bot, Controller human)
    {
        int handCount = human.HandZone.Count;
        if (handCount == 0 || human.Hero.IsImmune) return 0;
        // Once Curse of Rafaam / Cursed! enters a match, copy/transform/shuffle/transfer effects (Chameleos,
        // Shadow of Demise, Azalina, Finley, Dead Man's Hand, Soulwarden, Cho) can populate any human hand slot
        // without revealing hand identities. Conservatively bound turn-start curse damage by 2 * handCount.
        if (bot.HandZone.Any(card => card.Card.Id == "LOE_007t")) return 2L * handCount;
        int rafaam = Cards.FromId("LOE_007").AssetId;
        int cursed = Cards.FromId("LOE_007t").AssetId;
        // Only inspect publicly observable facts (plus bot-received Cursed! transfers) so live and fair-projected
        // histories stay identical and unrevealed transfers to the human never leak deck/hand identities.
        foreach (var fact in human.Game.HistoryFacts.Records)
            if (fact is HistoryCardFact card && card.DefinitionKnown
                && (card is CardPlayedFact || card is SpellCastFact || card is CardDiscardedFact
                    || card is CardTransferredFact && card.ControllerId == bot.Id && card.DbfId == cursed)
                && (card.DbfId == rafaam || card.DbfId == cursed))
                return 2L * handCount;
        return 0;
    }

    private static bool HasBasicHeroPower(Hero hero)
    {
        if (hero.HeroPower == null || hero.Controller.SecondaryHeroPower != null) return false;
        var power = hero.HeroPower.Card;
        int basePower = hero.Card[GameTag.HERO_POWER];
        // The exact modern base ID can coexist with a legacy power in the base hero's definition.
        return basePower > 0 && power.AssetId == basePower || power.Id == hero.Card.Id + "bp";
    }

    // Effects can change the stealth override without updating NativeTags.
    private static bool HasStealth(Character entity) => (bool?)ModifiedStealth.GetValue(entity) ?? entity.Card.Stealth;

    private static int ReadHealth(Character entity)
    {
        entity.PeekStats(out _, out int maxHealth, out int damage);
        return maxHealth - damage;
    }

    private static long EffectiveHealth(Hero hero) => (long)ReadHealth(hero) + hero.Armor;
    private static bool HasDivineShield(Hero hero) => hero.HasDivineShield || hero[GameTag.DIVINE_SHIELD] != 0;

    private static bool CanAttackNextTurn(Minion minion, int attack, int health) =>
        !minion.Untouchable && minion[GameTag.UNTOUCHABLE] == 0 && minion[GameTag.DORMANT] == 0
        && !minion.IsFrozen && !minion.CantAttack && minion[GameTag.CANT_ATTACK] == 0
        && attack > 0 && health > 0 && !minion.ToBeDestroyed && !OldGodRules.BlocksAttack(minion);

    private static bool CanHitHero(Minion minion) => minion[GameTag.CANNOT_ATTACK_HEROES] == 0;
    private static int AttackCount(Minion minion) => minion[GameTag.MEGA_WINDFURY] > 0 ? 4 : minion.HasWindfury ? 2 : 1;

    private static bool HasDeathrattle(Minion minion) => !minion.IsSilenced
        && (minion.HasDeathrattle || minion.Card.Power?.DeathrattleTask != null)
        || minion.AppliedEnchantments?.Any(e => e.Card.Power?.DeathrattleTask != null) == true;

    private static bool HasUnsafeAttackerEffects(Minion minion) =>
        HasUnsafeEntityEffects(minion, false) || HasOutgoingDamageModifier(minion) || HasUnmodelledCombat(minion);

    private static bool ProvidesBoardDamageModifier(Minion minion) => !minion.IsSilenced && !minion.Untouchable
        && (minion[CombatRules.BonusRace] > 0 || minion[CombatRules.DoubleRace] > 0);

    private static bool HasUnmodelledCombat(Minion minion) =>
        minion[GameTag.FORGETFUL] != 0 || minion[ShieldAura] != 0
        || !minion.IsSilenced && (minion.Card.Id == "TID_712" || minion.Card.Id == "JAIL_443");

    private static bool HasUnsafeSideEffects(Controller player) =>
        // Persistent controller enchantments carry rest-of-game rules (resurrection, scheduled returns, entry setters)
        // often outside their Card.Power; only an empty JAIL_509e draw backlog is inert.
        player.AppliedEnchantments?.Any(e => e.Card.Id != "JAIL_509e" || e[GameTag.TAG_SCRIPT_DATA_NUM_2] > 0) == true
        || HasUnsafeEntityEffects(player, true) || HasUnsafeEntityEffects(player.Hero, true)
        || player.SecondaryHeroPower != null
        || player.Hero.HeroPower != null && HasUnsafeEntityEffects(player.Hero.HeroPower, true);

    private static bool HasUnsafeEntityEffects(EngineEntity entity, bool includeDeathrattle)
    {
        if (entity.AppliedEnchantments?.Any(e => e.ActivatedTrigger != null || e.OngoingEffect != null
            || HasUnsafePower(e.Card?.Power, includeDeathrattle)) == true) return true;
        // End-of-turn expiry can change stats or keywords before the first attack. Read _targetId without hydrating _target.
        if (entity.Game.OneTurnEffects.Any(effect => effect.entityId == entity.Id)
            || entity.Game.OneTurnEffectEnchantments.Any(e => (int)EnchantmentTargetId.GetValue(e) == entity.Id)) return true;
        if (entity is Character character && character.IsSilenced) return false;
        return HasUnsafePower(entity.Card?.Power, includeDeathrattle)
            || entity is IPlayable playable && (playable.ActivatedTrigger != null || playable.OngoingEffect != null);
    }

    private static bool HasUnsafePower(Power power, bool includeDeathrattle) => power != null
        && (power.Trigger != null || power.Aura != null || power.OverkillTask != null
            || includeDeathrattle && power.DeathrattleTask != null);

    private static bool IsTurnTrigger(TriggerType? trigger) =>
        trigger == TriggerType.TURN_START || trigger == TriggerType.TURN_END || trigger == TriggerType.MULTITRIGGER;

    private static bool HasUnsafeWeaponEffects(Weapon weapon) =>
        weapon.Card.Id == "BE_000" || weapon[CombatRules.HalveHeroDamage] != 0 || weapon[CombatRules.ReplaceHeroDamage] != 0
        || HasUnsafeEntityEffects(weapon, true);

    private static bool HasWeaponTurnEffects(Weapon weapon)
    {
        var power = weapon.Card?.Power;
        return power?.Aura != null || weapon.OngoingEffect != null || IsTurnTrigger(power?.Trigger?.Type)
            || IsTurnTrigger(weapon.ActivatedTrigger?.Type)
            || weapon.AppliedEnchantments?.Any(e => e.OngoingEffect != null || e.Card.Power?.Aura != null
                || IsTurnTrigger(e.ActivatedTrigger?.Type) || IsTurnTrigger(e.Card.Power?.Trigger?.Type)) == true;
    }

    private static long WeaponFaceDamage(Hero hero, Weapon weapon)
    {
        if (weapon == null || HasUnsafeWeaponEffects(weapon)
            || weapon.Durability <= 0 || weapon.AttackDamage <= 0
            || hero.IsFrozen || hero.CantAttack || hero[GameTag.CANT_ATTACK] != 0
            || hero.CantAttackHeroes || hero[GameTag.CANNOT_ATTACK_HEROES] != 0
            || HasOutgoingDamageModifier(hero) || HasOutgoingDamageModifier(weapon)) return 0;
        int attacks = weapon[GameTag.MEGA_WINDFURY] > 0 || hero[GameTag.MEGA_WINDFURY] > 0 ? 4
            : weapon.IsWindfury || hero.HasWindfury ? 2 : 1;
        return Math.Min(attacks, weapon.Durability) * (long)weapon.AttackDamage;
    }

    private static bool HasIncomingDamageModifier(EngineEntity entity) =>
        entity[GameTag.INCOMING_DAMAGE_CAP] > 0 || entity[GameTag.INCOMING_COMBAT_DAMAGE_CAP] > 0
        || HasAdjustment(entity, GameTag.INCOMING_DAMAGE_ADJUSTMENT)
        || HasAdjustment(entity, GameTag.INCOMING_COMBAT_DAMAGE_ADJUSTMENT)
        || HasMultiplier(entity, GameTag.INCOMING_DAMAGE_MULTIPLIER)
        || HasMultiplier(entity, GameTag.INCOMING_COMBAT_DAMAGE_MULTIPLIER)
        || entity[GameTag.MULTIPLY_HERO_DAMAGE] != 0;

    private static bool HasOutgoingDamageModifier(EngineEntity entity)
    {
        if (HasAdjustment(entity, GameTag.OUTGOING_DAMAGE_ADJUSTMENT) || HasAdjustment(entity, GameTag.OUTGOING_COMBAT_DAMAGE_ADJUSTMENT)
            || entity[GameTag.OUTGOING_DAMAGE_CAP] > 0 || entity[GameTag.OUTGOING_COMBAT_DAMAGE_CAP] > 0
            || HasMultiplier(entity, GameTag.OUTGOING_DAMAGE_MULTIPLIER) || HasMultiplier(entity, GameTag.OUTGOING_COMBAT_DAMAGE_MULTIPLIER)
            || entity[GameTag.CANT_DAMAGE] != 0) return true;
        for (int tag = 31360; tag <= 31366; tag++)
            if (entity[(GameTag)tag] != 0) return true;
        return false;
    }

    private static bool HasAdjustment(EngineEntity entity, GameTag tag) =>
        entity[tag] != 0 || entity.NativeTags.TryGetValue(tag, out int value) && value != 0;

    private static bool HasMultiplier(EngineEntity entity, GameTag tag) =>
        IsNonIdentityMultiplier(entity[tag]) || entity.NativeTags.TryGetValue(tag, out int value) && IsNonIdentityMultiplier(value);

    private static bool IsNonIdentityMultiplier(int value) => value != 0 && value != 1;

    private struct Attacker
    {
        public int Attack, Health, Attacks;
        public bool DivineShield, Poisonous, Immune, CanHitHero, CanTrade, DiesOnDamage;
        public long FaceDamage => CanHitHero ? (long)Attack * Attacks : 0;
    }

    private struct Defender
    {
        public int Health, Attack, RebornAttack;
        public bool DivineShield, Poisonous, Freezes, Reborn, RebornShield, RebornPoisonous, RebornFreezes;
        public int MinimumHits => Health <= 0 ? 0 : 1 + (DivineShield ? 1 : 0) + (Reborn ? RebornShield ? 2 : 1 : 0);
    }

    private static bool CanClearTaunts(Attacker[] attackers, Defender[] defenders, long targetDamage, ref long budget)
    {
        if (budget <= 0) return false;
        budget--;
        long faceDamage = 0;
        int tradeAttacks = 0;
        foreach (var attacker in attackers)
        {
            faceDamage += attacker.FaceDamage;
            if (attacker.CanTrade) tradeAttacks += attacker.Attacks;
        }
        if (faceDamage < targetDamage) return false;
        int minimumHits = defenders.Sum(defender => defender.MinimumHits);
        if (minimumHits == 0) return true;
        if (tradeAttacks < minimumHits) return false;

        var tried = new HashSet<Attacker>();
        for (int a = 0; a < attackers.Length && budget > 0; a++)
        {
            var attacker = attackers[a];
            if (attacker.Attacks == 0 || !attacker.CanTrade || !tried.Add(attacker)) continue;
            for (int d = 0; d < defenders.Length && budget > 0; d++)
            {
                var defender = defenders[d];
                if (defender.Health <= 0) continue;
                Trade(attacker, defender, out attackers[a], out defenders[d]);
                if (CanClearTaunts(attackers, defenders, targetDamage, ref budget)) return true;
                attackers[a] = attacker;
                defenders[d] = defender;
            }
        }
        return false;
    }

    private static void Trade(Attacker attacker, Defender defender, out Attacker afterAttack, out Defender afterDefense)
    {
        afterAttack = attacker;
        afterAttack.Attacks--;
        if (!attacker.Immune && defender.Attack > 0)
        {
            if (attacker.DivineShield) afterAttack.DivineShield = false;
            else
            {
                afterAttack.Health -= defender.Attack;
                if (defender.Poisonous || defender.Freezes || attacker.DiesOnDamage || afterAttack.Health <= 0)
                    afterAttack.Attacks = 0;
            }
        }

        afterDefense = defender;
        if (defender.DivineShield) afterDefense.DivineShield = false;
        else
        {
            afterDefense.Health = attacker.Poisonous ? 0 : defender.Health - attacker.Attack;
            if (afterDefense.Health <= 0 && defender.Reborn)
                afterDefense = new Defender { Health = 1, Attack = defender.RebornAttack,
                    DivineShield = defender.RebornShield, Poisonous = defender.RebornPoisonous, Freezes = defender.RebornFreezes };
        }
    }
#endif
}
