using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Pipeline.Core;
using Diligent.Textures.Pipeline;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using CorePath = Diligent.Core.IO.Path;

namespace Terrain.Tests;

/// Baking the palette array, and the image work under it.
public class TerrainPaletteCookTests
{
    private const string ImageRoot = "scratch_terrain_palette_img";
    private const string SourceRoot = "scratch_terrain_palette_src";
    private const string CookedRoot = "scratch_terrain_palette_out";

    /// The palette cook decodes its albedos through the SOURCE database.
    ///
    /// The production shape has two: the cooked view, whose texture instances hold PRODUCTS,
    /// and the source view, where the authoring envelopes and their files live. Resolving an
    /// albedo against the cooked one casts to the wrong type and silently whites out every
    /// slice, which is what a terrain painted entirely white turned out to be.
    [Fact]
    public void ThePaletteCookDecodesThroughTheSourceDatabase()
    {
        MakeRoots();
        try
        {
            // A solid ORANGE source, because white is what the failure produces.
            Image authored = new Image(8, 8, PixelFormat.RGBA8);
            Span<byte> pixels = authored.PixelData;
            for (int t = 0; t < 64; t++)
            {
                pixels[(t * 4) + 0] = 200;
                pixels[(t * 4) + 1] = 120;
                pixels[(t * 4) + 2] = 30;
                pixels[(t * 4) + 3] = 255;
            }

            Assert.True(ImageIO.SaveImage(authored, CorePath.Join(ImageRoot, "albedo.png"),
                ImageFileFormat.PNG).IsOk);

            NativeFileSystem imageMount = new NativeFileSystem(ImageRoot);
            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers = (stream, mode) =>
                new BinarySerializerContext(stream, mode);

            Guid terrainId;
            {
                ContentDatabase sourceDb = new ContentDatabase(sourceMount, serializers, "xasset");
                Instance? albedoInstance = sourceDb.RootGroup.CreateInstance("albedo",
                    "Diligent.Textures.Pipeline.TextureAsset");
                Assert.NotNull(albedoInstance);

                TextureAsset textureAsset = new TextureAsset();
                textureAsset.FileName.Set("albedo.png");
                Assert.True(albedoInstance.WriteObject(textureAsset).IsOk);

                // The COOKED view carries no authoring envelope for that id, which is the truth
                // in production and the reason the cook has to reach through the source view.
                ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset");
                Instance? product = cookedDb.RootGroup.CreateInstance("terrain",
                    "Terrain.TerrainSource");
                Assert.NotNull(product);
                terrainId = product.Id;

                TerrainAsset asset = new TerrainAsset { PaletteTextureSize = 64 };
                asset.PaletteAlbedoIds.Add(albedoInstance.Id);
                asset.PaletteTileScales.Add(4.0f);

                AssetBuildContext context = new AssetBuildContext
                {
                    Sources = imageMount,
                    Output = product,
                    Database = cookedDb,
                    SourceDatabase = sourceDb,
                };

                Assert.True(new TerrainAssetBuilder().Build(asset, context).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(cookedMount, serializers, "rasset");
            Instance? instance = reopened.GetInstance(terrainId);
            Assert.NotNull(instance);

            IStream? stream = instance.ReadData(TerrainPaletteData.AlbedoStream);
            Assert.NotNull(stream);

            try
            {
                uint[] header = new uint[3];
                const int HeaderBytes = sizeof(uint) * 3;
                Assert.Equal(HeaderBytes, stream.Read(MemoryMarshal.AsBytes<uint>(header)));

                // One slice.
                Assert.Equal(1u, header[2]);

                int bytes = TerrainPaletteData.SliceBytes(header[0], header[1]);
                byte[] texels = new byte[bytes];
                Assert.Equal(bytes, stream.Read(texels));

                // The authored orange, not the white fallback.
                Assert.Equal(200, texels[0]);
                Assert.Equal(120, texels[1]);
                Assert.Equal(30, texels[2]);

                // And the one by one tail mip carries it too, so no level was left unfilled.
                int lastTexel = bytes - 4;
                Assert.Equal(200, texels[lastTexel + 0]);
                Assert.Equal(120, texels[lastTexel + 1]);
            }
            finally
            {
                (stream as IDisposable)?.Dispose();
            }
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// The per slice helpers: a solid colour survives a resize and a halving exactly, and the
    /// byte count covers the whole chain.
    [Fact]
    public void TheSliceHelpersResizeAndMip()
    {
        byte[] red = new byte[8 * 8 * 4];
        for (int i = 0; i < 64; i++)
        {
            red[(i * 4) + 0] = 200;
            red[(i * 4) + 1] = 10;
            red[(i * 4) + 2] = 10;
            red[(i * 4) + 3] = 255;
        }

        byte[] resized = new byte[4 * 4 * 4];
        TerrainImageOps.ResizeRgba8Bilinear(red, 8, 8, resized, 4, 4);
        Assert.Equal(200, resized[0]);
        Assert.Equal(10, resized[1]);
        Assert.Equal(255, resized[63]);

        byte[] mip = new byte[2 * 2 * 4];
        Assert.Equal(2u, TerrainImageOps.BoxHalveRgba8(resized, 4, mip));

        // The box filter of a solid is the solid.
        Assert.Equal(200, mip[0]);
        Assert.Equal(255, mip[3]);

        // Four by four plus two by two plus one by one, at four bytes a texel.
        Assert.Equal((16 + 4 + 1) * 4, TerrainPaletteData.SliceBytes(4, 3));
    }

    /// Albedo mips average in LINEAR space and re-encode.
    ///
    /// Averaging the encoded bytes of a black and white checker gives a mip that is visibly too
    /// dark. The albedo array uploads as sRGB, so its mips have to take the same care the
    /// texture cook does; the plain filter stays correct for the linear data maps beside it.
    [Fact]
    public void TheAlbedoHalveAveragesInLinearSpace()
    {
        byte[] checker = new byte[2 * 2 * 4];
        for (int t = 0; t < 4; t++)
        {
            checker[(t * 4) + 3] = 255;
        }

        // The diagonal is white, the rest black.
        foreach (int t in new[] { 0, 3 })
        {
            checker[(t * 4) + 0] = 255;
            checker[(t * 4) + 1] = 255;
            checker[(t * 4) + 2] = 255;
        }

        byte[] srgbMip = new byte[4];
        Assert.Equal(1u, TerrainImageOps.BoxHalveRgba8SrgbAware(checker, 2, srgbMip));

        // Half the light, encoded, is about 188.
        Assert.True(srgbMip[0] >= 186);
        Assert.True(srgbMip[0] <= 190);

        // Alpha is already linear, so a plain average.
        Assert.Equal(255, srgbMip[3]);

        byte[] plainMip = new byte[4];
        Assert.Equal(1u, TerrainImageOps.BoxHalveRgba8(checker, 2, plainMip));
        Assert.Equal(128, plainMip[0]);
    }

    private static void MakeRoots()
    {
        foreach (string root in new[] { ImageRoot, SourceRoot, CookedRoot })
        {
            _ = RemoveDirectoryRecursive(root);
            _ = CreateDirectory(root);
        }

        TerrainPipeline.RegisterAll();
        TerrainResources.RegisterAll();
        TexturePipeline.RegisterAll();
    }

    private static void RemoveRoots()
    {
        foreach (string root in new[] { ImageRoot, SourceRoot, CookedRoot })
        {
            RemoveDirectoryRecursive(root);
        }
    }
}
