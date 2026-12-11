using Diligent.Core.Serialization;

namespace Diligent.Pipeline.Cook.Tests;

/// What every stand in builder here cooks to, so a case can read one number back and know which
/// inputs reached the build.
[Serialized]
public partial class CookWidgetProduct
{
    public int CookedValue;
}

/// The widget's product at another data version: a format change no builder number mirrors.
[Serialized(2)]
public partial class CookWidgetProductV2
{
    public int CookedValue;
}
