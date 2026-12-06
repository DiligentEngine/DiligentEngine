using Diligent.Shell;
using Xunit;

namespace Diligent.Input.Tests;

/// The data errors a map can carry. Every one is something an editor must refuse to save, because
/// the alternative is a binding that reads zero at runtime with nothing to say why.
public class InputMapValidationTests
{
    /// A map with one set holding one action of kind bound to source.
    private static InputMap Build(ActionKind kind, BindingSource source,
        InteractionKind interaction = InteractionKind.None, string setName = "gameplay",
        string actionName = "fire")
    {
        InputMap map = new InputMap();
        ActionSet set = new ActionSet();
        set.Name = setName;
        map.Sets.Add(set);

        InputAction action = new InputAction();
        action.Name = actionName;
        action.Kind = kind;
        action.Interaction = new Interaction { Kind = interaction, Seconds = 0.3f };

        Binding binding = new Binding();
        binding.Source = source;
        binding.Code = (uint)KeyCode.Space;
        action.Bindings.Add(binding);
        set.Actions.Add(action);
        return map;
    }

    [Fact]
    public void AWellFormedMapValidates()
    {
        InputMap map = Build(ActionKind.Button, BindingSource.Key, InteractionKind.Hold);
        Assert.True(InputMapValidation.Validate(map, out string error));
        Assert.True(string.IsNullOrEmpty(error), "a pass leaves the error untouched");
    }

    /// An empty map is coherent. Nothing to check is not the same as something wrong, and a new
    /// project starts here.
    [Fact]
    public void AnEmptyMapValidates() => Assert.True(InputMapValidation.Validate(new InputMap()));

    [Fact]
    public void AnUnnamedSetOrActionIsRefused()
    {
        InputMap unnamedSet = Build(ActionKind.Button, BindingSource.Key, InteractionKind.None,
            string.Empty);
        Assert.False(InputMapValidation.Validate(unnamedSet, out string setError));
        Assert.Equal("action set with an empty name", setError);

        InputMap unnamedAction = Build(ActionKind.Button, BindingSource.Key,
            InteractionKind.None, "gameplay", string.Empty);
        Assert.False(InputMapValidation.Validate(unnamedAction, out string actionError));
        Assert.Equal("action with an empty name", actionError);
    }

    /// An interaction is a press state machine, so on an axis it is a setting that would silently
    /// do nothing.
    [Fact]
    public void AnInteractionOnANonButtonIsRefused()
    {
        InputMap map = Build(ActionKind.Axis1D, BindingSource.GamepadAxis, InteractionKind.Tap);
        Assert.False(InputMapValidation.Validate(map, out string error));
        Assert.Equal("interaction on a non-Button action", error);
    }

    [Fact]
    public void AKindMismatchIsRefusedInBothDirections()
    {
        InputMap analogOnButton = Build(ActionKind.Button, BindingSource.GamepadAxis);
        Assert.False(InputMapValidation.Validate(analogOnButton, out string buttonError));
        Assert.Equal("analog binding on a Button action", buttonError);

        InputMap twoDOnButton = Build(ActionKind.Button, BindingSource.GamepadStick);
        Assert.False(InputMapValidation.Validate(twoDOnButton));

        InputMap twoDOnAxis1D = Build(ActionKind.Axis1D, BindingSource.MouseDelta);
        Assert.False(InputMapValidation.Validate(twoDOnAxis1D, out string axisError));
        Assert.Equal("2D binding on an Axis1D action", axisError);

        InputMap keyOnAxis2D = Build(ActionKind.Axis2D, BindingSource.Key);
        Assert.False(InputMapValidation.Validate(keyOnAxis2D, out string vectorError));
        Assert.Equal("non-2D binding on an Axis2D action", vectorError);
    }

    /// A digital source on an Axis1D is FINE: a key with Scale -1 is how one axis is built out of
    /// two keys, which is the whole point of the scale field.
    [Fact]
    public void ADigitalSourceOnAnAxis1DIsAccepted()
    {
        Assert.True(InputMapValidation.Validate(Build(ActionKind.Axis1D, BindingSource.Key)));
        Assert.True(InputMapValidation.Validate(
            Build(ActionKind.Axis1D, BindingSource.GamepadButton)));
    }

    /// The caller may not want the message, and asking for no message must not change the verdict.
    [Fact]
    public void TheErrorStringIsOptional() =>
        Assert.False(InputMapValidation.Validate(Build(ActionKind.Axis2D, BindingSource.Key)));

    /// The FIRST problem is the one reported: the rest are usually the same mistake again, and a
    /// save dialog has room for one line.
    [Fact]
    public void OnlyTheFirstProblemIsReported()
    {
        InputMap map = new InputMap();
        ActionSet set = new ActionSet();
        set.Name = "gameplay";
        map.Sets.Add(set);

        InputAction first = new InputAction();
        first.Name = "aim";
        first.Kind = ActionKind.Axis2D;
        Binding key = new Binding();
        key.Source = BindingSource.Key;
        first.Bindings.Add(key);
        set.Actions.Add(first);

        InputAction second = new InputAction();
        second.Name = string.Empty;
        second.Kind = ActionKind.Button;
        set.Actions.Add(second);

        Assert.False(InputMapValidation.Validate(map, out string error));
        Assert.Equal("non-2D binding on an Axis2D action", error);
    }
}
