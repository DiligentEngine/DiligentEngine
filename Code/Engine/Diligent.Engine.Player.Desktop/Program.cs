using Diligent.Engine.Player.DesktopMain;

namespace Diligent.Engine.Player.Desktop;

/// The DESKTOP entry for the player.
///
/// A SEPARATE PROJECT from the browser entry rather than one project with a platform switch,
/// because what differs is not code: the dependencies differ, and a compile time branch cannot drop
/// one, so a single project would link the desktop shell into a web build. The link flags and the
/// target name differ too.
///
/// The boot is DesktopPlayerMain's, in a library, so a project's own build boots the same way with
/// its packages linked in.
public static class Program
{
    /// The whole player binds content by reflection, which is what open question 6 is about: the
    /// entry point is where that stops being propagated, since there is nothing above it.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The player's content binds by reflection; see open question 6.")]
    public static int Main(string[] args)
    {
        // The plugins this player links, before the run reads the registry.
        LinkedPlugins.Link();
        return DesktopPlayerMain.Run(args);
    }
}
