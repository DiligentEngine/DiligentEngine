using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// ActionManager: owns and ticks running actions. Owned by the SceneRoot; Node.RunAction forwards
// here.
//
// THE REFERENCE IT TOOK OF EACH ACTION IS THE COLLECTOR'S NOW. The Beef took a reference when it
// added an action and released it when the action finished, was removed, or the manager went; the
// list itself is that hold here, and dropping an action from the list is the whole of letting it
// go. The caller keeps whatever it holds either way, which was the point of the Beef's sentence
// about it.

/// Owns and ticks the actions running in one GUI.
public partial class ActionManager
{
    private readonly List<Action> m_actions = [];

    /// How many are running.
    public int Count => m_actions.Count;

    public bool IsEmpty => m_actions.Count == 0;

    /// Adds and starts an action.
    public void AddAction(Action? action)
    {
        if (action == null)
        {
            return;
        }

        action.Start();
        m_actions.Add(action);
    }

    /// Calls `visit(action)` for each running action.
    public void ForEachAction(ActionVisitor visit)
    {
        ArgumentNullException.ThrowIfNull(visit);

        foreach (Action action in m_actions)
        {
            visit(action);
        }
    }

    /// Ticks all actions, each by `elapsed` times its target's time scale, 1 without one; drops
    /// finished ones and those whose target is gone. An action that cannot bring its target into
    /// view, on a target out of view at the last frame, writes quietly: its target's invalidations
    /// mark it alone, asking for no frame.
    public void Update(TimeSpan elapsed, ActionTimeScale? scaleOf = null)
    {
        for (int i = 0; i < m_actions.Count;)
        {
            Action action = m_actions[i];
            Node? target = action.ResolveTarget();
            if ((target == null) && (action.Target != null))
            {
                // Its target was destroyed.
                m_actions.RemoveAt(i);
                continue;
            }

            float scale = ((scaleOf != null) && (target != null)) ? scaleOf(target) : 1.0f;

            // Out of view, an action that cannot bring its target into view changes nothing that
            // shows: what it writes marks the target alone, asking for no frame.
            bool quiet = (target != null) && target.WasOutOfView && !action.CanMoveTarget;
            if (quiet)
            {
                target!.BeginQuietInvalidation();
            }

            if (scale == 1.0f)
            {
                action.Update(elapsed);
            }
            else if (scale > 0.0f)
            {
                // By ticks: TimeSpan.FromSeconds would round to whole milliseconds.
                double seconds = (double)(float)elapsed.TotalSeconds * (double)scale;
                action.Update(new TimeSpan((long)(seconds * TimeSpan.TicksPerSecond)));
            }

            if (quiet)
            {
                target!.EndQuietInvalidation();
            }

            if (i >= m_actions.Count)
            {
                // An action cleared the manager.
                break;
            }

            if (m_actions[i].IsDone)
            {
                m_actions.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }
    }

    /// Whether an action is running that `matches(action, target)` takes, which is how a root asks
    /// whether it owes another frame.
    public bool AnyAction(ActionMatch matches)
    {
        ArgumentNullException.ThrowIfNull(matches);

        foreach (Action action in m_actions)
        {
            Node? target = action.ResolveTarget();
            if ((target != null) && matches(action, target))
            {
                return true;
            }
        }

        return false;
    }

    public bool RemoveAllActionsFromTarget(Node? target)
    {
        bool removed = false;
        for (int i = 0; i < m_actions.Count;)
        {
            if (m_actions[i].Target == target)
            {
                m_actions.RemoveAt(i);
                removed = true;
            }
            else
            {
                i++;
            }
        }

        return removed;
    }

    public Action? GetActionByTag(ulong tag)
    {
        foreach (Action action in m_actions)
        {
            if (action.Tag == tag)
            {
                return action;
            }
        }

        return null;
    }

    public void Clear() => m_actions.Clear();
}

/// How fast an action's time runs: its target's root may be paused, which is 0, or slowed.
///
/// The Beef declared this as a typealias nested in the manager. A C# delegate at namespace scope
/// is the nearest thing, as it was for the keymap's predicate and the action's weak resolver.
public delegate float ActionTimeScale(Node target);

/// What ForEachAction calls for each running action.
public delegate void ActionVisitor(Action action);

/// Whether a running action and its live target are the pair being looked for.
public delegate bool ActionMatch(Action action, Node target);
