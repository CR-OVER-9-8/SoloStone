using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

// Gates weapon durability loss visuals and graveyard destruction transitions during a hero's regular
// attack until the AttackSpellController finishes moving the hero back, without suppressing PowerTask.DoTask.
internal static class NativeWeaponDurabilityGate
{
    private const float LockTimeoutSeconds = 3.5f;

    private sealed class DeferredZoneTransition
    {
        public Card Card;
        public Zone TargetZone;
        public ZoneChange Change;
    }

    private sealed class BoundAttack
    {
        public AttackSpellController Controller;
        public int WeaponId;
        public Card WeaponCard;
        public PowerTaskList Origin;
        public int InitialDamage;
        public bool WaitingMoveBack;
        public bool Finished;
        public bool SawDamageMeta;
        public bool NativeMetaPassedThrough;
        public float ElapsedSeconds;
        public DeferredZoneTransition DeferredGraveyard;
    }

    [ThreadStatic]
    private static bool _inDeferredFlush;

    private static ManualLogSource _log;
    private static string _activeMatchId;
    private static bool _applicationPaused;
    private static bool _applicationFocused = true;
    private static float _lastTickTime = -1f;

    private static readonly Dictionary<AttackSpellController, BoundAttack> _attacksByController =
        new Dictionary<AttackSpellController, BoundAttack>();
    private static readonly Dictionary<int, List<BoundAttack>> _attacksByWeapon =
        new Dictionary<int, List<BoundAttack>>();

    private static readonly FieldInfo _attackTypeField =
        AccessTools.Field(typeof(AttackSpellController), "m_attackType");
    private static readonly MethodInfo _actorGetSpellMethod = FindActorSpellMethod("GetSpell");
    private static readonly MethodInfo _actorActivateBirthMethod = FindActorSpellMethod("ActivateSpellBirthState");
    private static readonly object _damageSpellType = ResolveDamageSpellType(_actorGetSpellMethod ?? _actorActivateBirthMethod);

    private static MethodInfo FindActorSpellMethod(string name)
    {
        foreach (MethodInfo m in typeof(Actor).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (m.Name != name) continue;
            ParameterInfo[] ps = m.GetParameters();
            if (ps.Length == 1 && ps[0].ParameterType.IsEnum && ps[0].ParameterType.Name == "SpellType")
                return m;
        }
        return null;
    }

    private static object ResolveDamageSpellType(MethodInfo m)
    {
        if (m == null) return null;
        try { return Enum.Parse(m.GetParameters()[0].ParameterType, "DAMAGE"); }
        catch { return null; }
    }

    internal static void Initialize(Harmony harmony, ManualLogSource log = null)
    {
        _log = log;
        Patch(harmony, AccessTools.Method(typeof(AttackSpellController), "AddPowerSourceAndTargets", new[] { typeof(PowerTaskList) }),
            "AttackSpellController.AddPowerSourceAndTargets", postfix: nameof(AfterAddPowerSourceAndTargets));
        Patch(harmony, AccessTools.Method(typeof(AttackSpellController), "OnProcessTaskList", Type.EmptyTypes),
            "AttackSpellController.OnProcessTaskList", prefix: nameof(BeforeProcessTaskList));
        Patch(harmony, AccessTools.Method(typeof(AttackSpellController), "MoveSourceHeroBack", new[] { typeof(Card) }),
            "AttackSpellController.MoveSourceHeroBack", prefix: nameof(BeforeMoveSourceHeroBack));
        Patch(harmony, AccessTools.Method(typeof(AttackSpellController), "OnHeroMoveBackFinished", Type.EmptyTypes),
            "AttackSpellController.OnHeroMoveBackFinished", postfix: nameof(AfterHeroMoveBackFinished));
        Patch(harmony, AccessTools.Method(typeof(AttackSpellController), "FinishEverything", Type.EmptyTypes),
            "AttackSpellController.FinishEverything", postfix: nameof(AfterFinishEverything));
        Patch(harmony, AccessTools.Method(typeof(SpellController), "OnFinished", Type.EmptyTypes),
            "SpellController.OnFinished", postfix: nameof(AfterSpellControllerFinished));
        Patch(harmony, AccessTools.Method(typeof(Card), "OnMetaData", new[] { typeof(Network.HistMetaData) }),
            "Card.OnMetaData", prefix: nameof(BeforeCardOnMetaData));
        Patch(harmony, AccessTools.Method(typeof(Card), "TransitionToZone", new[] { typeof(Zone), typeof(ZoneChange) }),
            "Card.TransitionToZone", prefix: nameof(BeforeCardTransitionToZone));
    }

