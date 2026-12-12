using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.GUI;
using Diligent.Input;

namespace Diligent.Editor.Input;

// What the input map page's grid says of a set's rows beyond what its fields say: an action by its
// name and, closed, its kind and its bindings in a line; a binding by its source and, closed, its
// input; a binding's settings shown only for the sources that have them (a dead zone for what is
// analog, the screen area for touch, the four keys for a four-key binding); the kinds and the
// sources by the page's own words; an input's row the capture's. The page's describe hook, a pure
// function of the set so its tests need no page. Paths are the fields' own names
// ("Actions.0.Bindings.1.NegX").

public static class InputMapRows
{
    /// The hint of a row whose value is an input a binding listens for (a key, a button, a stick):
    /// the page's capture editor takes it.
    public const string InputCodeHint = "inputCode";

    /// What the page's grid says of `set`'s row `path` (the field source over the set), in `info`.
    public static void Describe(ActionSet set, string path, PropertyInfo info)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(info);

        if (path == "Priority")
        {
            info.Description =
                "When two active sets bind the same input, the higher priority takes it";
            return;
        }

        if (path == "Actions")
        {
            info.DisplayName = "Actions";
            info.Description = "What the game reads while this set is on; Add adds one to this set";
            return;
        }

        int a = IndexAfter(path, "Actions.", out string rest);
        if ((a < 0) || (a >= set.Actions.Count))
        {
            return;
        }

        InputAction action = set.Actions[a];
        if (rest.Length == 0)
        {
            // An action: by its name; closed, its kind and its bindings in a line.
            info.DisplayName = (action.Name.Length == 0) ? "(unnamed)" : action.Name;

            StringBuilder summary = new StringBuilder();
            _ = summary.Append(CultureInfo.InvariantCulture,
                $"{InputMapEdit.KindTitle(action.Kind)}: ");
            BindingsLine(action, summary);
            info.Summary = summary.ToString();
            return;
        }

        if (rest == "Kind")
        {
            info.Description = "What the action reports: pressed or not, one axis, or two";
            foreach (PropertyChoice choice in info.Choices)
            {
                choice.Name = InputMapEdit.KindTitle((ActionKind)choice.Value);
            }

            return;
        }

        if (rest == "Processors")
        {
            info.DisplayName = "Processing";
            info.Summary = string.Create(CultureInfo.InvariantCulture,
                $"Sensitivity {action.Processors.Sensitivity:F2}{(action.Processors.Snap ? ", snaps on reverse" : string.Empty)}");
            return;
        }

        // When it fires: as soon as pressed, after a hold, on a quick tap or on two; closed, the
        // choice and its time in a line.
        if (rest == "Interaction")
        {
            InteractionKind kind = action.Interaction.Kind;
            info.DisplayName = "Interaction";
            info.Description =
                "When it fires: as soon as pressed, after a hold, on a quick tap, or on two";
            info.Summary = InputMapEdit.InteractionTitle(kind);
            if (kind != InteractionKind.None)
            {
                info.Summary += string.Create(CultureInfo.InvariantCulture,
                    $" {((kind == InteractionKind.Hold) ? "for" : "within")} {action.Interaction.Seconds:F2}s");
            }

            return;
        }

        if (rest == "Interaction.Kind")
        {
            info.DisplayName = "Kind";
            foreach (PropertyChoice choice in info.Choices)
            {
                choice.Name = InputMapEdit.InteractionTitle((InteractionKind)choice.Value);
            }

            return;
        }

        if (rest == "Interaction.Seconds")
        {
            // Hold: held for this long; a tap: released, or pressed again, within it.
            info.DisplayName = (action.Interaction.Kind == InteractionKind.Hold)
                ? "Hold For"
                : "Within";
            info.Description = "Seconds";
            Range(info, 0.0, 10.0, 0.05);
            info.Visible = action.Interaction.Kind != InteractionKind.None;
            return;
        }

        if (rest == "Bindings")
        {
            info.DisplayName = "Bindings";
            info.Description = "The inputs that drive it; Add binds another";
            return;
        }

