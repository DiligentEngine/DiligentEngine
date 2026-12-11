using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Pipeline.Core;
using Diligent.VG.Resource;
using Diligent.VG.SVG;

namespace Diligent.VG.Pipeline;

/// Cooks a vector image, loading it on the way through: the document must read as the renderer reads
/// it, or the cook fails.
public sealed class VectorImageAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(VectorImageAsset);

    public Type ProductType => typeof(VectorImageResource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        VectorImageAsset image = (VectorImageAsset)asset;
        if (image.FileName.Value.Length == 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"VG: the vector image has no linked source file, so there is nothing to cook");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        Result<string> svg = AssetSource.ReadText(context, image.FileName.Value);
        if (!svg.IsOk)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"VG: the vector image's source file '{image.FileName.Value}' is missing");
            return Result.Fail(svg.Error);
        }

        if (!SVGLoader.Load(svg.Value).IsOk)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"VG: the vector image '{image.FileName.Value}' is not an SVG this engine reads");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        VectorImageResource cooked = new VectorImageResource
        {
            Svg = svg.Value,
        };
        return context.Output.WriteObject(cooked);
    }
}
