using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Button = Diligent.GUI.Button;
using GuiImage = Diligent.GUI.Image;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Scene;

// The inspector inside a scene page, one per page, on the GUI's property grid. It shows the page's
// selection: its head (the type icon, the name, the kind; several selected say how many), and one
// grid of sections (the editor's PropertySections): the entity's Active, its Transform (a copy of
// each entity's, its rotation in Euler degrees), then each component every selected entity has, its
// reflected rows with the editors by hint (an asset reference a slot taking what the builders make,
// an entity reference a slot over the scene's entities: EntityRef taken as a reference by its id).
// Several entities are edited at once, a row differing among them shown mixed.
//   - Every edit is one undo step on the page's stack: a component's as its edit context's paste of
//     each entity's component as the edit left it (the components found again by entity and type),
//     the transform's and Active's through the edit context's commands.
//   - A component's header has its verbs: copy, paste over it, reset to its defaults, revert to its
//     prefab (while it overrides it), remove; Add Component is the picker over the component types
//     the selection lacks, by category, each with its icon and its description.
//   - A component's extras, asked of its type (InspectorExtrasRegistry): its notices, its actions
//     and sections of their own, under its header.
//   - The scene selected (its hierarchy row), the scene's settings: a section per system's block,
//     each property showing and editing where it lands (the block's own values, or its profile's
//     while it uses one), a block's profile actions under its header (open it, make one from these
//     values, copy its values into the scene).
//   - A search narrows the rows. While the page simulates the grid is read only, and says so.
//   - Built again when the selection, the scene's shape or the components change; otherwise only
//     the values are shown again, so a gizmo's drag or an undo shows as it happens.
// Its components are read through their run time reflection (FieldPropertySource), not the
// toolkit's reflected source: that one reflects the GUI's own objects.

/// What a scene inspector asks of its page and the editor.
public sealed class SceneInspectorServices
{
    public EditorContext? Context;

    /// The page whose selection it shows.
    public EditorPage? Page;

    /// The entities' type icons; null: none.
    public EditorIcons? Icons;

    /// The asset slots' (null: none). Not owned.
    public ResourceRefServices? Refs;

    /// What a reference written binds through; null: on its next resolve. Not owned.
    public ResourceManager? Resources;

    /// Opens the picker for a request (Add Component).
    public System.Action<PickerRequest>? Pick;

    /// Opens the entity picker for a request (an entity slot's pick).
    public System.Action<EntityPickRequest>? PickEntity;

    /// Whether the page simulates (the grid read only meanwhile).
    public Func<bool>? Simulating;

    /// Whether the scene's own row is selected (then the scene's settings show).
    public Func<bool>? SceneSelected;

    /// The scene's icon (a prefab's or a scene's document) and name, for its head.
    public string SceneIcon = string.Empty;

    public Func<string>? SceneName;
}

[SuppressMessage("Reliability", "CA1001",
    Justification = "The GUI tree owns its nodes; Detach closes the question, as the Beef's destructor did.")]
public sealed class SceneInspectorView
{
    private const string ActiveKey = "e";
    private const string TransformKey = "t";

    private readonly SceneEditContext m_edit;
    private readonly SceneInspectorServices m_services;
    private readonly Node m_pane;
    private readonly PropertyGrid? m_grid;
    private readonly TextField? m_name;
    private readonly PropertySections m_sections = new PropertySections();

    // What the entity slots ask (the grid's registry borrows it).
    private readonly EntityRefServices m_entityRefs = new EntityRefServices();

    // The selection it shows, in order.
    private readonly List<Guid> m_entities = [];

    // Transform: a copy of each entity's, the source's objects; an edit sets them back.
    private readonly List<Transform> m_transforms = [];

    private readonly List<ComponentSection> m_components = [];
    private readonly List<SettingsSection> m_settings = [];

    // Active: a value per entity.
    private PropertyBag? m_active;
    private FieldPropertySource? m_transform;
    private string m_filter = string.Empty;
    private ulong m_signature = ~0UL;
    private bool m_readOnly;

    /// Paste Component's overwrite question.
    private MessageBox? m_pasteConfirm;

    // The transform and component edits made, each a group of its own.
    private ulong m_edits;

