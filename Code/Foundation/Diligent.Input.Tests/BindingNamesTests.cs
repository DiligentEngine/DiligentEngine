using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Shell;
using Xunit;

namespace Diligent.Input.Tests;

/// Bindings and the enums around them, rendered as labels.
public class BindingNamesTests
{
    private static string Name(uint code)
    {
        StringBuilder text = new StringBuilder();
        BindingNames.KeyName(code, text);
        return text.ToString();
    }

    private static string Describe(BindingSource source, uint code)
    {
        Binding binding = new Binding();
        binding.Source = source;
        binding.Code = code;
        StringBuilder text = new StringBuilder();
        BindingNames.DescribeBinding(binding, text);
        return text.ToString();
    }

    [Fact]
    public void KeysRenderAsLettersDigitsFunctionKeysAndNames()
    {
        Assert.Equal("A", Name((uint)KeyCode.A));
        Assert.Equal("Z", Name((uint)KeyCode.Z));
        Assert.Equal("0", Name((uint)KeyCode.Num0));
        Assert.Equal("9", Name((uint)KeyCode.Num9));
        Assert.Equal("F1", Name((uint)KeyCode.F1));
        Assert.Equal("F24", Name((uint)KeyCode.F24));
        Assert.Equal("Return", Name((uint)KeyCode.Return));
        Assert.Equal("Space", Name((uint)KeyCode.Space));
        Assert.Equal("LShift", Name((uint)KeyCode.LeftShift));
        Assert.Equal("RAlt", Name((uint)KeyCode.RightAlt));
    }

