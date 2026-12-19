using System;
using Diligent.Model.FBX;
using Diligent.Model.GLTF;
using Diligent.Models;
using Diligent.Models.IO;

namespace Diligent.ModelImporter;

/// Loading a model file through every format this library knows.
///
/// Each call makes its own loaders and picks one by the file's extension, without the
/// process-wide registry. A loader holds the file it is reading until it is disposed, so a
/// loader reached through the registry could be picked by a load on another thread and have
/// its data freed under that load when the first one finished. Loads run on import workers,
/// previews and tools at once, and none of them can share a loader.
public static class ModelFileLoad
{
    /// Loads the file, leaving the model's bounds calculated on success.
    public static ModelLoadResult Load(string path, Models.Model outModel)
    {
        ArgumentNullException.ThrowIfNull(path);

        using GltfLoader gltf = new GltfLoader();
        using FbxLoader fbx = new FbxLoader();

        ReadOnlySpan<char> extension = ModelLoaderRegistry.GetExtension(path);
        IModelLoader? loader = null;
        if (gltf.SupportsExtension(extension))
        {
            loader = gltf;
        }
        else if (fbx.SupportsExtension(extension))
        {
            loader = fbx;
        }

        if (loader == null)
        {
            return ModelLoadResult.UnsupportedFormat;
        }

        ModelLoadResult loaded = loader.Load(path, outModel);
        if (loaded == ModelLoadResult.Ok)
        {
            outModel.CalculateBounds();
        }

        return loaded;
    }
}
