namespace Diligent.GUI;

// The button core with its content centred: a text, an icon and the text, or whatever markup puts
// inside it.
//
// WHAT WERE SEPARATE KINDS ELSEWHERE ARE ITS ATTRIBUTES: an icon button has an icon, a toggle
// button `toggle`, a repeat button `repeat`. One widget with three flags rather than three
// widgets, so a sheet's `button { ... }` reaches all of them. See ButtonBase.

[GuiReflect(true)]
public partial class Button : ButtonBase
{
    public Button()
    {
        // CSS `button { ... }` targets it by default.
        Tag = "button";

        using (new Node.StyleWriteScope(this))
        {
            EditLayoutStyle(s => s.JustifyContent = Justify.Center);
        }
    }
}