    /// A key with no name still renders something a person can report, rather than an empty prompt
    /// that looks like a missing binding.
    [Fact]
    public void AnUnnamedKeyFallsBackToItsCode()
    {
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
            $"Key#{(uint)KeyCode.Semicolon}"), Name((uint)KeyCode.Semicolon));
        Assert.Equal("Key#9999", Name(9999));
    }

    [Fact]
    public void PadButtonsRenderByPositionNotByLabel()
    {
        Assert.Equal("Pad South", BindingNames.PadButtonName((uint)GamepadButton.South));
        Assert.Equal("Pad North", BindingNames.PadButtonName((uint)GamepadButton.North));
        Assert.Equal("DPad Up", BindingNames.PadButtonName((uint)GamepadButton.DPadUp));
        Assert.Equal("Pad LB", BindingNames.PadButtonName((uint)GamepadButton.LeftShoulder));
        Assert.Equal("Pad Start", BindingNames.PadButtonName((uint)GamepadButton.Start));

        // Every button names itself now, the touchpad too.
        Assert.Equal("Pad Touchpad", BindingNames.PadButtonName((uint)GamepadButton.Touchpad));
    }

    [Fact]
    public void DescribeBindingDispatchesOnTheSource()
    {
        Assert.Equal("E", Describe(BindingSource.Key, (uint)KeyCode.E));
        Assert.Equal("Pad South",
            Describe(BindingSource.GamepadButton, (uint)GamepadButton.South));
        Assert.Equal("Mouse Left",
            Describe(BindingSource.MouseButton, (uint)MouseButton.Left));
        Assert.Equal("Mouse Right",
            Describe(BindingSource.MouseButton, (uint)MouseButton.Right));
        Assert.Equal("Mouse Middle",
            Describe(BindingSource.MouseButton, (uint)MouseButton.Middle));
        Assert.Equal("Mouse Button",
            Describe(BindingSource.MouseButton, (uint)MouseButton.X1));
        Assert.Equal("Mouse dX",
            Describe(BindingSource.MouseAxis, (uint)MouseAxisCode.DeltaX));
        Assert.Equal("Mouse dY",
            Describe(BindingSource.MouseAxis, (uint)MouseAxisCode.DeltaY));
        Assert.Equal("Mouse Wheel",
            Describe(BindingSource.MouseAxis, (uint)MouseAxisCode.Wheel));
        Assert.Equal("Mouse Delta (2D)", Describe(BindingSource.MouseDelta, 0));
        Assert.Equal("Pad Left X",
            Describe(BindingSource.GamepadAxis, (uint)GamepadAxis.LeftX));
        Assert.Equal("Pad RT",
            Describe(BindingSource.GamepadAxis, (uint)GamepadAxis.RightTrigger));
        Assert.Equal("Left Stick",
            Describe(BindingSource.GamepadStick, (uint)StickCode.Left));
        Assert.Equal("Right Stick",
            Describe(BindingSource.GamepadStick, (uint)StickCode.Right));
        Assert.Equal("Touch Region", Describe(BindingSource.TouchButton, 0));
        Assert.Equal("Touch Stick", Describe(BindingSource.TouchStick, 0));
        Assert.Equal("Touch Drag", Describe(BindingSource.TouchDrag, 0));
    }

    /// Every button its own name (a prompt's sheet draws a glyph per name): the stick presses read
    /// "Pad Button" once, so Sprint on the left stick could not be told from any other.
    [Fact]
    public void EveryPadButtonHasANameOfItsOwn()
    {
        Assert.Equal("Pad LS", BindingNames.PadButtonName((uint)GamepadButton.LeftStick));
        for (uint a = 0; a < (uint)GamepadButton.Count; a++)
        {
            Assert.NotEqual("Pad Button", BindingNames.PadButtonName(a));
            for (uint b = a + 1; b < (uint)GamepadButton.Count; b++)
            {
                Assert.NotEqual(BindingNames.PadButtonName(a), BindingNames.PadButtonName(b));
            }
        }
    }

    /// A composite names all four keys, in the order the fields are declared, so a prompt reads as
    /// the shape the player's hand makes.
    [Fact]
    public void ACompositeNamesItsFourKeys()
    {
        Binding wasd = new Binding();
        wasd.Source = BindingSource.Composite2D;
        wasd.NegX = (uint)KeyCode.A;
        wasd.PosX = (uint)KeyCode.D;
        wasd.NegY = (uint)KeyCode.S;
        wasd.PosY = (uint)KeyCode.W;

        StringBuilder label = new StringBuilder();
        BindingNames.DescribeBinding(wasd, label);

        // Up, left, down, right, as a player reads them.
        Assert.Equal("W A S D", label.ToString());
    }

    [Fact]
    public void TheEnumsNameThemselves()
    {
        Assert.Equal("Key", BindingNames.SourceName(BindingSource.Key));
        Assert.Equal("PadBtn", BindingNames.SourceName(BindingSource.GamepadButton));
        Assert.Equal("Keys4", BindingNames.SourceName(BindingSource.Composite2D));
        Assert.Equal("TouchStick", BindingNames.SourceName(BindingSource.TouchStick));
        Assert.Equal("TouchDrag", BindingNames.SourceName(BindingSource.TouchDrag));

        Assert.Equal("Button", BindingNames.KindName(ActionKind.Button));
        Assert.Equal("Axis1D", BindingNames.KindName(ActionKind.Axis1D));
        Assert.Equal("Axis2D", BindingNames.KindName(ActionKind.Axis2D));

        Assert.Equal("On Press", BindingNames.InteractionName(InteractionKind.None));
        Assert.Equal("Hold", BindingNames.InteractionName(InteractionKind.Hold));
        Assert.Equal("Tap", BindingNames.InteractionName(InteractionKind.Tap));
        Assert.Equal("Double Tap", BindingNames.InteractionName(InteractionKind.DoubleTap));
    }

    [Fact]
    public void ValidSourcesListsWhatEachKindAccepts()
    {
        List<BindingSource> buttons = [];
        BindingNames.ValidSources(ActionKind.Button, buttons);
        Assert.Equal(4, buttons.Count);
        Assert.Equal(BindingSource.Key, buttons[0]);
        Assert.Equal(BindingSource.GamepadButton, buttons[2]);

        List<BindingSource> axis1D = [];
        BindingNames.ValidSources(ActionKind.Axis1D, axis1D);
        Assert.Equal(5, axis1D.Count);
        Assert.Equal(BindingSource.GamepadAxis, axis1D[4]);

        List<BindingSource> axis2D = [];
        BindingNames.ValidSources(ActionKind.Axis2D, axis2D);
        Assert.Equal(5, axis2D.Count);
        Assert.Equal(BindingSource.GamepadStick, axis2D[0]);
        Assert.Equal(BindingSource.Composite2D, axis2D[1]);
        Assert.Equal(BindingSource.TouchDrag, axis2D[4]);
    }

    /// The list an editor cycles through and the rule a save enforces are the SAME rule. If they
    /// drift, the editor offers a source that then refuses to save, which reads to the user as the
    /// editor being broken.
    [Fact]
    public void EveryOfferedSourceActuallyValidates()
    {
        foreach (ActionKind kind in new[] { ActionKind.Button, ActionKind.Axis1D,
            ActionKind.Axis2D })
        {
            List<BindingSource> sources = [];
            BindingNames.ValidSources(kind, sources);

            foreach (BindingSource source in sources)
            {
                InputMap map = new InputMap();
                ActionSet set = new ActionSet();
                set.Name = "gameplay";
                map.Sets.Add(set);

                InputAction action = new InputAction();
                action.Name = "act";
                action.Kind = kind;
                Binding binding = new Binding();
                binding.Source = source;
                action.Bindings.Add(binding);
                set.Actions.Add(action);

                Assert.True(InputMapValidation.Validate(map, out string error),
                    $"{BindingNames.KindName(kind)} offers {BindingNames.SourceName(source)}: {error}");
            }
        }
    }
}
