namespace Diligent.GUI;

// A game's screens: the screen stack and button prompts, with the core's leaving, back command,
// input kind and data tweens under it.
//
// REGISTERGAMEKITELEMENTS IS GamekitElements.Register, where the Beef had a free function and a
// file-static flag in a `static { }` block, as ElementTypes.RegisterGuiElements does for the GUI's
// own widgets.

/// The gamekit's element types.
public static class GamekitElements
{
    private static bool s_registered;

    /// Registers the gamekit's element types (Screens, Screen, Prompt), once: a host calls it at
    /// start-up beside RegisterGuiElements, so markup and scripts can make them.
    public static void Register()
    {
        if (s_registered)
        {
            return;
        }

        s_registered = true;
        _ = ElementTypes.Register(ScreenStack.StaticGuiType);
        _ = ElementTypes.Register(Screen.StaticGuiType);
        _ = ElementTypes.Register(Prompt.StaticGuiType);
    }
}
