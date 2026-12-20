using System;
using BepInEx.Logging;
using HarmonyLib;

internal static class WeaponDurabilityGateSmoke
{
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL WeaponDurabilityGate: " + name);
    }

    private static (GameState Gs, PowerProcessor Pp, Card Hero, Card Weapon, Actor Actor, Entity WeaponEnt) Setup()
    {
        var pp = new PowerProcessor();
        var gs = new GameState(pp);
        GameState.Instance = gs;
        var actor = new Actor();
        var weaponEnt = new Entity { Id = 10, Weapon = true, Damage = 0, Zone = TAG_ZONE.PLAY };
        var player = new Player();
        var weapon = new Card { Actor = actor, Entity = weaponEnt, Controller = player };
        weaponEnt.Card = weapon;
        player.WeaponCard = weapon;
        var heroEnt = new Entity { Id = 1, Hero = true, Zone = TAG_ZONE.PLAY };
        var hero = new Card { Entity = heroEnt, Controller = player };
        gs.Entities[weaponEnt.Id] = weaponEnt;
        gs.Entities[heroEnt.Id] = heroEnt;
        UnityEngine.Time.Now = 0f;
        NativeWeaponDurabilityGate.ApplicationPause(false);
        NativeWeaponDurabilityGate.ApplicationFocus(true);
        NativeWeaponDurabilityGate.ResetMatch();
        return (gs, pp, hero, weapon, actor, weaponEnt);
    }

    internal static void Run()
    {
        var harmony = new Harmony("test.native-weapon-durability-gate");
        var log = new ManualLogSource();
        try
        {
            NativeWeaponDurabilityGate.Initialize(harmony, log);
            Check(log.Messages.Count == 0, "all weapon durability gate hooks install cleanly");

            OverlappingAndDetachedOrigin();
            VisualFaultIsolation(log);
            UnrelatedDamageAndNonRegularAttack();
            FocusPauseAndMatchReset();
        }
        finally
        {
            NativeWeaponDurabilityGate.ResetMatch();
            harmony.UnpatchSelf();
        }
        Console.WriteLine("PASS weapon durability gate under HarmonyX (overlap, detached origin, fault isolation, scoping, focus pause, reset)");
    }

    private static void OverlappingAndDetachedOrigin()
    {
        var (_, pp, hero, weapon, actor, weaponEnt) = Setup();
        var origin1 = new PowerTaskList { Attack = AttackType.REGULAR };
        var origin2 = new PowerTaskList { Attack = AttackType.REGULAR };
        var ctrl1 = new AttackSpellController { Source = hero, m_attackType = AttackType.REGULAR };
        var ctrl2 = new AttackSpellController { Source = hero, m_attackType = AttackType.REGULAR };
        ctrl1.SetTaskList(origin1);
        ctrl2.SetTaskList(origin2);

        ctrl1.InvokeProcess();
        ctrl2.InvokeProcess();
        Check(actor.TextBlocked, "weapon text blocked during hero attack");

        pp.Current = origin1;
        weapon.OnMetaData(new Network.HistMetaData { MetaType = 1 });
        Check(weapon.MetaCalls == 0, "damage meta suppressed while attack 1 is active");

        // Detach task list before finish to simulate NativeSpellWatchdog / native teardown ordering.
        ctrl1.SetTaskList(null);
        ctrl1.OnHeroMoveBackFinished();
        Check(actor.TextBlocked, "finishing attack 1 keeps weapon locked while attack 2 remains active");
        Check(actor.Births == 1, "attack 1 durability birth plays on its own release");

        ctrl2.SetTaskList(null);
        weaponEnt.Damage = 1;
        ctrl2.OnHeroMoveBackFinished();
        Check(!actor.TextBlocked, "weapon text unblocks once all attacks finish");
        Check(actor.FullUpdates == 1 && actor.TextUpdates == 1, "weapon actor refreshes once unlocked");
    }

    private static void VisualFaultIsolation(ManualLogSource log)
    {
        int beforeLogs = log.Messages.Count;
        var (_, pp, hero, weapon, actor, weaponEnt) = Setup();
        var origin = new PowerTaskList { Attack = AttackType.REGULAR };
        var ctrl = new AttackSpellController { Source = hero, m_attackType = AttackType.REGULAR };
        ctrl.SetTaskList(origin);
        ctrl.InvokeProcess();

        pp.Current = origin;
        weapon.OnMetaData(new Network.HistMetaData { MetaType = 1 });
        weaponEnt.Damage = 1;
        weapon.TransitionToZone(new ZoneGraveyard(), new ZoneChange());
        Check(weapon.TransitionCalls == 0, "graveyard transition deferred while attack is active");

        actor.ThrowOnBirth = true;
        ctrl.OnHeroMoveBackFinished();
        Check(!actor.TextBlocked, "text unblocked despite visual birth exception");
        Check(weapon.TransitionCalls == 1, "deferred graveyard transition still executes after visual fault");
        Check(log.Messages.Count > beforeLogs, "visual fault is logged instead of silently swallowed");
    }

    private static void UnrelatedDamageAndNonRegularAttack()
    {
        var (_, pp, hero, weapon, actor, _) = Setup();
        var attackOrigin = new PowerTaskList { Attack = AttackType.REGULAR };
        var otherOrigin = new PowerTaskList { Attack = AttackType.INVALID };
        var proposed = new AttackSpellController { Source = hero, m_attackType = AttackType.PROPOSED };
        proposed.SetTaskList(attackOrigin);
        proposed.InvokeProcess();
        Check(!actor.TextBlocked, "non-regular attack does not lock weapon");

        var regular = new AttackSpellController { Source = hero, m_attackType = AttackType.REGULAR };
        regular.SetTaskList(attackOrigin);
        regular.InvokeProcess();
        Check(actor.TextBlocked, "regular attack locks weapon");

        pp.Current = otherOrigin;
        weapon.OnMetaData(new Network.HistMetaData { MetaType = 1 });
        Check(weapon.MetaCalls == 1, "unrelated weapon damage origin is not gated");

        // Equipping a replacement weapon mid-attack must not lock the replacement weapon.
        var replacementActor = new Actor();
        var replacement = new Card { Actor = replacementActor, Entity = new Entity { Id = 11, Weapon = true, Zone = TAG_ZONE.PLAY }, Controller = hero.Controller };
        hero.Controller.WeaponCard = replacement;
        regular.InvokeMoveBack(hero);
        Check(!replacementActor.TextBlocked, "MoveSourceHeroBack does not rebind a replacement weapon");
        regular.OnHeroMoveBackFinished();
    }

    private static void FocusPauseAndMatchReset()
    {
        var (_, pp, hero, weapon, actor, _) = Setup();
        var origin = new PowerTaskList { Attack = AttackType.REGULAR };
        var ctrl = new AttackSpellController { Source = hero, m_attackType = AttackType.REGULAR };
        ctrl.SetTaskList(origin);
        ctrl.InvokeProcess();

        NativeWeaponDurabilityGate.Update(true, "match-1");
        NativeWeaponDurabilityGate.ApplicationFocus(false);
        UnityEngine.Time.Now = 10f;
        NativeWeaponDurabilityGate.Update(true, "match-1");
        Check(actor.TextBlocked, "unfocused time does not expire the weapon lock");

        pp.Current = origin;
        weapon.TransitionToZone(new ZoneGraveyard(), new ZoneChange());
        Check(weapon.TransitionCalls == 0, "graveyard transition still deferred while paused");

        NativeWeaponDurabilityGate.ResetMatch();
        Check(!actor.TextBlocked, "ResetMatch unblocks weapon text");
        Check(weapon.TransitionCalls == 0, "ResetMatch discards deferred transition without replaying into next match");

        NativeWeaponDurabilityGate.ApplicationFocus(true);
        NativeWeaponDurabilityGate.Update(true, "match-2");
        Check(weapon.TransitionCalls == 0, "next match update does not replay stale transition");
    }
}
