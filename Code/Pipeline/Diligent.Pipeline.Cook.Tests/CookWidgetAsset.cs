using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Pipeline.Cook.Tests;

/// A stand in asset: a setting, and optionally a source file.
///
/// Deliberately trivial. What the cases measure is the DRIVER, so an asset that cooked anything
/// real would only add ways for a case to fail for the wrong reason.
[Serialized]
public partial class CookWidgetAsset : Asset
{
    public int Quality = 1;
}
