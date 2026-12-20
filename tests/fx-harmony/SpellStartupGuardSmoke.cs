using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;

internal static class SpellStartupGuardSmoke
{
    internal static void Run()
    {
        var harmony = new Harmony("test.native-spell-startup");
        var log = new ManualLogSource();
        try
        {
            NativeSpellStartupGuard.Initialize(harmony, log);
            Check(log.Messages.Count == 0, "production hooks install under HarmonyX");
            AttackDeathVisual();
            StartupFaults(log);
            AttackAfterProposal();
            BannerStartupFaults();
            StaleAndReleasedOwners();
        }
        finally { harmony.UnpatchSelf(); }
        Console.WriteLine("PASS native spell startup guards under HarmonyX");
    }

    private static void AttackDeathVisual()
    {
        var attack = new AttackSpellController { Source = new Card() };
        ClientBridge.OwnsLiveMatch = false;
        Check(Catch(() => attack.DeathVisual()) is NullReferenceException, "missing actor reproduces the unguarded failure");
        ClientBridge.OwnsLiveMatch = true;
        attack.DeathVisual();
        var actor = new Actor();
        attack.DeathVisual(new Card { Actor = actor });
        attack.Source = new Card { Actor = actor };
        attack.DeathVisual(new Card());
        attack.DeathVisual();
        Check(actor.Deaths == 2, "preserve native death visuals for ready explicit and default actors");
        attack.Source = null;
        attack.DeathVisual();
    }

    private static void StartupFaults(ManualLogSource log)
    {
        var controller = new SpellController();
        var native = Start(controller, out var processor, out var task);
        Check(native.MoveNext() && ReferenceEquals(native.Current, SpellController.Pause), "preserve native suspension and yield value");
        Check(!native.MoveNext() && task.Applications == 1 && controller.Cleanups == 1 && log.Messages.Count == 0,
            "successful native iterator bypasses recovery");

        foreach (bool pendingTasks in new[] { false, true })
        {
            controller = new SpellController();
            var fault = new InvalidOperationException("injected startup fault");
            controller.Ready = () => throw fault;
            controller.PendingTasks = pendingTasks;
            native = Start(controller, out processor, out task);
            var queued = new PowerTaskList();
            processor.Queue.Enqueue(queued);
            Check(native.MoveNext() && !native.MoveNext(), "startup fault exits through the iterator wrapper");
            Check(task.Applications == (pendingTasks ? 0 : 1) && controller.Cleanups == 1 && controller.GetPowerTaskList() == null
                && !controller.IsProcessingTaskList() && processor.Queue.Peek() == queued && queued.Applications == 0,
                "the native callback applies current history once and leaves the next queued task intact");
            Check((ReferenceEquals(processor.Current, task) == pendingTasks)
                && log.Messages.Last().Contains(pendingTasks ? "released-awaiting-tasks" : "SPELL_STARTUP_RECOVERED") && log.Messages.Last().Contains(fault.Message),
                "recovery records the original fault");
        }

        var attackFault = new InvalidOperationException("attack already dispatched");
        var attack = new AttackSpellController { Source = new Card() };
        attack.Dispatch = () =>
        {
            attack.Source.Attacking = true;
            attack.FinishedListener = attack.Complete;
            throw attackFault;
        };
        native = Start(attack, out processor, out task);
        int messages = log.Messages.Count;
        Check(native.MoveNext() && ReferenceEquals(Catch(() => native.MoveNext()), attackFault)
            && attack.Source.Attacking && attack.FinishedListener != null && processor.Current == task
            && attack.GetPowerTaskList() == task && task.Applications == 0 && log.Messages.Count == messages,
            "partially dispatched attack keeps its listener, flags, task and original exception");

        var initial = new InvalidOperationException("startup error");
        controller = new SpellController { Ready = () => throw initial, Release = () => throw new Exception("cleanup error") };
        native = Start(controller, out processor, out task);
        Check(native.MoveNext() && ReferenceEquals(Catch(() => native.MoveNext()), initial) && task.Applications == 0
            && log.Messages.Last().Contains("cleanup error"), "failed native cleanup reports both faults and preserves the original");
    }