    /// The inspector over `edit`'s selection in `pane` (the markup's `inspector-icon`,
    /// `inspector-name`, `inspector-kind`, `inspector-search`, `inspector-add`, `inspector-grid`,
    /// `inspector-state`, `inspector-note`, by id). `edit` and `pane` are borrowed and outlive it.
    [RequiresUnreferencedCode("The inspector reads its objects' fields by reflection.")]
    public SceneInspectorView(SceneEditContext edit, SceneInspectorServices services, Node pane)
    {
        ArgumentNullException.ThrowIfNull(services);

        m_edit = edit;
        m_services = services;
        m_pane = pane;
        m_grid = Find<PropertyGrid>("inspector-grid");
        if (m_grid != null)
        {
            if (m_services.Refs != null)
            {
                ResourceRefEditor.Register(m_grid.Editors, m_services.Refs);
            }

            // An entity reference: a slot over this scene's entities, chosen before the asset slot.
            m_entityRefs.Edit = m_edit;
            m_entityRefs.Icons = m_services.Icons;
            if (m_services.PickEntity != null)
            {
                m_entityRefs.Pick = request => m_services.PickEntity!(request);
            }

            EntityRefEditor.Register(m_grid.Editors, m_entityRefs);

            // A bone name picked from the animator's skeleton.
            BoneNameEditor.Register(m_grid.Editors, m_edit);

            // A behaviour's class, picked from the game's.
            BehaviorClassEditor.Register(m_grid.Editors,
                () => m_services.Context?.Behaviors ?? BehaviorClassCatalog.Shared);

            // The physics block's groups, a grid.
            CollisionMatrixEditor.Register(m_grid.Editors);

            // A component's notices and actions.
            PropertyExtras.Register(m_grid.Editors);
            m_grid.Source = m_sections;
            m_grid.SetOnRowMenu(HeaderMenu);
        }

        Find<TextField>("inspector-search")?.SetOnTextChanging(text => Search(text.ToString()));

        Button? paste = Find<Button>("inspector-paste");
        if (paste != null)
        {
            paste.SetOnClick(() => _ = PasteComponent());
            paste.Displayed = false;
        }

        Find<Button>("inspector-add")?.SetOnClick(OpenAddComponent);
        m_name = Find<TextField>("inspector-name");

        // Enter, or the focus leaving with a new name: one entity's rename (several name no one).
        m_name?.SetOnTextChanged(text =>
        {
            if ((m_entities.Count == 1) && (text.Length != 0))
            {
                m_edit.RenameEntity(m_entities[0], text.ToString());
            }
        });

        Node? note = Find<Node>("inspector-note");
        if (note != null)
        {
            note.Displayed = false;
        }

        Refresh();
    }

    public PropertyGrid? Grid => m_grid;

    public PropertySections Sections => m_sections;

    /// Whether a copied component waits on the clipboard for the entities selected (Paste
    /// Component's button shows then).
    public bool CanPasteComponent => !m_readOnly && (m_entities.Count > 0)
        && (m_services.Context != null)
        && !m_services.Context.ClipboardData("component").IsEmpty;

    /// The overwrite question, while it is open.
    public MessageBox? PasteConfirm =>
        ((m_pasteConfirm != null) && m_pasteConfirm.IsOpen) ? m_pasteConfirm : null;

    public string Kind => Find<Label>("inspector-kind")?.Text ?? string.Empty;

    private bool ShowsScene => (m_services.SceneSelected != null) && m_services.SceneSelected();

    /// Lets the grid and the pane's controls go, then its sources, before the scene goes. What the
    /// Beef's destructor did.
    public void Detach()
    {
        if (m_grid != null)
        {
            m_grid.Source = null;
            m_grid.SetOnRowMenu(null);
        }

        Find<TextField>("inspector-search")?.SetOnTextChanging(null);
        Find<Button>("inspector-add")?.SetOnClick(null);
        Find<Button>("inspector-paste")?.SetOnClick(null);
        if ((m_pasteConfirm != null) && m_pasteConfirm.IsOpen)
        {
            // Its answer would reach a gone view.
            m_pasteConfirm.Close();
        }

        m_name?.SetOnTextChanged(null);
        Clear();
    }

    /// Once a frame: built again when what it shows changed; else its values shown again.
    [RequiresUnreferencedCode("The inspector reads its objects' fields by reflection.")]
    public void Refresh()
    {
        bool readOnly = (m_services.Simulating != null) && m_services.Simulating();
        if (readOnly != m_readOnly)
        {
            m_readOnly = readOnly;
            m_sections.ReadOnly = readOnly;
            Node? note = Find<Node>("inspector-note");
            if (note != null)
            {
                note.Displayed = readOnly;
            }

            // Refused visibly: a component cannot be added while the scene simulates.
            Button? add = Find<Button>("inspector-add");
            if (add != null)
            {
                add.Enabled = !readOnly;
            }
        }

        ulong signature = Signature();
        if (signature != m_signature)
        {
            m_signature = signature;
            Build();
            return;
        }

        // The values as they are now (a gizmo's drag, an undo): the transforms read again, the
        // notices asked again, the grid told, except while it is editing one (its row is the
        // gesture's).
        ShowPaste();
        PullTransforms();
        RefreshExtras();

        // Each frame: the grid hears only of a source whose values moved, so an entity at rest
        // costs its rows nothing.
        if ((m_grid != null) && !m_grid.IsEditing)
        {
            foreach (ComponentSection section in m_components)
            {
                if (!section.Source!.Editing)
                {
                    section.Source.RefreshIfChanged();
                }
            }
        }
    }

    /// The search over the rows, as typing it does.
    public void Search(string text)
    {
        m_filter = text ?? string.Empty;
        if (m_grid != null)
        {
            m_grid.Filter = m_filter;
        }
    }

    /// Add Component's picker.
    [RequiresUnreferencedCode("Reads a component type's attributes by reflection.")]
    public void OpenAddComponent()
    {
        if ((m_services.Pick == null) || (m_entities.Count == 0) || m_readOnly)
        {
            return;
        }

        PickerRequest request = new PickerRequest
        {
            Placeholder = "Search components",
        };

        List<string> names = [];
        AddableComponents(names);
        foreach (string name in names)
        {
            Type? type = ComponentTypeNamed(name);
            PickerItem item = request.Add(name, (type != null) ? TitleOf(type) : name);
            if (type == null)
            {
                continue;
            }

            item.Section = type.GetCustomAttribute<CategoryAttribute>()?.Name ?? "Other";

            // A sentence: the foot's, not the row's.
            item.Description = type.GetCustomAttribute<DescriptionAttribute>()?.Text
                ?? string.Empty;
            if (m_services.Icons != null)
            {
                TypeIcon icon = m_services.Icons.For(type, "Component");
                item.Glyph = icon.Source;
                item.GlyphClass = icon.Class;
            }
        }

        // Sections show where their first item is: sorted, each category's rows together (by the
        // categories' names, then the components').
        request.Items.Sort((a, b) =>
        {
            int section = string.Compare(a.Section, b.Section, StringComparison.Ordinal);
            return (section != 0)
                ? section
                : string.Compare(a.Name, b.Name, StringComparison.Ordinal);
        });

        request.EmptyTitle = "Nothing more to add";
        request.EmptyText = "Every component the scene knows is on the selection.";
        request.OnPicked = key => _ = AddComponent(key);
        m_services.Pick(request);
    }

