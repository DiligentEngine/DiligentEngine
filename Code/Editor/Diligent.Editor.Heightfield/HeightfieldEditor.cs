using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Heightfield.Pipeline;

namespace Diligent.Editor.Heightfield;

/// The heightfield editor's composition: the asset serializables, its page and its thumbnail
/// generator when the context has a thumbnail service.
public static class HeightfieldEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context)
    /// for its services when it is made (the window exists by then).
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        HeightfieldPipeline.RegisterAll();
        _ = context.Pages.Register(new HeightfieldEditorPageFactory(services));
        ImageFilePreviewFactory.Register(context, typeof(HeightfieldAsset));
        context.Thumbnails?.RegisterGenerator(new HeightfieldThumbnailGenerator());
    }
}
