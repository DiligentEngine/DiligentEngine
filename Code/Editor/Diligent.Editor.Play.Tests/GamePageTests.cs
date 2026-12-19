using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Project;
using Diligent.Engine.Render;
using Diligent.Engine.Run;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Input;
using Diligent.Resource;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Diligent.Shell.Null;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Play.Tests;

/// The Game tab from its markup (Data/Editor/Game.xml) on a headless host, no game running: the
/// kit's transport (Play while stopped; Pause and Stop while it runs or waits; the state named; a
/// Play waiting for the cook said so and cancelled by Stop), the resolutions in the dropdown and
/// the phone kept with the project.
///
/// THE DEBUGGER CASES ARE GONE with the script debugger: the Beef's second case also opened the
/// debugger beside the game by its toggle and checked that its share came back, and its last case
/// checked that a failed start left no breakpoint sync or hover probe wired to the tab. A behaviour
/// is C# here, so there is no such panel and nothing of it to unwire; what the failed start still
/// has to undo (its scenes, its run) is checked.
public class GamePageTests
{
    [Fact]
    public void TheKitsTransportOverAStoppedRunAPlayWaitingForTheCookSaysSoAndStopCancelsIt()
    {
        using Bed bed = new Bed("scratch_game_page_transport");
        ButtonBase? play = bed.Find<ButtonBase>("game-play");
        ButtonBase? pause = bed.Find<ButtonBase>("game-pause");
        ButtonBase? stop = bed.Find<ButtonBase>("game-stop");
        Label? state = bed.Find<Label>("game-state");
        Label? cook = bed.Find<Label>("game-cook");
        Assert.NotNull(play);
        Assert.NotNull(pause);
        Assert.NotNull(stop);
        Assert.NotNull(state);
        Assert.NotNull(cook);
        Assert.True(play.Enabled);
        Assert.False(pause.Enabled);
        Assert.False(stop.Enabled);
        Assert.Equal("Stopped", state.Text);
        Assert.True(state.HasClass("stopped"));
        Assert.False(cook.Displayed);

        // The cook is busy: Play waits for it, and says so.
        bed.Context.CookBusy = () => true;
        Assert.True(play.HandleActivate());
        bed.Page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(bed.Page.IsStarting);
        Assert.True(bed.Page.HoldsPlaySaves,
            "from Play: the save tools wait while it waits on the cook");
        Assert.True(cook.Displayed);
        Assert.False(play.Enabled);
        Assert.True(stop.Enabled);

        Assert.True(stop.HandleActivate());
        bed.Page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(bed.Page.IsStarting);
        Assert.False(bed.Page.HoldsPlaySaves);
        Assert.False(cook.Displayed);
        Assert.True(play.Enabled);
        Assert.Equal("Stopped", state.Text);
    }

    /// Play waits for the project's code as for the cook: a build or a reload in progress holds the
    /// start, the reload's stop leaves the waiting Play waiting, and it starts once the code is in.
    [Fact]
    public void PlayWaitsForTheProjectsCodeAndAReloadKeepsItWaiting()
    {
        using Bed bed = new Bed("scratch_game_page_code_wait");
        bool building = true;
        bed.Context.CodeBusy = () => building;
        bed.Page.Play();
        bed.Page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(bed.Page.IsStarting);
        Assert.False(bed.Page.IsRunning);

        // The reload stops what runs; this Play has not started, so it keeps waiting.
        bed.Page.StopRun();
        bed.Page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(bed.Page.IsStarting);

        // The code is in: the start goes.
        building = false;
        bed.Page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(bed.Page.IsStarting);
    }

    [Fact]
    public void TheResolutionsInTheDropdownAPickAndThePhoneKeptWithTheProject()
    {
        using Bed bed = new Bed("scratch_game_page_resolutions");
        ComboBox? resolution = bed.Find<ComboBox>("game-resolution");
        Assert.NotNull(resolution);

        List<GameResolutionChoice> choices = bed.Page.ResolutionChoices();
        Assert.True(choices.Count >= 2);
        Assert.Equal(choices.Count, resolution.ItemCount);
        Assert.Equal(choices[0].Label, resolution.SelectedText);

        resolution.SelectByUser(1);
        Assert.Equal(choices[1].Key, bed.Page.ResolutionKey);

        GamePageSettings? saved = bed.Store.Find<GamePageSettings>();
        Assert.NotNull(saved);
        Assert.Equal(choices[1].Key, saved.ResolutionKey);

        // A pick from code shows in the dropdown, its handler staying out.
        Assert.True(bed.Page.SelectResolution(choices[0].Key));
        Assert.Equal(0, resolution.SelectedIndex);
        Assert.Equal(choices[0].Key, saved.ResolutionKey);

        ButtonBase? phone = bed.Find<ButtonBase>("game-phone");
        Assert.NotNull(phone);
        bed.Page.SelectPhonePreview(true);
        Assert.True(phone.Checked);
        Assert.True(bed.Page.PhonePreview);
        Assert.True(bed.Store.Find<GamePageSettings>()!.PhonePreview);
    }