    private static void StaleAndReleasedOwners()
    {
        var fault = new InvalidOperationException("owner moved");
        var controller = new SpellController();
        var native = Start(controller, out var processor, out var task);
        controller.Dispatch = () => { controller.Complete(); throw fault; };
        Check(native.MoveNext() && ReferenceEquals(Catch(() => native.MoveNext()), fault) && task.Applications == 1
            && controller.Cleanups == 1, "a fault after native completion does not repeat it");

        foreach (string scope in new[] { "task", "processor", "match", "outside", "reset", "subspell", "cutscene" })
        {
            controller = scope == "cutscene" ? new CutsceneAttackSpellController() : new SpellController();
            controller.Ready = () => throw fault;
            native = Start(controller, out processor, out task);
            Check(native.MoveNext(), "coroutine has started");
            var next = new PowerTaskList();
            if (scope == "task") processor.Current = next;
            else if (scope == "processor") GameState.Instance = new GameState(new PowerProcessor { Current = task });
            else if (scope == "match") ClientBridge.DiagnosticMatchId = "other";
            else if (scope == "outside") ClientBridge.OwnsLiveMatch = false;
            else if (scope == "reset") task.Block = PegasusGame.HistoryBlock.Type.GAME_RESET;
            else if (scope == "subspell") task.IsSubSpell = true;
            Check(ReferenceEquals(Catch(() => native.MoveNext()), fault) && task.Applications == 0
                && next.Applications == 0 && controller.Cleanups == 0, "unsafe recovery preserves original fault: " + scope);
        }
    }

    private static void AttackAfterProposal()
    {
        foreach (var type in new[] { AttackType.REGULAR, AttackType.CANCELED, AttackType.ONLY_ATTACKER })
        {
            var attacker = new Card();
            var proposal = new AttackSpellController { Source = attacker };
            proposal.Dispatch = () => { attacker.EnableAttacking(true); proposal.Complete(); };
            var native = Start(proposal, out var processor, out var proposed);
            proposed.Attack = AttackType.PROPOSED;
            Check(native.MoveNext() && !native.MoveNext() && proposed.Applications == 1 && !attacker.TryClick(),
                "proposal finishes with the surviving attacker locked");
            var followup = new PowerTaskList { Attack = type };
            processor.Current = followup;
            var attack = new AttackSpellController { Source = attacker, Ready = () => throw new Exception("readiness") };
            bool clickableAtRelease = false;
            attack.Release = () => clickableAtRelease = attacker.TryClick();
            native = attack.Begin(processor, followup);
            bool terminal = type != AttackType.ONLY_ATTACKER;
            Check(native.MoveNext() && !native.MoveNext() && followup.Applications == 1 && attack.Cleanups == 1
                && clickableAtRelease == terminal && attacker.TryClick() == terminal,
                "release inherited input lock only for a terminal attack: " + type);
        }
    }

    private static void BannerStartupFaults()
    {
        foreach (var banner in new SpellController[] { new SecretSpellController(), new SigilSpellController(), new SideQuestSpellController() })
        {
            var fault = new Exception("banner not ready");
            banner.Ready = () => throw fault;
            var native = Start(banner, out var processor, out var task);
            Check(native.MoveNext() && ReferenceEquals(Catch(() => native.MoveNext()), fault) && processor.Current == task
                && banner.IsProcessingTaskList() && banner.GetPowerTaskList() == task && banner.Cleanups == 0 && task.Applications == 0,
                "preserve pre-dispatch banner ownership: " + banner.GetType().Name);
        }
    }

    private static IEnumerator Start(SpellController controller, out PowerProcessor processor, out PowerTaskList task)
    {
        ClientBridge.OwnsLiveMatch = true;
        ClientBridge.DiagnosticMatchId = "offline-fixture";
        task = new PowerTaskList();
        processor = new PowerProcessor { Current = task };
        GameState.Instance = new GameState(processor);
        return controller.Begin(processor, task);
    }

