using System;
using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Editor.App;
using Diligent.Engine.Animation;
using Diligent.GUI;
using Diligent.Scenes;
using ComboBox = Diligent.GUI.ComboBox;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Scene;

// The inspector's bone name: a string with the BoneName attribute (an IK chain's bones, an aim's)
// picked from the bones of the animator at or above the entity shown, so a chain is chosen, not
// typed. "(none)" first, then the bones in the skeleton's order; a name the skeleton does not have
// stays listed and says so (the component turns itself off for it while the scene runs). With no
// animator, or its skeleton not loaded, the plain text field. A pick is one write through the grid,
// so one undo step.
public sealed class BoneNameEditor : PropertyEditor
{
    /// The hint the field source gives a BoneName row (RegisterHintAttribute).
    public const string Hint = "boneName";
    public const string NoneText = "(none)";

    private static bool s_hinted;

    /// Borrowed: the registrar's, outliving the editor.
    private readonly SceneEditContext m_edit;

    private readonly ComboBox m_combo;
    private readonly TextField m_field;

    /// The combo's items' names, "" for none.
    private readonly List<string> m_names = [];

    private bool m_listing;

    /// Showing a value, not the user picking one.
    private bool m_binding;

    /// `edit` outlives the editor (the registrar's).
    public BoneNameEditor(SceneEditContext edit)
    {
        m_edit = edit;
        AddClass("bone-name");

        m_combo = new ComboBox
        {
            Placeholder = Toolkit.MixedValueText(),
        };

        m_combo.SetOnSelectionChanged(index =>
        {
            if (m_binding || (index < 0) || (index >= m_names.Count))
            {
                return;
            }

            ApplyEdit(new PropertyWrite(new Variant(m_names[index])));
        });

        m_field = new TextField();
        m_field.SetOnTextChanged(text =>
            ApplyEdit(new PropertyWrite(new Variant(text.ToString()))));

        _ = AddChild(m_combo);
        _ = AddChild(m_field);
    }

    public override bool IsTyping => m_field.IsFocused;

    public ComboBox ComboBox => m_combo;

    public TextField Field => m_field;

    /// True while it lists a skeleton's bones; false for the text field.
    public bool ListsBones => m_listing;

    /// The editor for every BoneName row `registry` shows, over `edit`'s scene; and the field
    /// source told to hint those rows (once per process: a second call hints nothing more).
    public static void Register(PropertyEditorRegistry registry, SceneEditContext edit)
    {
        ArgumentNullException.ThrowIfNull(registry);

        if (!s_hinted)
        {
            s_hinted = true;
            FieldPropertySource.RegisterHintAttribute<BoneNameAttribute>(Hint);
        }

        registry.RegisterHint(Hint, () => new BoneNameEditor(edit));
    }

    public override void OnLayout()
    {
        m_combo.Arrange(ContentBounds);
        m_field.Arrange(ContentBounds);
    }

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_binding = true;
        try
        {
            string current = value.Mixed ? string.Empty : value.Value.AsString;
            Skeleton? skeleton = SkeletonAbove();
            m_listing = skeleton != null;
            m_combo.Visible = m_listing;
            m_field.Visible = !m_listing;
            if (skeleton != null)
            {
                m_names.Clear();
                m_names.Add(string.Empty);
                m_combo.ItemsText = "";
                m_combo.AddItem(NoneText);
                for (int i = 0; i < skeleton.BoneCount; i++)
                {
                    m_names.Add(skeleton.GetBone(i)!.Name);
                    m_combo.AddItem(m_names[^1]);
                }

                if ((current.Length > 0) && (skeleton.FindBone(current) < 0))
                {
                    m_names.Add(current);
                    m_combo.AddItem($"{current} (not in the skeleton)");
                }

                int selected = -1;
                if (!value.Mixed)
                {
                    for (int i = 0; i < m_names.Count; i++)
                    {
                        if (m_names[i] == current)
                        {
                            selected = i;
                        }
                    }
                }

                m_combo.SelectedIndex = selected;
                m_combo.Enabled = !IsReadOnly;
            }
            else
            {
                m_field.Placeholder = value.Mixed ? Toolkit.MixedValueText() : string.Empty;
                m_field.Text = current;
                m_field.IsReadOnly = IsReadOnly;
            }
        }
        finally
        {
            m_binding = false;
        }
    }

    protected override void OnTextStyleChange()
    {
        ShareTextStyle(m_combo);
        ShareTextStyle(m_field);
    }

    // The skeleton of the animator at or above the entity the inspector shows (its primary, for
    // several); null with none, or its skeleton not loaded.
    private Skeleton? SkeletonAbove()
    {
        if (m_edit.EntitySelection.IsEmpty)
        {
            return null;
        }

        Diligent.Scenes.Scene scene = m_edit.Scene;
        EntityHandle entity = scene.FindEntity(m_edit.EntitySelection.Primary);
        if (!entity.IsAssigned)
        {
            return null;
        }

        if (IkScene.FindAuthoringAnimator(scene, entity, out IkAuthoringAnimator animator)
            != IkLookup.Found)
        {
            return null;
        }

        return animator.Skeleton;
    }
}
