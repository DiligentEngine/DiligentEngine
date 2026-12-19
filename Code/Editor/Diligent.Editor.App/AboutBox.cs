using System;
using System.Globalization;
using System.Linq;
using Diligent.Engine.Project;
using Diligent.GUI;

namespace Diligent.Editor.App;

/// Help &gt; About: the engine's name and this build's identity (the version with its label, its build
/// number or "local build", the build stamp), what it runs on (its configuration, the graphics API
/// and the adapter), and a Copy Version button beside OK that hands the same text to the caller to
/// put on the clipboard, so a report names the exact build and where it ran.
public static class AboutBox
{
    /// What the editor runs on, "Debug, Vulkan, NVIDIA GeForce RTX 2060": the configuration, the
    /// graphics API and the adapter, each left out when empty. The status bar shows it too.
    public static string BuildLine(string configuration, string api, string adapter) =>
        string.Join(", ", new[] { configuration, api, adapter }.Where(part => part.Length > 0));

    /// The About box's text and what Copy Version copies: the engine's name and `identity`, and
    /// `build` (BuildLine) on a line of its own when there is one.
    public static string Line(string identity, string build = "") =>
        build.Length > 0
            ? string.Create(CultureInfo.InvariantCulture,
                $"{EngineVersion.ProductName} {identity}\n{build}")
            : string.Create(CultureInfo.InvariantCulture,
                $"{EngineVersion.ProductName} {identity}");

    /// The About box over `identity` (EngineVersion.BuildIdentity) and `build` (BuildLine): OK,
    /// and Copy Version, which calls `copy` with the text before the box closes (null copies
    /// nothing).
    public static MessageBox Make(string identity, string build, Action<string>? copy)
    {
        MessageBox about = new MessageBox();
        about.Configure($"About {EngineVersion.ProductName}", Line(identity, build),
            MessageBox.Buttons.Ok);
        _ = about.AddButton("Copy Version", "copy");

        // The box's own listener: the line is its message.
        _ = about.AddEventListener(EventType.Changed, e =>
        {
            if ((copy != null) && (about.ResultName == "copy"))
            {
                copy(about.Message);
            }
        });

        return about;
    }
}