    private static Exception Catch(Action action)
    {
        try { action(); return null; }
        catch (Exception error) { return error; }
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}

// Test doubles model ownership and the callback boundary exercised by the production patch.
internal sealed class Actor
{
    internal int Deaths;
    internal bool TextBlocked;
    internal int Preloads;
    internal int Births;
    internal int FullUpdates;
    internal int TextUpdates;
    internal bool ThrowOnBirth;
    public void SetBlockTextComponentUpdate(bool value) => TextBlocked = value;
    public object GetSpell(SpellType type) { Preloads++; return null; }
    public void ActivateSpellBirthState(SpellType type)
    {
        if (ThrowOnBirth) throw new InvalidOperationException("injected visual fault");
        Births++;
    }
    public void UpdateAllComponents(bool value) => FullUpdates++;
    public void UpdateTextComponents() => TextUpdates++;
}

internal enum SpellType { NONE, DAMAGE }
internal enum TAG_ZONE { INVALID, PLAY, GRAVEYARD, HAND }
internal class Zone
{
    internal int LayoutUpdates;
    public void UpdateLayout() => LayoutUpdates++;
}
internal sealed class ZoneGraveyard : Zone { }
internal sealed class ZoneWeapon : Zone { }
internal sealed class ZoneChangeList
{
    internal PowerTaskList TaskList;
    public PowerTaskList GetTaskList() => TaskList;
}
internal sealed class ZoneChange
{
    internal ZoneChangeList ParentList;
    public ZoneChangeList GetParentList() => ParentList;
}

internal sealed class Player
{
    internal Card WeaponCard;
    public Card GetWeaponCard() => WeaponCard;
}

internal sealed class Entity
{
    internal int Id;
    internal bool Hero;
    internal bool Weapon;
    internal int Damage;
    internal Card Card;
    internal TAG_ZONE Zone = TAG_ZONE.PLAY;
    public int GetEntityId() => Id;
    public bool IsHero() => Hero;
    public bool IsWeapon() => Weapon;
    public int GetDamage() => Damage;
    public Card GetCard() => Card;
    public TAG_ZONE GetZone() => Zone;
}

internal static class Network
{
    internal sealed class HistMetaData { public int MetaType; }
}

namespace UnityEngine
{
    internal static class Time { internal static float Now; public static float realtimeSinceStartup => Now; }
}

internal sealed class Card
{
    internal Actor Actor;
    internal Entity Entity;
    internal Player Controller;
    internal bool Attacking;
    internal int MetaCalls;
    internal int TransitionCalls;
    internal bool ThrowOnTransition;
    public void EnableAttacking(bool value) => Attacking = value;
    internal bool TryClick() => !Attacking;
    public Actor GetActor() => Actor;
    public Entity GetEntity() => Entity;
    public Player GetController() => Controller;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnMetaData(Network.HistMetaData meta) { MetaCalls++; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void TransitionToZone(Zone zone, ZoneChange change)
    {
        if (ThrowOnTransition) throw new InvalidOperationException("injected zone transition fault");
        TransitionCalls++;
    }
}

internal class SpellController
{
    internal static readonly object Pause = new object();
    private PowerTaskList task;
    private PowerProcessor processor;
    private bool processing, finishRequested;
    internal Action Ready, Dispatch, Release;
    internal Card Source;
    internal int Cleanups;
    internal bool PendingTasks;

