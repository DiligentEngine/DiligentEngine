using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.Runtime.Client;
using Xunit;
using Panel = Diligent.GUI.Panel;
using Window = Diligent.GUI.Window;

namespace Diligent.Editor.App.Tests;

/// The type the pages tests' assets are; only its name is stored, the instances never written.
/// Serializable, as every content type is, which is how the editor finds one by its name.
public class PagesTestAsset : ISerializable
{
    public void Serialize(ISerializer ar)
    {
    }
}

/// One a builder cooks (PagesTestBuilder): its page comes from PagesTestAsset's factory.
public sealed class PagesTestBuiltAsset : PagesTestAsset
{
}

/// One no page edits.
public sealed class PagesTestUnpagedAsset : ISerializable
{
    public void Serialize(ISerializer ar)
    {
    }
}

/// One whose factory breaks the contract: its page is not a UIEditorPage.
public sealed class PagesTestHeadlessAsset : ISerializable
{
    public void Serialize(ISerializer ar)
    {
    }
}

/// A builder for PagesTestBuiltAsset, so the cook counts one never cooked as missing. Build is
/// never reached: the bed holds the cook's mutation lock while a page opens.
public sealed class PagesTestBuilder : IAssetBuilder
{
    public Type AssetType => typeof(PagesTestBuiltAsset);

    public Type ProductType => typeof(PagesTestBuiltAsset);

    public Result Build(Asset asset, AssetBuildContext context) =>
        Result.Fail(ErrorCode.Unknown);
}

/// What the test pages were asked to do, across them all.
public sealed class PagesTestCounts
{
    public int Closed;

    public int Updates;

    public int Renders;

    public int Overlays;
}

public sealed class PagesTestPage : UIEditorPage
{
    private readonly string m_title;

    /// Borrowed; null counts nothing.
    private readonly PagesTestCounts? m_counts;

    private Panel? m_content;

    public PagesTestPage(string title, PagesTestCounts? counts)
    {
        m_title = title;
        m_counts = counts;
    }

    public int Saves { get; private set; }

    /// The asset its last save went into: its InstanceId then.
    public Guid SavedInto { get; private set; } = Guid.Empty;

    /// Its next saves fail.
    public bool FailSave { get; set; }

    /// Work it holds besides its asset (a scene page's clip); empty: none.
    public string Besides { get; set; } = string.Empty;

    public int BesidesSaves { get; private set; }

    public override string Title => m_title;

    public override Node Content => m_content ??= new Panel();

    public override void ListUnsavedBesides(List<string> outNames)
    {
        if (Besides.Length != 0)
        {
            outNames.Add(Besides);
        }
    }

    public override Result SaveBesides()
    {
        if (Besides.Length == 0)
        {
            return Result.Ok;
        }

        BesidesSaves++;
        Besides = string.Empty;
        return Result.Ok;
    }

    public override Result Save()
    {
        if (FailSave)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        Saves++;
        SavedInto = InstanceId;
        ClearDirty();
        return Result.Ok;
    }

    public override void OnClose()
    {
        if (m_counts != null)
        {
            m_counts.Closed++;
        }
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        if (m_counts != null)
        {
            m_counts.Updates++;
        }
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        if (m_counts != null)
        {
            m_counts.Renders++;
        }
    }

    public override void OnAfterSceneRender(IApplicationHost host, ref FrameContext frame)
    {
        if (m_counts != null)
        {
            m_counts.Overlays++;
        }
    }
}

/// A page that is not a UIEditorPage: what a Game page factory breaking the contract makes.
public sealed class PagesTestHeadlessPage : EditorPage
{
    public override string Title => "Headless";

    public override Result Save() => Result.Ok;
}

public sealed class PagesTestFactory : IEditorPageFactory
{
    /// Borrowed.
    private readonly PagesTestCounts m_counts;

    public PagesTestFactory(PagesTestCounts counts) => m_counts = counts;

    public Type PrimaryType => typeof(PagesTestAsset);

    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new PagesTestPage(instance.Name, m_counts);
}

public sealed class PagesTestHeadlessFactory : IEditorPageFactory
{
    public Type PrimaryType => typeof(PagesTestHeadlessAsset);

    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new PagesTestHeadlessPage();
}

