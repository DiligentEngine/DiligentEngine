namespace Diligent.GUI.Tests;

using System;
using System.Collections.Generic;
using Xunit;
using Action = Diligent.GUI.Action;

/// An action that records every tick it is given, so the time scale can be read off it, and that
/// finishes when told to.
internal sealed class RecordingAction : Action
{
    private bool m_done;

    public List<TimeSpan> Ticks { get; } = [];

    public override bool IsDone => m_done;

    public override float CurrentProgress => 0.0f;

    public override TimeSpan TotalTime => TimeSpan.FromSeconds(1.0);

    /// It CAN move its target, so it is never written quietly: the probe action is the one that
    /// cannot.
    public override bool CanMoveTarget => true;

    public override void Start()
    {
    }

    public override void Stop() => m_done = true;

    public override void Update(TimeSpan elapsed) => Ticks.Add(elapsed);

    public void Finish() => m_done = true;
}

/// A node that reports a drawn frame of its own, so a target can be out of view without a GUI to
/// draw it. LastDrawnFrame is virtual for exactly this reason: a root overrides it to answer from
/// the host's count.
internal sealed class OutOfViewNode : Node
{
    public override uint LastDrawnFrame => 5;
}

/// Reads its target's open quiet invalidations from inside its own Update, which is the only
/// moment the manager's bracket is open.
internal sealed class QuietWatcher : Action
{
    private readonly Node m_node;

    public QuietWatcher(Node node) => m_node = node;

    public int SeenInsideUpdate { get; private set; }

    public bool Moves { get; set; }

    public override bool IsDone => false;

    public override bool CanMoveTarget => Moves;

    public override float CurrentProgress => 0.0f;

    public override TimeSpan TotalTime => TimeSpan.FromSeconds(1.0);

    public override void Start()
    {
    }

    public override void Stop()
    {
    }

    public override void Update(TimeSpan elapsed) =>
        SeenInsideUpdate = m_node.QuietInvalidations;
}

/// Empties the manager from inside its own Update.
internal sealed class ClearingAction : Action
{
    private readonly ActionManager m_manager;

    public ClearingAction(ActionManager manager) => m_manager = manager;

    public override bool IsDone => false;

    public override float CurrentProgress => 0.0f;

    public override TimeSpan TotalTime => TimeSpan.FromSeconds(1.0);

    public override void Start()
    {
    }

    public override void Stop()
    {
    }

    public override void Update(TimeSpan elapsed) => m_manager.Clear();
}

/// The action manager: what it starts, what it drops, how a time scale reaches each tick, and the
/// quiet bracket around an action that cannot bring its target into view.
///
/// NOT THE BEEF'S CASES, and it has none that reach this type directly: all seven of its
/// references go through root.ActionManager, so they build a SceneRoot and come with it. This is
/// the third stage of Node.bf, which carries the three members the manager reads.
public class ActionManagerTests
{
    [Fact]
    public void AnAddedActionIsStartedAndCountedAndAFinishedOneIsDroppedOnTheNextTick()
    {
        ActionManager manager = new ActionManager();
        Assert.True(manager.IsEmpty);

        ProbeAction action = new ProbeAction();
        manager.AddAction(action);
        Assert.True(action.Started);
        Assert.Equal(1, manager.Count);
        Assert.False(manager.IsEmpty);

        // Still running: it stays, and it is ticked.
        manager.Update(TimeSpan.FromSeconds(1.0));
        Assert.Equal(1, manager.Count);

        // Done: dropped as the tick that found it done ends.
        action.Stopped = true;
        manager.Update(TimeSpan.FromSeconds(1.0));
        Assert.True(manager.IsEmpty);

        // A null action is no action.
        manager.AddAction(null);
        Assert.True(manager.IsEmpty);
    }

    [Fact]
    public void AnActionWhoseTargetWasDestroyedIsDroppedWithoutBeingTicked()
    {
        ActionManager manager = new ActionManager();
        ElementTable table = new ElementTable();
        Node node = new Node();
        uint slot = table.Take(node);

        RecordingAction action = new RecordingAction
        {
            Target = node,
        };
        action.SetWeakTarget(new Action.WeakTarget(table, slot, table.Generation(slot),
            static weak => weak.Table?.Resolve(weak.Slot, weak.Generation)));
        manager.AddAction(action);

        // Its target resolves, so it runs.
        manager.Update(TimeSpan.FromSeconds(1.0));
        Assert.Single(action.Ticks);
        Assert.Equal(1, manager.Count);

        // The target goes. The weak hold stops resolving, and an action with a target set but
        // none resolving is dropped, untouched: this is why the two are distinguished at all.
        table.Free(slot);
        manager.Update(TimeSpan.FromSeconds(1.0));
        Assert.True(manager.IsEmpty);
        Assert.Single(action.Ticks);
    }

