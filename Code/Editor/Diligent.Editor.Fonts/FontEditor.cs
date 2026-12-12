using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Fonts.Pipeline;

namespace Diligent.Editor.Fonts;

/// The font editor's composition: the asset serializables, its page and its thumbnail generator
/// when the context has a thumbnail service.
public static class FontEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context) for
    /// its services when it is made (the window exists by then).
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        FontsPipeline.RegisterAll();
        _ = context.Pages.Register(new FontEditorPageFactory(services));
        context.Thumbnails?.RegisterGenerator(new FontThumbnailGenerator());
    }
}
