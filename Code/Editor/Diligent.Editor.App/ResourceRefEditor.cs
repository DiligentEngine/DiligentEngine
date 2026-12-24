using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;

namespace Diligent.Editor.App;

// The inspector's asset reference: the property grid's editor for GUI.Toolkit's Reference kind, an
// asset slot. What may fill it is asked of the builders, never listed here: the source asset types
// whose builder makes the type the reference points at (EditorContext.SourceAssetTypesOf). Pick,
// drop and clear are one write, the grid's, so one undo step; a pick opens the asset picker
// (AssetPickerWindow). Open and reveal show the asset. What it asks of the editor is a table of its
// own (ResourceRefServices), so a test gives its own and the application fills it from its context.
//
// An entity reference is not this editor's: an EntityRef is no reference to an asset, and only a
// scene names its entities, so it comes with the scene page's inspector.

/// What a referenced asset shows: its name, its type's glyph and the class that tints it, and its
/// thumbnail in the glyph's place once there is one.
public sealed class ResourceRefShown
{
    /// The asset's thumbnail; null until one is generated (a bind asks again). Borrowed.
    public Drawable? Picture;

    public string Name = string.Empty;

    /// The glyph's image; empty: none.
    public string Glyph = string.Empty;

    /// Its category's class (a tint); empty: the plain colour.
    public string GlyphClass = string.Empty;
}

/// What a reference row asks of the editor. Each is optional: one unset leaves its verb out.
public sealed class ResourceRefServices
{
    /// The asset types, by name, that may fill a reference to `target`, appended to `outTypes`.
    public System.Action<Type?, List<string>>? AcceptedTypes { get; set; }

    /// What `id` names, into `outShown`; false when the project has no such asset (a dangling
    /// reference).
    public Func<Guid, ResourceRefShown, bool>? Describe { get; set; }

    /// Opens a picker over `types` (empty: any), `current` checked; `chosen` assigns what it picks
    /// (nil: None).
    public PickAsset? Pick { get; set; }

    public System.Action<Guid>? Open { get; set; }

    public System.Action<Guid>? Reveal { get; set; }

    /// Opens a picker over `types` (empty: any) with `current` checked; `chosen` takes what it
    /// picks.
    public delegate void PickAsset(IReadOnlyList<string> types, Guid current,
        System.Action<Guid> chosen);

    /// A table filled from the editor's context: the builders' types (SourceAssetTypesOf; none, the
    /// type itself, a reference naming a source asset type), the project's names, the type icons,
    /// the asset picker over the project's sources (`open` shows the asset picker for a request;
    /// null: no pick), the context's open and reveal. `context` and `icons` outlive it.
    [RequiresUnreferencedCode("Reaches EditorPageRegistry.ResolveType, which reflects; see open question 6.")]
    public static ResourceRefServices From(EditorContext context, EditorIcons icons,
        System.Action<AssetPickRequest>? open)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(icons);
        ResourceRefServices services = new ResourceRefServices();
        if (open != null)
        {
            services.Pick = (types, current, chosen) =>
            {
                EditorProject? project = context.Project;
                if (project == null)
                {
                    // Given up: no project, nothing to pick.
                    return;
                }

                AssetPickRequest request = new AssetPickRequest
                {
                    Current = current,
                    Chosen = chosen,
                };
                foreach (string type in types)
                {
                    request.Types.Add(type);
                }

                open(request);
            };
        }

        // What the builders make it from; none: the type itself, a reference naming a source asset
        // type (as Project Settings' does).
        services.AcceptedTypes = (target, outTypes) =>
        {
            int start = outTypes.Count;
            if (context.SourceAssetTypesOf != null)
            {
                List<Type> assets = [];
                context.SourceAssetTypesOf(target!, assets);
                foreach (Type asset in assets)
                {
                    outTypes.Add(asset.Name);
                }
            }

            if ((outTypes.Count == start) && (target != null))
            {
                outTypes.Add(target.Name);
            }
        };

        services.Describe = (id, outShown) =>
        {
            EditorProject? project = context.Project;
            Instance? instance = project?.SourceDb.GetInstance(id);
            if (instance == null)
            {
                return false;
            }

            outShown.Name = instance.Name;

            // The instance names its type in full; the page registry knows the type by it.
            Type? type = context.Pages.ResolveType(instance.TypeName);
            if (type != null)
            {
                TypeIcon icon = icons.For(type, "Asset");
                outShown.Glyph = icon.Source;
                outShown.GlyphClass = icon.Class;
            }

            // Null until generated; a bind asks again.
            outShown.Picture = context.Thumbnails?.Get(id);
            return true;
        };

