using System;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// A virtualised list over a model. Everything but its default row lives in ItemView; its default
// row is one label showing the item's display text, which a row factory or a markup template
// replaces.

[GuiReflect(true)]
public partial class ListView : ItemView
{
    public ListView()
    {
        Tag = "listview";

        // What a screen reader takes it for.
        AccessRoleName = "list";

        using (new Node.StyleWriteScope(this))
        {
            // Its own values, which a sheet returns to.
            TextColor = new Color(0.88f, 0.90f, 0.94f, 1.0f);
        }
    }

    protected override string RowTag => "listviewrow";

    protected override Node CreateContent(uint type)
    {
        Label label = new Label
        {
            // A ROW'S CELL TAG, NOT A SHEET'S GENERIC LABEL, so `listcell { ... }` reaches a
            // row's text without reaching every label in the GUI.
            Tag = "listcell",
        };

        using (new Node.StyleWriteScope(label))
        {
            label.SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
            label.Padding = new Thickness(8.0f, 0.0f, 8.0f, 0.0f);

            // A press on it is the row's.
            label.HitTestVisible = false;
        }

        return label;
    }

    protected override void BindContent(Node content, int item, ModelIndex index)
    {
        ArgumentNullException.ThrowIfNull(content);

        StringBuilder text = new StringBuilder();
        Model!.Data(index).AppendTo(text);
        ((Label)content).Text = text.ToString();
    }
}
