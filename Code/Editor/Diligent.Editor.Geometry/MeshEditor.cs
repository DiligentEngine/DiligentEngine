using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Geometry.Pipeline;

namespace Diligent.Editor.Geometry;

/// Opens a mesh asset, static or skinned (one factory per type), in the mesh viewer; a page asks for
/// its services when it is made.
public sealed class MeshEditorPageFactory : IEditorPageFactory
{
    private readonly Type m_type;

    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public MeshEditorPageFactory(Type type, AssetPageServicesSource services)
    {
        m_type = type;
        m_services = services;
    }

    public Type PrimaryType => m_type;

    /// The page reads the asset's fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches MeshEditorPage.MeshEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new MeshEditorPage(context, m_services.Make(), instance, m_type);
}

/// The mesh editor's composition: the preview preference serializables, a page for each of the two
/// mesh asset types (sibling Asset subclasses, so a factory each, not one by nearest type), and the
/// import window's preview of a model file.
public static class MeshEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context) for
    /// its services when it is made (the window exists by then).
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        GeometryEditorSerializables.Register();
        _ = context.Pages.Register(new MeshEditorPageFactory(typeof(StaticMeshAsset), services));
        _ = context.Pages.Register(new MeshEditorPageFactory(typeof(SkinnedMeshAsset), services));

        // The import window's preview of a model file.
        ModelFilePreviewFactory.Register(context, services);
    }
}
