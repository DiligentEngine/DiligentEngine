using System;
using System.Collections.Generic;
using System.Globalization;

namespace Diligent.GUI;

// What a sheet's declarations name that nothing takes: a cook warns of a typo (`colour: red`) the
// style pass would drop without a word. A name stands when the style table has it (a property or
// a shorthand), when it is a custom property (`--accent`), or when an element type registered now
// takes it by its CSS name (`nav-up`, a gamekit screen's `covers`): so the check asks the element
// types the tools register, not a list.
//
// STYLECHECK IS A STATIC CLASS, where the Beef had three free functions in a `static { }` block.
// They are one job asked of a sheet, so they sit under one name a reader can find rather than
// three loose ones.

/// What a sheet names that nothing takes.
public static class StyleCheck
{
    /// The CSS names the registered element types take as reflected properties (with their
    /// bases'), each once, added to `outNames`.
    public static void RegisteredCssNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        ElementTypes.ForEach((tag, element) =>
        {
            for (GuiTypeInfo? type = element; type != null; type = type.Base)
            {
                foreach (GuiPropertyInfo property in type.OwnProperties)
                {
                    if ((property.Css.Length != 0) && !outNames.Contains(property.Css))
                    {
                        outNames.Add(property.Css);
                    }
                }
            }
        });
    }

    /// Whether a declaration's `name` is one a style takes (see the file's note).
    public static bool IsKnownStyleName(ReadOnlySpan<char> name, ReadOnlySpan<string> cssNames)
    {
        if ((name.Length > 2) && (name[0] == '-') && (name[1] == '-'))
        {
            // A custom property.
            return true;
        }

        if ((StyleProperties.FindStyleProperty(name) != null)
            || StyleProperties.IsStyleShorthand(name))
        {
            // By name: a value holding var() is only expanded once substituted.
            return true;
        }

        foreach (string known in cssNames)
        {
            if (name.Equals(known, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// Says each declaration of `sheet`'s rules and keyframe stops whose name nothing takes, with
    /// its rule's line, added to `outDiagnostics`.
    public static void CheckStyleSheetNames(StyleSheet sheet, List<GuiDiagnostic> outDiagnostics)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(outDiagnostics);

        List<string> cssNames = [];
        RegisteredCssNames(cssNames);

        void Say(uint line, string message) => outDiagnostics.Add(new GuiDiagnostic
        {
            Level = GuiDiagnostic.Severity.Warning,
            Line = line,
            Message = message,
        });

        ReadOnlySpan<string> known =
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(cssNames);

        foreach (StyleRule rule in sheet.Rules)
        {
            foreach (StyleProperty property in rule.Properties)
            {
                if (!IsKnownStyleName(property.Name, known))
                {
                    Say(rule.Line, string.Create(CultureInfo.InvariantCulture,
                        $"{rule.SelectorText} sets '{property.Name}', which no style or element"
                        + $" takes"));
                }
            }
        }

        foreach (Keyframes keyframes in sheet.AllKeyframes)
        {
            foreach (KeyframeStop stop in keyframes.Stops)
            {
                foreach (StyleProperty property in stop.Properties)
                {
                    if (!string.Equals(property.Name, "animation-timing-function",
                            StringComparison.Ordinal)
                        && !IsKnownStyleName(property.Name, known))
                    {
                        Say(0, string.Create(CultureInfo.InvariantCulture,
                            $"@keyframes {keyframes.Name} sets '{property.Name}', which no style"
                            + $" takes"));
                    }
                }
            }
        }
    }
}