/// EditorPages over a real EditorContext and EditorDock (opened into a panel 800 by 600 of a GUI
/// of its own, with no host, as DockBed's) and a scratch project with two assets a test page
/// edits. The notices land in Said, the status lines in Statuses. With `withCook`, the real cook
/// service over the project with PagesTestBuilder, its mutation lock the bed's Locked, and
/// resources over the cooked database.
internal sealed class PagesBed : IDisposable
{
    internal PagesBed(string dir, bool withCook = false)
    {
        Dir = dir;
        _ = FileSystem.RemoveDirectoryRecursive(Dir);
        Assert.True(EditorProject.Create(Dir, "Pages").IsOk);
        EditorProject? project = EditorProject.Open(Dir);
        Assert.NotNull(project);
        Project = project;

        string type = typeof(PagesTestAsset).FullName!;
        Instance? one = Project.SourceDb.RootGroup.CreateInstance("One", type);
        Instance? two = Project.SourceDb.RootGroup.CreateInstance("Two", type);
        Assert.NotNull(one);
        Assert.NotNull(two);
        One = one;
        Two = two;

        // The context saves a page's live edits to other assets into the open project, as the
        // editor's does.
        Context.SetProject(Project);
        Context.Pages.Register(new PagesTestFactory(Counts));
        Context.Pages.Register(new PagesTestHeadlessFactory());
        Context.OnNotice = (kind, message) => Said.Add(message);
        Context.OnStatus = Statuses.Add;

        Root = GuiFixtures.NewScene(800.0f, 600.0f);
        Into.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(800.0f);
            s.Height = LayoutLength.Px(600.0f);
        });

        Root.AddChild(Into);
        Dock.Open(Into, null, new EditorDockContents());
        Root.UpdateLayout();

        if (withCook)
        {
            Builders = new BuilderRegistry();
            Builders.Register(new PagesTestBuilder());
            Cook = new EditorCookService
            {
                ExternalMutationLock = () => Locked,
            };

            Cook.Initialize(Project, Builders);
            Resources = new ResourceManager(Project.CookedDb);
        }

        Pages = new EditorPages(new EditorPagesServices
        {
            Context = Context,
            Dock = Dock,
            Cook = Cook,
            Project = () => NoProject ? null : Project,
            Resources = () => Resources,
            DialogRoot = () => NoDialogs ? null : Root,
            LoadMarkup = MarkupFixtures.LoadMarkup,
        });
    }

    internal PagesTestCounts Counts { get; } = new PagesTestCounts();

    internal string Dir { get; }

    internal EditorProject Project { get; }

    /// Borrowed from the project's sources.
    internal Instance One { get; }

    internal Instance Two { get; }

    internal EditorContext Context { get; } = new EditorContext();

    internal List<string> Said { get; } = [];

    internal List<string> Statuses { get; } = [];

    internal SceneRoot Root { get; }

    internal Panel Into { get; } = new Panel();

    internal EditorDock Dock { get; } = new EditorDock();

    internal BuilderRegistry? Builders { get; }

    internal EditorCookService? Cook { get; }

    internal ResourceManager? Resources { get; }

    /// Holds the cook's mutation lock: a request waits instead of starting a worker.
    internal bool Locked { get; set; }

    /// The pages are given no project (Sources null).
    internal bool NoProject { get; set; }

    /// The pages are given no dialog root.
    internal bool NoDialogs { get; set; }

    /// How often the unsaved-pages gate went on (Gate).
    internal int Proceeded { get; private set; }

    internal EditorPages? Pages { get; private set; }

    internal DockLayout Layout => Dock.Controller.Layout;

    internal string LastSaid => (Said.Count == 0) ? string.Empty : Said[^1];

    internal static string PanelId(Instance instance) => EditorPages.PanelIdOf(instance.Id);

    /// The open message box in the tree; null with none.
    internal static MessageBox? FindBox(Node node)
    {
        if ((node is MessageBox question) && question.IsOpen)
        {
            return question;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            MessageBox? found = FindBox(node.GetChildAt(i)!);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    /// How many message boxes are open in the tree.
    internal static int OpenBoxes(Node node)
    {
        int count = ((node is MessageBox question) && question.IsOpen) ? 1 : 0;
        for (int i = 0; i < node.ChildCount; i++)
        {
            count += OpenBoxes(node.GetChildAt(i)!);
        }

        return count;
    }

    internal static Button? ButtonNamed(MessageBox question, string text)
    {
        for (int i = 0; i < question.ButtonCount; i++)
        {
            if (question.ButtonAt(i)!.Text == text)
            {
                return question.ButtonAt(i);
            }
        }

        return null;
    }

    /// The open window in the tree that is not a message box (Save As's); null with none.
    internal static Window? FindWindow(Node node)
    {
        if ((node is Window window) && window.IsOpen && (window is not MessageBox))
        {
            return window;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Window? found = FindWindow(node.GetChildAt(i)!);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    /// How many windows that are not message boxes are open in the tree.
    internal static int OpenWindows(Node node)
    {
        int count = ((node is Window window) && window.IsOpen && (window is not MessageBox))
            ? 1
            : 0;
        for (int i = 0; i < node.ChildCount; i++)
        {
            count += OpenWindows(node.GetChildAt(i)!);
        }

        return count;
    }

    /// The GUI laid out, then the pages' tick (the closes asked for run).
    internal void Frame()
    {
        Root.UpdateLayout();
        Pages!.Tick();
    }

    /// The unsaved-pages gate as an exit asks it; its going on counts in Proceeded.
    internal bool Gate() =>
        Pages!.ConfirmUnsavedThen("Save All and Exit", "Exit Without Saving", () => Proceeded++);

    /// Asks the gate with pages unsaved (asserted that it asks), and the question it shows.
    internal MessageBox AskGate()
    {
        Assert.False(Gate(), "it asks: nothing goes on yet");
        Root.UpdateLayout();
        MessageBox? question = FindBox(Root);
        Assert.True(question != null, "the question shows");
        return question;
    }

    /// Asks to close `page` as its tab would, and the question it shows (asserted).
    internal MessageBox Ask(EditorPage page)
    {
        Pages!.RequestClose(page);
        Root.UpdateLayout();
        MessageBox? question = FindBox(Root);
        Assert.True(question != null, "the question shows");
        return question;
    }

    /// Lets the pages go while the tree that holds their content is still there, as the Beef's
    /// destructor did.
    internal void DropPages()
    {
        Pages!.Detach();
        Pages = null;
    }

    public void Dispose()
    {
        // The pages first (they reach the dock and the context), the cook before the project it
        // reads, the dock before the tree.
        Pages?.Detach();
        Pages = null;
        if (Cook != null)
        {
            Cook.Shutdown();
        }

        Resources?.Dispose();
        Dock.Dispose();
        Context.SetProject(null);
        Project.Dispose();
        _ = FileSystem.RemoveDirectoryRecursive(Dir);
    }
}