    /// An action with no target at all is not a dropped action: Target is null and nothing
    /// resolves, which is the same pair of answers, so the manager checks Target to tell them
    /// apart.
    [Fact]
    public void AnActionWithNoTargetKeepsRunning()
    {
        ActionManager manager = new ActionManager();
        RecordingAction action = new RecordingAction();
        manager.AddAction(action);

        manager.Update(TimeSpan.FromSeconds(1.0));
        manager.Update(TimeSpan.FromSeconds(1.0));
        Assert.Equal(2, action.Ticks.Count);
        Assert.Equal(1, manager.Count);
    }

    [Fact]
    public void TheTimeScaleStretchesEachTickAndZeroStopsTheActionWithoutDroppingIt()
    {
        ActionManager manager = new ActionManager();
        Node node = new Node();
        RecordingAction action = new RecordingAction
        {
            Target = node,
        };
        manager.AddAction(action);

        // No scale at all: the tick passes through untouched.
        manager.Update(TimeSpan.FromSeconds(1.0));
        Assert.Equal(TimeSpan.FromSeconds(1.0), action.Ticks[0]);

        // A scale of exactly 1 is the same path, and must not go through the arithmetic.
        manager.Update(TimeSpan.FromSeconds(1.0), static _ => 1.0f);
        Assert.Equal(TimeSpan.FromSeconds(1.0), action.Ticks[1]);

        // Half speed: half the time reaches the action.
        manager.Update(TimeSpan.FromSeconds(1.0), static _ => 0.5f);
        Assert.Equal(TimeSpan.FromSeconds(0.5), action.Ticks[2]);

        // Paused: no tick at all, and the action stays. A root that pauses a subtree leaves its
        // actions where they are rather than ending them.
        manager.Update(TimeSpan.FromSeconds(1.0), static _ => 0.0f);
        Assert.Equal(3, action.Ticks.Count);
        Assert.Equal(1, manager.Count);

        // A negative scale is no more a tick than zero is.
        manager.Update(TimeSpan.FromSeconds(1.0), static _ => -2.0f);
        Assert.Equal(3, action.Ticks.Count);
    }

    /// The scale is carried in ticks rather than through TimeSpan.FromSeconds, which would round
    /// to whole milliseconds; a third of a frame is not a whole number of them.
    [Fact]
    public void AScaledTickKeepsItsSubMillisecondPart()
    {
        ActionManager manager = new ActionManager();
        Node node = new Node();
        RecordingAction action = new RecordingAction
        {
            // It needs a target: the scale is asked for a node, so an action with none is never
            // scaled at all, which the case below this one states.
            Target = node,
        };
        manager.AddAction(action);

        // A sixtieth of a second at a third speed: 0.00555... seconds, which is not a whole
        // number of milliseconds.
        manager.Update(TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60),
            static _ => 1.0f / 3.0f);

