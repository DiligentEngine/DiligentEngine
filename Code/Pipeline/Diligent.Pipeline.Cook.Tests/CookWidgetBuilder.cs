using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Pipeline.Core;

namespace Diligent.Pipeline.Cook.Tests;

/// Cooks the setting plus the size of its source file, so a case can tell which of the two changed
/// from the number alone.
public sealed class CookWidgetBuilder : IAssetBuilder
{
    /// Settable, so a case can bump it and watch every product of this builder re-cook.
    public static int CurrentVersion { get; set; } = 1;

    /// Settable, so a case can change what the builder compiles against.
    public static ulong CurrentEnvironment { get; set; }

    /// Settable, so a case can make the build fail on demand.
    public static bool ShouldFail { get; set; }

    /// Settable, so a case can say what the build needs is not here (a plugin not loaded).
    public static bool Unavailable { get; set; }

    /// Settable, so a case can change the product type (and with it the data version) it says it
    /// writes.
    public static Type CurrentProductType { get; set; } = typeof(CookWidgetProduct);

    public Type AssetType => typeof(CookWidgetAsset);

    public Type ProductType => CurrentProductType;

    public int Version => CurrentVersion;

    public ulong EnvironmentHash => CurrentEnvironment;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (ShouldFail)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        if (Unavailable)
        {
            return Result.Fail(ErrorCode.Unavailable);
        }

        CookWidgetAsset widget = (CookWidgetAsset)asset;
        CookWidgetProduct product = new CookWidgetProduct
        {
            CookedValue = widget.Quality,
        };

        if (widget.FileName.Value.Length != 0)
        {
            List<byte> bytes = [];
            Result read = AssetSource.ReadBytes(context, widget.FileName.Value, bytes);
            if (!read.IsOk)
            {
                return read;
            }

            product.CookedValue += bytes.Count;
        }

        return context.Output!.WriteObject(product);
    }
}
