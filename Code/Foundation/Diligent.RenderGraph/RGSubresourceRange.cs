using System;

namespace Diligent.RenderGraph;

/// The slice of a texture an access covers, which is what lets two passes write different shadow
/// cascades of one array without the solver calling it a hazard.
///
/// A COUNT OF ZERO means everything remaining from the base, so a default range is the whole
/// resource and a caller that does not care about subresources never has to say so.
public struct RGSubresourceRange : IEquatable<RGSubresourceRange>
{
    public uint BaseMipLevel = 0;
    public uint MipLevelCount = 0;
    public uint BaseArrayLayer = 0;
    public uint ArrayLayerCount = 0;

    public RGSubresourceRange()
    {
    }

    public RGSubresourceRange(uint baseMipLevel, uint mipLevelCount, uint baseArrayLayer,
        uint arrayLayerCount)
    {
        BaseMipLevel = baseMipLevel;
        MipLevelCount = mipLevelCount;
        BaseArrayLayer = baseArrayLayer;
        ArrayLayerCount = arrayLayerCount;
    }

    /// Every count zero, which is the whole resource. NEW rather than `default`: the fields carry
    /// initialisers, and C# runs those only for `new`.
    public static RGSubresourceRange All => new RGSubresourceRange();

    public bool IsAll =>
        (BaseMipLevel == 0) && (MipLevelCount == 0) && (BaseArrayLayer == 0)
        && (ArrayLayerCount == 0);

    /// Whether two ranges share any subresource, which is the question a hazard turns on.
    ///
    /// The totals resolve the open ended counts, so a range that says everything and one that
    /// names a single mip still compare honestly.
    public bool Overlaps(RGSubresourceRange other, uint totalMips = 1, uint totalLayers = 1)
    {
        uint myMipEnd = (MipLevelCount == 0) ? totalMips : (BaseMipLevel + MipLevelCount);
        uint otherMipEnd = (other.MipLevelCount == 0)
            ? totalMips : (other.BaseMipLevel + other.MipLevelCount);
        uint myLayerEnd = (ArrayLayerCount == 0) ? totalLayers : (BaseArrayLayer + ArrayLayerCount);
        uint otherLayerEnd = (other.ArrayLayerCount == 0)
            ? totalLayers : (other.BaseArrayLayer + other.ArrayLayerCount);

        bool mipsOverlap = (BaseMipLevel < otherMipEnd) && (other.BaseMipLevel < myMipEnd);
        bool layersOverlap = (BaseArrayLayer < otherLayerEnd) && (other.BaseArrayLayer < myLayerEnd);
        return mipsOverlap && layersOverlap;
    }

    public bool Equals(RGSubresourceRange other) =>
        (BaseMipLevel == other.BaseMipLevel) && (MipLevelCount == other.MipLevelCount)
        && (BaseArrayLayer == other.BaseArrayLayer) && (ArrayLayerCount == other.ArrayLayerCount);

    public override bool Equals(object? obj) => obj is RGSubresourceRange other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(BaseMipLevel, MipLevelCount, BaseArrayLayer, ArrayLayerCount);

    public static bool operator ==(RGSubresourceRange a, RGSubresourceRange b) => a.Equals(b);

    public static bool operator !=(RGSubresourceRange a, RGSubresourceRange b) => !a.Equals(b);
}
