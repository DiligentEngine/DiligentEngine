using System;
using Diligent.Core;
using Diligent.Pipeline.Core;

namespace Diligent.Editor.Tests;

/// A builder that declares one extra source file and builds nothing.
public sealed class WidgetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(WidgetAsset);

    public Type ProductType => typeof(WidgetAsset);

    public int Version => 3;

    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);
        outDeps.AddFile("extra.bin");
    }

    public Result Build(Asset asset, AssetBuildContext context) => Result.Ok;
}
