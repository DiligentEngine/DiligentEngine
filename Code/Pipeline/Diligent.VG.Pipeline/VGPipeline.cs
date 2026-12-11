using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VG.Resource;

namespace Diligent.VG.Pipeline;

/// Registration for the vector graphics authoring types, and what another cook reads a vector image
/// through.
[SerializableRegistry]
public static partial class VGPipeline
{
    /// The SVG a vector image asset carries: its cooked product when the cook has made it, else its
    /// linked source file (a headless or source database cook). NotFound when `id` names no vector
    /// image. What a UI theme's `@icon` embeds.
    public static Result<string> ReadVectorImage(AssetBuildContext context, Guid id)
    {
        ArgumentNullException.ThrowIfNull(context);

        IContentDatabase?[] databases = [context.Database, context.SourceDatabase];
        foreach (IContentDatabase? database in databases)
        {
            Instance? instance = database?.GetInstance(id);
            if (instance == null)
            {
                continue;
            }

            ISerializable? read = instance.ReadObject();
            if (read is VectorImageResource cooked)
            {
                return Result<string>.Ok(cooked.Svg);
            }

            if (read is VectorImageAsset asset)
            {
                return AssetSource.ReadText(context, asset.FileName.Value);
            }
        }

        return Result<string>.Fail(ErrorCode.NotFound);
    }
}
