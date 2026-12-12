using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Imaging.Pipeline;

namespace Diligent.Editor.Image;

/// The image editor's composition: the asset serializables and its page.
public static class ImageEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context)
    /// for its services when it is made (the window exists by then).
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        ImagePipeline.RegisterAll();
        _ = context.Pages.Register(new ImageEditorPageFactory(services));
        ImageFilePreviewFactory.Register(context, typeof(ImageAsset));
    }
}