    internal IEnumerator Begin(PowerProcessor owner, PowerTaskList list)
    {
        task = list;
        processor = owner;
        processing = true;
        return WaitForCardsThenDoTaskList();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private IEnumerator WaitForCardsThenDoTaskList()
    {
        yield return Pause;
        if (IsCardBusy(Source)) yield break;
        if (Dispatch == null) Complete();
        else Dispatch();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool IsCardBusy(Card card)
    {
        Ready?.Invoke();
        return false;
    }

    internal void Complete()
    {
        ForceKill();
        if (Cleanups == 0) OnFinished();
    }

    public void ForceKill()
    {
        Release?.Invoke();
        processing = false;
        task = null;
        if (!PendingTasks)
        {
            processor.Current.Applications++;
            processor.Current = null;
        }
        if (finishRequested) OnFinished();
    }

    protected virtual void OnFinished()
    {
        if (processing) finishRequested = true;
        else Cleanups++;
    }

    public bool IsProcessingTaskList() => processing;
    public Card GetSource() => Source;
    public PowerTaskList GetPowerTaskList() => task;
    internal void SetTaskList(PowerTaskList list) => task = list;
    public static implicit operator bool(SpellController ctrl) => ctrl != null && !ctrl.Destroyed;
    // Simulates Unity's fake-null: a destroyed controller compares == null while staying
    // reference-non-null, which is what ReferenceEquals must see through.
    public static bool operator ==(SpellController left, SpellController right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (ReferenceEquals(right, null)) return !ReferenceEquals(left, null) && left.Destroyed;
        return false;
    }
    public static bool operator !=(SpellController left, SpellController right) => !(left == right);
    internal bool Destroyed;
}

internal class AttackSpellController : SpellController
{
    internal AttackType m_attackType = AttackType.REGULAR;
    internal Action FinishedListener;
    internal void DeathVisual(Card source = null) => ActivateSpellDeathState(source);

    [MethodImpl(MethodImplOptions.NoInlining)]
    protected bool AddPowerSourceAndTargets(PowerTaskList taskList) { return true; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void OnProcessTaskList() { }

    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void MoveSourceHeroBack(Card hero) { }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnHeroMoveBackFinished() { }

    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void FinishEverything() { }

    internal bool InvokeAddPowerSourceAndTargets(PowerTaskList taskList) => AddPowerSourceAndTargets(taskList);
    internal void InvokeProcess() => OnProcessTaskList();
    internal void InvokeMoveBack(Card hero) => MoveSourceHeroBack(hero);
    internal void InvokeFinishEverything() => FinishEverything();
    internal void InvokeOnFinished() => OnFinished();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ActivateSpellDeathState(Card source)
    {
        var card = source ?? GetSource();
        if (card != null) card.Actor.Deaths++;
    }
}

internal sealed class CutsceneAttackSpellController : AttackSpellController { }
internal enum AttackType { INVALID, REGULAR, PROPOSED, CANCELED, ONLY_ATTACKER }

internal sealed class PowerTask
{
    internal object Power;
    public object GetPower() => Power;
}

internal sealed class PowerTaskList
{
    internal int Applications;
    internal PegasusGame.HistoryBlock.Type Block;
    internal bool IsSubSpell;
    internal AttackType Attack;
    internal PowerTaskList Origin;
    internal List<PowerTask> Tasks = new List<PowerTask>();
    public AttackType GetAttackType() => Attack;
    public int GetId() => 524;
    public PegasusGame.HistoryBlock.Type GetBlockType() => Block;
    public bool IsSubSpellTaskList() => IsSubSpell;
    public PowerTaskList GetOrigin() => Origin ?? this;
    public List<PowerTask> GetTaskList() => Tasks;
}

internal sealed class PowerProcessor
{
    internal readonly Queue<PowerTaskList> Queue = new Queue<PowerTaskList>();
    internal readonly List<PowerTaskList> AllTaskLists = new List<PowerTaskList>();
    internal PowerTaskList Current;
    internal bool HistoryBlocking;
    internal int HistoryFinishes;
    public PowerTaskList GetCurrentTaskList() => Current;
    public bool IsHistoryBlocking() => HistoryBlocking;
    public void ForceStopHistoryBlocking() => HistoryBlocking = false;
    public void ForEachTaskList(Action<int, PowerTaskList> action)
    {
        for (int i = 0; i < AllTaskLists.Count; i++) action(i, AllTaskLists[i]);
    }
    internal void OnBigCardFinished() { HistoryBlocking = false; HistoryFinishes++; }
}

internal sealed class GameState
{
    private readonly PowerProcessor processor;
    internal readonly Dictionary<int, Entity> Entities = new Dictionary<int, Entity>();
    internal static GameState Instance;
    internal GameState(PowerProcessor processor) { this.processor = processor; }
    public static GameState Get() => Instance;
    public PowerProcessor GetPowerProcessor() => processor;
    public Entity GetEntity(int id) => Entities.TryGetValue(id, out var ent) ? ent : null;
}

internal static class ClientBridge
{
    internal static bool OwnsLiveMatch;
    internal static string DiagnosticMatchId;
}

namespace PegasusGame
{
    internal static class HistoryBlock { internal enum Type { ATTACK, GAME_RESET } }
}

namespace BepInEx.Logging
{
    internal sealed class ManualLogSource
    {
        internal readonly List<string> Messages = new List<string>();
        public void LogWarning(object message) => Messages.Add(message.ToString());
    }
}
