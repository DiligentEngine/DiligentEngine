namespace Diligent.Pipeline.Cook.Tests;

using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

/// An asset whose product depends on the export TARGET, so it cooks per target and is salted in the
/// recipe rather than carried forward.
[Serialized]
public partial class VariantAsset : Asset
{
}
