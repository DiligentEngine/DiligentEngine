using System;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG.SVG;

namespace Diligent.GUI;

// IPictureBaker: the seam the GUI asks for a vector picture through, drawn once at the size it
// shows in device pixels and kept as a texture, so that what would tessellate its paths every
// frame (an SVG skin's nine pieces, each the whole document clipped to its place) draws textured
// quads instead. The host's renderer bakes, to a GPU texture never read back; the GUI only asks.
// A picture asked for and not yet baked comes back null and is queued: the GUI draws it as paths
// meanwhile, and redraws when the baker's generation moves, which is a bake landing.

/// Where an atlas keeps a picture: the page the renderer samples (premultiplied colour, as a
/// bake's texture) and the picture's rectangle on it, in the page's pixels.
public partial struct PictureRegion
{
    /// The largest side a picture keeps in an atlas: larger ones are baked alone, through Baked.
    public const uint LargestAtlasPicture = 128;

    /// Borrowed: the baker keeps it.
    public ImageData? Page;

    public Rectangle Source;

    /// The Beef wrote `Page = null` and `Source = .()` as field initializers, with a constructor
    /// taking nothing to run them. Both of those are the zero here, so a default PictureRegion is
    /// already what that constructor made and it would say nothing.
    public PictureRegion(ImageData page, Rectangle source)
    {
        ArgumentNullException.ThrowIfNull(page);

        Page = page;
        Source = source;
    }
}

public interface IPictureBaker
{
    /// `document` at `width` by `height` device pixels in an atlas shared by many pictures, as an
    /// icon is, so that pictures drawn one after another are one draw: its page and rectangle, or
    /// null while it is not baked yet, which asking queues, or when it is larger than an atlas
    /// keeps (PictureRegion.LargestAtlasPicture). A `mask` picture is baked white where it
    /// covers, to take a tint when it is drawn; otherwise it is baked as authored. The document
    /// must outlive the bake, as it must for Baked.
    PictureRegion? AtlasRegion(SVGDocument document, uint width, uint height, bool mask);

    /// `document` drawn at `width` by `height` device pixels: the image the renderer samples its
    /// texture by, in premultiplied colour, or null while it is not baked yet, which asking
    /// queues. The document must outlive the bake, as a resource provider's does. Borrowed: the
    /// baker keeps it.
    ImageData? Baked(SVGDocument document, uint width, uint height);

    /// Counts the bakes that have landed: a GUI that drew a picture as paths while it waited
    /// redraws when this moves.
    ulong Generation { get; }
}
