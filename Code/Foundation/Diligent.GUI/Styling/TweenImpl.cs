using System;

namespace Diligent.GUI;

// A node's tweens, and a GUI's data value's. These live apart from Node because a tween targets a
// node and Node itself does not see the tweens.
//
// A TWEEN REPLACES THE ONE ALREADY MOVING ITS PROPERTY, from the value showing, and the search has
// to look INSIDE groups: a sequence's current step is as much a running tween as a bare one. That
// is what VisitRunning walks, and it stops at a group that is done rather than descending into it.
//
// THE OWNER MARK COMES FROM ONE COUNTER FOR THE WHOLE LIBRARY, so two binaries that both make
// tweens cannot hand out the same mark and silently take each other's properties.
//
// SpringTo RETARGETS A SPRING ALREADY MOVING THE PROPERTY rather than starting a second one, which
// is the whole point of a spring: a drag that keeps changing its end should keep its speed, and
// starting again would jolt at every change.
//
// A DATA TWEEN HAS NO NODE, so it is added to the context's action manager directly and a GUI
// root's pause does not hold it. Its end is written as text because Tween parses its own values,
// which keeps one path through the parsing for every route.
//
// THE REFERENCE COUNTING IS GONE, and with it the comments about who releases what. The Beef handed
// back a reference the caller released, the manager and any group holding their own, and a script's
// handle holding one more; the collector answers all of that. What survives is the ORDER: a tween
// is shaped before it runs, and RunAction starts it, which is when it takes its property.

internal static partial class TweenDetail
{
    private static long s_nextOwner;

    /// A mark no other tween has had. See the file comment.
    public static ulong NextTweenOwner() => (ulong)System.Threading.Interlocked.Increment(
        ref s_nextOwner);
}

/// What TweenImpl keeps out of the public surface.
internal static partial class TweenImplDetail
{
    /// Calls `f(tween)` for each running tween, inside groups too. See the file comment.
    public static void VisitRunning(Action action, TweenVisitor f)
    {
        if (action.IsDone)
        {
            return;
        }

        if (action is Tween tween)
        {
            f(tween);
            return;
        }

        if (action is TweenGroup group)
        {
            group.ForEachRunning(step => VisitRunning(step, f));
        }
    }

    public static void ForEachRunningTween(Node node, TweenVisitor f)
    {
        node.ActionManager?.ForEachAction(action => VisitRunning(action, f));
    }

    /// Another tween of `tween`'s property on its node, running on its own or in a group, gives
    /// way to it.
    public static void ReplaceOthersOf(Tween tween)
    {
        Node? target = tween.ResolveTarget();
        if (target == null)
        {
            return;
        }

        ForEachRunningTween(target, other =>
        {
            if (!ReferenceEquals(other, tween)
                && ReferenceEquals(other.ResolveTarget(), target)
                && string.Equals(other.Property, tween.Property, StringComparison.Ordinal))
            {
                // The new one starts from the value it shows.
                other.Replace();
            }
        });
    }
}

internal delegate void TweenVisitor(Tween tween);

public partial class Node
{
    /// A tween of this node as Animate makes one, not yet running: a step for a group.
    public Tween CreateTween(ReadOnlySpan<char> property, ReadOnlySpan<char> to, float seconds) =>
        CreateTween(property, to, seconds, "ease");

    public Tween CreateTween(ReadOnlySpan<char> property, ReadOnlySpan<char> to, float seconds,
        ReadOnlySpan<char> easing)
    {
        Tween tween = new Tween(property, to, seconds,
            Easings.Parse(easing) ?? Easing.Ease());
        TargetAction(tween);
        return tween;
    }

    /// Moves `property` to `to` over `seconds` on the GUI's clock, eased as `easing` names. The
    /// property is named as a sheet names it and composes over the cascade, holding its end until
    /// stopped; a name no sheet knows is a reflected property. A tween of the same property
    /// replaces the running one, from the value showing. Inert on a node in no GUI.
    public Tween Animate(ReadOnlySpan<char> property, ReadOnlySpan<char> to, float seconds) =>
        Animate(property, to, seconds, "ease");

    public Tween Animate(ReadOnlySpan<char> property, ReadOnlySpan<char> to, float seconds,
        ReadOnlySpan<char> easing)
    {
        Tween tween = CreateTween(property, to, seconds, easing);

        // Its start replaces the one running.
        RunAction(tween);
        return tween;
    }

    /// Moves `property` toward `to` as a damped spring. See the file comment: a spring already
    /// moving it turns toward the new end from where it is, at the speed it has.
    public Tween SpringTo(ReadOnlySpan<char> property, ReadOnlySpan<char> to,
        float stiffness = 170.0f, float damping = 26.0f, float mass = 1.0f)
    {
        Tween? running = null;
        string name = property.ToString();
        TweenImplDetail.ForEachRunningTween(this, tween =>
        {
            if (tween.IsSpring && ReferenceEquals(tween.ResolveTarget(), this)
                && string.Equals(tween.Property, name, StringComparison.Ordinal))
            {
                running = tween;
            }
        });

        if (running != null)
        {
            running.Spring(stiffness, damping, mass);
            running.Retarget(to);
            return running;
        }

        Tween created = CreateTween(property, to, 0.0f);
        created.Spring(stiffness, damping, mass);
        RunAction(created);
        return created;
    }

    /// Runs `group` on this node's GUI clock.
    public void Play(TweenGroup? group)
    {
        if (group != null)
        {
            RunAction(group);
        }
    }

    /// Stops what moves `property` and gives it back to the sheet; a tween that ended holds its
    /// end until this. False when nothing moved it.
    public bool StopAnimation(ReadOnlySpan<char> property)
    {
        bool stopped = false;
        string name = property.ToString();
        TweenImplDetail.ForEachRunningTween(this, tween =>
        {
            if (ReferenceEquals(tween.ResolveTarget(), this)
                && string.Equals(tween.Property, name, StringComparison.Ordinal))
            {
                tween.Cancel();
                stopped = true;
            }
        });

        if (this is UINode node)
        {
            stopped = node.RemoveMotion(name) || stopped;
        }

        return stopped;
    }
}

public partial class GUIContext
{
    /// A data value's tween as AnimateData makes one, not yet running: a step for a group.
    public Tween CreateDataTween(ReadOnlySpan<char> name, double to, float seconds) =>
        CreateDataTween(name, to, seconds, "ease");

    public Tween CreateDataTween(ReadOnlySpan<char> name, double to, float seconds,
        ReadOnlySpan<char> easing)
    {
        // As text, because Tween parses its own values. See the file comment.
        Tween tween = new Tween(name, GuiValue.Format(to), seconds,
            Easings.Parse(easing) ?? Easing.Ease());
        tween.TargetData(Data);
        return tween;
    }

    /// Moves data value `name` to `to` over `seconds` on the GUI's clock: whatever is bound to it
    /// follows each frame, in the value's own type. A tween of the same name replaces the running
    /// one, from the value showing, and a GUI root's pause does not hold it.
    public Tween AnimateData(ReadOnlySpan<char> name, double to, float seconds) =>
        AnimateData(name, to, seconds, "ease");

    public Tween AnimateData(ReadOnlySpan<char> name, double to, float seconds,
        ReadOnlySpan<char> easing)
    {
        Tween tween = CreateDataTween(name, to, seconds, easing);

        // Its start replaces the one moving the value.
        ActionManager.AddAction(tween);
        return tween;
    }
}
