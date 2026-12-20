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

    internal sealed class DeferredZoneTransition
    {
        public Card Card;
        public Zone TargetZone;
        public ZoneChange Change;
    }

    internal sealed class PendingGraveyardRetry
    {
        public int WeaponId;
        public DeferredZoneTransition Deferred;
        public int RetriesRemaining;
        public string Reason;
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
        public bool Released;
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
    private static readonly Dictionary<int, int> _lastVisualizedDamageByWeapon = new Dictionary<int, int>();
    internal static readonly List<PendingGraveyardRetry> _pendingGraveyardRetries = new List<PendingGraveyardRetry>();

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
            _lastVisualizedDamageByWeapon.Clear();
            _pendingGraveyardRetries.Clear();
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

        ProcessPendingGraveyardRetries();

        if (_attacksByController.Count == 0 && _pendingGraveyardRetries.Count == 0)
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
                // WaitingMoveBack starts false: an aborted attack that never starts moving back
                // (BeforeMoveSourceHeroBack sets it) releases immediately on FinishEverything
                // instead of sitting until the timeout.
                WaitingMoveBack = false,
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
            if (!_lastVisualizedDamageByWeapon.ContainsKey(weaponId))
                _lastVisualizedDamageByWeapon[weaponId] = weaponEnt.GetDamage();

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

    private static BoundAttack FindMatchingAttack(int weaponId, Card card, PowerTaskList taskOrigin, bool allowUnscopedSingle)
    {
        if (!_attacksByWeapon.TryGetValue(weaponId, out List<BoundAttack> list) || list == null || list.Count == 0)
            return null;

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

    // The ZoneChange's own parent task list names the history entry the move belongs to; only fall
    // back to the processor's current list when the change carries no parent.
    private static PowerTaskList GetZoneChangeOrigin(ZoneChange change)
    {
        if (change != null)
        {
            try
            {
                PowerTaskList tl = change.GetParentList()?.GetTaskList();
                PowerTaskList origin = tl != null ? tl.GetOrigin() : null;
                if (origin != null) return origin;
            }
            catch
            {
            }
        }
        return GetCurrentOrigin();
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
            PowerTaskList taskOrigin = GetPayloadOrigin(__0);
            BoundAttack attack = FindMatchingAttack(weaponId, __instance, taskOrigin, allowUnscopedSingle: false);
            if (attack == null)
            {
                // An unrelated pass-through only records the damage the client already showed
                // natively; it must not suppress a bound attack's own fallback birth.
                if (_lastVisualizedDamageByWeapon.TryGetValue(weaponId, out int nativeVisualized))
                    _lastVisualizedDamageByWeapon[weaponId] = Math.Max(nativeVisualized, ent.GetDamage());
                return true;
            }

            attack.SawDamageMeta = true;
            if (_lastVisualizedDamageByWeapon.TryGetValue(weaponId, out int visualized))
                _lastVisualizedDamageByWeapon[weaponId] = Math.Max(visualized, ent.GetDamage());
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
        if (_inDeferredFlush || __instance == null || _attacksByWeapon.Count == 0)
            return true;
        try
        {
            if (__0 is ZoneWeapon)
            {
                // A different weapon entering ZoneWeapon means the bound one left play; flush the
                // stale weapon's deferred graveyard move before the replacement equips, so
                // Player.GetWeaponCard() never serves the broken weapon mid-attack.
                FlushStaleWeaponsBeforeEquip(__instance);
                return true;
            }
            if (!(__0 is ZoneGraveyard)) return true;

            Entity ent = __instance.GetEntity();
            if (ent == null || !ent.IsWeapon()) return true;

            BoundAttack attack = FindMatchingAttack(ent.GetEntityId(), __instance, GetZoneChangeOrigin(__1), allowUnscopedSingle: true);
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

    private static void FlushStaleWeaponsBeforeEquip(Card incoming)
    {
        Player controller = incoming != null ? incoming.GetController() : null;
        if (controller == null) return;
        List<BoundAttack> toFlush = null;
        foreach (var kv in _attacksByWeapon)
        {
            List<BoundAttack> list = kv.Value;
            if (list == null) continue;
            for (int i = 0; i < list.Count; i++)
            {
                BoundAttack attack = list[i];
                if (attack == null || attack.Released || attack.DeferredGraveyard == null) continue;
                if (ReferenceEquals(attack.WeaponCard, incoming)) continue;
                Player boundController = attack.WeaponCard != null ? attack.WeaponCard.GetController() : null;
                if (!ReferenceEquals(boundController, controller)) continue;
                if (toFlush == null) toFlush = new List<BoundAttack>();
                toFlush.Add(attack);
            }
        }
        if (toFlush == null) return;
        for (int i = 0; i < toFlush.Count; i++)
            ReleaseAttack(toFlush[i], "replacementWeapon");
    }

    private static void ReleaseAttack(BoundAttack attack, string reason)
    {
        if (attack == null || attack.Released) return;
        attack.Released = true;
        int weaponId = attack.WeaponId;

        // ReferenceEquals: a destroyed Unity controller compares == null, so the old null check
        // leaked the binding here and re-fired its release every frame.
        if (!ReferenceEquals(attack.Controller, null))
            _attacksByController.Remove(attack.Controller);

        bool stillLocked = false;
        // Read last-visualized before any removal: Step B below needs the value even when
        // this was the last bound attack and the entry is being cleaned up.
        int lastVisualized = _lastVisualizedDamageByWeapon.TryGetValue(weaponId, out int seenDamage)
            ? seenDamage
            : attack.InitialDamage;
        if (_attacksByWeapon.TryGetValue(weaponId, out List<BoundAttack> list))
        {
            list.Remove(attack);
            if (list.Count == 0)
            {
                _attacksByWeapon.Remove(weaponId);
                _lastVisualizedDamageByWeapon.Remove(weaponId);
            }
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

        // Step B: play durability visual birth once if we suppressed it. The last-visualized
        // bookkeeping keeps a second overlapping attack from replaying the same single tick.
        int currentDamage = ent != null ? ent.GetDamage() : 0;
        bool shouldPlayBirth = attack.SawDamageMeta
            || (!attack.NativeMetaPassedThrough && ent != null && currentDamage > lastVisualized);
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
        if (shouldPlayBirth && stillLocked)
        {
            // SawDamageMeta means a durability visual played for this swing even if its tag change
            // has not landed yet, so advance at least past InitialDamage + 1 without overshooting
            // past currentDamage when damage already ticked up before release.
            int visualized = attack.SawDamageMeta
                ? Math.Max(lastVisualized, Math.Max(currentDamage, attack.InitialDamage + 1))
                : Math.Max(lastVisualized, currentDamage);
            _lastVisualizedDamageByWeapon[weaponId] = visualized;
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
                TryUpdateZoneLayout(deferred.TargetZone, weaponId, reason);
            }
            catch (Exception error)
            {
                _log?.LogWarning($"WEAPON_DURABILITY_GATE_TRANSITION_FAILED weapon={weaponId} reason={reason} error={error.Message}");
                _pendingGraveyardRetries.Add(new PendingGraveyardRetry
                {
                    WeaponId = weaponId,
                    Deferred = deferred,
                    RetriesRemaining = 3,
                    Reason = reason
                });
            }
            finally
            {
                _inDeferredFlush = prevFlush;
            }
        }
    }

    private static void ProcessPendingGraveyardRetries()
    {
        if (_pendingGraveyardRetries.Count == 0) return;
        for (int i = _pendingGraveyardRetries.Count - 1; i >= 0; i--)
        {
            PendingGraveyardRetry retry = _pendingGraveyardRetries[i];
            DeferredZoneTransition deferred = retry?.Deferred;
            if (deferred == null || deferred.Card == null)
            {
                _pendingGraveyardRetries.RemoveAt(i);
                continue;
            }
            bool prevFlush = _inDeferredFlush;
            _inDeferredFlush = true;
            try
            {
                deferred.Card.TransitionToZone(deferred.TargetZone, deferred.Change);
                TryUpdateZoneLayout(deferred.TargetZone, retry.WeaponId, "retry");
                _pendingGraveyardRetries.RemoveAt(i);
            }
            catch (Exception error)
            {
                retry.RetriesRemaining--;
                if (retry.RetriesRemaining <= 0)
                {
                    _pendingGraveyardRetries.RemoveAt(i);
                    _log?.LogWarning($"WEAPON_DURABILITY_GATE_TRANSITION_RETRIES_EXHAUSTED weapon={retry.WeaponId} reason={retry.Reason} error={error.Message}");
                }
                else
                {
                    _log?.LogWarning($"WEAPON_DURABILITY_GATE_TRANSITION_RETRY_FAILED weapon={retry.WeaponId} remaining={retry.RetriesRemaining} error={error.Message}");
                }
            }
            finally
            {
                _inDeferredFlush = prevFlush;
            }
        }
    }

    private static void TryUpdateZoneLayout(Zone zone, int weaponId, string reason)
    {
        if (zone == null) return;
        try { zone.UpdateLayout(); }
        catch (Exception error)
        {
            _log?.LogWarning($"WEAPON_DURABILITY_GATE_ZONE_LAYOUT_FAILED weapon={weaponId} reason={reason} error={error.Message}");
        }
    }
}
