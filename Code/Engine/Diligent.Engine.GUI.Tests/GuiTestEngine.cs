using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Engine.Input;
using Diligent.Engine.Scenes;
using Diligent.GUI;
using Diligent.GUI.Resources;
using Diligent.Input;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Scenes;
using Diligent.VFS;

namespace Diligent.Engine.GUI.Tests;

/// A run of its own, for the run screen tests (an ApplicationRun is the real one).
public sealed class GuiTestRun : RunBase
{
    public GuiTestRun()
        : base("test")
    {
    }
}

/// An earlier pump in the same lane before the GUI: claims the pointer, when told to.
public sealed class GuiClaimingSubsystem : Subsystem
{
    /// BORROWED: the fixture's, which outlives it.
    private readonly InputSubsystem m_input;

    public GuiClaimingSubsystem(InputSubsystem input)
    {
        m_input = input;
    }

    public bool Claims;

    public override int UpdateOrder => -650;

    public override void BeginFrame(float deltaTime)
    {
        if (!Claims)
        {
            return;
        }

        ConsumptionMask mask = new ConsumptionMask
        {
            Pointer = true,
        };
        m_input.Runtime.SetConsumptionMask(mask);
    }
}

/// A context with the scene subsystem and the GUI's (and the input subsystem's, on fake devices,
/// with what an earlier pump claims before the GUI), started, the GUI reading its shaders and
/// built-in font through the data root.
public sealed class GuiTestEngine : IDisposable
{
    /// The host's runs: made first, so it outlives the subsystems.
    public RunRegistry Runs { get; } = new RunRegistry();

    public SubsystemManager Context { get; } = new SubsystemManager();

    public SceneManager Scenes { get; } = new SceneManager();

    public SceneSubsystem SceneSystems { get; }

    /// The active input source, installed on the input subsystem, which borrows it.
    public GuiFakeDevices Devices { get; } = new GuiFakeDevices();

    public InputSubsystem Input { get; }

    public GuiClaimingSubsystem Claiming { get; }

    public NativeFileSystem? DataMount { get; }

    public GuiSubsystem Gui { get; }

    /// `existingRun` is added to the runs BEFORE the subsystems start, for a case about a run
    /// that was already there when the GUI came up (a project opened in the editor): the fixture
    /// otherwise makes every run after startup, which is the easy half of that path. With
    /// `withoutData`, the GUI has no data mount, as a player whose data folder holds only the
    /// shader pack.
    public GuiTestEngine(RunBase? existingRun = null, bool withoutData = false)
    {
        if (existingRun != null)
        {
            Runs.Add(existingRun);
        }

        SceneSystems = Context.AddSubsystem<SceneSubsystem>();
        SceneSystems.RegisterManager(Scenes);
        SceneModule guiModule = new SceneModule("gui", GuiScene.AddGuiSceneManagers, null);
        SceneSystems.SetComposition(SceneComposition.Build([guiModule]));

        // Headless: the shell's devices read as released.
        Input = Context.RegisterSubsystem(new InputSubsystem(null));
        Claiming = Context.RegisterSubsystem(new GuiClaimingSubsystem(Input));

        string dataRoot = DataRoot.FindDataRoot();
        if (!withoutData && !string.IsNullOrEmpty(dataRoot))
        {
            DataMount = new NativeFileSystem(dataRoot);
        }

        Gui = Context.RegisterSubsystem(new GuiSubsystem(DataMount));
        Context.SetRunManager(Runs);
        Context.Startup();
        Input.SetSourceProvider(Devices);
    }

    /// Whether the action layer was told the pointer is taken (an earlier claim, the GUI's).
    public bool PointerClaimed => Input.Runtime.GetConsumptionMask().Pointer;

    /// A document with this markup.
    public static GuiDocument MakeDocument(string markup)
    {
        GuiDocument document = new GuiDocument();
        document.Markup = markup;
        return document;
    }

    /// A 100 x 40 button at `at`.
    public static Button MakeButton(string id, Float2 at)
    {
        Button button = new Button
        {
            Id = id,
            Position = at,
            Size = new Float2(100.0f, 40.0f),
        };
        return button;
    }

    /// A screen's content holding one button.
    public static UIWidget MakeMenu(string buttonId)
    {
        UIWidget menu = new UIWidget();
        _ = menu.AddChild(MakeButton(buttonId, new Float2(20.0f, 20.0f)));
        return menu;
    }

    /// A frame as the application runs one: the last one's end (EndFrame), then this one's opening
    /// lane, where the GUI's work runs, its input pumped; a test reads what it did before its end.
    /// The frame's events go and the mouse's buttons become its last.
    public void Frame()
    {
        Context.EndFrame();
        Context.BeginFrame(1.0f / 60.0f);
        Devices.EndOfFrame();
    }

    /// DISPOSED rather than shut down: unregistering has to happen while the borrowed subsystem is
    /// still alive, which is what the Beef's field destructor order did.
    public void Dispose()
    {
        Input.SetSourceProvider(null);
        Context.Dispose();
        Gui.Dispose();
        Scenes.Dispose();
    }
}
