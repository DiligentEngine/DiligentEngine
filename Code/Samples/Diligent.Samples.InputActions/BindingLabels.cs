using Diligent.Input;

namespace Diligent.Samples.InputActions;

/// Short names for the binding sources, for the panel.
public static class BindingLabels
{
    public static string SourceLabel(BindingSource source) => source switch
    {
        BindingSource.Key => "Key",
        BindingSource.MouseButton => "MouseBtn",
        BindingSource.MouseAxis => "MouseAxis",
        BindingSource.MouseDelta => "MouseDelta",
        BindingSource.GamepadButton => "PadBtn",
        BindingSource.GamepadAxis => "PadAxis",
        BindingSource.GamepadStick => "PadStick",
        BindingSource.Composite2D => "Keys4",
        BindingSource.TouchButton => "TouchBtn",
        BindingSource.TouchStick => "TouchStick",
        BindingSource.TouchDrag => "TouchDrag",
        _ => "?",
    };
}