        if (rest.StartsWith("Processors.", StringComparison.Ordinal))
        {
            DescribeProcessorField(rest["Processors.".Length..], info);
            return;
        }

        int b = IndexAfter(rest, "Bindings.", out string field);
        if ((b < 0) || (b >= action.Bindings.Count))
        {
            return;
        }

        Binding binding = action.Bindings[b];
        if (field.Length == 0)
        {
            // A binding: by its source; closed, its input, and when the action's kind does not take
            // its source (a map the game cannot read), that said on its own row.
            info.DisplayName = InputMapEdit.SourceTitle(binding.Source);

            StringBuilder summary = new StringBuilder();
            BindingNames.DescribeBinding(binding, summary);
            if (!InputMapEdit.SourceFitsKind(action.Kind, binding.Source))
            {
                _ = summary.Append(CultureInfo.InvariantCulture,
                    $"  (not taken by a {InputMapEdit.KindTitle(action.Kind)} action)");
            }

            info.Summary = summary.ToString();
            return;
        }

        DescribeBindingField(binding, field, info);
        if (field == "Source")
        {
            // Only the sources this action's kind takes (and the one it has).
            List<BindingSource> valid = [];
            BindingNames.ValidSources(action.Kind, valid);
            for (int i = info.Choices.Count - 1; i >= 0; i--)
            {
                BindingSource value = (BindingSource)info.Choices[i].Value;
                if (!valid.Contains(value) && (value != binding.Source))
                {
                    info.Choices.RemoveAt(i);
                }
            }
        }
    }

    /// The leading index of `path` after `prefix` ("Actions.2.Bindings" after "Actions.": 2), and
    /// what follows it in `rest` ("Bindings"); -1 when it does not begin so.
    public static int IndexAfter(string path, string prefix, out string rest)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(prefix);

        rest = string.Empty;
        if (!path.StartsWith(prefix, StringComparison.Ordinal))
        {
            return -1;
        }

        string tail = path[prefix.Length..];
        int digits = 0;
        while ((digits < tail.Length) && char.IsDigit(tail[digits]))
        {
            digits++;
        }

        if (digits == 0)
        {
            return -1;
        }

        rest = ((digits < tail.Length) && (tail[digits] == '.'))
            ? tail[(digits + 1)..]
            : string.Empty;

        return int.TryParse(tail[..digits], CultureInfo.InvariantCulture, out int index)
            ? index
            : -1;
    }

    /// An action's bindings in a line ("W, Space"), appended.
    public static void BindingsLine(InputAction action, StringBuilder outLine)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(outLine);

        if (action.Bindings.Count == 0)
        {
            _ = outLine.Append("no binding yet");
            return;
        }

        for (int i = 0; i < action.Bindings.Count; i++)
        {
            if (i > 0)
            {
                _ = outLine.Append(", ");
            }

            BindingNames.DescribeBinding(action.Bindings[i], outLine);
        }
    }

    // A binding's setting: whether its source has it, and how it is named and bounded.
    private static void DescribeBindingField(Binding binding, string field, PropertyInfo info)
    {
        BindingSource source = binding.Source;
        bool composite = source == BindingSource.Composite2D;
        bool deadZone = (source == BindingSource.MouseAxis)
            || (source == BindingSource.GamepadAxis) || (source == BindingSource.GamepadStick)
            || (source == BindingSource.TouchStick);
        bool invert = (source == BindingSource.MouseAxis) || (source == BindingSource.MouseDelta)
            || (source == BindingSource.GamepadAxis) || (source == BindingSource.GamepadStick)
            || (source == BindingSource.TouchStick) || (source == BindingSource.TouchDrag)
            || composite;
        bool gamepad = (source == BindingSource.GamepadButton)
            || (source == BindingSource.GamepadAxis) || (source == BindingSource.GamepadStick);
        bool touch = (source == BindingSource.TouchButton)
            || (source == BindingSource.TouchStick) || (source == BindingSource.TouchDrag);

        if (field == "Source")
        {
            info.DisplayName = "Source";
            foreach (PropertyChoice choice in info.Choices)
            {
                choice.Name = InputMapEdit.SourceTitle((BindingSource)choice.Value);
            }
        }
        else if (field == "Code")
        {
            info.DisplayName = "Input";
            info.Hint = InputCodeHint;
            info.Visible = !composite;
        }
        else if ((field == "NegX") || (field == "PosX") || (field == "NegY") || (field == "PosY"))
        {
            info.DisplayName = field switch
            {
                "NegX" => "Left",
                "PosX" => "Right",
                "NegY" => "Down",
                _ => "Up",
            };

            info.Hint = InputCodeHint;
            info.Visible = composite;
        }
        else if (field == "Modifiers")
        {
            // A chord's modifiers: not authored on this page.
            info.Visible = false;
        }
        else if (field == "Device")
        {
            // A choice: Any, or a pad by its number from 1 (the device its index from 0, -1 for
            // any).
            info.DisplayName = "Gamepad";
            info.Description = "Which connected gamepad: any, or one by its number";
            info.Kind = PropertyKind.Enum;
            info.Choices.Clear();
            info.AddChoice("Any", -1);
            for (long pad = 0; pad < 4; pad++)
            {
                info.AddChoice((pad + 1).ToString(CultureInfo.InvariantCulture), pad);
            }

            info.Visible = gamepad;
        }
        else if (field == "DeadZone")
        {
            info.Description = "Movement smaller than this reads as none";
            Range(info, 0.0, 1.0, 0.01);
            info.Hint = "slider";
            info.Visible = deadZone;
        }
        else if (field == "Scale")
        {
            info.DisplayName = "Scale";
            info.Description = "Multiplies what the input reports (negative flips it)";
            Range(info, -100.0, 100.0, 0.05);
            info.Visible = source != BindingSource.TouchButton;
        }
        else if (field == "Invert")
        {
            info.DisplayName = "Invert";
            info.Description = "Flip the direction";
            info.Visible = invert;
        }
        else if (field == "Normalize")
        {
            info.DisplayName = "Normalize";
            info.Description = "Diagonals as long as straight moves";
            info.Visible = composite;
        }
        else if ((field == "RegionX") || (field == "RegionY") || (field == "RegionW")
            || (field == "RegionH"))
        {
            info.DisplayName = field switch
            {
                "RegionX" => "Area X",
                "RegionY" => "Area Y",
                "RegionW" => "Area Width",
                _ => "Area Height",
            };

            info.Description = "A fraction of the screen, 0 to 1";
            Range(info, 0.0, 1.0, 0.01);
            info.Visible = touch;
        }
        else if (field == "StickRadius")
        {
            info.DisplayName = "Radius";

            // Normalised as the regions are: the runtime divides the touch's offset from its
            // anchor, a fraction of the screen, by it (ActionRuntime).
            info.Description = "How far the stick deflects for a full reading: a fraction of the "
                + "screen, 0 to 1";
            Range(info, 0.0, 1.0, 0.01);
            info.Visible = source == BindingSource.TouchStick;
        }
    }

    // An action's processing, named and bounded.
    private static void DescribeProcessorField(string field, PropertyInfo info)
    {
        if (field == "Sensitivity")
        {
            info.Description =
                "Above 0, a key-driven axis ramps toward its value at this rate a second";
            Range(info, 0.0, 100.0, 0.05);
        }
        else if (field == "Gravity")
        {
            info.Description = "Above 0, the rate a second it returns to rest once released";
            Range(info, 0.0, 100.0, 0.05);
        }
        else if (field == "ResponseExponent")
        {
            info.DisplayName = "Curve";
            info.Description = "Shapes an analog input: the value to this power (1 is straight)";
            Range(info, 0.1, 5.0, 0.05);
        }
        else if (field == "Snap")
        {
            info.DisplayName = "Snap on Reverse";
            info.Description = "Jump to zero first when the direction flips";
        }
        else if (field == "TimeScale")
        {
            info.DisplayName = "Scale with Time";
            info.Description = "Multiply by the game's time scale, once there is one";
        }
    }

    private static void Range(PropertyInfo info, double min, double max, double step)
    {
        info.HasRange = true;
        info.Min = min;
        info.Max = max;
        info.Step = step;
    }
}
