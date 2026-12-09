using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// Values that update what depends on them (after AUI's property system: dependency tracking, no
// manual subscriptions). A Property holds a value and records who reads it; a Computed is a value
// derived from others, re-evaluated lazily when one of them changes; an Effect runs a function
// and runs it again when something it read changes. Nothing subscribes by hand: what an
// evaluation reads is what it depends on, found again on every run, so a branch that stops
// reading a value stops depending on it.
//
// Changes push invalidation and pull values: a Property's change marks Computeds stale (they
// recompute when next read) and queues Effects on their scheduler, which a SceneRoot flushes
// once a frame, so a burst of changes costs one run per effect. An effect without a scheduler
// (a node outside any scene, a test) runs at once.
//
// The evaluation in progress is per thread, not per GUI: two GUIs never share an observer, and
// an evaluation never spans threads. Single-threaded otherwise, like the tree.
//
// WHAT HAPPENED TO THE DESTRUCTORS. The Beef gave four of these types a `~this`, because its
// links are raw pointers and a deleted object must unlink or leave a dangling one. Here the links
// are references and the collector takes cycles, so most of that work has nothing to do. Two
// pieces of it are NOT about memory and survive as Dispose:
//   - An Effect must leave its scheduler's queue, or a scheduler holding the last reference to a
//     retired effect still runs it. Effect is IDisposable, and a disposed one also unlinks from
//     its sources so a later change cannot queue it again.
//   - A retired EffectScheduler must release the effects queued on it, or each keeps pointing at
//     a scheduler that will never flush, and IsQueued stays true forever: the effect then
//     silently stops responding to changes, which is worse than a leak.
// Observable, Observer and Property need no Dispose: nothing runs them, and an observer that
// keeps a property alive is keeping something it may yet read. DetachAll stays public for an
// owner that wants to cut the links itself.

/// Something that may be read and may change: links itself to whoever read it, and tells them
/// when it changes.
public sealed class Observable
{
    private readonly List<Observer> m_observers = [];

    public int ObserverCount => m_observers.Count;

    /// The observers, for Observer to unlink itself. Internal because the Beef reached across
    /// with `[Friend]`, which is this assembly's own business either way.
    internal List<Observer> Observers => m_observers;

    /// Records a read by the evaluating observer, if any (once per evaluation).
    public void Track()
    {
        Observer? observer = Observer.Current;
        if (observer == null)
        {
            return;
        }

        if (observer.Sources.Contains(this))
        {
            return;
        }

        observer.Sources.Add(this);
        m_observers.Add(observer);
    }

    /// Everything that read this is told it changed (Computeds go stale, Effects queue).
    public void Notify()
    {
        if (m_observers.Count == 0)
        {
            return;
        }

        // A copy: an observer told may re-evaluate at once (no scheduler) and relink.
        Observer[] observers = [.. m_observers];
        foreach (Observer observer in observers)
        {
            observer.Invalidate();
        }
    }

    /// Unlinks every observer from this value.
    public void DetachAll()
    {
        foreach (Observer observer in m_observers)
        {
            _ = observer.Sources.Remove(this);
        }

        m_observers.Clear();
    }
}

/// Something that reads: a Computed or an Effect. Its sources are what its last evaluation read.
public abstract class Observer
{
    /// The observer evaluating on this thread (the one a read is recorded for), or null.
    [ThreadStatic]
    private static Observer? s_current;

    private readonly List<Observable> m_sources = [];

    public int SourceCount => m_sources.Count;

    internal static Observer? Current => s_current;

    internal List<Observable> Sources => m_sources;

    /// Runs `fn` with no observer: what it reads is not recorded (an effect's writes that read a
    /// value first, a native handler called from inside an evaluation).
    public static T Untracked<T>(Func<T> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        Observer? previous = s_current;
        s_current = null;
        try
        {
            return fn();
        }
        finally
        {
            s_current = previous;
        }
    }