    /// A playtest's script stands in for the view: its pointer moves over the game's content, in
    /// the render resolution's pixels pie_run's mouse moves are given in, and follows the tab's
    /// resolution when it changes. It had no area, so a scripted game never had a pointer.
    [Fact]
    public void AScriptedRunsPointerMovesOverTheGamesRenderResolution()
    {
        using Bed bed = new Bed("scratch_game_page_scripted_pointer");

        // The user's preview sizes, seeded, give the dropdown sizes of its own.
        bed.Context.UserEditorSettings = new SettingsStore();
        List<GameResolutionChoice> fixedSizes = bed.Page.ResolutionChoices()
            .FindAll(c => (c.Width > 0) && (c.Height > 0));
        Assert.True(fixedSizes.Count >= 2);
        Assert.True(bed.Page.SelectResolution(fixedSizes[0].Key));

        Diligent.GUI.Viewport view = bed.Page.View;
        view.Bind(null, null, new NullInputManager(), 1);
        view.Place(new Rectangle(0.0f, 0.0f, 640.0f, 360.0f),
            new Rectangle(0.0f, 0.0f, 640.0f, 360.0f), new Float2(640.0f, 360.0f));

        ScriptedInputSource source = new ScriptedInputSource();
        bed.Page.BeginScriptedInput(source);
        Assert.Equal(new Float2(fixedSizes[0].Width, fixedSizes[0].Height), source.PointerArea);

        Assert.True(bed.Page.SelectResolution(fixedSizes[1].Key));
        view.Place(new Rectangle(0.0f, 0.0f, 640.0f, 360.0f),
            new Rectangle(0.0f, 0.0f, 640.0f, 360.0f), new Float2(640.0f, 360.0f));
        bed.Page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal(new Float2(fixedSizes[1].Width, fixedSizes[1].Height), source.PointerArea);
        bed.Page.EndScriptedInput();
    }

    /// No script debugger: a behaviour is C#, debugged by the debugger attached to the editor, so
    /// the tab has neither the debugger's toggle nor its panel, and the game takes the whole stage.
    [Fact]
    public void TheTabHasNoScriptDebuggerAndTheGameTakesTheStage()
    {
        using Bed bed = new Bed("scratch_game_page_no_debugger");
        Assert.Null(bed.Find<Node>("game-debugger-toggle"));
        Assert.Null(bed.Find<Node>("game-debugger"));
        Assert.NotNull(bed.Find<Node>("game-view-pane"));
    }

    /// Tabs side by side are told apart: Game, then Game 2, Game 3.
    [Fact]
    public void TabsSideBySideAreToldApartGameThenGame2Game3()
    {
        Assert.Equal("Game", GameEditorPage.TitleFor("game-page"));
        Assert.Equal("Game 2", GameEditorPage.TitleFor("game-page-1"));
        Assert.Equal("Game 3", GameEditorPage.TitleFor("game-page-2"));

        // The bed's tab is the first.
        using Bed bed = new Bed("scratch_game_page_titles");
        Assert.Equal("Game", bed.Page.Title);
    }

    /// Shift+F1 gives the keyboard back: the game view lets the focus go, and captures no more
    /// until it is clicked.
    [Fact]
    public void ShiftF1GivesTheKeyboardBackTheViewLetsTheFocusGoAndCapturesNoMore()
    {
        using Bed bed = new Bed("scratch_game_page_keys");
        SceneRoot root = new SceneRoot(new GUIContext())
        {
            Size = new Float2(800.0f, 600.0f),
        };

        root.AddChild(bed.Page.Content);
        root.UpdateLayout();

        Diligent.GUI.Viewport view = bed.Page.View;

        // As a running game's view is: focused (a click) and capturing every key.
        root.EventDispatcher.FocusNode = view;
        view.CapturesAllKeys = true;
        Assert.True(view.IsFocused);

        _ = root.EventDispatcher.InjectKeyDown((uint)Diligent.GUI.KeyCode.F1, Events.KeyModShift);
        Assert.False(view.CapturesAllKeys);
        Assert.False(view.IsFocused, "the game reads keys only while its view has the focus");

        // The next frame does not arm it again while the view is not focused.
        bed.Page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(view.CapturesAllKeys);
        root.RemoveChild(bed.Page.Content);
    }

