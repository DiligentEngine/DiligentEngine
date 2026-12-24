using System;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Imaging.Pipeline;

namespace Diligent.Editor.Image;

/// Opens an ImageAsset in the image page; a page asks for its services when it is made.
public sealed class ImageEditorPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public ImageEditorPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(ImageAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the
    /// registry's interface, which cannot carry the attribute, so it is suppressed here as the
    /// editor's other pages do.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches ImageEditorPage.ImageEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new ImageEditorPage(context, m_services.Make(), instance);
}
