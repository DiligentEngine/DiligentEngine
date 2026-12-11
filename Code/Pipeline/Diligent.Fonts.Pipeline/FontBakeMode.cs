using Diligent.Core;

namespace Diligent.Fonts.Pipeline;

/// How a font asset bakes.
///
/// The Beef also marked it [Scriptable]; the script surface went with the no-scripting decision,
/// and the domain is a plain string here.
[TypeDomain("pipeline")]
public enum FontBakeMode : uint
{
    /// A ramp of coverage rasterisations, one atlas per size.
    RasterRamp,

    /// A single distance field atlas, which samples at any size once the vector path is on.
    DistanceField,
}
