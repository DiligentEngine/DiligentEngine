using System.Text;
using Diligent.Core;
using Diligent.Fonts;

namespace Diligent.GUI;

// The small members that belong to no section of their own: the accessibility bookkeeping a
// bridge reads and clears, the per-axis position shorthands markup uses, the two services a node
// reaches through its root, and the mnemonic and debug name.
//
// THE PROPERTIES CODE SET AND THE BOUND COMMAND ARE NOT HERE. `Command`, `HasCommand`,
// OnBoundCommandState and OnBoundCommandText all turn on BindCommand, which is the Beef's
// GUIClusterImpl extension of Node, and they land with that file. Only SceneRoot and the
// dispatcher reach them, so nothing is looking for them yet.

public partial class Node
{
    /// Its children at points of its own, not mirrored.
    private bool m_placesChildren;

    /// A hash of its node as last sent to the accessibility bridge; 0 means never.
    private ulong m_accessSent;

    /// A hash of what was last sent of it to the bridge. Marked again, as by an animation's
    /// frames, it is sent again only when this changes.
    public ulong AccessSent
    {
        get => m_accessSent;
        set => m_accessSent = value;
    }

    /// Whether code placed it, meaning Position was set from code: its insets are a place in its
    /// parent's box rather than inside its border.
    public bool IsPlacedByCode => m_placedByCode;

    /// Device pixels per unit at its last arrange; its edges round to them.
    public float PixelScale => m_pixelScale;

    /// It places its children itself, at points of its own rather than in a flow, as a canvas or
    /// a node graph does, so right to left does not move them. What is inside each child still
    /// runs as its own direction says.
    public bool PlacesChildren
    {
        get => m_placesChildren;
        set => m_placesChildren = value;
    }

    /// The pointer is over a scroll bar, or one is being dragged.
    public bool IsPointerOnBars => (m_scrollHover != 0) || (m_scrollDragAxis <= 1);

    [GuiProperty]
    public float X
    {
        get => m_position.X;
        set => Position = new Float2(value, m_position.Y);
    }

    [GuiProperty]
    public float Y
    {
        get => m_position.Y;
        set => Position = new Float2(m_position.X, value);
    }

    /// Its access key, such as the F of an ampersand-marked File, lower case, or 0: Alt and the
    /// key focus and activate it in its window or menu.
    public virtual uint Mnemonic => 0;

    /// The font service of the GUI this node is in, or null: what a rich text's runs that set a
    /// font of their own ask.
    public virtual IFontService? FontService => Parent?.FontService;

    /// The resources of the GUI this node is in, or null: what loads a rich text's icons.
    ///
    /// NOT IResourceProvider, which is what the Beef called it: an earlier commit renamed it to
    /// ResourceProvider, because it is an abstract class that keeps the inline SVGs it has parsed,
    /// and an I prefix tells every C# reader the opposite.
    public virtual ResourceProvider? ResourceProvider => Parent?.ResourceProvider;

    public void ClearAccessDirty()
    {
        m_accessDirty = false;
        m_accessChildDirty = false;
    }

    public void ClearNeedsRedraw() => m_needsRedraw = false;

    /// A short name for diagnostics: its type, to which a widget adds its id.
    public virtual void DebugName(StringBuilder outText)
    {
        System.ArgumentNullException.ThrowIfNull(outText);

        outText.Append(GetType().Name);
    }
}
