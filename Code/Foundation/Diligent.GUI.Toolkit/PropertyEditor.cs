using System;
using System.Collections.Generic;
using System.Globalization;

namespace Diligent.GUI;

// A property grid's editors: the value part of a row, bound to one property at a time (rows are
// pooled, so an editor shows one property, then another), editing through its host as gestures
// (begun, previewed, committed or cancelled). The registry chooses an editor in layers: by the
// property's hint, then by its kind, then a row that says nothing fits; an application registers
// its own.

/// What an editor edits through: its grid, which tracks the gesture and asks the source.
public interface IPropertyEditHost
{
    void BeginPropertyEdit(ReadOnlySpan<char> path);

    void PreviewPropertyEdit(ReadOnlySpan<char> path, PropertyWrite write);

    void CommitPropertyEdit(ReadOnlySpan<char> path, PropertyWrite write);

    void CancelPropertyEdit(ReadOnlySpan<char> path);

    /// Changes a list (an insert, a removal, a move): one call, one undo entry.
    bool EditPropertyList(ReadOnlySpan<char> path, ListEdit edit);

    /// What is under `path`, appended to `outInfos`: what an editor covering its children shows.
    void GetChildProperties(ReadOnlySpan<char> path, List<PropertyInfo> outInfos);

    /// Each one's value over the objects.
    PropertyValue ReadPropertyValue(ReadOnlySpan<char> path, PropertyKind kind);
}

/// The value part of a property's row.
[GuiReflect]
public abstract partial class PropertyEditor : UIWidget
{
    // Not owned: the grid that holds the editor.
    private IPropertyEditHost? m_host;
    private string m_path = string.Empty;
    private bool m_readOnly;

    public PropertyEditor() => Tag = "propertyeditor";

    public string Path => m_path;

    public bool IsReadOnly => m_readOnly;

    /// Being typed into: the grid then leaves what it shows alone as the values refresh (a value
    /// typed is the edit's until Return or the focus leaving commits it).
    public virtual bool IsTyping => false;

    /// Shows more than one line (a grid of values): its row is then as tall as it measures, the
    /// name and the chevron in the row's first line. Any other editor fills its row's one line.
    public virtual bool IsMultiline => false;

    protected IPropertyEditHost? Host => m_host;

    /// Shows `info`'s property at `path`, whose value over the objects is `value`.
    public void Bind(IPropertyEditHost host, ReadOnlySpan<char> path, PropertyInfo info,
        PropertyValue value)
    {
        ArgumentNullException.ThrowIfNull(info);

        m_host = host;
        m_path = new string(path);
        m_readOnly = info.ReadOnly;
        OnBind(info, value);
    }

    /// Shows a property and its value; read only, it shows and does not edit.
    protected abstract void OnBind(PropertyInfo info, PropertyValue value);

    // The gesture, through the host. Apply is one begun and committed at once (a click).
    protected void BeginEdit()
    {
        if ((m_host != null) && !m_readOnly)
        {
            m_host.BeginPropertyEdit(m_path);
        }
    }

    protected void PreviewEdit(PropertyWrite write)
    {
        if ((m_host != null) && !m_readOnly)
        {
            m_host.PreviewPropertyEdit(m_path, write);
        }
    }

    protected void CommitEdit(PropertyWrite write)
    {
        if ((m_host != null) && !m_readOnly)
        {
            m_host.CommitPropertyEdit(m_path, write);
        }
    }

    protected void CancelEdit()
    {
        if ((m_host != null) && !m_readOnly)
        {
            m_host.CancelPropertyEdit(m_path);
        }
    }

    protected void ApplyEdit(PropertyWrite write)
    {
        BeginEdit();
        CommitEdit(write);
    }

    protected bool EditList(ListEdit edit) =>
        (m_host != null) && !m_readOnly && m_host.EditPropertyList(m_path, edit);
}

public static partial class Toolkit
{
    /// What a kind is called (the fallback row's words).
    public static string PropertyKindName(PropertyKind kind) => kind switch
    {
        PropertyKind.Group => "group",
        PropertyKind.Bool => "bool",
        PropertyKind.Integer => "integer",
        PropertyKind.Float => "float",
        PropertyKind.String => "string",
        PropertyKind.Enum => "enum",
        PropertyKind.Flags => "flags",
        PropertyKind.List => "list",
        PropertyKind.Color => "colour",
        PropertyKind.Curve => "curve",
        PropertyKind.Gradient => "gradient",
        _ => "reference",
    };
}

