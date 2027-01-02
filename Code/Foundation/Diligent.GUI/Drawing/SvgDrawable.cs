using System;
using Diligent.Core;
using Diligent.VG.SVG;

namespace Diligent.GUI;

// SvgDrawable: an SVG picture as image content (an Image widget's picture, a menu item's or a
// button's icon), at the size it lands in device pixels, crisp at any size. Its intrinsic size is
// the document's. A tint other than white recolours it whole, as VG's SVG renderer does, so an
// icon takes its colour; white draws it as authored. With a picture baker it is baked once per
// size into the baker's atlas (white, and when tinted one bake for every tint) and drawn as one
// textured quad, so pictures one after another are one draw; as VG paths without one, until the
// bake lands, or when it is larger than an atlas keeps.
//
// THE OWNERSHIP FLAG IS GONE. The Beef took a document either borrowed, from the resource
// provider, or owned, parsed from text, and deleted the owned one with itself; SVGDocument is a
// plain class here with nothing native behind it, so the collector settles both cases and the
// `owns` argument had nothing left to say.

public sealed class SvgDrawable : Drawable
{
    public SvgDrawable(SVGDocument? document) => Document = document;

    public SVGDocument? Document { get; }

    public override Float2? IntrinsicSize =>
        ((Document == null) || (Document.Width <= 0.0f) || (Document.Height <= 0.0f))
            ? null
            : new Float2(Document.Width, Document.Height);

    /// An SVG from its markup; null when it does not parse.
    public static SvgDrawable? FromText(ReadOnlySpan<char> svg)
    {
        Result<SVGDocument> loaded = SVGLoader.Load(svg);
        return loaded.IsOk ? new SvgDrawable(loaded.Value) : null;
    }

    public override void Draw(DrawContext ctx, Rect dest) => DrawTinted(ctx, dest, Color.White);

    public override void DrawTinted(DrawContext ctx, Rect dest, Color tint)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if ((Document == null) || (dest.Width <= 0.0f) || (dest.Height <= 0.0f))
        {
            return;
        }

        bool white = (tint.R >= 1.0f) && (tint.G >= 1.0f) && (tint.B >= 1.0f) && (tint.A >= 1.0f);

        IPictureBaker? baker = ctx.PictureBaker;
        if (baker != null)
        {
            float scale = ctx.DeviceScale;
            float width = Diligent.Core.Math.Round(dest.Width * scale);
            float height = Diligent.Core.Math.Round(dest.Height * scale);
            float largest = PictureRegion.LargestAtlasPicture;
            if ((width >= 1.0f) && (height >= 1.0f) && (width <= largest) && (height <= largest))
            {
                PictureRegion? region = baker.AtlasRegion(Document, (uint)width, (uint)height,
                    !white);
                if (region.HasValue)
                {
                    ctx.VG.DrawImagePremultiplied(region.Value.Page, dest.ToRectangle(),
                        region.Value.Source, white ? Color.White : tint);
                    return;
                }
            }
        }

        Color? recolour = white ? null : tint;
        SVGRenderer.Render(ctx.VG, Document, dest.ToRectangle(), recolour);
    }
}

/// Picking a picture's kind by its source. The Beef's static block at the end of SvgDrawable.bf.
public static class Pictures
{
    /// Whether a source's last name has an ending (".png", ".svg"): a file's, not an id's.
    public static bool HasFileEnding(ReadOnlySpan<char> path)
    {
        for (int i = path.Length - 1; i >= 0; i--)
        {
            if (path[i] == '.')
            {
                return true;
            }

            if ((path[i] == '/') || (path[i] == '\\'))
            {
                return false;
            }
        }

        return false;
    }

    /// A picture by its source, as a resource provider has it: an SvgDrawable for an SVG source (a
    /// .svg path or one written inline), an ImageDrawable otherwise, of the region or sprite frame
    /// a fragment names (ResourceProvider.Raster), or a SpriteClipDrawable for a fragment naming
    /// a sprite atlas's clip, or, for a source with no file ending, which is an id, whichever of
    /// SVG or image the provider has, each borrowing the provider's picture; null when the
    /// provider has none.
    public static Drawable? PictureDrawable(ResourceProvider resources, ReadOnlySpan<char> path)
    {
        ArgumentNullException.ThrowIfNull(resources);

        if (ResourceProvider.IsSvgSource(path))
        {
            SVGDocument? svg = resources.Svg(path);
            return (svg != null) ? new SvgDrawable(svg) : null;
        }

        if (resources.Raster(path, out SpriteImage sprite))
        {
            return new ImageDrawable(sprite);
        }

        ResourceProvider.SplitImageFragment(path, out ReadOnlySpan<char> file,
            out ReadOnlySpan<char> fragment);
        if (fragment.Length != 0)
        {
            return (resources.LoadSpriteClip(file, fragment, out SpriteClipImage? clip)
                && (clip != null) && (clip.Frames.Count != 0))
                ? new SpriteClipDrawable(clip)
                : null;
        }

        // A source with no file ending, a resource id or an engine's brace-wrapped guid, says
        // nothing of its kind: the provider knows, so a vector image named so is asked for as one.
        if (!HasFileEnding(path))
        {
            SVGDocument? document = resources.Svg(path);
            if (document != null)
            {
                return new SvgDrawable(document);
            }
        }

        return null;
    }
}