    private static void Patch(Harmony harmony, MethodInfo target, string label, string prefix = null, string postfix = null)
    {
        if (target == null)
        {
            _log?.LogWarning("WEAPON_DURABILITY_GATE_MISSING_TARGET " + label);
            return;
        }
        harmony.Patch(target,
            prefix: prefix != null ? new HarmonyMethod(typeof(NativeWeaponDurabilityGate), prefix) : null,
            postfix: postfix != null ? new HarmonyMethod(typeof(NativeWeaponDurabilityGate), postfix) : null);
    }

    internal static void ApplicationPause(bool paused)
    {
        _applicationPaused = paused;
        _lastTickTime = -1f;
    }

    internal static void ApplicationFocus(bool focused)
    {
        _applicationFocused = focused;
        _lastTickTime = -1f;
    }

    internal static void ResetMatch()
    {
        try
        {
            foreach (var kv in _attacksByWeapon)
            {
                List<BoundAttack> list = kv.Value;
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    Actor actor = SafeGetActor(list[i]?.WeaponCard);
                    if (actor != null)
                    {
                        try { actor.SetBlockTextComponentUpdate(false); }
                        catch (Exception error)
                        {
                            _log?.LogWarning($"WEAPON_DURABILITY_GATE_RESET_UNBLOCK_FAILED weapon={kv.Key} error={error.Message}");
                        }
                    }
                }
            }
        }
        finally
        {
            _attacksByController.Clear();
            _attacksByWeapon.Clear();
            _lastTickTime = -1f;
            _activeMatchId = null;
        }
    }

    internal static void Update(bool ownsMatch = true, string matchId = null)
    {
        if (!ownsMatch || (!string.IsNullOrEmpty(matchId) && _activeMatchId != null && _activeMatchId != matchId))
        {
            ResetMatch();
            if (ownsMatch) _activeMatchId = matchId;
            return;
        }
        if (matchId != null) _activeMatchId = matchId;

        if (_attacksByController.Count == 0)
        {
            _lastTickTime = -1f;
            return;
        }

        if (_applicationPaused || !_applicationFocused)
        {
            _lastTickTime = -1f;
            return;
        }

        try
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            float dt = 0f;
            if (_lastTickTime >= 0f && now >= _lastTickTime)
                dt = now - _lastTickTime;
            _lastTickTime = now;

            GameState gs = GameState.Get();
            List<BoundAttack> toRelease = null;

            foreach (var kv in _attacksByController)
            {
                BoundAttack attack = kv.Value;
                attack.ElapsedSeconds += dt;
                bool expired = attack.ElapsedSeconds > LockTimeoutSeconds;
                Entity wEnt = gs != null ? gs.GetEntity(attack.WeaponId) : null;
                bool invalid = wEnt == null || (attack.DeferredGraveyard == null && wEnt.GetZone() != TAG_ZONE.PLAY);
                bool goneOrDone = attack.Controller == null || !attack.Controller || (attack.Finished && !attack.WaitingMoveBack);

                if (expired || invalid || goneOrDone)
                {
                    if (toRelease == null) toRelease = new List<BoundAttack>();
                    toRelease.Add(attack);
                }
            }

            if (toRelease != null)
            {
                for (int i = 0; i < toRelease.Count; i++)
                    ReleaseAttack(toRelease[i], "updateTick");
            }
        }
        catch (Exception error)
        {
            _log?.LogWarning("WEAPON_DURABILITY_GATE_UPDATE_FAILED " + error.Message);
        }
    }

    private static bool TryGetHeroWeapon(Card sourceCard, out int weaponEntityId, out Card weaponCard, out Entity weaponEnt)
    {
        weaponEntityId = 0;
        weaponCard = null;
        weaponEnt = null;
        if (sourceCard == null) return false;
        Entity srcEnt = sourceCard.GetEntity();
        if (srcEnt == null || !srcEnt.IsHero()) return false;
        Player controller = sourceCard.GetController();
        weaponCard = controller != null ? controller.GetWeaponCard() : null;
        weaponEnt = weaponCard != null ? weaponCard.GetEntity() : null;
        if (weaponEnt == null || weaponEnt.GetEntityId() <= 0 || weaponEnt.GetZone() != TAG_ZONE.PLAY) return false;
        weaponEntityId = weaponEnt.GetEntityId();
        return true;
    }

    private static PowerTaskList GetControllerOrigin(AttackSpellController ctrl)
    {
        if (ctrl == null) return null;
        try
        {
            PowerTaskList tl = ctrl.GetPowerTaskList();
            return tl != null ? tl.GetOrigin() : null;
        }
        catch
        {
            return null;
        }
    }

    private static PowerTaskList GetCurrentOrigin()
    {
        try
        {
            PowerTaskList tl = GameState.Get()?.GetPowerProcessor()?.GetCurrentTaskList();
            return tl != null ? tl.GetOrigin() : null;
        }
        catch
        {
            return null;
        }
    }

    private static PowerTaskList GetPayloadOrigin(object powerPayload)
    {
        if (powerPayload == null) return null;
        try
        {
            PowerProcessor pp = GameState.Get()?.GetPowerProcessor();
            if (pp != null)
            {
                PowerTaskList foundOrigin = null;
                pp.ForEachTaskList((idx, tl) =>
                {
                    if (foundOrigin != null || tl == null) return;
                    List<PowerTask> tlTasks = tl.GetTaskList();
                    if (tlTasks == null) return;
                    for (int i = 0; i < tlTasks.Count; i++)
                    {
                        PowerTask pt = tlTasks[i];
                        if (pt != null && ReferenceEquals(pt.GetPower(), powerPayload))
                        {
                            foundOrigin = tl.GetOrigin();
                            return;
                        }
                    }
                });
                if (foundOrigin != null) return foundOrigin;
            }
        }
        catch
        {
        }
        return GetCurrentOrigin();
    }

    private static Actor SafeGetActor(Card card)
    {
        if (card == null) return null;
        try { return card.GetActor(); }
        catch { return null; }
    }

    private static void TryBindAttack(AttackSpellController ctrl, PowerTaskList explicitTaskList = null)
    {
        if (ctrl == null) return;
        try
        {
            if (_attacksByController.ContainsKey(ctrl)) return;
            if (!TryGetHeroWeapon(ctrl.GetSource(), out int weaponId, out Card weaponCard, out Entity weaponEnt)) return;

            AttackType attackType = AttackType.INVALID;
            if (_attackTypeField != null && _attackTypeField.GetValue(ctrl) is AttackType fieldType)
                attackType = fieldType;
            if (attackType == AttackType.INVALID)
            {
                PowerTaskList tl = explicitTaskList ?? ctrl.GetPowerTaskList();
                if (tl != null) attackType = tl.GetAttackType();
            }

            if (attackType != AttackType.REGULAR) return;

            PowerTaskList boundOrigin = null;
            if (explicitTaskList != null)
            {
                try { boundOrigin = explicitTaskList.GetOrigin(); } catch { }
            }
            if (boundOrigin == null)
                boundOrigin = GetControllerOrigin(ctrl);

            var attack = new BoundAttack
            {
                Controller = ctrl,
                WeaponId = weaponId,
                WeaponCard = weaponCard,
                Origin = boundOrigin,
                InitialDamage = weaponEnt.GetDamage(),
                WaitingMoveBack = true,
                Finished = false,
                SawDamageMeta = false,
                NativeMetaPassedThrough = false,
                ElapsedSeconds = 0f
            };
            _attacksByController[ctrl] = attack;
            if (!_attacksByWeapon.TryGetValue(weaponId, out List<BoundAttack> list))
            {
                list = new List<BoundAttack>();
                _attacksByWeapon[weaponId] = list;
            }
            list.Add(attack);

            try
            {
                Actor wActor = SafeGetActor(weaponCard);
                if (wActor != null)
                {
                    wActor.SetBlockTextComponentUpdate(true);
                    if (_actorGetSpellMethod != null && _damageSpellType != null)
                        _actorGetSpellMethod.Invoke(wActor, new[] { _damageSpellType });
                }
            }
            catch (Exception error)
            {
                _log?.LogWarning($"WEAPON_DURABILITY_GATE_LOCK_VISUAL_FAILED weapon={weaponId} error={error.Message}");
            }
        }
        catch (Exception error)
        {
            _log?.LogWarning("WEAPON_DURABILITY_GATE_BIND_FAILED " + error.Message);
        }
    }

    private static void AfterAddPowerSourceAndTargets(AttackSpellController __instance, PowerTaskList __0, bool __result)
    {
        if (__result)
            TryBindAttack(__instance, __0);
    }

    private static void BeforeProcessTaskList(AttackSpellController __instance)
    {
        TryBindAttack(__instance);
    }

    private static void BeforeMoveSourceHeroBack(AttackSpellController __instance)
    {
        if (__instance == null) return;
        if (_attacksByController.TryGetValue(__instance, out BoundAttack attack))
            attack.WaitingMoveBack = true;
    }

    private static void AfterHeroMoveBackFinished(AttackSpellController __instance)
    {
        if (__instance == null) return;
        if (_attacksByController.TryGetValue(__instance, out BoundAttack attack))
        {
            attack.WaitingMoveBack = false;
            ReleaseAttack(attack, "moveBackFinished");
        }
    }

    private static void AfterFinishEverything(AttackSpellController __instance)
    {
        if (__instance == null) return;
        if (_attacksByController.TryGetValue(__instance, out BoundAttack attack))
        {
            attack.Finished = true;
            if (!attack.WaitingMoveBack)
                ReleaseAttack(attack, "finishEverything");
        }
    }

    private static void AfterSpellControllerFinished(SpellController __instance)
    {
        if (!(__instance is AttackSpellController asc)) return;
        if (_attacksByController.TryGetValue(asc, out BoundAttack attack))
        {
            attack.Finished = true;
            if (!attack.WaitingMoveBack)
                ReleaseAttack(attack, "spellFinished");
        }
    }

    private static BoundAttack FindMatchingAttack(int weaponId, Card card, object powerPayload, bool allowUnscopedSingle)
    {
        if (!_attacksByWeapon.TryGetValue(weaponId, out List<BoundAttack> list) || list == null || list.Count == 0)
            return null;

        PowerTaskList taskOrigin = powerPayload != null ? GetPayloadOrigin(powerPayload) : GetCurrentOrigin();
        if (taskOrigin != null)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Origin != null && ReferenceEquals(list[i].Origin, taskOrigin))
                    return list[i];
            }
        }

        if ((taskOrigin == null || allowUnscopedSingle) && list.Count == 1
            && (list[0].Origin == null || taskOrigin == null)
            && (card == null || ReferenceEquals(list[0].WeaponCard, card)))
            return list[0];

        return null;
    }

    private static bool BeforeCardOnMetaData(Card __instance, Network.HistMetaData __0)
    {
        if (_inDeferredFlush || __instance == null || __0 == null || _attacksByWeapon.Count == 0)
            return true;
        try
        {
            if (Convert.ToInt32(__0.MetaType) != 1) return true;
            Entity ent = __instance.GetEntity();
            if (ent == null || !ent.IsWeapon()) return true;

            int weaponId = ent.GetEntityId();
            BoundAttack attack = FindMatchingAttack(weaponId, __instance, __0, allowUnscopedSingle: false);
            if (attack == null)
            {
                if (_attacksByWeapon.TryGetValue(weaponId, out List<BoundAttack> boundList) && boundList != null)
                {
                    for (int i = 0; i < boundList.Count; i++)
                        boundList[i].NativeMetaPassedThrough = true;
                }
                return true;
            }

            attack.SawDamageMeta = true;
            return false;
        }
        catch (Exception error)
        {
            _log?.LogWarning("WEAPON_DURABILITY_GATE_METADATA_FAILED " + error.Message);
            return true;
        }
    }

    private static bool BeforeCardTransitionToZone(Card __instance, Zone __0, ZoneChange __1)
    {
        if (_inDeferredFlush || __instance == null || !(__0 is ZoneGraveyard) || _attacksByWeapon.Count == 0)
            return true;
        try
        {
            Entity ent = __instance.GetEntity();
            if (ent == null || !ent.IsWeapon()) return true;

            BoundAttack attack = FindMatchingAttack(ent.GetEntityId(), __instance, null, allowUnscopedSingle: true);
            if (attack == null) return true;

            attack.DeferredGraveyard = new DeferredZoneTransition
            {
                Card = __instance,
                TargetZone = __0,
                Change = __1
            };
            return false;
        }
        catch (Exception error)
        {
            _log?.LogWarning("WEAPON_DURABILITY_GATE_ZONE_GATE_FAILED " + error.Message);
            return true;
        }
    }

    private static void ReleaseAttack(BoundAttack attack, string reason)
    {
        if (attack == null) return;
        int weaponId = attack.WeaponId;

        if (attack.Controller != null)
            _attacksByController.Remove(attack.Controller);

        bool stillLocked = false;
        if (_attacksByWeapon.TryGetValue(weaponId, out List<BoundAttack> list))
        {
            list.Remove(attack);
            if (list.Count == 0)
                _attacksByWeapon.Remove(weaponId);
            else
                stillLocked = true;
        }

        GameState gs = GameState.Get();
        Entity ent = gs != null ? gs.GetEntity(weaponId) : null;
        Card wCard = ent != null ? ent.GetCard() : attack.WeaponCard;
        Actor wActor = SafeGetActor(wCard);

        // Step A: unconditionally unblock and refresh weapon text when no attacks remain bound.
        if (!stillLocked && wActor != null)
        {
            try
            {
                wActor.SetBlockTextComponentUpdate(false);
                wActor.UpdateAllComponents(true);
                wActor.UpdateTextComponents();
            }
            catch (Exception error)
            {
                _log?.LogWarning($"WEAPON_DURABILITY_GATE_UNBLOCK_FAILED weapon={weaponId} reason={reason} error={error.Message}");
            }
        }

        // Step B: play durability visual birth once if we suppressed it (never replay after native pass-through).
        bool shouldPlayBirth = attack.SawDamageMeta
            || (!attack.NativeMetaPassedThrough && ent != null && ent.GetDamage() > attack.InitialDamage);
        if (shouldPlayBirth && wActor != null)
        {
            try
            {
                if ((stillLocked || attack.DeferredGraveyard != null || (ent != null && ent.GetZone() == TAG_ZONE.PLAY))
                    && _actorActivateBirthMethod != null && _damageSpellType != null)
                    _actorActivateBirthMethod.Invoke(wActor, new[] { _damageSpellType });
            }
            catch (Exception error)
            {
                _log?.LogWarning($"WEAPON_DURABILITY_GATE_VISUAL_FAILED weapon={weaponId} reason={reason} error={error.Message}");
            }
        }

        // Step C: mandatory deferred graveyard transition, cleared only after execution completes.
        DeferredZoneTransition deferred = attack.DeferredGraveyard;
        if (deferred != null && deferred.Card != null)
        {
            bool prevFlush = _inDeferredFlush;
            _inDeferredFlush = true;
            try
            {
                deferred.Card.TransitionToZone(deferred.TargetZone, deferred.Change);
                attack.DeferredGraveyard = null;
            }
            catch (Exception error)
            {
                _log?.LogWarning($"WEAPON_DURABILITY_GATE_TRANSITION_FAILED weapon={weaponId} reason={reason} error={error.Message}");
            }
            finally
            {
                _inDeferredFlush = prevFlush;
            }
        }
    }
}
