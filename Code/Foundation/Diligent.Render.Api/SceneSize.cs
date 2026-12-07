using Diligent.Core;

namespace Diligent.Render;

/// The size a view's scene draws at when it is not the viewport's own, and which part of that
/// image the viewport shows: all of it, or for a Crop fit the slice that fills the viewport.
/// Unset (nought) draws at the viewport's size.
///
/// CONSTRUCT IT WITH `new`: the source rectangle defaults to the whole image, and a defaulted
/// one would show a slice of no width at all.
public struct SceneSize
{
    public uint Width;
    public uint Height;

    /// The shown part of the scene image, as fractions of it.
    public float SourceX = 0.0f;
    public float SourceY = 0.0f;
    public float SourceWidth = 1.0f;
    public float SourceHeight = 1.0f;

    /// How the finished image is turned as it is presented (a landscape game on a portrait
    /// screen).
    public ContentRotation Rotation = ContentRotation.None;

    public SceneSize()
    {
    }

    public SceneSize(uint width, uint height)
    {
        Width = width;
        Height = height;
    }

    public readonly bool IsSet => (Width > 0) && (Height > 0);

    /// The image is presented turned.
    public readonly bool IsTurned => Rotation != ContentRotation.None;

    /// A fit of a width by height scene into a region: the scene size, and the slice of it
    /// the fit shows (the whole image, but for Crop).
    public static SceneSize FromFit(ContentFit fit)
    {
        SceneSize size = new SceneSize((uint)fit.ContentSize.X, (uint)fit.ContentSize.Y)
        {
            Rotation = fit.Rotation,
        };

        if ((fit.ContentSize.X > 0.0f) && (fit.ContentSize.Y > 0.0f))
        {
            Rectangle source = fit.SrcRect();
            size.SourceX = source.X / fit.ContentSize.X;
            size.SourceY = source.Y / fit.ContentSize.Y;
            size.SourceWidth = source.Width / fit.ContentSize.X;
            size.SourceHeight = source.Height / fit.ContentSize.Y;
        }

        return size;
    }
}
