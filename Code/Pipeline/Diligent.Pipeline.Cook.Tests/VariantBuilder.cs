using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Pipeline.Core;

namespace Diligent.Pipeline.Cook.Tests;

/// Cooks a number that ENCODES the target, so a case can see which profile a product was built
/// under, plus a sidecar so the copy forward path's stream copy is exercised too.
public sealed class VariantBuilder : IAssetBuilder
{
    public Type AssetType => typeof(VariantAsset);

    public Type ProductType => typeof(CookWidgetProduct);

    public BuildVariance Variance => BuildVariance.PlatformVariant;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        CookWidgetProduct product = new CookWidgetProduct
        {
            CookedValue = context.Target.Astc ? 999 : 100,
        };

        Result written = context.Output!.WriteObject(product);
        if (!written.IsOk)
        {
            return written;
        }

        List<byte> payload = [(byte)product.CookedValue];
        return context.Output.WriteData("data",
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(payload));
    }
}
