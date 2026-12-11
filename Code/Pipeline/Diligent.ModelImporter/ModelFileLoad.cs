using Diligent.Model.FBX;
using Diligent.Model.GLTF;
using Diligent.Models;
using Diligent.Models.IO;

namespace Diligent.ModelImporter;

/// Loading a model file through every format this library knows.
///
/// Registration is scoped to the call rather than left standing, so loading a model from a tool, a
/// test or an import never depends on somebody else having registered first, and never leaves a
/// loader behind that outlives what registered it.
public static class ModelFileLoad
{
    /// Loads the file, leaving the model's bounds calculated on success.
    public static ModelLoadResult Load(string path, Models.Model outModel)
    {
        GltfLoader gltf = new GltfLoader();
        FbxLoader fbx = new FbxLoader();
        ModelLoaderRegistry.Register(gltf);
        ModelLoaderRegistry.Register(fbx);
        try
        {
            ModelLoadResult loaded = ModelLoaderRegistry.Load(path, outModel);
            if (loaded == ModelLoadResult.Ok)
            {
                outModel.CalculateBounds();
            }

            return loaded;
        }
        finally
        {
            ModelLoaderRegistry.Unregister(fbx);
            ModelLoaderRegistry.Unregister(gltf);
        }
    }
}
