using System;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Pipeline.Core;

namespace Diligent.Render.Pipeline;

/// Cooks an Environment Profile to its record by a copy.
public sealed class EnvironmentProfileAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(EnvironmentProfileAsset);

    public Type ProductType => typeof(EnvironmentProfileSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// The sky texture is a runtime reference: its product must exist, but its edits never re-cook
    /// the profile, whose factory binds it at load.
    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        EnvironmentProfileAsset profile = (EnvironmentProfileAsset)asset;
        if (profile.Values.SkyTexture.Id != Guid.Empty)
        {
            outDeps.References.Add(profile.Values.SkyTexture.Id);
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        EnvironmentProfileSource cooked = new EnvironmentProfileSource();
        ((EnvironmentProfileAsset)asset).Values.CopyTo(cooked.Values);
        return context.Output.WriteObject(cooked);
    }
}

/// Cooks a Post Process Profile to its record by a copy.
public sealed class PostProcessProfileAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(PostProcessProfileAsset);

    public Type ProductType => typeof(PostProcessProfileSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// 2: the record has no antialiasing mode (the quality level's), so one cooked before is cooked
    /// again.
    public int Version => 2;

    /// The grading lookup texture is a runtime reference, as the environment's sky is.
    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        PostProcessProfileAsset profile = (PostProcessProfileAsset)asset;
        if (profile.Values.GradingLut.Id != Guid.Empty)
        {
            outDeps.References.Add(profile.Values.GradingLut.Id);
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        PostProcessProfileSource cooked = new PostProcessProfileSource();
        ((PostProcessProfileAsset)asset).Values.CopyTo(cooked.Values);
        return context.Output.WriteObject(cooked);
    }
}

/// Cooks a Render Quality to its record by a copy; it references nothing.
public sealed class RenderQualityAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(RenderQualityAsset);

    public Type ProductType => typeof(RenderQualitySource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        RenderQualitySource cooked = new RenderQualitySource();
        ((RenderQualityAsset)asset).Values.CopyTo(cooked.Values);
        return context.Output.WriteObject(cooked);
    }
}
