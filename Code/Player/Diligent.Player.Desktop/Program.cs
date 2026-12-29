using Diligent.Player.DesktopMain;

namespace Diligent.Player.Desktop;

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
    public static int Main(string[] args) => Diligent.Core.CrashWatch.Run(args, Start);

    private static int Start(string[] args)
    {
        // The plugins this player links, before the run reads the registry.
        LinkedPlugins.Link();
        return DesktopPlayerMain.Run(args);
    }
}
