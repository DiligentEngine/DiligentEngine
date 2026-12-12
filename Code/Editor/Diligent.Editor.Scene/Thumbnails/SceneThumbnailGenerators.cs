using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Hashing;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

public static class SceneThumbnailGenerators
{
    /// Registers the generators for every asset the scene editor can scene. The service owns them;
    /// `context` is read by the ones that reach the project's source assets.
    public static void Register(ThumbnailService service, EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(service);

        service.RegisterSceneGenerator(new MeshThumbnailGenerator());
        service.RegisterSceneGenerator(new MaterialThumbnailGenerator());
        service.RegisterSceneGenerator(new PrefabThumbnailGenerator(context));
        service.RegisterSceneGenerator(new SceneThumbnailGenerator(context));
        service.RegisterSceneGenerator(new SkeletonThumbnailGenerator());
        service.RegisterSceneGenerator(new ModelManifestThumbnailGenerator(context));
    }
}
