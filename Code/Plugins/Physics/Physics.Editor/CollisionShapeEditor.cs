using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Physics.Pipeline;

namespace Diligent.Editor.Physics;

/// The collision shape editor's composition: the asset serializables, its page and its thumbnail
/// generator when the context has a thumbnail service.
public static class CollisionShapeEditor
{
    /// The thumbnail generator while registered (the service's).
    private static CollisionThumbnailGenerator? s_thumbnails;

    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context)
    /// for its services when it is made (the window exists by then). The factory's key, for
    /// Unregister.
    public static ulong Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        PhysicsPipeline.RegisterAll();
        ulong key = context.Pages.Register(new CollisionShapeEditorPageFactory(services));
        if ((context.Thumbnails != null) && (s_thumbnails == null))
        {
            s_thumbnails = new CollisionThumbnailGenerator();
            context.Thumbnails.RegisterSceneGenerator(s_thumbnails);
        }

        return key;
    }

    /// Removes the page factory `key` names and the thumbnail generator: collision shapes fall back
    /// to their icon.
    public static void Unregister(EditorContext context, ulong key)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.RemovePageFactory(key);
        if ((s_thumbnails != null) && (context.Thumbnails != null))
        {
            context.Thumbnails.RemoveSceneGenerator(s_thumbnails);
        }

        s_thumbnails = null;
    }
}
