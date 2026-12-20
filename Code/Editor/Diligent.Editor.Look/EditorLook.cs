using System;
using Diligent.Editor.Core;
using Diligent.Graphics;
using Diligent.RHI;

namespace Diligent.Editor.App;

/// An accent Preferences offers: its name and its fill.
public readonly struct EditorAccent
{
    public EditorAccent(string name, string fill)
    {
        Name = name;
        Fill = fill;
    }

    public string Name { get; }

    public string Fill { get; }
}

/// The user's appearance inputs (Preferences): the scheme, the accent, the density, less motion,
/// the UI scale and how the windows present. The defaults are the editor's. A class: Set copies
/// another.
public sealed class EditorLook
{
    /// The densities the editor's sheets give (Editor/density-&lt;name&gt;.css), in their order.
    public static readonly string[] Densities = ["compact", "default", "comfortable"];

    /// The accents Preferences offers, each a fill white text reads on (azure is the editor's).
    /// Any other #rrggbb is taken too.
    public static readonly EditorAccent[] Accents =
    [
        new EditorAccent("Azure", "#2f6fdf"),
        new EditorAccent("Violet", "#6d5bd8"),
        new EditorAccent("Teal", "#0f8a7e"),
        new EditorAccent("Magenta", "#b03d93"),
    ];

    public bool Dark = true;

    /// Azure.
    public string Accent = "#2f6fdf";

    /// compact, default or comfortable: Editor/density-&lt;name&gt;.css.
    public string Density = "compact";

    public bool ReduceMotion;

    public float UiScale = 1.0f;

    /// Vsync.
    public PresentMode PresentMode = PresentMode.Fifo;

    /// Whether `text` is a colour as #rrggbb.
    public static bool IsHexColor(string text)
    {
        if ((text == null) || (text.Length != 7) || (text[0] != '#'))
        {
            return false;
        }

        for (int i = 1; i < 7; i++)
        {
            char c = text[i];
            if (!(((c >= '0') && (c <= '9')) || ((c >= 'a') && (c <= 'f'))
                || ((c >= 'A') && (c <= 'F'))))
            {
                return false;
            }
        }

        return true;
    }

    public void Set(EditorLook other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(other, this))
        {
            return;
        }

        Dark = other.Dark;
        Accent = other.Accent;
        Density = other.Density;
        ReduceMotion = other.ReduceMotion;
        UiScale = other.UiScale;
        PresentMode = other.PresentMode;
    }

    /// The look the user's settings ask for (null: none, the defaults); what they leave unset or
    /// name wrongly (a density with no sheet, an accent that is no colour) is the editor's default.
    public void ReadFrom(EditorUiSettings? ui)
    {
        // The defaults, then what the settings say over them.
        Set(new EditorLook());
        if (ui == null)
        {
            return;
        }

        Dark = ui.Scheme != "light";
        if (IsHexColor(ui.Accent))
        {
            Accent = ui.Accent;
        }

        foreach (string density in Densities)
        {
            if (density == ui.Density)
            {
                Density = density;
            }
        }

        ReduceMotion = ui.ReduceMotion;
        UiScale = System.Math.Clamp(ui.UiScale, EditorUiSettings.MinUiScale,
            EditorUiSettings.MaxUiScale);
        if (PresentModes.Find(ui.PresentMode, out PresentMode named))
        {
            PresentMode = named;
        }
    }

    /// The look into the user's settings, the section's other fields kept.
    public void StoreInto(EditorUiSettings ui)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ui.Scheme = Dark ? "dark" : "light";
        ui.Accent = Accent;
        ui.Density = Density;
        ui.ReduceMotion = ReduceMotion;
        ui.UiScale = UiScale;
        ui.PresentMode = PresentModes.Name(PresentMode);
    }
}
