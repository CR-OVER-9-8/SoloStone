using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

// Gates weapon durability loss and destruction visuals during a hero's regular attack until the
// AttackSpellController finishes moving the hero back, then flushes MetaData(DAMAGE), TAG_CHANGE(DAMAGE),
// component refresh, and ZONE=GRAVEYARD atomically in the same frame.
internal static class NativeWeaponDurabilityGate
{
    private const float LockTimeoutSeconds = 3.5f;

    [ThreadStatic]
    private static bool _inDeferredFlush;

    private sealed class DeferredWeaponTaskEntry
    {
        public PowerTask Task;
        public PowerTaskList Origin;
    }

    private static readonly HashSet<int> _blockingWeapons = new HashSet<int>();
    private static readonly Dictionary<int, float> _blockDeadline = new Dictionary<int, float>();
    private static readonly Dictionary<int, List<DeferredWeaponTaskEntry>> _deferredTasks = new Dictionary<int, List<DeferredWeaponTaskEntry>>();
    private static readonly Dictionary<int, List<AttackSpellController>> _controllersByWeapon = new Dictionary<int, List<AttackSpellController>>();
    private static readonly HashSet<AttackSpellController> _waitingMoveBack = new HashSet<AttackSpellController>();
    private static readonly HashSet<AttackSpellController> _finishedControllers = new HashSet<AttackSpellController>();
    private static readonly HashSet<AttackSpellController> _regularControllers = new HashSet<AttackSpellController>();
    private static readonly HashSet<PowerTaskList> _completedAttackOrigins = new HashSet<PowerTaskList>();
    private static readonly FieldInfo _attackTypeField = AccessTools.Field(typeof(AttackSpellController), "m_attackType");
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

    internal static void Initialize(Harmony harmony)
    {
        Patch(harmony, AccessTools.Method(typeof(AttackSpellController), "OnProcessTaskList", Type.EmptyTypes),
            prefix: nameof(BeforeProcessTaskList));
        Patch(harmony, AccessTools.Method(typeof(AttackSpellController), "MoveSourceHeroBack", new[] { typeof(Card) }),
            prefix: nameof(BeforeMoveSourceHeroBack));
        Patch(harmony, AccessTools.Method(typeof(AttackSpellController), "OnHeroMoveBackFinished", Type.EmptyTypes),
            postfix: nameof(AfterHeroMoveBackFinished));
        Patch(harmony, AccessTools.Method(typeof(AttackSpellController), "FinishEverything", Type.EmptyTypes),
            postfix: nameof(AfterFinishEverything));
        Patch(harmony, AccessTools.Method(typeof(SpellController), "OnFinished", Type.EmptyTypes),
            postfix: nameof(AfterSpellControllerFinished));
        Patch(harmony, AccessTools.Method(typeof(PowerTask), "DoTask", Type.EmptyTypes),
            prefix: nameof(BeforePowerTaskDoTask));
    }

    private static void Patch(Harmony harmony, MethodInfo target, string prefix = null, string postfix = null)
    {
        if (target == null) return;
        harmony.Patch(target,
            prefix: prefix != null ? new HarmonyMethod(typeof(NativeWeaponDurabilityGate), prefix) : null,
            postfix: postfix != null ? new HarmonyMethod(typeof(NativeWeaponDurabilityGate), postfix) : null);
    }

