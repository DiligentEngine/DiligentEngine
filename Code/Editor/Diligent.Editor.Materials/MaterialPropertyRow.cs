using Diligent.Materials;

namespace Diligent.Editor.Materials;

/// The row a material property gets on the material page, by its declared type: a colour picker
/// only for a declared colour (which shows the sRGB value as entered), a picker plus an intensity
/// for a colour that may pass white, and plain numbers for any other Float4.
public enum MaterialPropertyRow : byte
{
    /// Not shown (samplers, matrices).
    None,
    Number,
    Numbers2,
    Numbers3,
    Numbers4,
    Integer,
    Color,
    ColorWithIntensity,
    Texture,
}

/// The choice itself, pure, so it is testable without a live page.
public static class MaterialPropertyRows
{
    public static MaterialPropertyRow For(MaterialPropertyType type) => type switch
    {
        MaterialPropertyType.Float => MaterialPropertyRow.Number,
        MaterialPropertyType.Float2 => MaterialPropertyRow.Numbers2,
        MaterialPropertyType.Float3 => MaterialPropertyRow.Numbers3,
        MaterialPropertyType.Float4 => MaterialPropertyRow.Numbers4,
        MaterialPropertyType.Int => MaterialPropertyRow.Integer,
        MaterialPropertyType.Color => MaterialPropertyRow.Color,
        MaterialPropertyType.ColorHdr => MaterialPropertyRow.ColorWithIntensity,
        MaterialPropertyType.Texture2D or MaterialPropertyType.TextureCube =>
            MaterialPropertyRow.Texture,
        _ => MaterialPropertyRow.None,
    };
}
