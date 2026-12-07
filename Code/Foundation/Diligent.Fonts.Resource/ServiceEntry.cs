using Diligent.Imaging;

namespace Diligent.Fonts.Resource;

/// One resolvable (family, size) in the service's table.
internal sealed class ServiceEntry
{
    public string Family { get; set; } = string.Empty;

    public float PixelHeight { get; set; }

    /// The wrapper handed to callers. Held here, but see OwnsViews for what inside it is ours.
    public CachedFont? Cached { get; set; }

    /// Product owned, so never disposed here.
    public ImageData? Image { get; set; }

    /// Whether this is a SYNTHESIZED entry, whose font and atlas are view wrappers this entry
    /// created and may dispose. A base entry's font and atlas belong to the product, and
    /// disposing the CachedFont would take the product's tables with it.
    public bool OwnsViews { get; set; }
}