    // System.Action IN FULL, here and below. This module declares an Action of its own,
    // the undoable action of Scene/Action.bf, and inside the Diligent.GUI namespace that
    // name finds the class rather than the delegate. Written out as the port writes
    // System.Math beside Diligent.Core.Math, which also says to a reader that the short
    // name here would mean something else.
    public static void Untracked(System.Action fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        Observer? previous = s_current;
        s_current = null;
        try
        {
            fn();
        }
        finally
        {
            s_current = previous;
        }
    }

    /// A source changed.
    public abstract void Invalidate();

    /// Runs `fn` as this observer: the sources of the last run are dropped, and what `fn` reads
    /// becomes the new ones.
    protected T Evaluate<T>(Func<T> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        ClearSources();
        Observer? previous = s_current;
        s_current = this;
        try
        {
            return fn();
        }
        finally
        {
            s_current = previous;
        }
    }

    protected void Evaluate(System.Action fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        ClearSources();
        Observer? previous = s_current;
        s_current = this;
        try
        {
            fn();
        }
        finally
        {
            s_current = previous;
        }
    }

    protected void ClearSources()
    {
        foreach (Observable source in m_sources)
        {
            _ = source.Observers.Remove(this);
        }

        m_sources.Clear();
    }
}

/// A value that records its readers and tells them when it changes. Setting it to what it is
/// changes nothing. For a value type; text is StringProperty.
///
/// The Beef constrained T to having an `==` operator; C# compares through
/// EqualityComparer&lt;T&gt;.Default, which is the same test for a type that defines one and a
/// working test for a type that does not.
public sealed class Property<T>
{
    private readonly Observable m_changed = new Observable();
    private T m_value;

    public Property()
    {
        m_value = default!;
    }

    public Property(T value)
    {
        m_value = value;
    }

    public Observable Changed => m_changed;

    public T Get()
    {
        m_changed.Track();
        return m_value;
    }

    /// The value without recording the read.
    public T Peek() => m_value;

    /// Whether the value changed (and its readers were told).
    public bool Set(T value)
    {
        if (EqualityComparer<T>.Default.Equals(m_value, value))
        {
            return false;
        }

        m_value = value;
        m_changed.Notify();
        return true;
    }
}

/// Property for text.
///
/// One divergence, and it removes a hazard. The Beef owned a `String` and handed out a
/// `StringView` of it, valid only until the next Set; a C# string is immutable, so Get returns
/// the string itself and a reader that keeps it keeps a value that cannot change underneath it.
public sealed class StringProperty
{
    private readonly Observable m_changed = new Observable();
    private string m_value;

    public StringProperty() => m_value = string.Empty;

    public StringProperty(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        m_value = value;
    }

    public Observable Changed => m_changed;

    public string Get()
    {
        m_changed.Track();
        return m_value;
    }

    /// The value without recording the read.
    public string Peek() => m_value;

    /// Whether the value changed (and its readers were told).
    public bool Set(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (string.Equals(m_value, value, StringComparison.Ordinal))
        {
            return false;
        }

        m_value = value;
        m_changed.Notify();
        return true;
    }
}

/// A value derived from others: evaluated when first read, then again only when read after one
/// of the values it read changed. It records its own readers, as a Property does.
public sealed class Computed<T> : Observer
{
    private readonly Func<T> m_expression;
    private readonly Observable m_changed = new Observable();
    private T m_value;
    private bool m_stale = true;

    /// The Beef took OWNERSHIP of `expression`; here the delegate is just held.
    public Computed(Func<T> expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        m_expression = expression;
        m_value = default!;
    }

    public bool IsStale => m_stale;

    public Observable Changed => m_changed;

    public T Get()
    {
        m_changed.Track();
        if (m_stale)
        {
            m_value = Evaluate(m_expression);
            m_stale = false;
        }

        return m_value;
    }

    public override void Invalidate()
    {
        if (m_stale)
        {
            // Its readers were told already.
            return;
        }

        m_stale = true;
        m_changed.Notify();
    }
}

/// Where effects wait to run: a GUIContext holds one and flushes it once a frame, for all its
/// roots, so changes in between cost one run of each effect they reach.
public sealed class EffectScheduler : IDisposable
{
    /// How many rounds a flush runs before giving up on settling.
    private const int MaxRounds = 16;

