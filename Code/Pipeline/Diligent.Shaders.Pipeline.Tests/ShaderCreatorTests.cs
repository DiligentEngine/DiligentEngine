namespace Diligent.Shaders.Pipeline.Tests;

using global::System.Text;
using Diligent.Core;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;

/// File > New's Shader and a dropped .hlsl: the starter compiles against the engine's library, a new
/// shader links its starter and takes its instance's name, and a dropped file is staged and linked
/// under its stem.
public sealed class ShaderCreatorTests
{
    [Fact]
    public void TheStarterCompilesEveryVariantAgainstTheEnginesLibrary()
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, dataRoot);
        if (!HaveCompiler())
        {
            // No DXC runtime.
            return;
        }

        ShaderCheckOptions options = new ShaderCheckOptions
        {
            ShaderLibrary = DataRoot.DataPath(dataRoot, "Engine/Shaders"),
        };
        ShaderCheck check = new ShaderCheck();
        check.Run(ShaderCreators.Starter, "Shader.hlsl", options);
        Assert.True(check.IsOk, Errors(check));
        Assert.Equal(6, check.Block.Properties.Count);

        // WIND: the starter sways by its material's Wind group.
        Assert.Equal(ShaderFlags.Skinned | ShaderFlags.Instanced | ShaderFlags.Wind
                | ShaderFlags.MaterialTable,
            check.VertexMask);
    }

    [Fact]
    public void ANewShaderLinksItsStarterFileAndTakesItsInstancesName()
    {
        ShadersPipeline.RegisterAll();
        string db = "scratch_shader_creator_db";
        string sources = Join(CurrentDirectory, "scratch_shader_creator_src");
        _ = RemoveDirectoryRecursive(db);
        _ = RemoveDirectoryRecursive(sources);
        _ = CreateDirectory(db);
        _ = CreateDirectory(sources);
        try
        {
            NativeFileSystem mount = new NativeFileSystem(db);
            NativeFileSystem sourcesMount = new NativeFileSystem(sources);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
            AssetCreatorRegistry creators = new AssetCreatorRegistry();
            ShaderCreators.Register(creators);
            AssetCreator? creator = creators.FindByLabel("Low-Level Shader");
            Assert.NotNull(creator);
            Assert.Equal("Materials", creator.Category);

            Instance? first = creator.Create(null, database.RootGroup, sourcesMount, "Lava");
            Instance? second = creator.Create(null, database.RootGroup, sourcesMount, "Lava");
            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.NotNull(database.RootGroup.GetGroup("Shaders"));

            ShaderAsset? asset = second.ReadObject() as ShaderAsset;
            Assert.NotNull(asset);

            // The second took a unique name, and its shader name and file follow it.
            Assert.Equal(second.Name, asset.Name);
            Assert.NotEqual(first.Name, asset.Name);

            // In its group's folder.
            string expected = $"Shaders/{second.Name}.hlsl";
            Assert.Equal(expected, asset.FileName.Value);
            Assert.Equal("VSMain", asset.VertexEntryPoint);
            Assert.True(FileExists(Join(sources, expected)));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(db);
            _ = RemoveDirectoryRecursive(sources);
        }
    }

    [Fact]
    public void ADroppedHlslIsStagedIntoSourcesAndLinkedNamedByItsStem()
    {
        ShadersPipeline.RegisterAll();
        string root = Join(CurrentDirectory, "scratch_shader_import");
        string db = "scratch_shader_import_db";
        string sources = Join(root, "Sources");
        _ = RemoveDirectoryRecursive(root);
        _ = RemoveDirectoryRecursive(db);
        _ = CreateDirectory(root);
        _ = CreateDirectory(sources);
        _ = CreateDirectory(db);
        try
        {
            string loose = Join(root, "Hologram.hlsl");
            Assert.True(WriteFile(loose, Encoding.UTF8.GetBytes(ShaderCreators.Starter)).IsOk);

            NativeFileSystem mount = new NativeFileSystem(db);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
            ShaderFileImporter importer = new ShaderFileImporter();
            Assert.True(importer.Accepts("hlsl"));
            Assert.False(importer.Accepts("hlsli"), "a library include is not a shader");
            ImportContext context = new ImportContext(new NativeFileSystem(sources));
            Result<Instance> imported = importer.Import(loose, context, database.RootGroup, null,
                null, null);
            Assert.True(imported.IsOk);
            ShaderAsset? asset = imported.Value.ReadObject() as ShaderAsset;
            Assert.NotNull(asset);
            Assert.Equal("Hologram", asset.Name);
            Assert.Equal("Hologram.hlsl", asset.FileName.Value);
            Assert.True(FileExists(Join(sources, "Hologram.hlsl")));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
            _ = RemoveDirectoryRecursive(db);
        }
    }

    /// The surface creators: Lit and Unlit Surface Shader beside Low-Level Shader, each starter a
    /// surface shader that compiles, every program and variant, against the engine's library.
    [Fact]
    public void TheSurfaceStartersCompileAsSurfaceShaders()
    {
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        ShaderCreators.Register(creators);
        Assert.NotNull(creators.FindByLabel("Lit Surface Shader"));
        Assert.NotNull(creators.FindByLabel("Unlit Surface Shader"));
        Assert.NotNull(creators.FindByLabel("Low-Level Shader"));
        Assert.Null(creators.FindByLabel("Shader"));
        if (!HaveCompiler())
        {
            return;
        }

        ShaderCheckOptions options = new ShaderCheckOptions
        {
            ShaderLibrary = DataRoot.DataPath(DataRoot.FindDataRoot(), "Engine/Shaders"),
        };
        (string Text, SurfaceModel Model)[] starters =
        [
            (ShaderCreators.LitSurfaceStarter, SurfaceModel.Lit),
            (ShaderCreators.UnlitSurfaceStarter, SurfaceModel.Unlit),
        ];
        foreach ((string Text, SurfaceModel Model) starter in starters)
        {
            ShaderCheck check = new ShaderCheck();
            check.Run(starter.Text, "Starter.hlsl", options);
            Assert.True(check.IsOk, Errors(check));
            Assert.Equal(starter.Model, check.Surface);
            Assert.False(check.HasVertex, "the lava's Vertex() is a commented example");
            Assert.Equal(3, check.Programs.Count);
        }
    }

    private static bool HaveCompiler()
    {
        using ShaderCompiler compiler = new ShaderCompiler();
        return compiler.Initialize().IsOk;
    }

    private static string Errors(ShaderCheck check)
    {
        StringBuilder text = new StringBuilder();
        foreach (ShaderDiagnostic error in check.Errors)
        {
            _ = text.Append('\n').Append(error.Format());
        }

        return text.ToString();
    }
}
