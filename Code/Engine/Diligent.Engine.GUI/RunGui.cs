using System;
using Diligent.GUI;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Scenes;

namespace Diligent.Engine.GUI;

/// A run's GUI, as `RunAudio` is its audio and `RunInput` its input: what a GAME'S OWN CODE reaches
/// its interface through.
///
/// WHY THIS IS BACK, and the one thing decision 35 did not foresee. That decision dropped the
/// Beef's `GuiFacade` with the scripting, and its reasoning holds for everything it was about: the
/// 283 line script surface (the data model's values, commands, key maps, localization, a script
/// delegate per key capture) has no place here, and ENGINE code asks the subsystem for the root or
/// the stack it wants, "the same binding with no object in between". But a behaviour holds neither
/// the subsystem nor its run: it has its host's services, its run's, then the application's, and
/// nothing else. With the GUI offering none, a game could be driven and heard but could not touch
/// its own interface. Found by re-authoring a sample, not by reading.
///
/// SO IT IS THE RUN THAT MATTERS, which is exactly why an object is needed where the engine needs
/// none: every accessor beneath takes a run, and a game must not have to learn what a run is to
/// find its own screen. One of these is registered per run (the subsystem offers it as the audio
/// does), and one with no run for code outside every run, whose accessors answer the shared tier.
///
/// AND TWO PLAY TABS ARE TWO RUNS, which is the case that makes this a correctness matter rather
/// than a convenience. The editor plays a game in a Game tab and a second tab is a second instance
/// of the same game, each with its own screens: a GUI reached globally would put both on one stack,
/// where one instance's menu covers the other's game. Because the run is closed over here, two
/// instances of one behaviour cannot cross, and a networked playtest of two tabs side by side is
/// what it looks like.
///
/// DELIBERATELY SMALL: a game asks for the screen it draws on, the stack it pushes a document
/// onto, and a widget by name. Everything else, the tiers, the style sheets, the texture targets
/// and the draw path, belongs to the engine and is reached through the subsystem by code that has
/// a right to it.
public sealed class RunGui
{
    /// BORROWED: the subsystem, which outlives every run it offers this to.
    private readonly GuiSubsystem m_gui;

    /// BORROWED: the run whose GUI this is; null is outside every run, and answers the shared tier
    /// the way ScreenRootFor does.
    private readonly IRun? m_run;

    public RunGui(GuiSubsystem gui, IRun? run)
    {
        ArgumentNullException.ThrowIfNull(gui);

        m_gui = gui;
        m_run = run;
    }

    /// The run this draws for; null outside every run.
    public IRun? Run => m_run;

    /// The screen tier's root: the full screen interface a game draws over its world. Read per
    /// call rather than held, since a tier is made on first use and remade with the resolution.
    public SceneRoot? Root => m_gui.ScreenRootFor(m_run);

    /// The screen stack: what a game pushes a document onto and pops back off.
    public ScreenStack? Screens => m_gui.ScreensFor(m_run);

    /// Whether the screen is ready to be asked for anything. A game's OnStart may run before the
    /// first frame has sized it, so a behaviour waits on this rather than on a null it has to
    /// explain.
    public bool IsReady => Root != null;

    /// The widget with id `name` anywhere under the screen root, or null. The lookup a game makes
    /// constantly, so it is one call rather than a root walk written out at each site.
    public Node? Find(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        return Root?.FindElement(name);
    }

    /// The GUI a canvas in `scene` draws: a game's world space interface, which hangs off the
    /// scene rather than the screen.
    public SceneRoot? RootFor(Scene? scene) => m_gui.SceneRootFor(scene);
}
