using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Textures.Resource;
using Diligent.VFS;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Textures.Pipeline.Tests;

/// A scratch tree, a content database over it, and a build context wired to both.
///
/// The sources mount is the SAME directory as the database, which keeps a case to one scratch tree:
/// what these measure is the cook, not the mount.
internal sealed class TexturePipelineFixture : IDisposable
{
    public const string AssetTypeName = "Diligent.Textures.Pipeline.TextureAsset";
    public const string ProductTypeName = "Diligent.Textures.Resource.TextureResource";

    public TexturePipelineFixture(string name)
    {
        Root = $"scratch_texpipe_{name}";
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);

        Mount = new NativeFileSystem(Root);
        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Factory, "rasset");

        Context.Sources = Mount;
        Context.Database = Database;
        Context.Serializers = Factory;

        TextureResources.RegisterAll();
        TexturePipeline.RegisterAll();
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    public ContentDatabase Database { get; }

    public AssetBuildContext Context { get; } = new AssetBuildContext();

    public string Root { get; }

    /// A deterministic RGBA8 image: ramps across the channels, or grey when a true single channel
    /// mask is what the case needs.
    public static void FillRamp(List<byte> pixels, uint width, uint height, bool alpha, bool gray)
    {
        ArgumentNullException.ThrowIfNull(pixels);

        CollectionsMarshal.SetCount(pixels, (int)width * (int)height * 4);
        Span<byte> span = CollectionsMarshal.AsSpan(pixels);
        for (uint y = 0; y < height; y++)
        {
            for (uint x = 0; x < width; x++)
            {
                int p = (int)(((y * width) + x) * 4);
                span[p + 0] = (byte)((x * 255) / (width - 1));
                span[p + 1] = gray ? span[p + 0] : (byte)((y * 255) / (height - 1));
                span[p + 2] = gray
                    ? span[p + 0]
                    : (byte)(((x + y) * 255) / (width + height - 2));
                span[p + 3] = alpha ? (byte)((x * 255) / (width - 1)) : (byte)255;
            }
        }
    }

    /// A path inside the scratch tree, which is also what the mount resolves against.
    public string PathIn(string fileName) => Path.Join(Root, fileName);

    public Instance CreateSource(string name) =>
        Database.RootGroup.CreateInstance(name, AssetTypeName)!;

    public Instance CreateOutput(string name) =>
        Database.RootGroup.CreateInstance(name, ProductTypeName)!;

    /// Cooks an EMBEDDED texture: the pixels go into the source instance's own stream, which is the
    /// shape a model import produces, and no file is involved.
    public Result CookEmbedded(TextureAsset asset, ReadOnlySpan<byte> pixels,
        Instance outInstance)
    {
        ArgumentNullException.ThrowIfNull(outInstance);

        Instance source = CreateSource($"src_{outInstance.Name}");
        Result written = source.WriteObject(asset);
        if (!written.IsOk)
        {
            return written;
        }

        Result stream = source.WriteData(TextureAssetBuilder.EmbeddedStreamName, pixels);
        if (!stream.IsOk)
        {
            return stream;
        }

        Context.Source = source;
        Context.Output = outInstance;
        return new TextureAssetBuilder().Build(asset, Context);
    }

    /// The cooked record and its pixel payload, read back the way the runtime would.
    public static Result ReadCooked(Instance instance, TextureResource outRecord,
        List<byte> outPixels)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(outRecord);
        ArgumentNullException.ThrowIfNull(outPixels);

        if (instance.ReadObject() is not TextureResource record)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        outRecord.Width = record.Width;
        outRecord.Height = record.Height;
        outRecord.DepthOrArrayLayers = record.DepthOrArrayLayers;
        outRecord.MipLevels = record.MipLevels;
        outRecord.Format = record.Format;
        outRecord.Shape = record.Shape;

        IStream? stream = instance.ReadData(TextureAssetBuilder.PixelStreamName);
        if (stream == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        try
        {
            int size = (int)stream.Size();
            CollectionsMarshal.SetCount(outPixels, size);
            if ((size > 0)
                && (stream.Read(CollectionsMarshal.AsSpan(outPixels)) != size))
            {
                return Result.Fail(ErrorCode.Unknown);
            }

            return Result.Ok;
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    public void Dispose() => _ = RemoveDirectoryRecursive(Root);
}
