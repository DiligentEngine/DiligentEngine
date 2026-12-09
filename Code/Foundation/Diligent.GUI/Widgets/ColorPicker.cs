namespace Diligent.GUI;

/// A colour as hue (0-360), saturation, value and alpha, each of 0-1 but the hue.
public partial struct ColorHsv
{
}

/// What ColorPicker.bf keeps out of the public surface.
internal static partial class ColorPickerDetail
{
}

public partial class ColorSwatch
{
}

/// A picker's draggable area: the saturation and value plane, or a hue or alpha strip.
public partial class ColorPickerArea
{
    public enum Kind : byte
    {
        Plane,
        Hue,
        Alpha,
    }
}

public partial class ColorPicker
{
}
