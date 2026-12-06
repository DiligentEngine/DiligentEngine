using Diligent.Core;

namespace Diligent.VG;

/// One colour everywhere.
public sealed class VGSolidFill : IVGFill
{
    private readonly Color m_color = Color.White;

    public VGSolidFill()
    {
    }

    public VGSolidFill(Color color) => m_color = color;

    public Color BaseColor => m_color;

    /// Nothing varies, so the tessellator writes one colour rather than evaluating per vertex.
    public bool RequiresInterpolation => false;

    public static VGSolidFill White() => new VGSolidFill(Color.White);

    public static VGSolidFill Black() => new VGSolidFill(Color.Black);

    public static VGSolidFill Red() => new VGSolidFill(Color.Red);

    public static VGSolidFill Green() => new VGSolidFill(Color.Green);

    public static VGSolidFill Blue() => new VGSolidFill(Color.Blue);

    public static VGSolidFill Transparent() => new VGSolidFill(Color.Transparent);

    public Color GetColorAt(Float2 position, Rectangle bounds) => m_color;
}
