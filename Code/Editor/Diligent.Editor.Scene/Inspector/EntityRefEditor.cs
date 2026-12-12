using System;
using System.Collections.Generic;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Scenes;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Scene;

// The inspector's entity reference: a component's EntityRef as a slot, the grid's row for it (the
// field source takes EntityRef as a reference by its id, hinted "EntityRef", so this editor is
// chosen before the asset slot). It shows the entity referenced by its type icon and its name, "Not
// set", or "(missing)" when no entity of the scene has that id; its pick is the entity picker, the
// scene as its hierarchy shows it (the current one lit, None to clear); an entity dragged from the
// hierarchy drops on it. A pick, a drop and a clear are one write through the grid, so one undo
// step.
public sealed class EntityRefEditor : SingleControlEditor
{
    public const string MissingText = "(missing)";

    /// Borrowed: the registrar's, outliving the editor.
    private readonly EntityRefServices m_services;

    private readonly AssetPickerSlot m_slot;
    private Guid m_current = Guid.Empty;
    private bool m_mixed;

    /// `services` outlives the editor (the registrar's).
    public EntityRefEditor(EntityRefServices services)
    {
        m_services = services;
        AddClass("reference");
        m_slot = new AssetPickerSlot();
        Hold(m_slot);
    }

    public AssetPickerSlot Slot => m_slot;

    /// What it references: nil for none, or when the objects differ.
    public Guid Current => m_current;

    /// The editor for every EntityRef `registry` shows; `services` outlives it.
    public static void Register(PropertyEditorRegistry registry, EntityRefServices services)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry.RegisterHint(FieldPropertySource.EntityRefHint,
            () => new EntityRefEditor(services));
    }

    /// The entity picker's request it opens: its value, and an answer that writes the pick. Its
    /// pick lands only while the row still shows the property it was made for (rows are pooled).
    ///
    /// THE BEEF HELD A REFERENCE to the row for the request's life and dropped it with the answer;
    /// here the closure keeps the editor alive by itself, and the path check is what still makes a
    /// stale answer do nothing.
    public EntityPickRequest Request()
    {
        EntityPickRequest request = new EntityPickRequest();
        if (!m_mixed)
        {
            request.Current = m_current;
        }

        string path = Path;
        request.Chosen = id =>
        {
            if (Path != path)
            {
                // The row shows another property now.
                return;
            }

            // None: nil.
            Assign(id);
        };

        return request;
    }

    /// One write through the grid: a pick, a drop and a clear alike.
    public void Assign(Guid id) =>
        ApplyEdit(new PropertyWrite(
            new Variant((id == Guid.Empty) ? string.Empty : id.ToString("D"))));

    /// Takes a dragged entity, as a drop on it does; false when the payload carries none of this
    /// scene's.
    public bool Take(DragPayload payload)
    {
        List<Guid> entities = [];
        if (IsReadOnly || (m_services.Edit == null) || !EntityDrag.Read(payload, entities)
            || !m_services.Edit.Scene.FindEntity(entities[0]).IsAssigned)
        {
            return false;
        }

        Assign(entities[0]);
        return true;
    }

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_current = Guid.Empty;
        m_mixed = value.Mixed;
        if (!m_mixed)
        {
            string text = value.Value.AsString.Trim();
            if ((text.Length > 0) && Guid.TryParse(text, out Guid id))
            {
                m_current = id;
            }
        }

        bool writes = !IsReadOnly && (m_services.Edit != null);
        m_slot.SetOnPick((writes && (m_services.Pick != null))
            ? () => m_services.Pick!(Request())
            : null);
        m_slot.SetOnClear(writes ? () => Assign(Guid.Empty) : null);
        Show();
    }

    // An entity dragged from the hierarchy: the first it carries. The slot takes assets only, so an
    // entity's drag walks on to here.
    protected override void OnDragQuery(DropQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        List<Guid> entities = [];
        if (IsReadOnly || (m_services.Edit == null)
            || (query.Payload == null) || !EntityDrag.Read(query.Payload, entities))
        {
            return;
        }

        Diligent.Scenes.Scene scene = m_services.Edit.Scene;
        EntityHandle e = scene.FindEntity(entities[0]);
        if (!e.IsAssigned)
        {
            query.Refuse("That entity is in another scene");
            return;
        }

        query.Accept(DropEffect.Link);
        query.Reason = $"Use {scene.GetEntityName(e)}";
    }

    protected override void OnDrop(DragEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        _ = Take(e.Payload!);
    }

    private void Show()
    {
        if (m_mixed)
        {
            m_slot.SetGlyph("");
            m_slot.SetValue(Toolkit.MixedValueText());
            return;
        }

        if ((m_current == Guid.Empty) || (m_services.Edit == null))
        {
            m_slot.SetGlyph("");
            m_slot.SetValue("");
            return;
        }

        Diligent.Scenes.Scene scene = m_services.Edit.Scene;
        EntityHandle e = scene.FindEntity(m_current);
        if (!e.IsAssigned)
        {
            // An id no entity of the scene has.
            m_slot.SetValue(MissingText);
            m_slot.SetGlyph("Editor/Icons/warning.svg");
            return;
        }

        string name = scene.GetEntityName(e);
        m_slot.SetValue((name.Length == 0) ? "(unnamed)" : name);
        IconOf(scene, e, out string source, out string tint);
        m_slot.SetGlyph(source, tint);
    }

    // An entity's first component's icon, else the plain entity's.
    private void IconOf(Diligent.Scenes.Scene scene, EntityHandle e, out string outSource,
        out string outClass)
    {
        string source = string.Empty;
        string tint = string.Empty;
        if (m_services.Icons != null)
        {
            scene.ForEachManager(manager =>
            {
                if ((source.Length > 0) || (manager.ComponentType == null)
                    || !manager.HasComponent(e))
                {
                    return;
                }

                TypeIcon icon = m_services.Icons.For(manager.ComponentType, "");
                source = icon.Source;
                tint = icon.Class;
            });
        }

        outSource = (source.Length > 0) ? source : "Editor/Icons/cube.svg";
        outClass = tint;
    }
}

/// What the entity slots ask of their page. The registrar's; borrowed by the editors.
public sealed class EntityRefServices
{
    /// The scene whose entities it shows. Not owned.
    public SceneEditContext? Edit;

    /// The entities' type icons; null: the plain entity's. Not owned.
    public EditorIcons? Icons;

    /// Opens the entity picker for a request. Null: no pick.
    public System.Action<EntityPickRequest>? Pick;
}