    /// What Add Component offers the selection now, by type name, appended.
    public void AddableComponents(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        Diligent.Scenes.Scene scene = m_edit.Scene;
        scene.ForEachManager(manager =>
        {
            Type? type = manager.ComponentType;
            if (type == null)
            {
                return;
            }

            // What an entity of the selection lacks.
            bool lacking = false;
            foreach (Guid entity in m_entities)
            {
                lacking = lacking || !manager.HasComponent(scene.FindEntity(entity));
            }

            if (lacking)
            {
                outNames.Add(type.Name);
            }
        });
    }

    /// Paste Component: the copied component onto every selected entity, one undo step; when one
    /// has that component already, asked first (it is overwritten). False: nothing to do.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A component type's attributes are read by reflection; the editor is not trimmed.")]
    public bool PasteComponent()
    {
        if (!CanPasteComponent)
        {
            return false;
        }

        // Over a component an entity has, it overwrites it: asked first (the old inspector's).
        ReadOnlySpan<byte> clip = m_services.Context!.ClipboardData("component");
        Diligent.Scenes.Scene scene = m_edit.Scene;
        string typeId = SceneEditContext.PeekComponentTypeId(clip);
        ComponentManagerBase? manager = scene.FindManagerBySerializationId(typeId);
        bool overwrites = false;
        foreach (Guid entity in m_entities)
        {
            overwrites = overwrites
                || ((manager != null) && manager.HasComponent(scene.FindEntity(entity)));
        }

        Node? root = m_pane?.RootNode;
        if (!overwrites || (manager == null) || (root is not SceneRoot sceneRoot))
        {
            return PasteComponentNow();
        }

        string title = (manager.ComponentType != null)
            ? TitleOf(manager.ComponentType)
            : "component";
        if (m_pasteConfirm != null)
        {
            if (m_pasteConfirm.IsOpen)
            {
                m_pasteConfirm.Close();
            }
        }

        MessageBox question = new MessageBox();
        m_pasteConfirm = question;
        question.Configure("Overwrite Component?",
            $"{((m_entities.Count == 1) ? "This entity" : "An entity selected")} has a {title} "
            + "component already. Pasting overwrites it (you can undo).", MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
        _ = question.AddButton("Overwrite", "overwrite", DialogRole.Primary);
        _ = question.AddEventListener(EventType.Changed, e =>
        {
            if (question.ResultName == "overwrite")
            {
                _ = PasteComponentNow();
            }
        });

        question.OpenModal(sceneRoot);
        return true;
    }

    /// The same without asking (the confirm's yes).
    public bool PasteComponentNow()
    {
        if (!CanPasteComponent)
        {
            return false;
        }

        ReadOnlySpan<byte> clip = m_services.Context!.ClipboardData("component");
        m_edit.Commands.BeginGroup("inspector.paste");
        bool pasted = false;
        foreach (Guid entity in m_entities)
        {
            pasted = m_edit.PasteComponent(entity, clip) || pasted;
        }

        m_edit.Commands.EndGroup();

        // A separate action: never one undo step with the next.
        m_edit.Commands.LockGroup();
        return pasted;
    }

    /// Adds a component of the type named `typeName` to every selected entity, one undo step.
    public bool AddComponent(string typeName)
    {
        Type? type = ComponentTypeNamed(typeName);
        if ((type == null) || (m_entities.Count == 0) || m_readOnly)
        {
            return false;
        }

        ComponentManagerBase? manager = m_edit.FindManager(type);
        m_edit.Commands.BeginGroup("inspector.add");
        foreach (Guid entity in m_entities)
        {
            if ((manager != null) && !manager.HasComponent(m_edit.Resolve(entity)))
            {
                m_edit.AddComponent(entity, type);
            }
        }

        m_edit.Commands.EndGroup();

        // A separate action: never one undo step with the next.
        m_edit.Commands.LockGroup();
        return true;
    }

    // === For tests ===

    /// A section's extras' row at `name` (a notice's text, an action's label); nothing when there
    /// is none or it is hidden.
    public string ExtraText(string title, string name) =>
        ExtrasOf(title)?.Text(name) ?? string.Empty;

    /// Runs a section's action `name`, as its button does.
    public bool RunExtra(string title, string name) => ExtrasOf(title)?.Run(name) ?? false;

    /// A section's extras' source `index` (a behavior component's behaviours, a block's collision
    /// groups); null: none.
    public IPropertySource? ExtraSource(string title, int index)
    {
        Extras? extras = ExtrasOf(title);
        return ((extras != null) && (index < extras.SourceCount)) ? extras.SourceAt(index) : null;
    }

    /// A settings block's section by its title; null: none.
    public SceneSettingsSource? SettingsOf(string title)
    {
        foreach (SettingsSection section in m_settings)
        {
            if (section.Title == title)
            {
                return section.Source;
            }
        }

        return null;
    }

    /// A settings block's profile action `name` ("Open Profile", "Make Profile", "Copy Into
    /// Scene"): whether it shows now; RunProfileAction runs it.
    public bool ShowsProfileAction(string title, string name)
    {
        foreach (SettingsSection section in m_settings)
        {
            if ((section.Title == title) && (section.Profile != null))
            {
                return section.Profile.IsShown(name);
            }
        }

        return false;
    }

    public bool RunProfileAction(string title, string name)
    {
        foreach (SettingsSection section in m_settings)
        {
            if ((section.Title == title) && (section.Profile != null))
            {
                return section.Profile.Run(name);
            }
        }

        return false;
    }

    /// The sections' titles in order, by " | ".
    public string SectionTitles()
    {
        StringBuilder text = new StringBuilder();
        if (m_active != null)
        {
            _ = text.Append("Entity");
        }

        if (m_transform != null)
        {
            _ = text.Append(" | Transform");
        }

        foreach (ComponentSection section in m_components)
        {
            _ = text.Append(" | ").Append(section.Title);
        }

        foreach (SettingsSection section in m_settings)
        {
            if (text.Length > 0)
            {
                _ = text.Append(" | ");
            }

            _ = text.Append(section.Title);
        }

        return text.ToString();
    }

    /// The grid's path of `property` in the section titled `title`; empty when there is no such
    /// section.
    public string PathOf(string title, string property)
    {
        if (title == "Entity")
        {
            return PropertySections.PathIn(ActiveKey, property);
        }

        if (title == "Transform")
        {
            return PropertySections.PathIn(TransformKey, property);
        }

        foreach (ComponentSection section in m_components)
        {
            if (section.Title == title)
            {
                return PropertySections.PathIn(section.Key, property);
            }
        }

        // A settings block's: its own rows, else an extra source's (the collision groups).
        foreach (SettingsSection section in m_settings)
        {
            if (section.Title != title)
            {
                continue;
            }

            if (Holds(section.Source!, property))
            {
                return PropertySections.PathIn(section.Key, property);
            }

            for (int i = 0; i < ((section.Extras != null) ? section.Extras.SourceCount : 0); i++)
            {
                if (Holds(section.Extras!.SourceAt(i), property))
                {
                    return PropertySections.PathIn($"y{section.Key}.{i}", property);
                }
            }
        }

        return string.Empty;
    }

    /// The component a section's header path ("#Light") stands for; null: none.
    public Type? ComponentOf(string headerPath)
    {
        string key = m_sections.SectionOf(headerPath);
        foreach (ComponentSection section in m_components)
        {
            if (section.Key == key)
            {
                return section.Type;
            }
        }

        return null;
    }

    /// A header's menu as the grid builds it, at `headerPath`.
    public bool OpenHeaderMenu(string headerPath)
    {
        if (m_grid == null)
        {
            return false;
        }

        int row = m_grid.FindRow(headerPath);
        return (row >= 0) && m_grid.OpenRowMenu(row, new Float2(10.0f, 10.0f));
    }

    // === Building ===

    // Whether `source` has a top-level row named `property`.
    private static bool Holds(IPropertySource source, string property)
    {
        List<PropertyInfo> top = [];
        source.GetProperties(default, top);
        foreach (PropertyInfo info in top)
        {
            if (info.Name == property)
            {
                return true;
            }
        }

        return false;
    }

    private static ulong Mix(ulong hash, ulong value) => (hash ^ value) * 1099511628211UL;

    // The profile a block uses now; nil: its own values.
    private static Guid ProfileInUse(SceneEditContext edit, Type type) =>
        edit.FindSystemBySettingsType(type)?.SettingsProfile ?? Guid.Empty;

    /// A component type's title: its [DisplayName], else its name without "Component", made
    /// readable.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A component type's attributes are read by reflection; the editor is not trimmed.")]
    [RequiresUnreferencedCode("Reads a component type's attributes by reflection.")]
    private static string TitleOf(Type type)
    {
        DisplayNameAttribute? shown = type.GetCustomAttribute<DisplayNameAttribute>();
        if (shown != null)
        {
            return shown.Name;
        }

        ReadOnlySpan<char> name = type.Name;
        if (name.EndsWith("Component", StringComparison.Ordinal) && (name.Length > 9))
        {
            name = name[..^9];
        }

        return Toolkit.ReadablePropertyName(name);
    }

    private ulong Signature()
    {
        Diligent.Scenes.Scene scene = m_edit.Scene;
        ulong hash = Mix(14695981039346656037UL, scene.Revision);
        hash = Mix(hash, ShowsScene ? 1UL : 0UL);
        foreach (Guid entity in m_edit.EntitySelection.Items)
        {
            hash = Mix(hash, (ulong)entity.GetHashCode());
            EntityHandle e = scene.FindEntity(entity);
            ulong bit = 1;
            scene.ForEachManager(manager =>
            {
                if (e.IsAssigned && manager.HasComponent(e))
                {
                    hash = Mix(hash, bit);
                }

                bit <<= 1;
            });
        }

        return hash;
    }

    private void ShowPaste()
    {
        Node? paste = Find<Node>("inspector-paste");
        if (paste != null)
        {
            paste.Displayed = CanPasteComponent;
        }
    }

    private Extras? ExtrasOf(string title)
    {
        foreach (ComponentSection section in m_components)
        {
            if (section.Title == title)
            {
                return section.Extras;
            }
        }

        foreach (SettingsSection section in m_settings)
        {
            if (section.Title == title)
            {
                return section.Extras;
            }
        }

        return null;
    }

    private void Clear()
    {
        foreach (SettingsSection section in m_settings)
        {
            section.Source?.Detach();
        }

        m_sections.Clear();
        m_components.Clear();
        m_settings.Clear();
        m_transform = null;
        m_active = null;
        m_transforms.Clear();
        m_entities.Clear();
    }

    [RequiresUnreferencedCode("The inspector reads its objects' fields by reflection.")]
    private void Build()
    {
        Clear();

        Diligent.Scenes.Scene scene = m_edit.Scene;
        foreach (Guid entity in m_edit.EntitySelection.Items)
        {
            if (scene.FindEntity(entity).IsAssigned)
            {
                m_entities.Add(entity);
            }
        }

        bool any = m_entities.Count > 0;
        bool sceneShown = !any && ShowsScene;
        Node? state = Find<Node>("inspector-state");
        if (state != null)
        {
            state.Displayed = !any && !sceneShown;
        }

        if (m_grid != null)
        {
            m_grid.Displayed = any || sceneShown;
        }

        Node? add = Find<Node>("inspector-add");
        if (add != null)
        {
            // A scene has settings, not components.
            add.Displayed = any;
        }

        ShowPaste();
        BuildHead();
        if (sceneShown)
        {
            BuildScene();
            if ((m_grid != null) && (m_filter.Length > 0))
            {
                m_grid.Filter = m_filter;
            }

            return;
        }

        if (!any)
        {
            return;
        }

        // Active: a bag of one bool, a value per entity; a change is each entity's command.
        m_active = new PropertyBag(m_entities.Count);
        PropertyInfo active = m_active.Add("active", PropertyKind.Bool, new Variant(true));
        active.DisplayName = "Active";
        active.Description = "Off: the entity and everything under it neither show nor run";
        for (int i = 0; i < m_entities.Count; i++)
        {
            m_active.SetValue("active", i,
                new Variant(scene.IsActive(scene.FindEntity(m_entities[i]))));
        }

        m_active.SetOnCommit(commit =>
        {
            m_edit.Commands.BeginGroup("inspector.active");
            for (int i = 0; i < System.Math.Min(m_entities.Count, commit.After.Count); i++)
            {
                m_edit.SetEntityActive(m_entities[i], commit.After[i].AsBool);
            }

            m_edit.Commands.EndGroup();

            // A separate action: never one undo step with the next.
            m_edit.Commands.LockGroup();
        });

        m_sections.Add(ActiveKey, "Entity", m_active);
        BuildTransform();
        BuildComponents();
        if ((m_grid != null) && (m_filter.Length > 0))
        {
            m_grid.Filter = m_filter;
        }
    }

    [RequiresUnreferencedCode("Reads a component type's attributes by reflection.")]
    private void BuildHead()
    {
        Diligent.Scenes.Scene scene = m_edit.Scene;
        Label? kind = Find<Label>("inspector-kind");
        GuiImage? icon = Find<GuiImage>("inspector-icon");
        int count = m_entities.Count;
        if ((count == 0) && ShowsScene)
        {
            if (m_name != null)
            {
                m_name.Text = (m_services.SceneName != null) ? m_services.SceneName() : "";

                // The asset's name: Save As names another.
                m_name.Enabled = false;
            }

            if (kind != null)
            {
                kind.Text = "Scene";
            }

            if (icon != null)
            {
                icon.Source = (m_services.SceneIcon.Length == 0)
                    ? "Editor/Icons/Types/SceneDocument.svg"
                    : m_services.SceneIcon;
            }

            return;
        }

        if (m_name != null)
        {
            m_name.Text = (count == 1)
                ? scene.GetEntityName(scene.FindEntity(m_entities[0]))
                : string.Empty;
            m_name.Enabled = count == 1;
        }

        if (kind != null)
        {
            kind.Text = count switch
            {
                0 => string.Empty,
                1 => "Entity",
                _ => string.Create(CultureInfo.InvariantCulture, $"{count} entities"),
            };
        }

        if (icon != null)
        {
            string source = "Editor/Icons/cube.svg";
            if ((count == 1) && (m_services.Icons != null))
            {
                EntityHandle e = scene.FindEntity(m_entities[0]);
                bool found = false;
                scene.ForEachManager(manager =>
                {
                    if (found || (manager.ComponentType == null) || !manager.HasComponent(e))
                    {
                        return;
                    }

                    TypeIcon typeIcon = m_services.Icons.For(manager.ComponentType, string.Empty);
                    if (typeIcon.Source.Length > 0)
                    {
                        source = typeIcon.Source;
                        found = true;
                    }
                });
            }

            icon.Source = source;
        }
    }

    [RequiresUnreferencedCode("The inspector reads a transform's fields by reflection.")]
    private void BuildTransform()
    {
        // A copy of each entity's local transform is the source's object; an edit sets them back
        // through the edit context, one undo step for the selection.
        //
        // THE BEEF HANDED OVER THE ADDRESS of each copy in its list; here each is handed over
        // BOXED, and an apply writes the box back into the list, which is what sets them back.
        PullTransforms();
        m_transform = new FieldPropertySource(typeof(Transform), m_entities.Count,
            index => (index < m_transforms.Count) ? m_transforms[index] : null,
            apply =>
            {
                for (int i = 0; i < m_transforms.Count; i++)
                {
                    object box = m_transforms[i];
                    apply(i, box);
                    m_transforms[i] = (Transform)box;
                }

                // Never coalesced with the last.
                m_edit.Commands.BeginGroup($"inspector.transform.{++m_edits}");
                for (int i = 0; i < System.Math.Min(m_entities.Count, m_transforms.Count); i++)
                {
                    m_edit.SetLocalTransform(m_entities[i], m_transforms[i]);
                }

                m_edit.Commands.EndGroup();
            });

        m_sections.Add(TransformKey, "Transform", m_transform);
    }

    [RequiresUnreferencedCode("The inspector reads a transform's fields by reflection.")]
    private void PullTransforms()
    {
        Diligent.Scenes.Scene scene = m_edit.Scene;
        while (m_transforms.Count < m_entities.Count)
        {
            m_transforms.Add(new Transform());
        }

        while (m_transforms.Count > m_entities.Count)
        {
            m_transforms.RemoveAt(m_transforms.Count - 1);
        }

        // The row being edited is the gesture's.
        if (((m_grid != null) && m_grid.IsEditing) || ((m_transform != null) && m_transform.Editing))
        {
            return;
        }

        for (int i = 0; i < m_entities.Count; i++)
        {
            m_transforms[i] = scene.GetLocalTransform(scene.FindEntity(m_entities[i]));
        }

        m_transform?.RefreshIfChanged();
    }

    [RequiresUnreferencedCode("The inspector reads a component's fields by reflection.")]
    private void BuildComponents()
    {
        // Each component every selected entity has, in the scene's order of managers.
        Diligent.Scenes.Scene scene = m_edit.Scene;
        scene.ForEachManager(manager =>
        {
            Type? type = manager.ComponentType;
            if (type == null)
            {
                return;
            }

            foreach (Guid entity in m_entities)
            {
                if (!manager.HasComponent(scene.FindEntity(entity)))
                {
                    return;
                }
            }

            ComponentSection section = new ComponentSection
            {
                Key = $"c{m_components.Count}",
                Title = TitleOf(type),
                Type = type,
            };

            section.Source = new FieldPropertySource(type, m_entities.Count,
                index => ComponentBox(type, index),
                apply => CommitComponent(type, apply), m_services.Resources);
            m_sections.Add(section.Key, section.Title, section.Source);
            section.Extras = BuildExtras(type, section.Key, section.Title, true);
            m_components.Add(section);
        });
    }

    // A type's extras (a component's over the entities, a settings block's) under its section;
    // null: none.
    private Extras? BuildExtras(Type type, string key, string title, bool ofEntities)
    {
        Extras extras = new Extras(this, ofEntities);
        InspectorExtrasRegistry.ForEach(type, provider => provider(extras));
        if (extras.IsEmpty)
        {
            return null;
        }

        extras.Refresh();

        // Under the section's header: the grid groups a title's rows together.
        if (extras.HasRows)
        {
            m_sections.Add($"x{key}", title, extras.Bag);
        }

        for (int i = 0; i < extras.SourceCount; i++)
        {
            m_sections.Add($"y{key}.{i}", title, extras.SourceAt(i));
        }

        return extras;
    }

    // The scene's settings: a section per system's block, a block that can use a profile with the
    // profile's verbs over it.
    [RequiresUnreferencedCode("The inspector reads a settings block's fields by reflection.")]
    private void BuildScene()
    {
        EditorContext? context = m_services.Context;
        SceneEditContext edit = m_edit;
        List<Type> types = [];
        foreach (SceneSystem system in m_edit.Scene.Systems)
        {
            if (system.SettingsType != null)
            {
                types.Add(system.SettingsType);
            }
        }

        foreach (Type type in types)
        {
            string title = TitleOf(type);
            if (title.EndsWith(" Settings", StringComparison.Ordinal))
            {
                title = title[..^9];
            }

            SettingsSection section = new SettingsSection
            {
                Title = title,
                Source = new SceneSettingsSource(m_edit, type),
                Key = $"s{m_settings.Count}",
            };

            // A block that can use a profile: where its values are, and the profile's verbs.
            SceneSystem? system = m_edit.FindSystemBySettingsType(type);
            if ((system != null) && (system.SettingsProfileType != null) && (context != null))
            {
                Extras profile = new Extras(this, false);
                profile.AddShownAction("Open Profile", "Open Profile",
                    "The values below are this profile's: an edit changes every scene using it "
                    + "(written to the profile on save).",
                    () =>
                    {
                        Guid inUse = ProfileInUse(edit, type);
                        if ((context.OpenAsset != null) && (inUse != Guid.Empty))
                        {
                            context.OpenAsset(inUse);
                        }
                    },
                    () => ProfileInUse(edit, type) != Guid.Empty);

                string profileName = $"{m_edit.Scene.Name} {title}";
                profile.AddShownAction("Make Profile", "Make Profile",
                    "Saves these values as a new profile asset, and this scene uses it.",
                    () =>
                    {
                        Content.Instance? made = SettingsProfiles.Make(context, edit, type,
                            profileName);
                        if (made != null)
                        {
                            context.Notify(NoticeKind.Success,
                                $"Made profile '{made.Name}'; this scene uses it.");
                        }
                    },
                    () => ProfileInUse(edit, type) == Guid.Empty);

                profile.AddShownAction("Copy Into Scene", "Copy Into Scene",
                    "Copies the profile's values into this scene, which then uses its own (the "
                    + "profile is unchanged).",
                    () => _ = edit.MutateSceneSettings(type,
                        s => s.CopySettingsProfileIntoScene()),
                    () => ProfileInUse(edit, type) != Guid.Empty);

                m_sections.Add($"p{section.Key}", title, profile.Bag);
                section.Profile = profile;
            }

            m_sections.Add(section.Key, title, section.Source);
            section.Extras = BuildExtras(type, section.Key, title, false);
            m_settings.Add(section);
        }
    }

    private void RefreshExtras()
    {
        foreach (SettingsSection section in m_settings)
        {
            section.Source!.Refresh();
            section.Profile?.Refresh();
            section.Extras?.Refresh();
        }

        foreach (ComponentSection section in m_components)
        {
            section.Extras?.Refresh();
        }
    }

    // Object `object`'s live component of `type`, found again (a pool moves), BOXED where the Beef
    // took its address.
    private object? ComponentBox(Type type, int objectIndex)
    {
        if ((objectIndex < 0) || (objectIndex >= m_entities.Count))
        {
            return null;
        }

        return ComponentFieldAccess.Box(m_edit.FindManager(type),
            m_edit.Resolve(m_entities[objectIndex]));
    }

    // A component edit, one undo step: each entity's component changed by `apply`, kept as its edit
    // context's paste of it (undone by putting each one's back).
    private void CommitComponent(Type type, System.Action<int, object> apply)
    {
        // Never coalesced with the last.
        m_edit.Commands.BeginGroup($"inspector.component.{++m_edits}");
        for (int i = 0; i < m_entities.Count; i++)
        {
            ComponentTarget target = new ComponentTarget(m_edit, m_entities[i], type);
            int objectIndex = i;
            target.Mutate(instance => apply(objectIndex, instance));
        }

        m_edit.Commands.EndGroup();
    }

    private Type? ComponentTypeNamed(string name)
    {
        Type? found = null;
        m_edit.Scene.ForEachManager(manager =>
        {
            Type? type = manager.ComponentType;
            if ((type != null) && (found == null) && (type.Name == name))
            {
                found = type;
            }
        });

        return found;
    }

    [RequiresUnreferencedCode("Reads a component type's attributes by reflection.")]
    private void HeaderMenu(Menu menu, PropertyRow row)
    {
        ArgumentNullException.ThrowIfNull(menu);

        if (!row.Category)
        {
            return;
        }

        Type? type = ComponentOf(row.Path);
        if ((type == null) || m_readOnly)
        {
            return;
        }

        EditorContext? context = m_services.Context;

        // Copy: the first entity's; paste: over each selected entity's.
        if (context != null)
        {
            _ = menu.AddItem("Copy Component", () =>
            {
                if (m_entities.Count == 0)
                {
                    return;
                }

                List<byte> blob = [];
                m_edit.CopyComponent(m_entities[0], type, blob);
                if (blob.Count > 0)
                {
                    context.CopyToEditorClipboard("component", [.. blob], "component");
                }
            });

            MenuItem paste = menu.AddItem("Paste Component Values", () =>
            {
                ReadOnlySpan<byte> clip = context.ClipboardData("component");
                m_edit.Commands.BeginGroup("inspector.paste");
                foreach (Guid entity in m_entities)
                {
                    _ = m_edit.PasteComponent(entity, clip);
                }

                m_edit.Commands.EndGroup();

                // A separate action: never one undo step with the next.
                m_edit.Commands.LockGroup();
            });

            paste.Enabled = !context.ClipboardData("component").IsEmpty;
            menu.AddSeparator();
        }

        // Reset: the type's defaults, one step.
        foreach (ComponentSection section in m_components)
        {
            if (section.Type == type)
            {
                FieldPropertySource source = section.Source!;
                _ = menu.AddItem("Reset", () => _ = source.Revert(""));
            }
        }

        // Revert to Prefab: while a prefab's member overrides it.
        if (m_entities.Count == 1)
        {
            ComponentManagerBase? manager = m_edit.FindManager(type);
            if ((manager != null)
                && PrefabOverrides.FindMember(m_edit.Scene, m_entities[0],
                    out PrefabMemberInfo member))
            {
                MenuItem revert = menu.AddItem("Revert to Prefab",
                    () => _ = m_edit.RevertComponentToBaseline(m_entities[0], type));
                revert.Enabled = PrefabOverrides.IsComponentOverridden(m_edit.Scene, member,
                    manager);
            }
        }

        menu.AddSeparator();
        _ = menu.AddItem("Remove Component", () =>
        {
            m_edit.Commands.BeginGroup("inspector.remove");
            foreach (Guid entity in m_entities)
            {
                m_edit.RemoveComponent(entity, type);
            }

            m_edit.Commands.EndGroup();

            // A separate action: never one undo step with the next.
            m_edit.Commands.LockGroup();
        });
    }

    private T? Find<T>(string id)
        where T : Node
    {
        List<Node> pending = [m_pane];
        while (pending.Count > 0)
        {
            Node node = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            if ((node is UIWidget widget) && (widget.Id == id))
            {
                return node as T;
            }

            for (int i = 0; i < node.ChildCount; i++)
            {
                pending.Add(node.GetChildAt(i)!);
            }
        }

        return null;
    }

    private sealed class ComponentSection
    {
        public string Key = string.Empty;
        public string Title = string.Empty;
        public Type? Type;
        public FieldPropertySource? Source;

        /// Null: none.
        public Extras? Extras;
    }

    // The scene's settings while it is selected: a source per block, a block's profile actions.
    private sealed class SettingsSection
    {
        public string Key = string.Empty;
        public string Title = string.Empty;
        public SceneSettingsSource? Source;

        /// Null: the block has no profile.
        public Extras? Profile;

        /// Null: none.
        public Extras? Extras;
    }

    // A component's extras: a bag under its header, its notices asked again as values show, its
    // actions run on their rows' commits.
    private sealed class Extras : InspectorExtras
    {
        private readonly SceneInspectorView m_view;

        // A settings block's: no entities.
        private readonly bool m_ofEntities;

        private readonly List<Section> m_sources = [];
        private readonly List<Notice> m_notices = [];
        private readonly List<ActionRow> m_actions = [];

        /// A component's over the view's entities, or a settings block's (`ofEntities` false: one
        /// object, no entities).
        internal Extras(SceneInspectorView view, bool ofEntities)
        {
            m_view = view;
            m_ofEntities = ofEntities;
            Bag = new PropertyBag(ofEntities ? view.m_entities.Count : 1);
            Bag.SetOnCommit(commit =>
            {
                foreach (ActionRow action in m_actions)
                {
                    if ((action.Name == commit.Path) && (action.Run != null))
                    {
                        action.Run();
                    }
                }
            });
        }

        public PropertyBag Bag { get; }

        public override SceneEditContext Edit => m_view.m_edit;

        public override EditorContext? Context => m_view.m_services.Context;

        public override ReadOnlySpan<Guid> Entities =>
            m_ofEntities ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
                m_view.m_entities) : default;

        public bool HasRows => (m_notices.Count > 0) || (m_actions.Count > 0);

        public bool IsEmpty => !HasRows && (m_sources.Count == 0);

        public int SourceCount => m_sources.Count;

        public override void AddNotice(string name, System.Action<StringBuilder> message)
        {
            PropertyInfo info = Bag.Add(name, PropertyKind.String, new Variant(""));
            info.Hint = NoticePropertyEditor.Hint;
            info.ReadOnly = true;

            // Until it says something.
            info.Visible = false;
            m_notices.Add(new Notice { Name = name, Message = message });
        }

        public override void AddAction(string name, string label, string description,
            System.Action run)
        {
            PropertyInfo info = Bag.Add(name, PropertyKind.String, new Variant(label));
            info.Hint = ActionPropertyEditor.Hint;
            info.Description = description;
            for (int i = 0; i < Bag.ObjectCount; i++)
            {
                Bag.SetValue(name, i, new Variant(label));
            }

            m_actions.Add(new ActionRow { Name = name, Run = run });
        }

        public override void AddSection(IPropertySource source, System.Action? refresh) =>
            m_sources.Add(new Section { Source = source, Refresh = refresh });

        public IPropertySource SourceAt(int i) => m_sources[i].Source!;

        /// An action shown only while `shown` says so.
        public void AddShownAction(string name, string label, string description,
            System.Action run, Func<bool> shown)
        {
            ArgumentNullException.ThrowIfNull(shown);

            AddAction(name, label, description, run);
            m_actions[^1].Shown = shown;
            PropertyInfo? info = Bag.FindInfo(name);
            if (info != null)
            {
                info.Visible = shown();
            }
        }

        public bool IsShown(string name)
        {
            PropertyInfo? info = Bag.FindInfo(name);
            return (info != null) && info.Visible;
        }

        /// Each notice as it says now; shown while it says something.
        public void Refresh()
        {
            foreach (Section section in m_sources)
            {
                section.Refresh?.Invoke();
            }

            bool shown = false;
            StringBuilder message = new StringBuilder();
            foreach (Notice notice in m_notices)
            {
                _ = message.Clear();
                notice.Message?.Invoke(message);

                string said = message.ToString();
                if (said != notice.Said)
                {
                    notice.Said = said;
                    for (int i = 0; i < Bag.ObjectCount; i++)
                    {
                        Bag.SetValue(notice.Name, i, new Variant(said));
                    }
                }

                PropertyInfo? info = Bag.FindInfo(notice.Name);
                if ((info != null) && (info.Visible == (said.Length == 0)))
                {
                    info.Visible = said.Length > 0;
                    shown = true;
                }
            }

            foreach (ActionRow action in m_actions)
            {
                if (action.Shown == null)
                {
                    continue;
                }

                bool visible = action.Shown();
                PropertyInfo? info = Bag.FindInfo(action.Name);
                if ((info != null) && (info.Visible != visible))
                {
                    info.Visible = visible;
                    shown = true;
                }
            }

            if (shown)
            {
                Bag.PropertiesChanged();
            }
        }

        /// A notice's text as it says now, or an action's label.
        public string Text(string name)
        {
            foreach (Notice notice in m_notices)
            {
                if (notice.Name == name)
                {
                    return notice.Said;
                }
            }

            foreach (ActionRow action in m_actions)
            {
                if (action.Name == name)
                {
                    return Bag.GetValue(name, 0).AsString;
                }
            }

            return string.Empty;
        }

        public bool Run(string name)
        {
            foreach (ActionRow action in m_actions)
            {
                if ((action.Name == name) && (action.Run != null))
                {
                    action.Run();
                    return true;
                }
            }

            return false;
        }

        private sealed class Notice
        {
            public string Name = string.Empty;
            public System.Action<StringBuilder>? Message;
            public string Said = string.Empty;
        }

        private sealed class ActionRow
        {
            public string Name = string.Empty;
            public System.Action? Run;

            /// Null: always shown.
            public Func<bool>? Shown;
        }

        private sealed class Section
        {
            public IPropertySource? Source;
            public System.Action? Refresh;
        }
    }
}
