using System;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Engine.Run;
using Diligent.Graphics;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Engine.DefaultApp;

/// The player's present mode, a section of the game's user settings: the mode's name.
[Serialized(1)]
public sealed partial class DisplayUserSettings
{
    public string PresentMode = string.Empty;
}

/// How a run's window presents. The player and the editor's Game tab both fill their run's
/// DisplayOptions here; the player also keeps a choice in the user's settings, a section of the
/// file beside the game's other per user settings, so the next run starts in it.
public static class DisplayModes
{
    /// The window's present mode a project's setting names.
    public static RHI.PresentMode PresentModeOf(WindowPresentMode mode) => mode switch
    {
        WindowPresentMode.Mailbox => RHI.PresentMode.Mailbox,
        WindowPresentMode.Immediate => RHI.PresentMode.Immediate,
        _ => RHI.PresentMode.Fifo,
    };

    /// The name of the mode a run starts in: `asked` (a command line's, for this run) when a mode
    /// has that name, else `saved` (the player's choice) when one has, else the project's setting.
    public static string StartupPresentMode(ProjectSettings settings, string saved,
        string asked = "")
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (PresentModes.Find(asked, out RHI.PresentMode fromCommandLine))
        {
            return PresentModes.Name(fromCommandLine);
        }

        if (PresentModes.Find(saved, out RHI.PresentMode fromSave))
        {
            return PresentModes.Name(fromSave);
        }

        return PresentModes.Name(PresentModeOf(settings.PresentMode));
    }

    /// Fills `display` with every mode offered by name, presenting in `current`.
    public static void Offer(DisplayOptions display, string current)
    {
        ArgumentNullException.ThrowIfNull(display);

        display.Clear();
        foreach (NamedPresentMode entry in PresentModes.Named)
        {
            display.Add(entry.Name);
        }

        display.CurrentMode = current;
    }

    /// The choice kept in `user` (empty: none).
    public static string Saved(SettingsStore user)
    {
        ArgumentNullException.ThrowIfNull(user);

        DisplayUserSettings? saved = user.Find<DisplayUserSettings>();
        return (saved != null) ? saved.PresentMode : string.Empty;
    }

    /// Keeps `name` as the choice in `user`.
    public static void Keep(SettingsStore user, string name)
    {
        ArgumentNullException.ThrowIfNull(user);

        user.Section<DisplayUserSettings>().PresentMode = name;
        user.MarkChanged<DisplayUserSettings>();
    }
}
