using Diligent.Engine.GUI;
using Diligent.GUI;
using Diligent.Run;
using Xunit;

namespace Diligent.Engine.GUI.Tests;

/// A run's GUI, which is how a GAME'S OWN CODE reaches its interface: a behaviour has its host's
/// services, its run's, then the application's, and the GUI offered none until this.
[Collection("EngineGui")]
public class RunGuiTests
{
    [Fact]
    public void EachRunIsOfferedItsOwnGuiAndTheApplicationHasOne()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        using GuiTestRun runA = new GuiTestRun();
        using GuiTestRun runB = new GuiTestRun();
        engine.Runs.Add(runA);
        engine.Runs.Add(runB);

        // What a behaviour in that run finds, by the only route it has.
        RunGui? a = runA.FindService(typeof(RunGui)) as RunGui;
        RunGui? b = runB.FindService(typeof(RunGui)) as RunGui;
        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.NotSame(b, a);
        Assert.Same(runA, a!.Run);
        Assert.Same(runB, b!.Run);

        // And one outside every run, for code that belongs to no run.
        RunGui? app = engine.Context.FindService(typeof(RunGui)) as RunGui;
        Assert.NotNull(app);
        Assert.Null(app!.Run);
    }

    [Fact]
    public void TwoRunsDoNotShareAScreenStackSoTwoPlayTabsCannotCross()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        using GuiTestRun runA = new GuiTestRun();
        using GuiTestRun runB = new GuiTestRun();
        engine.Runs.Add(runA);
        engine.Runs.Add(runB);
        runA.Start();
        runB.Start();

        RunGui a = (RunGui)runA.FindService(typeof(RunGui))!;
        RunGui b = (RunGui)runB.FindService(typeof(RunGui))!;

        // THE REASON THE RUN IS CLOSED OVER AT ALL. The editor plays a game in a Game tab, and a
        // second tab is a SECOND RUN: two instances of one game, each pushing its own screens. A
        // GUI reached globally would have them both on one stack, where one instance's menu covers
        // the other's game, and the first symptom would be in the game rather than here.
        engine.Gui.RunScreens = true;
        ScreenStack? stackA = a.Screens;
        ScreenStack? stackB = b.Screens;
        Assert.NotNull(stackA);
        Assert.NotNull(stackB);
        Assert.NotSame(stackB, stackA);

        // Each answers its own subsystem accessor, which is the binding with no object in between
        // that decision 35 describes: this object only remembers which run is asking.
        Assert.Same(engine.Gui.ScreensFor(runA), stackA);
        Assert.Same(engine.Gui.ScreensFor(runB), stackB);
        Assert.NotSame(engine.Gui.Screens, stackA);

        // With run screens off they share the one tier, as the subsystem has always said, and the
        // facade says the same thing rather than a different one.
        engine.Gui.RunScreens = false;
        Assert.Same(engine.Gui.Screens, a.Screens);
        Assert.Same(engine.Gui.Screens, b.Screens);
    }

    [Fact]
    public void ARunMadeBeforeTheGuiStartedIsStillOfferedOne()
    {
        // A project opened in the editor, or a test that makes its run first: without the catch up
        // at registration those behaviours would find no GUI for the whole session.
        using GuiTestRun early = new GuiTestRun();
        using GuiTestEngine engine = new GuiTestEngine(early);

        Assert.NotNull(early.FindService(typeof(RunGui)));
    }
}