/// The row of a property no editor takes: it says so, the hint or the kind it could not fit.
[GuiReflect]
public partial class UnknownPropertyEditor : PropertyEditor
{
    private readonly Label m_label;

    public UnknownPropertyEditor()
    {
        AddClass("unknown");
        m_label = new Label();
        m_label.SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        m_label.HitTestVisible = false;
        AddChild(m_label);
    }

    public string Message => m_label.Text;

    public override void OnLayout() => m_label.Arrange(ContentBounds);

    protected override void OnBind(PropertyInfo info, PropertyValue value) =>
        m_label.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"No editor for {((info.Hint.Length != 0) ? info.Hint : Toolkit.PropertyKindName(info.Kind))}");

    protected override void OnTextStyleChange() => ShareTextStyle(m_label);
}

/// Makes a new editor.
public delegate PropertyEditor? PropertyEditorFactory();

/// The editors a grid chooses from. Each registered editor has a type of row of its own (its
/// pool), numbered from 1; 0 is the row no editor takes.
public sealed class PropertyEditorRegistry
{
    public const uint NoEditor = 0;

    private readonly List<Entry> m_entries = [];
    private uint m_generation;

    /// Counts the changes: a grid whose pools were made before one starts them again.
    public uint Generation => m_generation;

    /// The editor for properties hinted `hint`, before their kind's (replaces one of the hint).
    /// One that `coversChildren` shows what is under the property itself: its row has no chevron
    /// and no rows under it (a Float3's three fields on one row).
    public void RegisterHint(string hint, PropertyEditorFactory factory,
        bool coversChildren = false) =>
        Register(hint, false, PropertyKind.Group, factory, coversChildren);

    /// The editor for properties of `kind` that no hint takes (replaces the kind's).
    public void RegisterKind(PropertyKind kind, PropertyEditorFactory factory) =>
        Register(string.Empty, true, kind, factory, false);

    /// The editor `info` takes: by its hint, then its kind; NoEditor when none.
    public uint Choose(PropertyInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        if (info.Hint.Length != 0)
        {
            for (int i = 0; i < m_entries.Count; i++)
            {
                if (!m_entries[i].ByKind
                    && string.Equals(m_entries[i].Hint, info.Hint, StringComparison.Ordinal))
                {
                    return (uint)(i + 1);
                }
            }
        }

        for (int i = 0; i < m_entries.Count; i++)
        {
            if (m_entries[i].ByKind && (m_entries[i].Kind == info.Kind))
            {
                return (uint)(i + 1);
            }
        }

        return NoEditor;
    }

    /// Whether the editor of `type` shows what is under its property.
    public bool CoversChildren(uint type) =>
        (type != NoEditor) && (type <= (uint)m_entries.Count)
            && m_entries[(int)type - 1].CoversChildren;

    /// A new editor of `type` (Choose's answer).
    public PropertyEditor Create(uint type)
    {
        if ((type != NoEditor) && (type <= (uint)m_entries.Count)
            && (m_entries[(int)type - 1].Factory != null))
        {
            PropertyEditor? made = m_entries[(int)type - 1].Factory!();
            if (made != null)
            {
                return made;
            }
        }

        return new UnknownPropertyEditor();
    }

    private void Register(string hint, bool byKind, PropertyKind kind,
        PropertyEditorFactory factory, bool coversChildren)
    {
        m_generation++;
        foreach (Entry entry in m_entries)
        {
            if ((entry.ByKind == byKind)
                && (byKind
                    ? (entry.Kind == kind)
                    : string.Equals(entry.Hint, hint, StringComparison.Ordinal)))
            {
                entry.Factory = factory;
                entry.CoversChildren = coversChildren;
                return;
            }
        }

        m_entries.Add(new Entry
        {
            Hint = hint,
            ByKind = byKind,
            Kind = kind,
            Factory = factory,
            CoversChildren = coversChildren,
        });
    }

    private sealed class Entry
    {
        public string Hint { get; set; } = string.Empty;

        public bool ByKind { get; set; }

        public PropertyKind Kind { get; set; } = PropertyKind.Group;

        public PropertyEditorFactory? Factory { get; set; }

        public bool CoversChildren { get; set; }
    }
}
