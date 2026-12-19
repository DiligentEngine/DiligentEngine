using System;
using System.Threading.Tasks;
using Diligent.Models;
using Diligent.Models.IO;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.Path;

namespace Diligent.ModelImporter.Tests;

/// A loader stand-in that claims glTF and counts the loads that reach it.
internal sealed class ClaimingLoader : IModelLoader
{
    public int Loads;

    public bool SupportsExtension(ReadOnlySpan<char> extension) =>
        extension.Equals(".gltf", StringComparison.OrdinalIgnoreCase);

    public ModelLoadResult Load(string path, Models.Model model)
    {
        Loads++;
        return ModelLoadResult.ParseError;
    }
}

/// An import's load uses loaders of its own. A loader keeps the file it reads until it is
/// disposed, so a loader another load could reach would have its data freed under it.
[Collection("ModelImporter")]
public sealed class ModelFileLoadTests
{
    /// A loader standing in the process-wide registry is never what an import's load reaches.
    [Fact]
    public void ALoadDoesNotGoThroughTheRegistry()
    {
        string dataRoot = DataRoot.FindDataRoot();
        if (dataRoot.Length == 0)
        {
            return;
        }

        string path = Join(dataRoot, "Samples/Models/QuaterniusCharacter/glTF/Character.gltf");
        ClaimingLoader standing = new ClaimingLoader();
        ModelLoaderRegistry.Register(standing);
        try
        {
            Models.Model model = new Models.Model();
            Assert.Equal(ModelLoadResult.Ok, ModelFileLoad.Load(path, model));
            Assert.Equal(0, standing.Loads);
            Assert.True(model.Meshes.Length > 0, "the meshes loaded");
        }
        finally
        {
            ModelLoaderRegistry.Unregister(standing);
        }
    }

    /// Loads on several threads at once each read their own file whole.
    [Fact]
    public void LoadsOnSeveralThreadsAtOnceEachSucceed()
    {
        string dataRoot = DataRoot.FindDataRoot();
        if (dataRoot.Length == 0)
        {
            return;
        }

        string path = Join(dataRoot, "Samples/Models/QuaterniusCharacter/glTF/Character.gltf");
        Models.Model reference = new Models.Model();
        Assert.Equal(ModelLoadResult.Ok, ModelFileLoad.Load(path, reference));

        const int Loads = 8;
        ModelLoadResult[] results = new ModelLoadResult[Loads];
        int[] meshes = new int[Loads];
        Parallel.For(0, Loads, i =>
        {
            Models.Model model = new Models.Model();
            results[i] = ModelFileLoad.Load(path, model);
            meshes[i] = model.Meshes.Length;
        });

        for (int i = 0; i < Loads; i++)
        {
            Assert.Equal(ModelLoadResult.Ok, results[i]);
            Assert.Equal(reference.Meshes.Length, meshes[i]);
        }
    }
}
