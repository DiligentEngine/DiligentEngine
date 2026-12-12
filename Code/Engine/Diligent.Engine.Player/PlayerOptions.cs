using Diligent.VFS;
using Diligent.VFS.Pak;

namespace Diligent.Engine.Player;

/// Where a game and the engine's data are, when they are not folders the player finds by path (an
/// Android app's, read in place from its APK). Each one given replaces the lookup: Game holds
/// player.xml, Content is its Content.pak, and Data is the engine's data root.
///
/// OWNED until the player's boot takes them; whatever it leaves goes with this.
public sealed class PlayerMounts
{
    public IFileSystem? Game;

    public PakFileSystem? Content;

    public IFileSystem? Data;
}

/// What a player run was asked for on the way in.
public sealed class PlayerOptions
{
    public string ProjectDir = string.Empty;

    /// A source database path. Empty takes the manifest's own default scene.
    public string SceneOverride = string.Empty;

    /// A quality level's label to start at, ahead of the saved choice; not kept. Empty starts
    /// where the game would.
    public string QualityOverride = string.Empty;

    /// A present mode's name to start in, ahead of the saved choice; not kept.
    public string PresentModeOverride = string.Empty;

    /// The mode the window is made in, from the manifest and PresentModeOverride where the host
    /// reads them before the window exists (the desktop's); the run's start switches to the
    /// player's saved choice.
    public RHI.PresentMode PresentMode = RHI.PresentMode.Fifo;

    /// Above nought exits after that many seconds, which is what a smoke run wants.
    public float ExitAfterSeconds;

    /// The game's mounts made by the host (an Android app's, read from its APK); null, they come
    /// from ProjectDir. OWNED until the application takes them at startup.
    public IFileSystem? GameRoot;

    public PakFileSystem? ContentPak;
}
