using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Physics.Pipeline;

namespace Diligent.Editor.Physics;

/// The collision shape editor's composition: the asset serializables, its page and its thumbnail
/// generator when the context has a thumbnail service.
public static class CollisionShapeEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context)
    /// for its services when it is made (the window exists by then).
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        PhysicsPipeline.RegisterAll();
        _ = context.Pages.Register(new CollisionShapeEditorPageFactory(services));
        context.Thumbnails?.RegisterSceneGenerator(new CollisionThumbnailGenerator());
    }
}
