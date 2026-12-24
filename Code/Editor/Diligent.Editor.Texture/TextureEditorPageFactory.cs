using System;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Textures.Pipeline;

namespace Diligent.Editor.Texture;

/// Opens a TextureAsset in the texture page; a page asks for its services when it is made.
public sealed class TextureEditorPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public TextureEditorPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(TextureAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches TextureEditorPage.TextureEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new TextureEditorPage(context, m_services.Make(), instance);
}
