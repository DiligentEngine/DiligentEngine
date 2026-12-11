using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.RHI;
using Diligent.Textures.Resource;

namespace Diligent.Textures.Pipeline;

/// What a render texture holds: Ldr is what a tonemapped view writes and what UI shows; Hdr keeps
/// the linear values, for a material that wants them.
///
/// The Beef also marked it [Scriptable]; the script surface went with the no-scripting decision, and
/// the domain is a plain string here.
[TypeDomain("pipeline")]
public enum RenderTextureFormat : uint
{
    Ldr = 0,
    Hdr = 1,
}

/// An authored render texture: a size and a format, and no source file. A camera's target draws into
/// it; a sprite, a material or a UI image shows it.
[Category("Textures")]
[DisplayName("Render Texture")]
[Serialized]
public sealed partial class RenderTextureAsset : Asset
{
    [Range(1.0f, 4096.0f, 1.0f)]
    public uint Width = 256;

    [Range(1.0f, 4096.0f, 1.0f)]
    public uint Height = 256;

    [Description("Ldr for what a camera shows on screen or in UI; Hdr keeps linear values for a material")]
    public RenderTextureFormat Format = RenderTextureFormat.Ldr;

    /// Fills the cooked record this asset makes.
    public void Cook(RenderTextureResource cooked)
    {
        ArgumentNullException.ThrowIfNull(cooked);

        cooked.Width = Width;
        cooked.Height = Height;
        cooked.Format = (Format == RenderTextureFormat.Hdr)
            ? TextureFormat.RGBA16Float
            : TextureFormat.RGBA8UnormSrgb;
    }
}

/// Cooks a render texture's record, refusing a size past the limit at the cook rather than at the
/// first frame.
public sealed class RenderTextureAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(RenderTextureAsset);

    public Type ProductType => typeof(RenderTextureResource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        RenderTextureResource cooked = new RenderTextureResource();
        ((RenderTextureAsset)asset).Cook(cooked);
        if (!cooked.IsValid)
        {
            uint width = cooked.Width;
            uint height = cooked.Height;
            uint max = RenderTextureResource.MaxSize;
            GlobalLogger.Log(LogLevel.Error,
                $"Cook: render texture {width}x{height}: each side must be 1 to {max}");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        return context.Output.WriteObject(cooked);
    }
}

/// The texture domain's New Asset creators: a texture from a file is an import, but a render texture
/// has no file, so it is made here.
public static class TextureCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        // A 256 x 256 LDR render texture: a minimap's or a monitor's size.
        _ = registry.Register(new AssetCreator("Render Texture", "Textures",
            typeof(RenderTextureAsset),
            context => AssetCreator.CreateWritten(context.Target, context.NameOr("RenderTexture"),
                typeof(RenderTextureAsset), new RenderTextureAsset())));
    }
}
