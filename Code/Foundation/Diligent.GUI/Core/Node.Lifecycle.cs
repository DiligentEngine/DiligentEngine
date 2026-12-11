using Diligent.Core;

namespace Diligent.GUI;

// A node playing its way in and out, and what it tells a host about taking input.
//
// LEAVING AND ENTERING ARE STYLE STATES, not timers. A node that goes is put into `:leaving`,
// where the sheet's exit transition or animation runs, and the STYLE PASS removes it from its
// parent once what the sheet started has ended; a node that arrives is put into `:entering` the
// same way. So the node holds only the flags and the phase, and the pass decides when they end.
//
// LEAVING ENDS WHEN THE NODE LEAVES ITS PARENT, by this or any other removal, which is why
// RemoveChild clears m_leaving: a node taken back out of a removal is whole again rather than
// still half-faded.
//
// THE THREE FACTORIES ARE WHERE A NODE HANDS BACK A WIDGET, which is unusual for Node and worth
// noticing: a drag's preview, a drop's hint and a tooltip's content are all nodes the DISPATCHER
// will own and place, and any of them can be overridden to give something richer. The defaults
// here are the plain ones, and each shares the asking node's text style so a themed label does
// not hand back an unthemed preview.

public partial class Node
{
    /// Its entrance's first style is still to come.
    private bool m_entranceStart;

    /// The top of a tree a style pass ran over.
    private bool m_styledTree;

    /// Whether it is leaving, which is `:leaving`.
    public bool IsLeaving => m_leaving;

    /// Whether it or an ancestor is leaving.
    public bool IsTreeLeaving
    {
        get
        {
            for (Node? n = this; n != null; n = n.Parent)
            {
                if (n.m_leaving)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// An inert node and what it holds take no pointer, focus, navigation, keys or commands, and
    /// still draw: a game's screen under a blocking one. This is HTML's `inert`.
    public bool IsInert => m_inert;

    /// Whether it or an ancestor is inert or leaving, so it takes no input.
    public bool IsTreeInert
    {
        get
        {
            for (Node? n = this; n != null; n = n.Parent)
            {
                if (n.m_leaving || n.m_inert)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// In `:entering`, its entrance's first half.
    public bool IsEntering => m_enterPhase == 1;

    /// Entering, or moving to its own style after: `entered` is still to come.
    public bool IsArriving => m_enterPhase != 0;

    /// Whether the style pass tells it when what moves it settles: leaving or arriving.
    public bool WatchesMotion => m_leaving || (m_enterPhase != 0);

    public bool HasStylePass => m_styledTree;

    /// The style pass's: whether this is its entrance's first style, told once.
    ///
    /// THAT STYLE STARTS FROM `:entering`'S VALUES, as CSS's @starting-style does, and not from
    /// where an earlier visit left it, which matters for a popup opened again: nothing then
    /// transitions from before.
    public bool TakeEntranceStart()
    {
        bool start = m_entranceStart;
        m_entranceStart = false;
        return start;
    }

    /// A style pass ran over the tree this node tops: a node leaving it waits for the sheet's
    /// exit.
    public void NoteStylePass() => m_styledTree = true;

    /// Called on the tree's root when a style pass over the tree has ended: a scene root grants a
    /// focus that waited for it.
    public virtual void OnStylePassEnded()
    {
    }

    /// It owns a press at `local` for a drag of its own, such as a slider's thumb, a scroll bar or
    /// a field selecting: a drag from an ancestor is not offered.
    public virtual bool OwnsPressDrag(Float2 local) =>
        IsScrollContainer
        && (ScrollBarTrack(0).Contains(local) || ScrollBarTrack(1).Contains(local));

    /// A preview hears the effect a drop would have now; a default preview shows a badge.
    public virtual void OnDragPreviewEffect(DropEffect effect)
    {
    }

    /// Whether this node edits text and wants the platform's text input enabled while it holds
    /// focus. The shell bridge reads the focused node's answer and drives the window's text input
    /// accordingly.
    public virtual bool WantsTextInput => false;

    /// Whether what it takes is secret, as a password is: the platform's IME keeps out of it.
    public virtual bool IsTextInputSecret => false;

    /// Where text is typed in this node, in its own space, and the caret's x there: the IME places
    /// its candidate list beside it. False when it types no text.
    public virtual bool GetTextInputArea(out Rect outArea, out float outCaretX)
    {
        outArea = default;
        outCaretX = 0.0f;
        return false;
    }

    /// The preview a drag shows when its source gives none: the payload's label, in the source's
    /// font until a sheet says otherwise.
    public virtual Node CreateDragPreview(DragPayload payload)
    {
        System.ArgumentNullException.ThrowIfNull(payload);

        DragPreview preview = new DragPreview
        {
            Text = payload.Label,
        };
        if (this is UINode source)
        {
            source.ShareTextStyle(preview, false);
        }

        return preview;
    }

    /// The hint beside a drag's pointer: a target's reason, as a tooltip marked `drophint`, and
    /// `refused` as well where nothing takes the drop.
    public virtual Node CreateDropHint(string reason, bool refused)
    {
        Tooltip hint = new Tooltip
        {
            Text = reason,
        };
        hint.AddClass("drophint");
        if (refused)
        {
            hint.AddClass("refused");
        }

        if (this is UINode source)
        {
            source.ShareTextStyle(hint, false);
        }

        return hint;
    }

    /// What its tooltip shows for `text`: a Tooltip with its text by default, and any node for a
    /// richer one. Null means no tooltip.
    public virtual Node? CreateTooltipContent(string text) => new Tooltip { Text = text };

    /// Whether the pointer over this node is the GUI's, so a game host leaves a click there alone:
    /// a node that paints a background, takes focus, or listens for the pointer. A plain layout
    /// container lets the pointer through to the game.
    public virtual bool TakesPointer
    {
        get
        {
            if ((m_box.BackgroundColor.A > 0.0f) || (m_box.Layers.Count != 0) || m_tabFocusable)
            {
                return true;
            }

            foreach (Listener listener in m_listeners)
            {
                if (listener.Removed)
                {
                    continue;
                }

                switch (listener.Type)
                {
                    case EventType.MouseDown:
                    case EventType.MouseUp:
                    case EventType.MouseClick:
                    case EventType.MouseWheel:
                        return true;
                    default:
                        break;
                }
            }

            return false;
        }
    }
}