    private static void AddDeferredTask(int weaponId, PowerTask task, PowerTaskList origin)
    {
        if (weaponId <= 0 || task == null) return;
        if (!_deferredTasks.TryGetValue(weaponId, out List<DeferredWeaponTaskEntry> list))
        {
            list = new List<DeferredWeaponTaskEntry>();
            _deferredTasks[weaponId] = list;
        }
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i].Task, task))
            {
                if (list[i].Origin == null && origin != null) list[i].Origin = origin;
                return;
            }
        }
        list.Add(new DeferredWeaponTaskEntry { Task = task, Origin = origin });
    }

    private static PowerTaskList FindOwningTaskListOrigin(PowerProcessor pp, PowerTask task)
    {
        if (pp == null || task == null) return null;
        PowerTaskList foundOrigin = null;
        pp.ForEachTaskList((idx, tl) =>
        {
            if (foundOrigin != null || tl == null) return;
            List<PowerTask> tlTasks = tl.GetTaskList();
            if (tlTasks != null && tlTasks.Contains(task))
                foundOrigin = tl.GetOrigin();
        });
        return foundOrigin;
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

    internal static void Update()
    {
        if (_blockingWeapons.Count == 0) return;
        try
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            GameState gs = GameState.Get();
            PowerProcessor pp = gs != null ? gs.GetPowerProcessor() : null;
            List<int> toFlush = null;
            List<KeyValuePair<int, PowerTaskList>> partialReleases = null;

            foreach (int wid in _blockingWeapons)
            {
                bool expired = !_blockDeadline.TryGetValue(wid, out float deadline) || now > deadline;
                Entity wEnt = gs != null ? gs.GetEntity(wid) : null;
                bool invalid = wEnt == null || wEnt.GetZone() != TAG_ZONE.PLAY;
                bool allControllersDone = false;
                if (_controllersByWeapon.TryGetValue(wid, out List<AttackSpellController> boundCtrls) && boundCtrls != null)
                {
                    for (int i = boundCtrls.Count - 1; i >= 0; i--)
                    {
                        AttackSpellController boundCtrl = boundCtrls[i];
                        bool finishedOrGone = boundCtrl == null || !boundCtrl || _finishedControllers.Contains(boundCtrl);
                        if (finishedOrGone && (boundCtrl == null || !_waitingMoveBack.Contains(boundCtrl)))
                        {
                            PowerTaskList doneOrigin = GetControllerOrigin(boundCtrl);
                            if (doneOrigin != null)
                            {
                                if (partialReleases == null) partialReleases = new List<KeyValuePair<int, PowerTaskList>>();
                                partialReleases.Add(new KeyValuePair<int, PowerTaskList>(wid, doneOrigin));
                            }
                            boundCtrls.RemoveAt(i);
                        }
                    }
                    if (boundCtrls.Count == 0 && !HasPendingHeroAttack(pp, wid))
                        allControllersDone = true;
                }
                if (expired || invalid || allControllersDone)
                {
                    if (toFlush == null) toFlush = new List<int>();
                    toFlush.Add(wid);
                }
            }

            if (partialReleases != null)
            {
                for (int i = 0; i < partialReleases.Count; i++)
                {
                    var pr = partialReleases[i];
                    if (toFlush == null || !toFlush.Contains(pr.Key))
                        FlushDeferred(pr.Key, pr.Value, true);
                }
            }

            if (toFlush != null)
            {
                for (int i = 0; i < toFlush.Count; i++)
                    FlushDeferred(toFlush[i]);
            }
        }
        catch
        {
        }
    }

    private static bool TryGetHeroWeaponEntityId(Card sourceCard, out int weaponEntityId, out Card weaponCard)
    {
        weaponEntityId = 0;
        weaponCard = null;
        if (sourceCard == null) return false;
        Entity srcEnt = sourceCard.GetEntity();
        if (srcEnt == null || !srcEnt.IsHero()) return false;
        Player controller = sourceCard.GetController();
        weaponCard = controller != null ? controller.GetWeaponCard() : null;
        Entity weaponEnt = weaponCard != null ? weaponCard.GetEntity() : null;
        if (weaponEnt == null || weaponEnt.GetEntityId() <= 0 || weaponEnt.GetZone() != TAG_ZONE.PLAY) return false;
        weaponEntityId = weaponEnt.GetEntityId();
        return true;
    }

    private static void LockWeapon(int weaponId, AttackSpellController ctrl, Card weaponCard)
    {
        if (weaponId <= 0) return;
        _blockingWeapons.Add(weaponId);
        _blockDeadline[weaponId] = UnityEngine.Time.realtimeSinceStartup + LockTimeoutSeconds;
        if (ctrl != null)
        {
            if (!_controllersByWeapon.TryGetValue(weaponId, out List<AttackSpellController> ctrls))
            {
                ctrls = new List<AttackSpellController>();
                _controllersByWeapon[weaponId] = ctrls;
            }
            if (!ctrls.Contains(ctrl))
                ctrls.Add(ctrl);
        }
        try
        {
            Actor wActor = weaponCard != null ? weaponCard.GetActor() : null;
            if (wActor != null && _actorGetSpellMethod != null && _damageSpellType != null)
                _actorGetSpellMethod.Invoke(wActor, new[] { _damageSpellType });
        }
        catch
        {
        }
    }

    private static bool HasPendingHeroAttack(PowerProcessor pp, int weaponId)
    {
        if (pp == null || weaponId <= 0) return false;
        GameState gs = GameState.Get();
        Entity wEnt = gs != null ? gs.GetEntity(weaponId) : null;
        if (wEnt == null || !wEnt.IsWeapon() || wEnt.GetZone() != TAG_ZONE.PLAY) return false;
        Player controller = wEnt.GetController();
        Entity heroEnt = controller != null ? controller.GetHero() : null;
        int heroId = heroEnt != null ? heroEnt.GetEntityId() : 0;
        if (heroId <= 0) return false;

        bool found = false;
        pp.ForEachTaskList((idx, tl) =>
        {
            if (found || tl == null || tl.IsComplete()) return;
            if (tl.GetBlockType() != PegasusGame.HistoryBlock.Type.ATTACK) return;
            PowerTaskList origin = tl.GetOrigin();
            if (origin != null && _completedAttackOrigins.Contains(origin)) return;

            Entity attacker = tl.GetAttacker();
            Entity srcEnt = tl.GetSourceEntity(false);
            Network.HistBlockStart bs = tl.GetBlockStart();
            if ((attacker != null && attacker.GetEntityId() == heroId)
                || (srcEnt != null && srcEnt.GetEntityId() == heroId)
                || (bs != null && bs.Entities != null && bs.Entities.Contains(heroId)))
                found = true;
        });
        return found;
    }

    private static void MarkControllerOriginCompleted(AttackSpellController ctrl)
    {
        if (ctrl == null) return;
        try
        {
            PowerTaskList tl = ctrl.GetPowerTaskList();
            PowerTaskList origin = tl != null ? tl.GetOrigin() : null;
            if (origin != null) _completedAttackOrigins.Add(origin);
        }
        catch
        {
        }
    }

    private static void BeforeProcessTaskList(AttackSpellController __instance)
    {
        if (__instance == null) return;
        try
        {
            _finishedControllers.Remove(__instance);
            if (!TryGetHeroWeaponEntityId(__instance.GetSource(), out int weaponId, out Card weaponCard)) return;

            AttackType attackType = AttackType.INVALID;
            if (_attackTypeField != null && _attackTypeField.GetValue(__instance) is AttackType fieldType)
                attackType = fieldType;
            else
            {
                PowerTaskList tl = __instance.GetPowerTaskList();
                if (tl != null) attackType = tl.GetAttackType();
            }

            if (attackType != AttackType.REGULAR) return;
            _regularControllers.Add(__instance);
            _waitingMoveBack.Add(__instance);
            LockWeapon(weaponId, __instance, weaponCard);
        }
        catch
        {
        }
    }

    private static void BeforeMoveSourceHeroBack(AttackSpellController __instance, Card __0)
    {
        if (__instance == null) return;
        try
        {
            Card heroCard = __0 != null ? __0 : __instance.GetSource();
            Entity heroEnt = heroCard != null ? heroCard.GetEntity() : null;
            if (heroEnt == null || !heroEnt.IsHero() || !_regularControllers.Contains(__instance)) return;

            _waitingMoveBack.Add(__instance);
            if (TryGetHeroWeaponEntityId(heroCard, out int weaponId, out Card weaponCard))
                LockWeapon(weaponId, __instance, weaponCard);
        }
        catch
        {
        }
    }

    private static void AfterHeroMoveBackFinished(AttackSpellController __instance)
    {
        if (__instance == null) return;
        try
        {
            if (!_regularControllers.Contains(__instance)) return;
            _waitingMoveBack.Remove(__instance);
            _regularControllers.Remove(__instance);
            MarkControllerOriginCompleted(__instance);
            TryReleaseLock(__instance);
        }
        catch
        {
        }
    }

    private static void AfterFinishEverything(AttackSpellController __instance)
    {
        if (__instance == null) return;
        try
        {
            if (!_regularControllers.Contains(__instance)) return;
            _finishedControllers.Add(__instance);
            if (_waitingMoveBack.Contains(__instance)) return;
            _regularControllers.Remove(__instance);
            MarkControllerOriginCompleted(__instance);
            TryReleaseLock(__instance);
        }
        catch
        {
        }
    }

    private static void AfterSpellControllerFinished(SpellController __instance)
    {
        if (!(__instance is AttackSpellController asc) || !_regularControllers.Contains(asc)) return;
        try
        {
            if (_waitingMoveBack.Contains(asc)) return;
            _regularControllers.Remove(asc);
            MarkControllerOriginCompleted(asc);
            TryReleaseLock(asc);
        }
        catch
        {
        }
    }

    private static void TryReleaseLock(AttackSpellController ctrl)
    {
        if (ctrl == null || _blockingWeapons.Count == 0) return;
        PowerTaskList ctrlOrigin = GetControllerOrigin(ctrl);
        List<KeyValuePair<int, bool>> toRelease = null;
        foreach (var kv in _controllersByWeapon)
        {
            List<AttackSpellController> ctrls = kv.Value;
            if (ctrls == null) continue;
            bool removed = false;
            for (int i = ctrls.Count - 1; i >= 0; i--)
            {
                if (ctrls[i] == null || !ctrls[i] || ReferenceEquals(ctrls[i], ctrl))
                {
                    if (ReferenceEquals(ctrls[i], ctrl)) removed = true;
                    ctrls.RemoveAt(i);
                }
            }
            if (removed)
            {
                if (toRelease == null) toRelease = new List<KeyValuePair<int, bool>>();
                toRelease.Add(new KeyValuePair<int, bool>(kv.Key, ctrls.Count > 0));
            }
        }
        if (toRelease == null && TryGetHeroWeaponEntityId(ctrl.GetSource(), out int weaponId, out _) && _blockingWeapons.Contains(weaponId))
        {
            bool hasOthers = _controllersByWeapon.TryGetValue(weaponId, out List<AttackSpellController> boundCtrls)
                && boundCtrls != null && boundCtrls.Count > 0;
            toRelease = new List<KeyValuePair<int, bool>> { new KeyValuePair<int, bool>(weaponId, hasOthers) };
        }
        if (toRelease == null)
        {
            Card sourceCard = ctrl.GetSource();
            Player srcCtrl = sourceCard != null ? sourceCard.GetController() : null;
            GameState gs = GameState.Get();
            if (srcCtrl != null && gs != null)
            {
                foreach (int wid in _blockingWeapons)
                {
                    bool hasBound = _controllersByWeapon.TryGetValue(wid, out List<AttackSpellController> boundCtrls)
                        && boundCtrls != null && boundCtrls.Count > 0;
                    if (hasBound) continue;
                    Entity wEnt = gs.GetEntity(wid);
                    if (wEnt != null && wEnt.GetController() == srcCtrl)
                    {
                        if (toRelease == null) toRelease = new List<KeyValuePair<int, bool>>();
                        toRelease.Add(new KeyValuePair<int, bool>(wid, false));
                    }
                }
            }
        }
        if (toRelease != null)
        {
            for (int i = 0; i < toRelease.Count; i++)
            {
                var item = toRelease[i];
                FlushDeferred(item.Key, item.Value ? ctrlOrigin : null, item.Value);
            }
        }
    }

    private static bool BeforePowerTaskDoTask(PowerTask __instance)
    {
        if (_inDeferredFlush || __instance == null || __instance.IsCompleted()) return true;
        try
        {
            GameState gs = GameState.Get();
            if (gs == null) return true;
            Network.PowerHistory power = __instance.GetPower();
            if (power == null) return true;

            int candWeaponId = 0;
            bool isZoneGraveyard = false;
            if (power is Network.HistMetaData heroMd && Convert.ToInt32(heroMd.MetaType) == 1
                && heroMd.Info != null && heroMd.Info.Count == 1 && IsWeaponEntityId(gs, heroMd.Info[0]))
            {
                candWeaponId = heroMd.Info[0];
            }
            else if (power is Network.HistTagChange heroTc && IsWeaponEntityId(gs, heroTc.Entity))
            {
                if (heroTc.Tag == (int)GAME_TAG.DAMAGE)
                {
                    Entity wEnt = gs.GetEntity(heroTc.Entity);
                    if (wEnt != null && wEnt.GetZone() == TAG_ZONE.PLAY && heroTc.Value > wEnt.GetDamage())
                        candWeaponId = heroTc.Entity;
                }
                else if (heroTc.Tag == (int)GAME_TAG.ZONE && heroTc.Value == (int)TAG_ZONE.GRAVEYARD
                    && _blockingWeapons.Contains(heroTc.Entity))
                {
                    candWeaponId = heroTc.Entity;
                    isZoneGraveyard = true;
                }
            }

            if (candWeaponId > 0)
            {
                bool alreadyBlocking = _blockingWeapons.Contains(candWeaponId);
                PowerProcessor pp = gs.GetPowerProcessor();
                bool pendingAttack = !alreadyBlocking && !isZoneGraveyard && HasPendingHeroAttack(pp, candWeaponId);
                if (alreadyBlocking || pendingAttack)
                {
                    if (pendingAttack)
                    {
                        _blockingWeapons.Add(candWeaponId);
                        _blockDeadline[candWeaponId] = UnityEngine.Time.realtimeSinceStartup + LockTimeoutSeconds;
                    }
                    PowerTaskList taskOrigin = FindOwningTaskListOrigin(pp, __instance);
                    AddDeferredTask(candWeaponId, __instance, taskOrigin);
                    return false;
                }
            }
        }
        catch
        {
        }
        return true;
    }

    private static bool IsWeaponEntityId(GameState gs, int entityId)
    {
        if (entityId <= 0 || gs == null) return false;
        Entity ent = gs.GetEntity(entityId);
        return ent != null && ent.IsWeapon();
    }

    private static void FlushDeferred(int weaponId, PowerTaskList targetOrigin = null, bool keepLockForRemaining = false)
    {
        if (weaponId <= 0) return;
        bool partialFlush = keepLockForRemaining && targetOrigin != null;
        if (!partialFlush)
        {
            _blockingWeapons.Remove(weaponId);
            _blockDeadline.Remove(weaponId);
            _controllersByWeapon.Remove(weaponId);
        }
        if (!_deferredTasks.TryGetValue(weaponId, out List<DeferredWeaponTaskEntry> entries) || entries == null || entries.Count == 0)
        {
            if (!partialFlush) _deferredTasks.Remove(weaponId);
            return;
        }

        List<PowerTask> tasks = new List<PowerTask>();
        if (partialFlush)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                DeferredWeaponTaskEntry e = entries[i];
                if (e == null || e.Task == null)
                {
                    entries.RemoveAt(i);
                    i--;
                    continue;
                }
                if (ReferenceEquals(e.Origin, targetOrigin) || e.Origin == null)
                {
                    tasks.Add(e.Task);
                    entries.RemoveAt(i);
                    i--;
                }
            }
            if (entries.Count == 0) _deferredTasks.Remove(weaponId);
            if (tasks.Count == 0) return;
        }
        else
        {
            _deferredTasks.Remove(weaponId);
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i]?.Task != null) tasks.Add(entries[i].Task);
            }
            if (tasks.Count == 0) return;
        }

        bool prevFlush = _inDeferredFlush;
        _inDeferredFlush = true;
        try
        {
            GameState gs = GameState.Get();
            Entity ent = gs != null ? gs.GetEntity(weaponId) : null;
            Card wCard = ent != null ? ent.GetCard() : null;
            Actor wActor = wCard != null ? wCard.GetActor() : null;

            bool didMeta = false;
            bool didDamageTag = false;

            for (int i = 0; i < tasks.Count; i++)
            {
                PowerTask pt = tasks[i];
                if (pt != null && !pt.IsCompleted() && pt.GetPower() is Network.HistMetaData md && Convert.ToInt32(md.MetaType) == 1)
                {
                    pt.DoTask();
                    didMeta = true;
                }
            }

            bool hasDamageTag = false;
            for (int i = 0; i < tasks.Count; i++)
            {
                PowerTask pt = tasks[i];
                if (pt != null && !pt.IsCompleted() && pt.GetPower() is Network.HistTagChange tc && tc.Tag == (int)GAME_TAG.DAMAGE)
                {
                    hasDamageTag = true;
                    break;
                }
            }

            if (!didMeta && hasDamageTag)
            {
                PowerProcessor pp = gs != null ? gs.GetPowerProcessor() : null;
                if (pp != null)
                {
                    pp.ForEachTaskList((idx, tl) =>
                    {
                        if (tl == null || tl.IsComplete()) return;
                        List<PowerTask> tlTasks = tl.GetTaskList();
                        if (tlTasks == null) return;
                        for (int i = 0; i < tlTasks.Count; i++)
                        {
                            PowerTask pt = tlTasks[i];
                            if (pt != null && !pt.IsCompleted() && pt.GetPower() is Network.HistMetaData md
                                && Convert.ToInt32(md.MetaType) == 1 && md.Info != null && md.Info.Contains(weaponId))
                            {
                                pt.DoTask();
                                didMeta = true;
                            }
                        }
                    });
                }

                if (!didMeta && wActor != null && ent != null && ent.GetZone() == TAG_ZONE.PLAY
                    && _actorActivateBirthMethod != null && _damageSpellType != null)
                    _actorActivateBirthMethod.Invoke(wActor, new[] { _damageSpellType });
            }

            for (int i = 0; i < tasks.Count; i++)
            {
                PowerTask pt = tasks[i];
                if (pt != null && !pt.IsCompleted() && pt.GetPower() is Network.HistTagChange tc && tc.Tag == (int)GAME_TAG.DAMAGE)
                {
                    pt.DoTask();
                    didDamageTag = true;
                }
            }

            if (didDamageTag && wActor != null)
            {
                wActor.SetBlockTextComponentUpdate(false);
                wActor.UpdateAllComponents(true);
                wActor.UpdateTextComponents();
            }

            for (int i = 0; i < tasks.Count; i++)
            {
                PowerTask pt = tasks[i];
                if (pt != null && !pt.IsCompleted()) pt.DoTask();
            }
        }
        catch
        {
        }
        finally
        {
            _inDeferredFlush = prevFlush;
        }
    }
}
