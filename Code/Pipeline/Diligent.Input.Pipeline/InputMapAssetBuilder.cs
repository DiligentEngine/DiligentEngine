using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Input.Resource;
using Diligent.Pipeline.Core;

namespace Diligent.Input.Pipeline;

/// Cooks the authored map into its product, VALIDATING first: the editor's save and this cook go
/// through the same check, so a map that saves is a map that cooks.
public sealed class InputMapAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(InputMapAsset);

    public Type ProductType => typeof(InputMapResource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        InputMapAsset authored = (InputMapAsset)asset;
        if (!InputMapValidation.Validate(authored.Map, out string error))
        {
            GlobalLogger.Log(LogLevel.Error, $"Cook: the input map is invalid, {error}");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // The cooked resource is the same map behind a product type, so the product BORROWS what
        // the asset holds for the length of the write and gets its own back after. Copying the map
        // instead would buy nothing: the write only reads. The Beef put the swap back in a
        // destructor's way; here a finally does it.
        InputMapResource cooked = new InputMapResource();
        InputMap owned = cooked.Map;
        cooked.Map = authored.Map;
        try
        {
            return context.Output.WriteObject(cooked);
        }
        finally
        {
            cooked.Map = owned;
        }
    }
}