        TimeSpan given = action.Ticks[0];
        Assert.True(given.Ticks % TimeSpan.TicksPerMillisecond != 0,
            "rounded to whole milliseconds: " + given.Ticks.ToString());
        Assert.InRange(given.TotalSeconds, 0.00555, 0.00556);
    }

    /// The scale is a question about a NODE, so an action with no target runs at full speed
    /// whatever the scale says. Worth its own case: the manager asks for the scale only when it
    /// has a target to ask about, and a pause that was meant to stop everything leaves such an
    /// action running.
    [Fact]
    public void AnActionWithNoTargetIsNeverScaled()
    {
        ActionManager manager = new ActionManager();
        RecordingAction free = new RecordingAction();
        manager.AddAction(free);

        bool asked = false;
        manager.Update(TimeSpan.FromSeconds(1.0), _ =>
        {
            asked = true;
            return 0.0f;
        });

        // The scale was never asked for, and the full tick arrived.
        Assert.False(asked);
        Assert.Equal(TimeSpan.FromSeconds(1.0), free.Ticks[0]);

        // The same action with a target is scaled, so it is the target that decides.
        free.Target = new Node();
        manager.Update(TimeSpan.FromSeconds(1.0), static _ => 0.5f);
        Assert.Equal(TimeSpan.FromSeconds(0.5), free.Ticks[1]);
    }

    [Fact]
    public void AnActionThatCannotMoveAnOutOfViewTargetIsWrittenQuietly()
    {
        ActionManager manager = new ActionManager();

        // Out of view: its last drawn frame is 5 and it was drawn in none.
        OutOfViewNode hidden = new OutOfViewNode();
        Assert.True(hidden.WasOutOfView);
        Assert.Equal(0, hidden.QuietInvalidations);

        QuietWatcher quiet = new QuietWatcher(hidden)
        {
            Target = hidden,
        };
        manager.AddAction(quiet);

        manager.Update(TimeSpan.FromSeconds(1.0));

        // The bracket was open while it ran, and is closed again after.
        Assert.Equal(1, quiet.SeenInsideUpdate);
        Assert.Equal(0, hidden.QuietInvalidations);
    }

    [Fact]
    public void AnActionInViewOrOneThatCanMoveItsTargetIsNotWrittenQuietly()
    {
        ActionManager manager = new ActionManager();

        // In view: a plain node has no drawn frame to be behind, so it is not out of view.
        Node shown = new Node();
        Assert.False(shown.WasOutOfView);

        QuietWatcher inView = new QuietWatcher(shown)
        {
            Target = shown,
        };
        manager.AddAction(inView);
        manager.Update(TimeSpan.FromSeconds(1.0));
        Assert.Equal(0, inView.SeenInsideUpdate);

        // Out of view, but it can bring its target back into view, so it must be seen: a tween
        // moving a culled node is exactly this case.
        OutOfViewNode hidden = new OutOfViewNode();
        QuietWatcher moving = new QuietWatcher(hidden)
        {
            Target = hidden,
            Moves = true,
        };
        manager.AddAction(moving);
        manager.Update(TimeSpan.FromSeconds(1.0));
        Assert.Equal(0, moving.SeenInsideUpdate);
        Assert.Equal(0, hidden.QuietInvalidations);
    }

    [Fact]
    public void ActionsAreFoundByTagAndRemovedByTargetAndVisitedInOrder()
    {
        ActionManager manager = new ActionManager();
        Node one = new Node();
        Node two = new Node();

        RecordingAction first = new RecordingAction { Target = one, Tag = 7 };
        RecordingAction second = new RecordingAction { Target = two, Tag = 9 };
        RecordingAction third = new RecordingAction { Target = one, Tag = 7 };
        manager.AddAction(first);
        manager.AddAction(second);
        manager.AddAction(third);

        // By tag: the first one with it, since a tag need not be unique.
        Assert.Same(first, manager.GetActionByTag(7));
        Assert.Same(second, manager.GetActionByTag(9));
        Assert.Null(manager.GetActionByTag(11));

        List<Action> visited = [];
        manager.ForEachAction(visited.Add);
        Assert.Equal<Action>([first, second, third], visited);

        // By target: both of that node's go, and the other stays.
        Assert.True(manager.RemoveAllActionsFromTarget(one));
        Assert.Equal(1, manager.Count);
        Assert.Same(second, manager.GetActionByTag(9));

        // Asking again removes nothing, and says so.
        Assert.False(manager.RemoveAllActionsFromTarget(one));

        manager.Clear();
        Assert.True(manager.IsEmpty);
    }

    [Fact]
    public void AnActionThatClearsTheManagerWhileItRunsEndsTheTick()
    {
        ActionManager manager = new ActionManager();
        RecordingAction after = new RecordingAction();

        // Its update empties the manager, which is what an action whose done callback tears down a
        // GUI amounts to. The loop must notice rather than read past the end.
        ClearingAction clearing = new ClearingAction(manager);
        manager.AddAction(clearing);
        manager.AddAction(after);

        manager.Update(TimeSpan.FromSeconds(1.0));

        Assert.True(manager.IsEmpty);
        Assert.Empty(after.Ticks);
    }

    [Fact]
    public void AnyActionAsksOnlyAboutActionsWhoseTargetIsStillThere()
    {
        ActionManager manager = new ActionManager();
        ElementTable table = new ElementTable();
        Node live = new Node();
        uint slot = table.Take(live);

        RecordingAction withTarget = new RecordingAction { Target = live, Tag = 3 };
        withTarget.SetWeakTarget(new Action.WeakTarget(table, slot, table.Generation(slot),
            static weak => weak.Table?.Resolve(weak.Slot, weak.Generation)));
        manager.AddAction(withTarget);

        // An action with no target is never a match: the question is about a pair.
        manager.AddAction(new RecordingAction { Tag = 3 });

        Assert.True(manager.AnyAction((a, t) => (a.Tag == 3) && ReferenceEquals(t, live)));
        Assert.False(manager.AnyAction(static (a, _) => a.Tag == 99));

        // Once the target is gone the action is still in the list until the next tick, and it is
        // already no match.
        table.Free(slot);
        Assert.False(manager.AnyAction(static (a, _) => a.Tag == 3));
        Assert.Equal(2, manager.Count);
    }
}