        services.Open = id => context.OpenAsset?.Invoke(id);
        services.Reveal = id => context.RevealAsset?.Invoke(id);
        return services;
    }
}

/// A Reference property's row: an AssetPickerSlot over the asset its Guid names.
[GuiReflect]
public partial class ResourceRefEditor : SingleControlEditor
{
    /// What a reference to an asset the project lacks shows: still cleared, still replaced.
    public const string MissingText = "(missing)";

    /// Borrowed: the registrar's, outliving the editor.
    private readonly ResourceRefServices m_services;

    private readonly AssetPickerSlot m_slot;

    private readonly List<string> m_types = [];

    private bool m_mixed;

    /// `services` outlives the editor (the registrar's).
    public ResourceRefEditor(ResourceRefServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
        AddClass("reference");
        m_slot = new AssetPickerSlot();
        Hold(m_slot);
    }

    public AssetPickerSlot Slot => m_slot;

    /// What it references: nil for none, or when the objects differ.
    public Guid Current { get; private set; } = Guid.Empty;

    /// The editor for every Reference property `registry` shows; `services` outlives it.
    public static void Register(PropertyEditorRegistry registry, ResourceRefServices services)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterKind(PropertyKind.Reference, () => new ResourceRefEditor(services));
    }

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        ArgumentNullException.ThrowIfNull(info);
        Current = Guid.Empty;
        m_mixed = value.Mixed;
        if (!m_mixed)
        {
            string text = value.Value.AsString.Trim();
            if ((text.Length > 0) && Guid.TryParse(text, out Guid id))
            {
                Current = id;
            }
        }

        m_types.Clear();
        if ((info.ReferenceType != null) && (m_services.AcceptedTypes != null))
        {
            m_services.AcceptedTypes(info.ReferenceType, m_types);
        }

        m_slot.SetAcceptedTypes(System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(m_types));
        Wire();
        Show();
    }

    /// Its verbs, as far as the services and the property allow: a read-only one only opens (and
    /// reveals, which changes nothing either); over objects that differ, there is no one asset to
    /// open or reveal.
    private void Wire()
    {
        bool writes = !IsReadOnly;
        m_slot.SetOnPick((writes && (m_services.Pick != null)) ? Pick : null);
        m_slot.SetOnClear(writes ? (() => Assign(Guid.Empty)) : null);
        m_slot.SetOnDropped(writes ? Assign : null);
        m_slot.SetOnOpen(((m_services.Open != null) && !m_mixed)
            ? (() => m_services.Open(Current))
            : null);
        m_slot.SetOnReveal(((m_services.Reveal != null) && !m_mixed)
            ? (() => m_services.Reveal(Current))
            : null);
    }

    private void Show()
    {
        m_slot.SetPicture(null);
        if (m_mixed)
        {
            m_slot.SetGlyph(string.Empty);
            m_slot.SetValue(Toolkit.MixedValueText());
            return;
        }

        if (Current == Guid.Empty)
        {
            m_slot.SetGlyph(string.Empty);
            m_slot.SetValue(string.Empty);
            return;
        }

        ResourceRefShown shown = new ResourceRefShown();
        if ((m_services.Describe != null) && m_services.Describe(Current, shown))
        {
            m_slot.SetGlyph(shown.Glyph, shown.GlyphClass);
            m_slot.SetPicture(shown.Picture);
            m_slot.SetValue(shown.Name);
        }
        else
        {
            m_slot.SetGlyph(string.Empty);

            // Still cleared, still replaced.
            m_slot.SetValue(MissingText);
        }
    }

    /// The picker opens below the slot, the current value checked. It answers later, when the row
    /// may show another property (rows are pooled): its choice lands only on the property it was
    /// opened for.
    private void Pick()
    {
        string path = Path;
        m_services.Pick!(m_types, Current, id =>
        {
            if (Path == path)
            {
                Assign(id);
            }
        });
    }

    /// One write through the grid: a pick, a drop and a clear alike.
    private void Assign(Guid id) =>
        ApplyEdit(new PropertyWrite(new Variant((id == Guid.Empty)
            ? string.Empty
            : id.ToString("D", System.Globalization.CultureInfo.InvariantCulture))));
}
