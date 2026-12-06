using Diligent.Core;

namespace Diligent.Fonts;

/// Where to draw a glyph and where to sample it from: screen corners and atlas UVs.
[NoAlloc]
public struct GlyphQuad
{
    public float X0;
    public float Y0;
    public float X1;
    public float Y1;
    public float U0;
    public float V0;
    public float U1;
    public float V1;

    public GlyphQuad(float x0, float y0, float x1, float y1, float u0, float v0, float u1,
        float v1)
    {
        X0 = x0;
        Y0 = y0;
        X1 = x1;
        Y1 = y1;
        U0 = u0;
        V0 = v0;
        U1 = u1;
        V1 = v1;
    }

    public readonly float Width => X1 - X0;

    public readonly float Height => Y1 - Y0;
}
