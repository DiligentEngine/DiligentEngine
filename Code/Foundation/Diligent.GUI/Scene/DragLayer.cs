using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// A drag's layer in the top layer: the root's size, passing the pointer through, with its children
// (the preview, the hint) each at the point the dispatcher gives it, at its own size.
//
// IT REMEMBERS WHERE TO PUT EACH CHILD, by identity, and that is the whole of it. A drag's preview
// and its hint are ordinary nodes placed at pointer positions rather than by any layout, so this
// keeps a point per child and arranges each there. A child that has gone, such as a hint replaced
// by another, is forgotten on the next children change; the stored node is COMPARED and never
// followed, so a stale one is harmless.

/// A drag's layer in the top layer.
public partial class DragLayer : Node
{
    private readonly List<Placed> m_placed = [];

    /// Puts `child` at `at`, in this layer's space.
    public void Place(Node child, Float2 at)
    {
        for (int i = 0; i < m_placed.Count; i++)
        {
            if (m_placed[i].Child == child)
            {
                m_placed[i] = new Placed(child, at);
                RequestLayout();
                return;
            }
        }

        m_placed.Add(new Placed(child, at));
        RequestLayout();
    }

    /// A child gone, such as a hint replaced, is forgotten; matched by identity, never followed.
    public override void OnChildrenChanged()
    {
        for (int i = m_placed.Count - 1; i >= 0; i--)
        {
            if (!Holds(m_placed[i].Child))
            {
                m_placed.RemoveAt(i);
            }
        }
    }

    public override void OnLayout()
    {
        foreach (Placed p in m_placed)
        {
            if (Holds(p.Child))
            {
                Float2 size = p.Child.Measure(new LayoutConstraints());
                p.Child.Arrange(new Rect(p.At.X, p.At.Y, size.X, size.Y));
            }
        }
    }

    /// Whether `child` is one of its children, by identity.
    private bool Holds(Node child)
    {
        for (int i = 0; i < ChildCount; i++)
        {
            if (GetChildAt(i) == child)
            {
                return true;
            }
        }

        return false;
    }

    /// One child and where it goes.
    private readonly partial struct Placed
    {
        public Placed(Node child, Float2 at)
        {
            Child = child;
            At = at;
        }

        /// Its child: compared, never followed.
        public Node Child { get; }

        public Float2 At { get; }
    }
}
