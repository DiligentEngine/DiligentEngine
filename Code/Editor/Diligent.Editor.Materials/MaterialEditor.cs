using System;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Materials.Pipeline;

namespace Diligent.Editor.Materials;

/// Opens a MaterialAsset in the material page; a page asks for its services when it is made.
public sealed class MaterialEditorPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public MaterialEditorPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(MaterialAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches MaterialEditorPage.MaterialEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new MaterialEditorPage(context, m_services.Make(), instance);
}

/// The material editor's composition: the asset type's serializables, the preview preferences'
/// section (registered before the app loads the per-project store), and the page.
public static class MaterialEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context) for
    /// its services when it is made (the window exists by then).
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        MaterialsPipeline.RegisterAll();
        MaterialsEditorSerializables.Register();
        _ = context.Pages.Register(new MaterialEditorPageFactory(services));
    }
}
