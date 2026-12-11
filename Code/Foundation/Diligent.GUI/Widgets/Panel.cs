namespace Diligent.GUI;

// The plain container element. It lays out its children by its display kind, a flex column unless
// its sheet or markup says otherwise, and everything it does is the base node's.

[GuiReflect(true)]
public partial class Panel : UIWidget
{
    public Panel() => Tag = "panel";
}