    private List<Effect?> m_queue = [];

    /// The round being run (an effect disposed meanwhile is nulled here).
    private List<Effect?> m_batch = [];

    public bool HasPending => m_queue.Count != 0;

    public void Queue(Effect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        m_queue.Add(effect);
    }

    public void Forget(Effect effect)
    {
        _ = m_queue.Remove(effect);
        for (int i = 0; i < m_batch.Count; i++)
        {
            if (m_batch[i] == effect)
            {
                m_batch[i] = null;
            }
        }
    }

    /// Runs the queued effects, and those their runs queue, at most a few rounds (an effect that
    /// changes what it reads would never settle). How many ran.
    public uint Flush()
    {
        uint ran = 0;
        for (int round = 0; (round < MaxRounds) && (m_queue.Count != 0); round++)
        {
            (m_batch, m_queue) = (m_queue, m_batch);
            m_queue.Clear();
            for (int i = 0; i < m_batch.Count; i++)
            {
                Effect? effect = m_batch[i];
                if ((effect == null) || (effect.QueuedOn != this))
                {
                    // Disposed, or run since.
                    continue;
                }

                effect.Run();
                ran++;
            }

            m_batch.Clear();
        }

        return ran;
    }

    /// Releases the effects waiting on this scheduler, so none is left pointing at one that will
    /// never flush. See the note at the top of this file.
    public void Dispose()
    {
        foreach (Effect? effect in m_queue)
        {
            if (effect != null)
            {
                effect.QueuedOn = null;
            }
        }

        foreach (Effect? effect in m_batch)
        {
            if (effect != null)
            {
                effect.QueuedOn = null;
            }
        }

        m_queue.Clear();
        m_batch.Clear();
    }
}

/// A function run once at creation and again whenever something it read changed: on its
/// scheduler's next flush, or at once when it has none.
public sealed class Effect : Observer, IDisposable
{
    /// How many times a body may ask to run again before it is cut off.
    private const int MaxRounds = 16;

    private readonly System.Action m_body;
    private readonly Func<EffectScheduler?>? m_scheduler;
    private uint m_runs;

    /// Inside the body.
    private bool m_running;

    /// Told to run again meanwhile.
    private bool m_rerun;

    /// `scheduler` names where it waits; asked at each change, so an effect owned by a node finds
    /// the scheduler of the scene the node is in now. The Beef took OWNERSHIP of both delegates;
    /// here they are just held.
    public Effect(System.Action body, Func<EffectScheduler?>? scheduler = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        m_body = body;
        m_scheduler = scheduler;
        Run();
    }

    public uint RunCount => m_runs;

    public bool IsQueued => QueuedOn != null;

    internal EffectScheduler? QueuedOn { get; set; }

    /// Runs the body. An effect told to run again while it runs (its body changed what it read,
    /// with no scheduler to wait on) runs again after it finishes, not inside itself, a few times
    /// at most: one that never settles is cut off rather than recursing without end.
    public void Run()
    {
        QueuedOn = null;
        if (m_running)
        {
            m_rerun = true;
            return;
        }

        m_running = true;
        for (int round = 0; round < MaxRounds; round++)
        {
            m_rerun = false;
            m_runs++;
            Evaluate(m_body);
            if (!m_rerun)
            {
                break;
            }
        }

        m_running = false;
    }

    public override void Invalidate()
    {
        if (m_running)
        {
            // After this run, not inside it.
            m_rerun = true;
            return;
        }

        if (QueuedOn != null)
        {
            return;
        }

        EffectScheduler? scheduler = (m_scheduler != null) ? m_scheduler() : null;
        if (scheduler == null)
        {
            Run();
            return;
        }

        QueuedOn = scheduler;
        scheduler.Queue(this);
    }

    /// Leaves the scheduler's queue and unlinks from what it read, so it never runs again. See
    /// the note at the top of this file: this is the one destructor whose work is about behaviour
    /// rather than memory.
    public void Dispose()
    {
        if (QueuedOn != null)
        {
            QueuedOn.Forget(this);
            QueuedOn = null;
        }

        ClearSources();
    }
}
