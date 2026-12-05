namespace Diligent.Core;

/// How the segment LEAVING a key is interpolated toward the next key.
public enum CurveKeyInterpolation : byte
{
    /// Hold this key's value until the next key.
    Constant,

    /// Straight lerp to the next key.
    Linear,

    /// Cubic Hermite using this key's tangentOut and the next key's tangentIn.
    Cubic,
}