    /// RenderQuality in a Game tab: the run offers the project's levels and reads the one the tab
    /// plays at as current; a behaviour's set picks that level in the dropdown, for the session, as
    /// the user would, and the user's pick reaches the behaviours.
    [Fact]
    public void ItsRunOffersTheProjectsLevelsToBehavioursABehavioursChoiceMovesTheQualityDropdown()
    {
        string root = CorePath.Join(FileSystem.CurrentDirectory,
            "scratch_game_page_quality_choice_db");
        _ = FileSystem.RemoveDirectoryRecursive(root);
        Assert.True(FileSystem.CreateDirectory(root));
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            RenderProfileResources.RegisterAll(serializables);

            ContentDatabase database = new ContentDatabase(new NativeFileSystem(root),
                (stream, mode) => new BinarySerializerContext(stream, mode), "asset",
                serializables);

            Guid Write(string name)
            {
                RenderQualitySource source = new RenderQualitySource();
                source.Values.Label = name;
                Instance? instance = database.RootGroup.CreateInstance(name,
                    "Diligent.Engine.Render.RenderQualitySource");
                Assert.NotNull(instance);
                Assert.True(instance.WriteObject(source).IsOk);
                return instance.Id;
            }

            Guid low = Write("Low");
            Guid high = Write("High");

            using ResourceManager manager = new ResourceManager(database);
            manager.AddFactory(new RenderQualityFactory());

            // The tab's run, which outlives the tab.
            using ApplicationRun run = new ApplicationRun();
            using (Bed bed = new Bed("scratch_game_page_quality_choice", run))
            {
                bed.Context.Resources = manager;
                try
                {
                    ProjectSettings settings = bed.Project.Settings;
                    settings.QualityLevelIds.Add(low);
                    settings.QualityLevelIds.Add(high);
                    settings.DefaultQualityId = high;

                    GameEditorPage page = bed.Page;

                    // What a start offers its behaviours: the project's levels as they are then.
                    _ = QualityChoice.Offer(run.Quality, settings, manager, Guid.Empty);
                    DisplayModes.Offer(run.Display, "vsync");
                    page.OnUpdate(bed.Host, 1.0f / 60.0f);
                    Assert.Equal(2, run.Quality.Count());
                    Assert.Equal(high, run.Quality.CurrentId);

                    // A behaviour's choice is the dropdown's.
                    Assert.True(run.Quality.Set("Low"));
                    Assert.Equal(low.ToString("D"), page.QualityKey);
                    page.OnUpdate(bed.Host, 1.0f / 60.0f);
                    Assert.Equal(low, run.Quality.CurrentId);
                    Assert.Equal(low,
                        GameEditorPage.GameQualityLevel(settings, page.PlayedQualityLevel()));

                    // The user's pick back to the preset's reaches the behaviours.
                    Assert.True(page.SelectQuality(GameResolution.PresetQualityKey));
                    page.OnUpdate(bed.Host, 1.0f / 60.0f);
                    Assert.Equal(high, run.Quality.CurrentId);
                }
                finally
                {
                    bed.Context.Resources = null;
                }
            }

            // The tab is gone: its run offers nothing, and a set reaches no page.
            Assert.Equal(0, run.Quality.Count());
            Assert.False(run.Quality.Set("Low"));
            Assert.Equal(string.Empty, run.Display.PresentMode());
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    /// The Game tab plays at the project's starting quality level, as the player starts at it, read
    /// through the editor's resources; the engine's own highest when the project lists none or its
    /// level does not resolve.
    [Fact]
    public void TheGameTabPlaysAtTheProjectsStartingQualityLevel()
    {
        string root = CorePath.Join(FileSystem.CurrentDirectory, "scratch_game_page_quality_db");
        _ = FileSystem.RemoveDirectoryRecursive(root);
        Assert.True(FileSystem.CreateDirectory(root));
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            RenderProfileResources.RegisterAll(serializables);

            ContentDatabase database = new ContentDatabase(new NativeFileSystem(root),
                (stream, mode) => new BinarySerializerContext(stream, mode), "asset",
                serializables);

            RenderQualitySource low = new RenderQualitySource();
            low.Values.Label = "Low";
            low.Values.MsaaSamples = 1;
            low.Values.Antialiasing = AaMode.FXAA;
            low.Values.AmbientOcclusion = QualityTier.Off;

            Instance? lowInstance = database.RootGroup.CreateInstance("low",
                "Diligent.Engine.Render.RenderQualitySource");
            Assert.NotNull(lowInstance);
            Assert.True(lowInstance.WriteObject(low).IsOk);

            using ResourceManager manager = new ResourceManager(database);
            manager.AddFactory(new RenderQualityFactory());

            RenderQualitySettings quality = new RenderQualitySettings
            {
                MsaaSamples = 2,
            };

            // No levels: the engine's own highest.
            ProjectSettings settings = new ProjectSettings();
            GameEditorPage.GameQuality(settings, manager, quality);
            Assert.Equal(4u, quality.MsaaSamples);

            // The project's level, read through the editor's resources.
            settings.QualityLevelIds.Add(lowInstance.Id);
            GameEditorPage.GameQuality(settings, manager, quality);
            Assert.Equal("Low", quality.Label);
            Assert.Equal(1u, quality.MsaaSamples);
            Assert.Equal(AaMode.FXAA, quality.Antialiasing);
            Assert.Equal(QualityTier.Off, quality.AmbientOcclusion);

            // Without the resources, or a level that does not resolve: the engine's own highest.
            GameEditorPage.GameQuality(settings, null, quality);
            Assert.Equal(4u, quality.MsaaSamples);
            Assert.Equal("High", quality.Label);

            // A level the tab chose (its dropdown's, or the previewed preset's) while the project
            // lists it; one it does not list is ignored for the project's starting level.
            Guid other = Guid.NewGuid();
            settings.QualityLevelIds.Add(other);
            GameEditorPage.GameQuality(settings, manager, quality, lowInstance.Id);
            Assert.Equal("Low", quality.Label);

            GameEditorPage.GameQuality(settings, manager, quality, Guid.NewGuid());
            Assert.Equal("High", quality.Label);

            settings.QualityLevelIds.RemoveAt(settings.QualityLevelIds.Count - 1);

            // With a starting level that resolves, an unlisted choice is ignored for it.
            GameEditorPage.GameQuality(settings, manager, quality, Guid.NewGuid());
            Assert.Equal("Low", quality.Label);

            settings.QualityLevelIds[0] = Guid.NewGuid();
            GameEditorPage.GameQuality(settings, manager, quality);
            Assert.Equal(4u, quality.MsaaSamples);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    /// A start whose default scene does not load undoes itself as Stop does: its scenes go with it,
    /// so nothing of the run is left behind. Stop returned at once for a tab that was not running,
    /// and they stayed.
    [Fact]
    public void AStartWhoseDefaultSceneDoesNotLoadLeavesNothingOfTheRun()
    {
        // The tab's run, which outlives the tab.
        using ApplicationRun run = new ApplicationRun();
        using Bed bed = new Bed("scratch_game_page_failed_start", run, true);

        // A scene with no scene stream: it does not load.
        Instance? broken = bed.Project.SourceDb.RootGroup.CreateInstance("Broken",
            "Diligent.Scenes.Resource.SceneDocument");
        Assert.NotNull(broken);
        bed.Project.Settings.DefaultSceneId = broken.Id;

        bed.Page.Play();

        // The start runs, and fails on the scene.
        bed.Page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(bed.Page.IsRunning);
        Assert.Equal(0, run.Scenes.ActiveScenes.Length);
    }

    /// Markup under the data root, with the elements the editor's window registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsOk);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A host with an empty context: no renderer, no window, no game.
    private sealed class BareHost : IApplicationHost, IDisposable
    {
        public SubsystemManager Subsystems { get; } = new SubsystemManager();

        public IShell? Shell => null;

        public GraphicsDevice? Graphics => null;

        public RenderWindow? MainRenderWindow => null;

        public RenderWindow? OpenWindow(WindowSettings windowSettings,
            RenderWindowDesc renderDesc) => null;

        public void CloseWindow(RenderWindow? window)
        {
        }

        public void RequestExit(int code = 0)
        {
        }

        public void Dispose() => Subsystems.Dispose();
    }

    /// A scratch project in an editor context with a project editor store, and its Game tab.
    ///
    /// EACH CASE TAKES ITS OWN FOLDER, where the Beef's suite shared one name: xunit runs the cases
    /// of a class in parallel.
    private sealed class Bed : IDisposable
    {
        /// `instance` (borrowed, outliving the bed) is the tab's run; none by default.
        /// `withScenes` gives the host a scene subsystem, which a start needs to run at all.
        internal Bed(string folder, ApplicationRun? instance = null, bool withScenes = false)
        {
            if (withScenes)
            {
                _ = Host.Subsystems.AddSubsystem<Diligent.Engine.Scenes.SceneSubsystem>();
            }

            Dir = CorePath.Join(FileSystem.CurrentDirectory, folder);
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);
            Context.ProjectEditorSettings = Store;

            Page = new GameEditorPage(Context, Host, new GameEditorPageServices
            {
                LoadMarkup = LoadMarkup,
            }, null, instance, "game-page");
        }

        internal string Dir { get; }

        internal EditorProject Project { get; }

        internal SettingsStore Store { get; } = new SettingsStore();

        internal EditorContext Context { get; } = new EditorContext();

        internal BareHost Host { get; } = new BareHost();

        internal GameEditorPage Page { get; }

        internal T? Find<T>(string id)
            where T : Node => Page.Content.FindElement(id) as T;

        public void Dispose()
        {
            Page.OnClose();
            Context.ProjectEditorSettings = null;
            Context.SetProject(null);
            Project.Dispose();
            Host.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
