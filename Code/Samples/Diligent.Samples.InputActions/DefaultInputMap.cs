using Diligent.Input;
using Diligent.Shell;

namespace Diligent.Samples.InputActions;

/// The pristine defaults, which stand in for the map asset a real game would ship.
///
/// In code rather than loaded, because what this sample is about is the layer ABOVE the map:
/// the overlay, the capture, and the runtime. Where the defaults come from is beside the point.
public static class DefaultInputMap
{
    /// A fresh map.
    public static InputMap Create()
    {
        InputMap map = new InputMap();

        ActionSet gameplay = new ActionSet
        {
            Name = "Gameplay",
        };
        gameplay.Actions.Add(CreateMove());
        gameplay.Actions.Add(CreateJump());
        map.Sets.Add(gameplay);

        // A HIGHER priority set, so pushing it exclusively suppresses gameplay rather than
        // merely adding to it.
        ActionSet menu = new ActionSet
        {
            Name = "Menu",
            Priority = 10,
        };

        InputAction confirm = new InputAction
        {
            Name = "Confirm",
            Kind = ActionKind.Button,
        };
        confirm.Bindings.Add(new Binding
        {
            Source = BindingSource.Key,
            Code = (uint)KeyCode.Space,
        });
        menu.Actions.Add(confirm);

        map.Sets.Add(menu);
        return map;
    }

    /// Three bindings for ONE action: the keyboard composite, a stick, and a touch region.
    /// Whichever device is present drives it, and none of them knows about the others.
    private static InputAction CreateMove()
    {
        InputAction move = new InputAction
        {
            Name = "Move",
            Kind = ActionKind.Axis2D,
        };

        move.Bindings.Add(new Binding
        {
            Source = BindingSource.Composite2D,
            NegX = (uint)KeyCode.A,
            PosX = (uint)KeyCode.D,
            NegY = (uint)KeyCode.S,
            PosY = (uint)KeyCode.W,
        });

        move.Bindings.Add(new Binding
        {
            Source = BindingSource.GamepadStick,
            Code = (uint)StickCode.Left,

            // Stick plus Y is down; the square's plus Y is up.
            Invert = true,
        });

        move.Bindings.Add(new Binding
        {
            Source = BindingSource.TouchStick,
            RegionX = 0.0f,

            // The left side, below the debug panel.
            RegionY = 0.3f,
            RegionW = 0.45f,
            RegionH = 0.7f,
            StickRadius = 0.12f,
            Invert = true,
        });

        move.Processors.Sensitivity = 6.0f;
        move.Processors.Gravity = 10.0f;
        move.Processors.Snap = true;

        // Slow motion slows the movement.
        move.Processors.TimeScale = true;
        return move;
    }

    private static InputAction CreateJump()
    {
        InputAction jump = new InputAction
        {
            Name = "Jump",
            Kind = ActionKind.Button,
        };

        jump.Bindings.Add(new Binding
        {
            Source = BindingSource.Key,
            Code = (uint)KeyCode.Space,
        });

        jump.Bindings.Add(new Binding
        {
            Source = BindingSource.GamepadButton,
            Code = 0,
        });

        jump.Bindings.Add(new Binding
        {
            Source = BindingSource.TouchButton,
            RegionX = 0.55f,

            // The bottom right quadrant.
            RegionY = 0.55f,
            RegionW = 0.45f,
            RegionH = 0.45f,
        });

        return jump;
    }
}
