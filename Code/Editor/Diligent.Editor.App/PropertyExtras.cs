using System;
using Diligent.GUI;

namespace Diligent.Editor.App;

// Rows an editor's grid shows besides values, each a property of a source the editor fills (a
// PropertyBag), chosen by its hint:
//   - a notice (`notice`): its value is what it says, wrapped, styled as a warning (a rigid body
//     with a cooked shape and no collision shape: it has no collider);
//   - an action (`action`): a button its value names; a click commits the row as it is, so whoever
//     keeps the source runs the action on that commit (a zone's Bake).
// The editor's: only the editor uses them; they move to GUI.Toolkit if something else needs them.

[GuiReflect]
public partial class NoticePropertyEditor : SingleControlEditor
{
    public const string Hint = "notice";

    private readonly Label m_text;

    public NoticePropertyEditor()
    {
        AddClass("notice");
        m_text = new Label();
        m_text.AddClass("notice-text");
        Hold(m_text);
    }

    public string Text => m_text.Text;

    protected override void OnBind(PropertyInfo info, PropertyValue value) =>
        m_text.Text = value.Value.AsString;
}

[GuiReflect]
public partial class ActionPropertyEditor : SingleControlEditor
{
    public const string Hint = "action";

    private readonly Button m_button;

    private string m_label = string.Empty;

    public ActionPropertyEditor()
    {
        AddClass("action");
        m_button = new Button();
        m_button.SetOnClick(Run);
        Hold(m_button);
    }

    public Button Button => m_button;

    /// Runs it, as a click does: the row committed as it is.
    ///
    /// The Beef took a reference across the call, since the action may rebuild the grid and drop
    /// the last reference to this editor under its own feet. Here the collector holds the object as
    /// long as this frame names it, so the guard is the `this` reference itself.
    public void Run()
    {
        if (!IsReadOnly)
        {
            ApplyEdit(new PropertyWrite(new Variant(m_label)));
        }
    }

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        ArgumentNullException.ThrowIfNull(info);
        m_label = value.Value.AsString;
        m_button.Text = m_label;
        m_button.Tooltip = info.Description;
        m_button.Enabled = !IsReadOnly;
    }
}

public static class PropertyExtras
{
    /// Notices and actions in `registry`'s grid, by their hints.
    public static void Register(PropertyEditorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterHint(NoticePropertyEditor.Hint, static () => new NoticePropertyEditor());
        registry.RegisterHint(ActionPropertyEditor.Hint, static () => new ActionPropertyEditor());
    }
}
