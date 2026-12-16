using Diligent.GUI;

namespace Diligent.Editor.App;

/// An export preset's row: its icon, its name over its summary, and a warning saying what is
/// wrong when something is (a player this machine cannot make).
public sealed class PresetRow : UIWidget
{
    // Owned by the tree: the row holds its parts and never lets one go.
    private readonly GUI.Image m_icon;

    private readonly Label m_name;

    private readonly Label m_summary;

    private readonly GUI.Image m_warning;

    public PresetRow()
    {
        AddClass("preset-row");
        m_icon = Part<GUI.Image>(this, "preset-row-icon");
        Panel text = Part<Panel>(this, "preset-row-text");
        m_name = Part<Label>(text, "row-name");
        m_summary = Part<Label>(text, "preset-summary");
        m_warning = Part<GUI.Image>(this, "badge-icon");
        m_warning.AddClass("warning");
        m_warning.Source = "Editor/Icons/warning.svg";
    }

    public bool ShowsWarning => m_warning.Visible;

    public string ShownName => m_name.Text;

    public string ShownSummary => m_summary.Text;

    /// `icon` borrowed (null shows none); `warning` empty: none.
    public void Show(Drawable? icon, string name, string summary, string warning)
    {
        m_icon.SetDrawable(icon);
        m_name.Text = name;
        m_summary.Text = summary;
        m_warning.Tooltip = warning;
        m_warning.Visible = warning.Length > 0;
    }

    /// A part of class `cls` in `into`.
    private static T Part<T>(Node into, string cls)
        where T : UIWidget, new()
    {
        T part = new T();
        part.AddClass(cls);
        into.AddChild(part);
        return part;
    }
}
