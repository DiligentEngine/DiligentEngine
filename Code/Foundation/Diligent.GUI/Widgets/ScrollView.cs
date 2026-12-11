namespace Diligent.GUI;

// A Panel that scrolls on both axes and takes focus, so the keys scroll it.
//
// THE SCROLLING ITSELF IS THE BASE NODE'S, for any node a sheet gives `overflow: scroll` or
// `auto`: the wheel, the keys while focused, its bars, and a focused descendant brought into view.
// This widget only sets those two values and takes focus, so nothing here can drift from what the
// sheet's own `overflow` already does.

[GuiReflect(true)]
public partial class ScrollView : UIWidget
{
    public ScrollView()
    {
        Tag = "scrollview";

        // What a screen reader takes it for.
        AccessRoleName = "scrollview";

        TabFocusable = true;

        using (new Node.StyleWriteScope(this))
        {
            // Its own values, which a sheet returns to.
            EditLayoutStyle(s =>
            {
                s.OverflowX = Overflow.Auto;
                s.OverflowY = Overflow.Auto;
            });
        }
    }
}
