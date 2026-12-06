using System;

namespace Diligent.Input;

/// The data errors a map can carry, checked once and shared by every gate.
///
/// A kind mismatch is a DATA error, so it is surfaced here rather than zeroed at runtime: an
/// action declared Axis2D and bound to a key would otherwise read a silent (0, 0) forever, and
/// nothing on the way in would have said why. The asset save and the cook run the same function,
/// so a map that saves is a map that cooks.
public static class InputMapValidation
{
    /// True when the map is coherent. outError takes the FIRST problem found, which is the one
    /// worth showing: the rest are usually the same mistake repeated.
    public static bool Validate(InputMap map, out string error)
    {
        ArgumentNullException.ThrowIfNull(map);

        error = string.Empty;
        foreach (ActionSet set in map.Sets)
        {
            if (string.IsNullOrEmpty(set.Name))
            {
                error = "action set with an empty name";
                return false;
            }

            foreach (InputAction action in set.Actions)
            {
                if (string.IsNullOrEmpty(action.Name))
                {
                    error = "action with an empty name";
                    return false;
                }

                // An interaction is a press state machine, so it has nothing to say about an axis:
                // allowing it would be a setting that silently does nothing.
                if ((action.Interaction.Kind != InteractionKind.None)
                    && (action.Kind != ActionKind.Button))
                {
                    error = "interaction on a non-Button action";
                    return false;
                }

                foreach (Binding binding in action.Bindings)
                {
                    bool is2D = (binding.Source == BindingSource.GamepadStick)
                        || (binding.Source == BindingSource.Composite2D)
                        || (binding.Source == BindingSource.MouseDelta)
                        || (binding.Source == BindingSource.TouchStick)
                        || (binding.Source == BindingSource.TouchDrag);
                    bool isAxis = (binding.Source == BindingSource.MouseAxis)
                        || (binding.Source == BindingSource.GamepadAxis);

                    switch (action.Kind)
                    {
                        case ActionKind.Button:
                            if (is2D || isAxis)
                            {
                                error = "analog binding on a Button action";
                                return false;
                            }

                            break;

                        case ActionKind.Axis1D:
                            if (is2D)
                            {
                                error = "2D binding on an Axis1D action";
                                return false;
                            }

                            break;

                        case ActionKind.Axis2D:
                            if (!is2D)
                            {
                                error = "non-2D binding on an Axis2D action";
                                return false;
                            }

                            break;

                        default:
                            break;
                    }
                }
            }
        }

        return true;
    }

    /// For the callers that only want the verdict. The Beef's outError was a nullable String; a C#
    /// `out` cannot be omitted, so the overload is what makes the error optional.
    public static bool Validate(InputMap map) => Validate(map, out _);
}
