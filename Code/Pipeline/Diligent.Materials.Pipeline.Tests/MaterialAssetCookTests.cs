using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Materials.Resource;
using Diligent.Pipeline.Core;
using Diligent.Shaders;
using Diligent.Shaders.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.Materials.Pipeline.Tests;

/// The source side material cook: a material authored in code, captured into an asset naming a
/// shader, cooked into a database, and read back. On a built-in shader the authored layout is the
/// product's; on a custom shader the shader's cooked property table lays the product out and the
/// authored material supplies the values.
///
/// No GPU and no shader compiler: what a material cook produces is AUTHORING data, and the declared
/// properties and their packed defaults are the whole of it.
public sealed class MaterialAssetCookTests
{
    private const string Root = "scratch_materials_pipeline";
    private const string ProductType = "Diligent.Materials.Resource.MaterialSource";

    [Fact]
    public void AnAuthoredMaterialCooksIntoItsSource()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            MaterialResources.RegisterAll();
            MaterialsPipeline.RegisterAll();

            // A built-in shader, by name: no shader asset to lay the material out by.
            Guid shaderId = Guid.Empty;
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
                Instance? instance = database.RootGroup.CreateInstance("lit", ProductType);
                Assert.NotNull(instance);
                id = instance.Id;

                Material authored = new MaterialBuilder("litMat")
                    .Shader("lit")
                    .Transparent()
                    .Color("tint", new Float4(0.1f, 0.2f, 0.3f, 1.0f))
                    .Float("metallic", 0.7f)
                    .Texture("albedoMap")
                    .Build();

                MaterialAsset asset = new MaterialAsset();
                MaterialSource.FromMaterial(authored, shaderId, asset.Source);

