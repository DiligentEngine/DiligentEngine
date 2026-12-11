namespace Diligent.Engine.GUI;

/// How a canvas maps its document's pixels onto its view's.
public enum GuiScalerMode : byte
{
    /// One GUI pixel is one target pixel.
    ConstantPixel = 0,

    /// Laid out at the reference resolution, scaled uniformly to fit, centred.
    ReferenceResolution,
}
