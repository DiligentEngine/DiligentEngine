using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;

namespace Terrain;

/// Opens a TerrainAsset in the terrain page; a page asks for its services when it is made.
public sealed class TerrainEditorPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public TerrainEditorPageFactory(AssetPageServicesSource services) =>
        m_services = services;

    public Type PrimaryType => typeof(TerrainAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the
    /// registry's interface, which cannot carry the attribute.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches TerrainEditorPage.TerrainEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new TerrainEditorPage(context, m_services.Make(), instance);
}