                MaterialAssetBuilder assetBuilder = new MaterialAssetBuilder();
                Assert.Equal(typeof(MaterialAsset), assetBuilder.AssetType);
                AssetBuildContext context = new AssetBuildContext
                {
                    Output = instance,
                };
                Assert.True(assetBuilder.Build(asset, context).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(mount, serializers, "rasset");
            MaterialSource? cooked = reopened.ReadObject(id) as MaterialSource;
            Assert.NotNull(cooked);

            Assert.Equal("litMat", cooked.Name);
            Assert.Equal(shaderId, cooked.ShaderId);

            // What Transparent asked for.
            Assert.Equal(BlendMode.AlphaBlend, cooked.BlendMode);
            Assert.Equal(DepthMode.ReadOnly, cooked.DepthMode);

            Assert.Equal(3, cooked.PropertyNames.Count);
            Assert.Equal("tint", cooked.PropertyNames[0]);
            Assert.Equal("metallic", cooked.PropertyNames[1]);
            Assert.Equal("albedoMap", cooked.PropertyNames[2]);
            Assert.Equal((byte)MaterialPropertyType.Texture2D, cooked.PropertyTypes[2]);

            // The uniform block is the two numeric defaults, packed and rounded to sixteen bytes,
            // which is what a constant buffer wants: a float4 then a float.
            Assert.Equal(32, cooked.UniformDefaults.Count);
            Assert.True(IsNear(MaterialSourceRead.At<float>(cooked, 16), 0.7f));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// A material on a custom shader takes its layout from the shader's cooked property table: the
    /// shader's order and offsets, each value from the authored material by name where the type
    /// still matches, else the shader's default; a property or texture the shader no longer has is
    /// dropped. The material reads the shader's content, so a shader edit re-cooks it.
    [Fact]
    public void AMaterialOnACustomShaderIsLaidOutByTheShadersTable()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            MaterialResources.RegisterAll();
            MaterialsPipeline.RegisterAll();
            ShaderResources.RegisterAll();

            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");

            // The cooked shader: Bands moved after a new RimColor, Tint retyped to float, Steps
            // retyped to an int of the same size, ShadowColor unchanged, and AlbedoMap still a
            // texture.
            ShaderPropertiesBlock block = new ShaderPropertiesBlock();
            ShaderProperties.Parse(
                "properties {\n  Color ShadowColor = (0, 0, 1, 1);\n  Color RimColor = (1, 1, 0, 1);\n  float Bands = 3;\n  float Tint = 0.25;\n  int Steps = 4;\n  Texture AlbedoMap;\n  Sampler MainSampler;\n}\n",
                block);
            Assert.True(block.IsOk);
            ShaderSource shader = new ShaderSource
            {
                Name = "toon",
            };
            shader.SetProperties(block);
            Instance shaderInstance = database.RootGroup.CreateInstance("toon",
                "Diligent.Shaders.Resource.ShaderSource")!;
            Assert.True(shaderInstance.WriteObject(shader).IsOk);

            // The authored material, from an older version of the shader.
            Material authored = new MaterialBuilder("toonMat")
                .Shader("toon")

                // Now a float.
                .Color("Tint", new Float4(0.5f, 0.5f, 0.5f, 1.0f))
                .Color("ShadowColor", new Float4(0.2f, 0.1f, 0.3f, 1.0f))
                .Float("Bands", 5.0f)

                // No longer declared.
                .Float("Gone", 1.0f)

                // Now an int, the same size.
                .Float("Steps", 2.5f)
                .Texture("AlbedoMap")
                .Texture("Removed")
                .Build();
            MaterialAsset asset = new MaterialAsset();
            MaterialSource.FromMaterial(authored, shaderInstance.Id, asset.Source);
            Guid albedo = new Guid("00000001-0002-0003-0405-060708090a0b");
            Guid removed = new Guid("00000003-0004-0005-0607-08090a0b0c0d");
            asset.Source.TextureSlots.Add("AlbedoMap");
            asset.Source.TextureIds.Add(albedo);
            asset.Source.TextureSlots.Add("Removed");
            asset.Source.TextureIds.Add(removed);

            MaterialAssetBuilder builder = new MaterialAssetBuilder();
            AssetDependencies dependencies = new AssetDependencies();
            builder.ScanDependencies(asset, new AssetBuildContext(), dependencies);
            Assert.Single(dependencies.Reads);
            Assert.Equal(shaderInstance.Id, dependencies.Reads[0]);

            Instance materialInstance = database.RootGroup.CreateInstance("mat", ProductType)!;
            AssetBuildContext context = new AssetBuildContext
            {
                Database = database,
                Output = materialInstance,
            };
            Assert.True(builder.Build(asset, context).IsOk);

            MaterialSource? cooked =
                database.ReadObject(materialInstance.Id) as MaterialSource;
            Assert.NotNull(cooked);
            Assert.Equal(7, cooked.PropertyNames.Count);
            Assert.Equal("ShadowColor", cooked.PropertyNames[0]);
            Assert.Equal("RimColor", cooked.PropertyNames[1]);
            Assert.Equal("Bands", cooked.PropertyNames[2]);
            Assert.Equal("Tint", cooked.PropertyNames[3]);
            Assert.Equal((byte)MaterialPropertyType.Float, cooked.PropertyTypes[3]);
            Assert.Equal(32u, cooked.PropertyOffsets[2]);
            Assert.Equal((int)block.UniformSize, cooked.UniformDefaults.Count);
            Assert.True(IsNear(MaterialSourceRead.At<float>(cooked, 0), 0.2f)
                && IsNear(MaterialSourceRead.At<float>(cooked, 8), 0.3f),
                "ShadowColor: the authored value");
            Assert.True(IsNear(MaterialSourceRead.At<float>(cooked, 16), 1.0f),
                "RimColor: new, the shader's default");
            Assert.True(IsNear(MaterialSourceRead.At<float>(cooked, 32), 5.0f),
                "Bands: the authored value at its new offset");
            Assert.True(IsNear(MaterialSourceRead.At<float>(cooked, 36), 0.25f),
                "Tint: retyped, the shader's default");
            Assert.Equal(4, MaterialSourceRead.At<int>(cooked, 40));
            Assert.Single(cooked.TextureSlots);
            Assert.Equal("AlbedoMap", cooked.TextureSlots[0]);
            Assert.Equal(albedo, cooked.TextureIds[0]);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// A material on a custom shader that has not cooked fails, rather than cooking a layout the
    /// shader does not read.
    [Fact]
    public void AMaterialWhoseShaderHasNotCookedFails()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            MaterialResources.RegisterAll();
            MaterialsPipeline.RegisterAll();

            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
            Material authored = new MaterialBuilder("m").Shader("custom").Float("A", 1.0f).Build();
            MaterialAsset asset = new MaterialAsset();
            MaterialSource.FromMaterial(authored,
                new Guid("00000009-0009-0009-0909-090909090909"), asset.Source);
            AssetBuildContext context = new AssetBuildContext
            {
                Database = database,
                Output = database.RootGroup.CreateInstance("m", ProductType),
            };
            Assert.False(new MaterialAssetBuilder().Build(asset, context).IsOk);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// The layout the cook applies, called directly (the editor previews a shader's material and
    /// re-lays a material out when its shader is switched): with nothing authored, every property
    /// takes the shader's default; the render state comes from the authored material.
    [Fact]
    public void AShadersTableLaysOutAFreshMaterialWithItsDefaults()
    {
        ShaderPropertiesBlock block = new ShaderPropertiesBlock();
        ShaderProperties.Parse(
            "properties {\n  Color BaseColor = (1, 0.5, 0.25, 1);\n  float Roughness = 0.7;\n  int Steps = 4;\n  Texture AlbedoMap;\n  Sampler MainSampler;\n}\n",
            block);
        Assert.True(block.IsOk);
        ShaderSource shader = new ShaderSource
        {
            Name = "lava",
        };
        shader.SetProperties(block);

        MaterialSource authored = new MaterialSource
        {
            Name = "preview",
            BlendMode = BlendMode.AlphaBlend,
        };
        MaterialSource product = new MaterialSource();
        MaterialShaderLayout.LayOut(authored, shader, product);

        Assert.Equal("preview", product.Name);
        Assert.Equal("lava", product.ShaderName);
        Assert.Equal(BlendMode.AlphaBlend, product.BlendMode);
        Assert.Equal(5, product.PropertyNames.Count);
        Assert.Equal("AlbedoMap", product.PropertyNames[3]);
        Assert.Empty(product.TextureSlots);
        Assert.Equal((int)block.UniformSize, product.UniformDefaults.Count);
        Assert.True(IsNear(MaterialSourceRead.At<float>(product, 4), 0.5f));
        Assert.True(IsNear(MaterialSourceRead.At<float>(product, 16), 0.7f));
        Assert.Equal(4, MaterialSourceRead.At<int>(product, 20));
    }

    /// A material moved to another shader keeps what still fits: a PBR material moved to the
    /// built-in Unlit keeps its BaseColor and its albedo texture; what Unlit lacks is dropped.
    [Fact]
    public void ValuesCarryOntoAnotherShadersLayoutByNameTypeAndSize()
    {
        Material pbrMaterial = MaterialPresets.CreatePbr("m");
        Material unlitMaterial = MaterialPresets.CreateUnlit("m");
        MaterialSource pbr = new MaterialSource();
        MaterialSource.FromMaterial(pbrMaterial, Guid.Empty, pbr);
        MaterialSource unlit = new MaterialSource();
        MaterialSource.FromMaterial(unlitMaterial, Guid.Empty, unlit);

        Float4 red = new Float4(1, 0, 0, 1);
        Assert.True(MaterialSourceRead.Write(pbr, "BaseColor", red));
        Guid albedo = new Guid("00000005-0006-0000-0000-000000000000");
        pbr.TextureSlots.Add("AlbedoMap");
        pbr.TextureIds.Add(albedo);

        // Unlit has none.
        pbr.TextureSlots.Add("NormalMap");
        pbr.TextureIds.Add(new Guid("00000007-0008-0000-0000-000000000000"));

        MaterialShaderLayout.CarryValues(pbr, unlit);

        Assert.True(MaterialSourceRead.Find(unlit, "BaseColor") >= 0);
        Float4 carried = MaterialSourceRead.Read<Float4>(unlit, "BaseColor");
        Assert.Equal(1.0f, carried.X);
        Assert.Equal(0.0f, carried.Y);
        Assert.Single(unlit.TextureSlots);
        Assert.Equal("AlbedoMap", unlit.TextureSlots[0]);
        Assert.Equal(albedo, unlit.TextureIds[0]);
    }

    /// Phong takes the names PBR gives the colour, its map, the emission and the normal map, so a
    /// PBR material put on the built-in Phong keeps its look's makings; what Phong lacks (metal,
    /// roughness) is dropped and its own (specular, shininess) start at their defaults.
    [Fact]
    public void APbrMaterialPutOnTheBuiltInPhongKeepsItsColourAndItsMaps()
    {
        Material pbrMaterial = MaterialPresets.CreatePbr("m", new Float4(0.2f, 0.4f, 0.6f, 1.0f));
        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(pbrMaterial, Guid.Empty, source);
        Guid albedo = new Guid("00000005-0006-0000-0000-000000000000");
        Guid normal = new Guid("00000007-0008-0000-0000-000000000000");
        source.TextureSlots.Add("AlbedoMap");
        source.TextureIds.Add(albedo);
        source.TextureSlots.Add("NormalMap");
        source.TextureIds.Add(normal);

        // Phong has none.
        source.TextureSlots.Add("MetallicRoughnessMap");
        source.TextureIds.Add(new Guid("00000009-000a-0000-0000-000000000000"));

        MaterialShaderLayout.SetBuiltInShader(source, BuiltinShading.Phong);
        Assert.Equal("phong", source.ShaderName);
        Assert.True(MaterialSourceRead.Find(source, "BaseColor") >= 0);
        Assert.True(MaterialSourceRead.Find(source, "Metallic") < 0);
        Assert.True(Abs(MaterialSourceRead.Read<Float4>(source, "BaseColor").Y - 0.4f) < 1e-5f);
        Assert.Equal(2, source.TextureSlots.Count);
        Assert.Equal("AlbedoMap", source.TextureSlots[0]);
        Assert.Equal(albedo, source.TextureIds[0]);
        Assert.Equal("NormalMap", source.TextureSlots[1]);
        Assert.Equal(normal, source.TextureIds[1]);
    }

    /// A material switched onto a custom shader and back, as the material page's Shader row does it:
    /// on the shader it is the shader's layout with the shader's name and id, its BaseColor and
    /// render state kept; back on the built-in Unlit it is Unlit's layout, the id nil, the colour and
    /// state still kept.
    [Fact]
    public void AMaterialMovesOntoACustomShaderAndBackKeepingWhatFits()
    {
        ShaderPropertiesBlock block = new ShaderPropertiesBlock();
        ShaderProperties.Parse(
            "properties {\n  float Speed = 3;\n  Color BaseColor = (1, 1, 1, 1);\n}\n", block);
        Assert.True(block.IsOk);
        ShaderSource shader = new ShaderSource
        {
            Name = "lava",
        };
        shader.SetProperties(block);

        Material pbrMaterial = MaterialPresets.CreatePbr("m");
        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(pbrMaterial, Guid.Empty, source);
        source.CullMode = CullModeConfig.None;
        Float4 red = new Float4(1, 0, 0, 1);
        Assert.True(MaterialSourceRead.Write(source, "BaseColor", red));

        Guid lava = new Guid("00000003-0001-0004-0105-090206050305");
        MaterialShaderLayout.SetShader(source, lava, shader);
        Assert.Equal(lava, source.ShaderId);
        Assert.Equal("lava", source.ShaderName);
        Assert.Equal(2, source.PropertyNames.Count);
        Assert.Equal("Speed", source.PropertyNames[0]);
        Assert.Equal(CullModeConfig.None, source.CullMode);
        Assert.Equal(red, MaterialSourceRead.Read<Float4>(source, "BaseColor"));
        Assert.Equal(3.0f, MaterialSourceRead.Read<float>(source, "Speed"));

        MaterialShaderLayout.SetBuiltInShader(source, BuiltinShading.Unlit);
        Assert.Equal(Guid.Empty, source.ShaderId);
        Assert.Equal("unlit", source.ShaderName);
        Assert.True(MaterialSourceRead.Find(source, "Speed") < 0, "Unlit's layout");
        Assert.Equal(CullModeConfig.None, source.CullMode);
        Assert.Equal(red, MaterialSourceRead.Read<Float4>(source, "BaseColor"));
    }

    private static bool IsNear(float a, float b, float tolerance = 0.001f) =>
        Abs(a - b) <= tolerance;
}
