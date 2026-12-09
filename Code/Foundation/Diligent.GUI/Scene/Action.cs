using System;

namespace Diligent.GUI;

// Action: the base of what runs on a GUI's clock (the tweens, a widget's TickAction). An abstract
// lifecycle (Start, Stop, Update, IsDone) driven by the ActionManager, with a target, a tag, an id
// and an OnDone callback. The target is not owned: a node destroyed mid-animation takes its
// actions with it through the weak hold Node.RunAction gives them.
//
// THE REFERENCE COUNTING IS GONE, and with it the reason the Beef gave for the weak hold. It said
// an action whose target is gone is "dropped rather than run on freed memory", and the collector
// answers that half by itself. THE WEAK HOLD STAYS ANYWAY, because its other half is not about
// memory: the slot and generation in an element table answer whether the node is still IN THE GUI,
// which is a question about identity that a live reference cannot answer. An action kept past its
// GUI reads its target as gone, as it did before.
//
// It is also why this file could be ported before Node: every use of ElementTable here was either
// the type itself, which the skeleton declares, or an AddRef and a ReleaseRef, which the collector
// deletes. Nothing reaches into a member of it.

public enum ActionType
{
    OnStart,
    OnStop,
    OnUpdate,
    OnDone,
}

/// Resolves a weak hold to its node, or null once it is gone. The Beef used a Beef `function`, a
/// raw pointer that cannot capture; a named delegate says the same thing and stays verifiable.
public delegate Node? WeakTargetResolver(Action.WeakTarget weak);

/// What runs when an action finishes.
public delegate void ActionCallback(Action action);

public abstract partial class Action
{
    private ActionCallback? m_onDone;

    /// Not owned; read through ResolveTarget when held weakly.
    private Node? m_target;

    private WeakTarget m_weak = new WeakTarget();

    public abstract bool IsDone { get; }

    public abstract float CurrentProgress { get; }

    public abstract TimeSpan TotalTime { get; }

    /// Whether it can change where its target is, how big, or how far its drawing reaches: an
    /// animation that could bring a node out of view into view. One that cannot asks for no frames
    /// while its target is out of view; it still runs, so it is caught up when the target shows.
    /// True unless an action knows better.
    public virtual bool CanMoveTarget => true;

    /// Whether running it asks for frames. One that only keeps time, and changes what shows
    /// through the usual paths (a node added, a class set), says no: what it changes invalidates,
    /// and a frame with no change is skipped. True unless an action knows better.
    public virtual bool AsksForFrames => true;

    /// How much of the time its last Update was given ran past its end: a group's next step starts
    /// with it, so a sequence keeps time whatever the frames.
    public virtual TimeSpan Overrun => default;

    public ulong Id { get; set; }

    public ulong Tag { get; set; }

    /// The node it acts on; not owned.
    public Node? Target
    {
        get => m_target;
        set
        {
            m_target = value;
            OnTargetChange();
        }
    }

    public abstract void Start();

    public abstract void Stop();

    public abstract void Update(TimeSpan elapsed);

    /// Holds `weak` instead of the hold it had. The Beef took a reference on the new table and
    /// released the old one; the collector does that.
    public void SetWeakTarget(WeakTarget weak) => m_weak = weak;

    /// The target when it is alive, or when none was held weakly; null once it is gone.
    public Node? ResolveTarget() =>
        (m_weak.Resolve != null) ? m_weak.Resolve(m_weak) : m_target;

    public void SetOnDone(ActionCallback? callback) => m_onDone = callback;

    protected virtual void OnTargetChange()
    {
    }

    protected void FireDone() => m_onDone?.Invoke(this);

    /// A weak hold on the target, resolved through its GUI's element table, which Node.RunAction
    /// sets: an action whose target has left the GUI is dropped rather than run on a node that is
    /// no longer there.
    public partial struct WeakTarget
    {
        public WeakTarget()
        {
        }

        public WeakTarget(ElementTable? table, uint slot, uint generation,
            WeakTargetResolver? resolve)
        {
            Table = table;
            Slot = slot;
            Generation = generation;
            Resolve = resolve;
        }

        public ElementTable? Table { get; set; }

        public uint Slot { get; set; }

        public uint Generation { get; set; }

        public WeakTargetResolver? Resolve { get; set; }
    }
}
