using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Textures.Pipeline;

namespace Diligent.Editor.Texture;

/// The texture editor's composition: the asset serializables, its page and its thumbnail generator
/// when the context has a thumbnail service.
public static class TextureEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context) for
    /// its services when it is made (the window exists by then).
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        TexturePipeline.RegisterAll();
        _ = context.Pages.Register(new TextureEditorPageFactory(services));
        ImageFilePreviewFactory.Register(context, typeof(TextureAsset));
        context.Thumbnails?.RegisterGenerator(new TextureThumbnailGenerator());
    }
}
