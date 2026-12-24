using System;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Render.Pipeline;

namespace Diligent.Editor.Render;

/// Opens every previewed settings asset, profiles and quality levels, in the profile page (the
/// registry matches along the asset type's base chain); a page asks for its services when it is
/// made.
public sealed class SettingsProfilePageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public SettingsProfilePageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(PreviewedSettingsAsset);

    /// The page reads the values' fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SettingsProfilePage.SettingsProfilePage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new SettingsProfilePage(context, m_services.Make(), instance);
}

/// The profile page's composition: the asset types' serializables, the editor's own (the preview
/// scene each profile remembers, registered before the app loads the per-project store), and the
/// page.
public static class SettingsProfileEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context) for
    /// its services when it is made (the window exists by then).
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        RenderPipeline.RegisterAll();
        RenderEditorSerializables.Register();
        _ = context.Pages.Register(new SettingsProfilePageFactory(services));
    }
}
