using System;
using Diligent.Core;

namespace Diligent.VG;

/// A layer's drop shadow (CSS's `drop-shadow()`): a copy of what the layer drew, blurred by a
/// Gaussian of `Blur` (a sigma, device pixels), every pixel `Color` at the layer's alpha, and
/// drawn `Offset` away (device pixels) under the layer. None when the colour is transparent, as
/// `default` is.
[NoAlloc]
public struct VGDropShadow : IEquatable<VGDropShadow>
{
    public Float2 Offset;

    public float Blur;

    public Color Color;

    public readonly bool IsNone => Color.A <= 0.0f;

    public static bool operator ==(VGDropShadow a, VGDropShadow b) =>
        (a.Offset == b.Offset) && (a.Blur == b.Blur) && (a.Color == b.Color);

    public static bool operator !=(VGDropShadow a, VGDropShadow b) => !(a == b);

    public readonly bool Equals(VGDropShadow other) => this == other;

    public override readonly bool Equals(object? obj) => (obj is VGDropShadow other) && (this == other);

    public override readonly int GetHashCode() => HashCode.Combine(Offset, Blur, Color);
}
