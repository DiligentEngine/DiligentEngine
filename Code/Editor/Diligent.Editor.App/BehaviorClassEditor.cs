using System;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.GUI;
using ComboBox = Diligent.GUI.ComboBox;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.App;

// A behaviour class row's editor: a string naming a class by its full type name, picked from the
// classes the game's code declares of the slot's kind, "(none)" first, each by short name with its
// namespace beside it; a class the game does not declare stays listed and says so. The choices are
// read at each bind, so a rebuilt game's classes show the next time the row binds (its source
// refreshes its rows when the registry's generation moves). A pick is one write through the grid,
// so one undo step.
public sealed class BehaviorClassEditor : PropertyEditor
{
    private static bool s_hinted;

    /// Borrowed: the registrar's, outliving the editor.
    private readonly Func<BehaviorClassCatalog> m_catalog;
    private readonly BehaviorKind m_kind;
    private readonly ComboBox m_combo;

    /// The choices at the last bind.
    private BehaviorClassChoices? m_choices;

    /// Showing a value, not the user picking one.
    private bool m_binding;

    public BehaviorClassEditor(Func<BehaviorClassCatalog> catalog, BehaviorKind kind)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        m_catalog = catalog;
        m_kind = kind;
        AddClass("behavior-class");
        m_combo = new ComboBox
        {
            Placeholder = Toolkit.MixedValueText(),
        };

        m_combo.SetOnSelectionChanged(index =>
        {
            if (m_binding || (m_choices == null) || (index < 0) || (index >= m_choices.Count))
            {
                return;
            }

            ApplyEdit(new PropertyWrite(new Variant(m_choices.NameAt(index))));
        });

        _ = AddChild(m_combo);
    }

    public ComboBox ComboBox => m_combo;

    /// The hint a row naming a class of `kind` carries.
    public static string HintOf(BehaviorKind kind) => $"behaviorClass.{kind}";

    /// The editor for every behaviour class row `registry` shows, of each kind, over the classes
    /// `catalog` answers (asked at each bind); and the field source told to hint a field carrying
    /// BehaviorClass (once per process).
    public static void Register(PropertyEditorRegistry registry,
        Func<BehaviorClassCatalog> catalog)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(catalog);
        if (!s_hinted)
        {
            s_hinted = true;
            FieldPropertySource.RegisterHintAttribute<BehaviorClassAttribute>(
                attribute => HintOf(attribute.Kind));
        }

        foreach (BehaviorKind kind in (ReadOnlySpan<BehaviorKind>)[BehaviorKind.Run,
            BehaviorKind.Scene, BehaviorKind.Entity])
        {
            registry.RegisterHint(HintOf(kind), () => new BehaviorClassEditor(catalog, kind));
        }
    }

    public override void OnLayout() => m_combo.Arrange(ContentBounds);

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_binding = true;
        try
        {
            string current = value.Mixed ? string.Empty : value.Value.AsString;
            m_choices = new BehaviorClassChoices(m_catalog(), m_kind, current);
            m_combo.ItemsText = "";
            for (int i = 0; i < m_choices.Count; i++)
            {
                m_combo.AddItem(m_choices.ShownAt(i));
            }

            m_combo.SelectedIndex = value.Mixed ? -1 : m_choices.IndexOf(current);
            m_combo.Enabled = !IsReadOnly;
        }
        finally
        {
            m_binding = false;
        }
    }

    protected override void OnTextStyleChange() => ShareTextStyle(m_combo);
}
