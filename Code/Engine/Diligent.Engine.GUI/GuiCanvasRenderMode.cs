namespace Diligent.Engine.GUI;

/// Where a canvas is drawn.
public enum GuiCanvasRenderMode : byte
{
    /// In its scene's GUI, over the view.
    ScreenOverlay = 0,

    /// Into a texture of its own, which its entity's sprite or decal shows.
    RenderTexture,
}
