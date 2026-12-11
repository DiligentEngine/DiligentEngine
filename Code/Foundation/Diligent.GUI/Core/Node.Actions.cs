using Diligent.VG;

namespace Diligent.GUI;

// Running an action on a node, and the chrome measurements the box and the scrollbars both read.
//
// AN ACTION HOLDS ITS TARGET WEAKLY AS WELL AS DIRECTLY, which is the point of TargetAction: a
// node destroyed mid-animation takes its actions with it, because the manager drops any action
// whose weak hold stops resolving. The Beef needed that so an action could not run on freed
// memory; here the node would still be alive as long as the action held it, which is worse rather
// than better, since an animation would keep a removed subtree in the GUI's clock for ever. So the
// weak hold earns its place for a different reason than it was written for.

public partial class Node
{
    private bool m_flinging;

    /// Padding and border: what lies between the box's edge and its content.
    public Thickness Chrome
    {
        get
        {
            Thickness b = BorderThickness;
            Thickness p = Padding;
            return new Thickness(
                p.Left + b.Left,
                p.Top + b.Top,
                p.Right + b.Right,
                p.Bottom + b.Bottom);
        }
    }

    /// The box's border widths, which are its NodeBox's: the part of its chrome a sheet's border
    /// gives.
    public Thickness BorderThickness
    {
        get
        {
            BorderWidths w = m_box.BorderWidths;
            return new Thickness(w.Left, w.Top, w.Right, w.Bottom);
        }
    }

    /// The local bounds inset by the padding and border: where content and children go.
    public Rect ContentBounds
    {
        get
        {
            Thickness c = Chrome;
            return new Rect(
                c.Left,
                c.Top,
                System.MathF.Max(0.0f, m_size.X - c.TotalHorizontal),
                System.MathF.Max(0.0f, m_size.Y - c.TotalVertical));
        }
    }

    /// Starts `action` on this node, through the GUI's clock. A node in no GUI has no clock, so
    /// the action is targeted and then dropped.
    ///
    /// ONE OF NODE'S OUTWARD CALLS, and the only one of the four that reaches the action manager
    /// rather than the dispatcher or the commands. It is null-guarded the same way: ActionManager
    /// walks to the root and answers null outside a GUI.
    public void RunAction(Action? action)
    {
        if (action == null)
        {
            return;
        }

        TargetAction(action);
        ActionManager?.AddAction(action);
    }

    /// Makes this node `action`'s target, held weakly too. RunAction does it; a step of a group is
    /// targeted so, then run by its group.
    public void TargetAction(Action action)
    {
        System.ArgumentNullException.ThrowIfNull(action);

        action.Target = this;
        ElementRef elementRef = TakeElementRef();
        if (elementRef.Table != null)
        {
            action.SetWeakTarget(new Action.WeakTarget(
                elementRef.Table,
                elementRef.Slot,
                elementRef.Generation,
                ResolveActionTarget));
        }
    }

    public static Node? ResolveActionTarget(Action.WeakTarget weak) =>
        weak.Table?.Resolve(weak.Slot, weak.Generation);
}
