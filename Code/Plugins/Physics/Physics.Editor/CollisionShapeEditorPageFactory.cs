using System;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Physics.Pipeline;

namespace Diligent.Editor.Physics;

/// Opens a CollisionShapeAsset in the collision shape page; a page asks for its services when it
/// is made.
public sealed class CollisionShapeEditorPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public CollisionShapeEditorPageFactory(AssetPageServicesSource services) =>
        m_services = services;

    public Type PrimaryType => typeof(CollisionShapeAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches CollisionShapeEditorPage.CollisionShapeEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new CollisionShapeEditorPage(context, m_services.Make(), instance);
}
