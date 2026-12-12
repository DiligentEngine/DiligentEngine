using System;
using System.Globalization;
using Diligent.Engine.Project;
using Diligent.GUI;

namespace Diligent.Editor.App;

/// Help &gt; About: the engine's name and this build's identity (the version with its label, its build
/// number or "local build", the executable's stamp), and a Copy Version button beside OK that hands
/// the same line to the caller to put on the clipboard, so a report names the exact build.
public static class AboutBox
{
    /// The About box's text and what Copy Version copies: the engine's name and `identity`.
    public static string Line(string identity) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{EngineVersion.ProductName} {identity}");

    /// The About box over `identity` (EngineVersion.BuildIdentity): OK, and Copy Version, which
    /// calls `copy` with the line before the box closes (null copies nothing).
    public static MessageBox Make(string identity, Action<string>? copy)
    {
        MessageBox about = new MessageBox();
        about.Configure($"About {EngineVersion.ProductName}", Line(identity),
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
