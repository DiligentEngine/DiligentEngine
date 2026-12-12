using System;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Heightfield.Pipeline;

namespace Diligent.Editor.Heightfield;

/// Opens a HeightfieldAsset in the heightfield page; a page asks for its services when it is made.
public sealed class HeightfieldEditorPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public HeightfieldEditorPageFactory(AssetPageServicesSource services) =>
        m_services = services;

    public Type PrimaryType => typeof(HeightfieldAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the
    /// registry's interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset's fields by reflection; the editor is not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new HeightfieldEditorPage(context, m_services.Make(), instance);
}
