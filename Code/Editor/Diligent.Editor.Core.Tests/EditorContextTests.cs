using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.VFS;
using Xunit;

using static Diligent.Xml.Serialization.XmlFormat;
using IoPath = System.IO.Path;

namespace Diligent.Editor.Core.Tests;

/// The context: page dispatch and lifetime, the seams the app wires, interception, selection,
/// notices, the debugger state and the pending asset edits.
public sealed class EditorContextTests
{
    [Fact]
    public void TheRegistryDispatchesByNearestType()
    {
        EditorPageRegistry registry = new EditorPageRegistry();
        _ = registry.Register(new TestPageFactory(typeof(BaseAsset), "base"));

        // The base factory serves the derived type, along the base chain...
        IEditorPageFactory? found = registry.FindFactory(typeof(DerivedAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(BaseAsset), found.PrimaryType);

        // ...until a MORE SPECIFIC factory wins the distance contest.
        _ = registry.Register(new TestPageFactory(typeof(DerivedAsset), "derived"));
        found = registry.FindFactory(typeof(DerivedAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(DerivedAsset), found.PrimaryType);

        // The base type still dispatches to the base factory.
        found = registry.FindFactory(typeof(BaseAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(BaseAsset), found.PrimaryType);

        // No factory covers an unrelated chain, and a name resolves the same way.
        Assert.Null(registry.FindFactory(typeof(UnrelatedAsset)));
        IEditorPageFactory? byName = registry.FindFactory(typeof(DerivedAsset).FullName!);
        Assert.NotNull(byName);
        Assert.Equal(typeof(DerivedAsset), byName.PrimaryType);
    }

    [Fact]
    public void TheNearestTypesPreviewIsFoundByTheTypeOrItsName()
    {
        EditorContext context = new EditorContext();
        ImportPreviewRegistry registry = context.ImportPreviews;
        registry.Register(new TestPreviewFactory(typeof(BaseAsset)));

        // The base's preview serves the derived type until a nearer one is registered.
        Assert.Equal(typeof(BaseAsset), registry.Find(typeof(DerivedAsset))!.AssetType);
        registry.Register(new TestPreviewFactory(typeof(DerivedAsset)));
        Assert.Equal(typeof(DerivedAsset), registry.Find(typeof(DerivedAsset))!.AssetType);
        Assert.Equal(typeof(BaseAsset), registry.Find(typeof(BaseAsset))!.AssetType);
        Assert.Null(registry.Find(typeof(UnrelatedAsset)));

        // By full name, as an importer names the type it lists a file by.
        IImportPreviewFactory? byName = registry.FindByName(typeof(DerivedAsset).FullName!);
        Assert.NotNull(byName);
        Assert.Equal(typeof(DerivedAsset), byName.AssetType);
        Assert.Null(registry.FindByName("NoSuchAssetType"));
        Assert.Null(registry.FindByName(string.Empty));
        registry.Register(new TestPreviewFactory(null));

        // One with no type is dropped.
        Assert.Equal(2, registry.Count);

        // A plugin's preview goes as it unloads: its type falls back to the nearest base's again.
        registry.Remove(typeof(DerivedAsset));
        Assert.Equal(typeof(BaseAsset), registry.Find(typeof(DerivedAsset))!.AssetType);
        Assert.Equal(1, registry.Count);
    }

    /// A read runs off the main thread and is handed back only in Pump; one cancelled meanwhile (its
    /// preview gone) is dropped.
    [Fact]
    public void TheEditorsLongWorkRunsOnTheContextsPoolItsCompletionInPumpACancelledTasksNever()
    {
        EditorContext editor = new EditorContext();
        TaskPool tasks = editor.Tasks;
        Assert.Equal(TaskPool.DefaultWorkerCount, tasks.WorkerCount);
        int reads = 0;
        int handed = 0;
        _ = tasks.Submit("kept", context =>
        {
            _ = Interlocked.Increment(ref reads);
            return Result.Ok;
        },
        result => handed++);
        TaskHandle dropped = tasks.Submit("dropped", context =>
        {
            _ = Interlocked.Increment(ref reads);
            return Result.Ok;
        },
        result => handed += 10);

        // The preview went before its read came back.
        dropped.Cancel();
        Assert.Equal(2, tasks.InFlight);

        // Nothing is handed back outside Pump.
        Assert.Equal(0, handed);
        tasks.Finish();

        // Only the kept task's completion.
        Assert.Equal(1, handed);
        Assert.Equal(0, tasks.InFlight);

        // The cancelled one may have started before it was cancelled.
        Assert.True(reads >= 1);
    }

    [Fact]
    public void OpenFocusAndClosePages()
    {
        using Db db = new Db("scratch_editor_ctx_db");
        Instance? a = db.Database.RootGroup.CreateInstance("a", typeof(BaseAsset).FullName!);
        Instance? b = db.Database.RootGroup.CreateInstance("b", typeof(DerivedAsset).FullName!);
        Instance? c = db.Database.RootGroup.CreateInstance("c", typeof(UnrelatedAsset).FullName!);
        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.NotNull(c);

        EditorContext context = new EditorContext();
        int pagesChanged = 0;
        context.OnPagesChanged = () => pagesChanged++;
        _ = context.Pages.Register(new TestPageFactory(typeof(BaseAsset), "base"));

        EditorPage? pageA = context.OpenPage(a);
        Assert.NotNull(pageA);
        Assert.Equal(pageA, context.ActivePage);
        Assert.Single(context.OpenPages);
        Assert.Equal(1, pagesChanged);

        // The derived instance dispatches through the base factory.
        EditorPage? pageB = context.OpenPage(b);
        Assert.NotNull(pageB);
        Assert.Equal(pageB, context.ActivePage);
        Assert.Equal(2, context.OpenPages.Count);

        // Re-opening the same instance focuses the existing page.
        Assert.Equal(pageA, context.OpenPage(a));
        Assert.Equal(pageA, context.ActivePage);
        Assert.Equal(2, context.OpenPages.Count);

        // No factory for the unrelated type.
        Assert.Null(context.OpenPage(c));

        // Closing the active page activates a surviving neighbour.
        context.ClosePage(pageA);
        Assert.Single(context.OpenPages);
        Assert.Equal(pageB, context.ActivePage);
        context.ClosePage(pageB);
        Assert.Empty(context.OpenPages);
        Assert.Null(context.ActivePage);
    }

    /// A plugin unloading removes its page factory: the pages that factory made close (a dirty one
    /// too), the others stay, and its type opens through the next nearest factory.
    [Fact]
    public void ARemovedFactoryClosesItsPagesAndItsTypeFallsBackToTheNextNearest()
    {
        using Db db = new Db("scratch_editor_ctx_remove_factory");
        Instance? a = db.Database.RootGroup.CreateInstance("a", typeof(BaseAsset).FullName!);
        Instance? b = db.Database.RootGroup.CreateInstance("b", typeof(DerivedAsset).FullName!);
        Assert.NotNull(a);
        Assert.NotNull(b);

        EditorContext context = new EditorContext();
        ulong baseKey = context.Pages.Register(new TestPageFactory(typeof(BaseAsset), "base"));
        ulong derivedKey =
            context.Pages.Register(new TestPageFactory(typeof(DerivedAsset), "derived"));
        Assert.NotEqual(0u, baseKey);
        Assert.NotEqual(0u, derivedKey);
        Assert.NotEqual(baseKey, derivedKey);

        // Nothing added.
        Assert.Equal(0u, context.Pages.Register(new TestPageFactory(null, "typeless")));
        Assert.Equal(2, context.Pages.Count);

        EditorPage? game = context.AdoptPage(new TestPage("Game"));
        EditorPage? pageA = context.OpenPage(a);
        EditorPage? pageB = context.OpenPage(b);
        Assert.NotNull(game);
        Assert.NotNull(pageA);
        Assert.NotNull(pageB);
        Assert.Equal(baseKey, pageA.FactoryKey);

        // The nearest.
        Assert.Equal(derivedKey, pageB.FactoryKey);

        // Made without a factory.
        Assert.Equal(0u, game.FactoryKey);

        // No factory has key 0: the adopted page stays.
        context.RemovePageFactory(0);
        Assert.Equal(3, context.OpenPages.Count);
        Assert.Equal(2, context.Pages.Count);

        // The derived factory goes (a plugin unloading): its page closes, unsaved edits and all.
        pageB.MarkDirty();
        context.RemovePageFactory(derivedKey);
        Assert.Equal(2, context.OpenPages.Count);
        Assert.Equal(game, context.OpenPages[0]);
        Assert.Equal(pageA, context.OpenPages[1]);
        Assert.Equal(1, context.Pages.Count);

        // Gone already.
        Assert.False(context.Pages.Unregister(derivedKey));

        // The derived instance opens again through the base factory now.
        EditorPage? reopened = context.OpenPage(b);
        Assert.NotNull(reopened);
        Assert.Equal(baseKey, reopened.FactoryKey);
        Assert.Equal("base", reopened.Title);

        context.RemovePageFactory(baseKey);
        Assert.Single(context.OpenPages);
        Assert.Equal(game, context.OpenPages[0]);
        Assert.Equal(0, context.Pages.Count);

        // No factory left.
        Assert.Null(context.OpenPage(a));
    }

    /// RevealPage makes a page active and then asks the application to raise its panel; headless (no
    /// hook) it is SetActivePage; null clears the active page and raises nothing.
    [Fact]
    public void RevealPageActivatesThenRaisesAndNullRaisesNothing()
    {
        using Db db = new Db("scratch_editor_ctx_reveal");
        Instance? a = db.Database.RootGroup.CreateInstance("a", typeof(BaseAsset).FullName!);
        Instance? b = db.Database.RootGroup.CreateInstance("b", typeof(BaseAsset).FullName!);
        Assert.NotNull(a);
        Assert.NotNull(b);
        EditorContext context = new EditorContext();
        _ = context.Pages.Register(new TestPageFactory(typeof(BaseAsset), "base"));
        EditorPage? one = context.OpenPage(a);
        EditorPage? two = context.OpenPage(b);
        Assert.NotNull(one);
        Assert.NotNull(two);
        Assert.Equal(two, context.ActivePage);

        // Headless: no hook, RevealPage is SetActivePage.
        context.RevealPage(one);
        Assert.Equal(one, context.ActivePage);

        // With the application's hook: the page is active first, then raised; a repeat raises again.
        List<EditorPage> shown = [];
        context.OnRevealPage = page =>
        {
            Assert.Equal(page, context.ActivePage);
            shown.Add(page);
        };
        context.RevealPage(two);
        context.RevealPage(two);
        Assert.Equal(2, shown.Count);
        Assert.Equal(two, shown[0]);
        context.RevealPage(null);
        Assert.Null(context.ActivePage);

        // Nothing to raise.
        Assert.Equal(2, shown.Count);
        context.ClosePage(one);
        context.ClosePage(two);
    }

    [Fact]
    public void NotifyProjectSettingsChangedFiresTheSubscribedHook()
    {
        EditorContext context = new EditorContext();
        int fired = 0;
        context.NotifyProjectSettingsChanged();
        context.OnProjectSettingsChanged = () => fired++;
        context.NotifyProjectSettingsChanged();
        context.NotifyProjectSettingsChanged();
        Assert.Equal(2, fired);
    }

    [Fact]
    public void IsCodeBusyDefaultsToNotBusyAndReadsTheWiredQuery()
    {
        EditorContext context = new EditorContext();

        // Unwired is never busy, so a deferred start never hangs.
        Assert.False(context.IsCodeBusy);
        bool busy = true;
        context.CodeBusy = () => busy;
        Assert.True(context.IsCodeBusy);
        busy = false;
        Assert.False(context.IsCodeBusy);
    }

    [Fact]
    public void IsCookBusyDefaultsToNotBusyAndReadsTheWiredQuery()
    {
        EditorContext context = new EditorContext();

        // Unwired is never busy, so a deferred start never hangs.
        Assert.False(context.IsCookBusy);
        bool busy = true;
        context.CookBusy = () => busy;
        Assert.True(context.IsCookBusy);
        busy = false;
        Assert.False(context.IsCookBusy);
        context.CookBusy = null;
        Assert.False(context.IsCookBusy);
    }

    [Fact]
    public void OpenAssetInterceptorsClaimNewestFirstAndUnregisterCleanly()
    {
        using Db db = new Db("scratch_editor_ctx_intercept");
        Instance? a = db.Database.RootGroup.CreateInstance("a", typeof(BaseAsset).FullName!);
        Assert.NotNull(a);
        EditorContext context = new EditorContext();

        // No interceptors: not claimed.
        Assert.False(context.TryInterceptOpenAsset(a));

        List<int> order = [];
        ulong first = context.AddOpenAssetInterceptor(instance =>
        {
            order.Add(1);
            return true;
        });
        ulong second = context.AddOpenAssetInterceptor(instance =>
        {
            order.Add(2);
            return false;
        });
        Assert.True(context.TryInterceptOpenAsset(a));

        // Newest first, then the fall through.
        Assert.Equal(2, order.Count);
        Assert.Equal(2, order[0]);
        Assert.Equal(1, order[1]);

        // A true answer short circuits.
        order.Clear();
        context.RemoveOpenAssetInterceptor(second);
        ulong third = context.AddOpenAssetInterceptor(instance =>
        {
            order.Add(3);
            return true;
        });
        Assert.True(context.TryInterceptOpenAsset(a));
        Assert.Single(order);
        Assert.Equal(3, order[0]);

        context.RemoveOpenAssetInterceptor(first);
        context.RemoveOpenAssetInterceptor(third);
        Assert.False(context.TryInterceptOpenAsset(a));
    }

    [Fact]
    public void AdoptedInstanceLessPagesShareTheOwnershipFlow()
    {
        EditorContext context = new EditorContext();
        EditorPage? page = context.AdoptPage(new TestPage("Game"));
        Assert.NotNull(page);
        Assert.Single(context.OpenPages);
        Assert.Equal(page, context.ActivePage);
        Assert.Equal(Guid.Empty, page.InstanceId);
        context.ClosePage(page);
        Assert.Empty(context.OpenPages);
        Assert.Null(context.ActivePage);
        Assert.Null(context.AdoptPage(null));
        Assert.Empty(context.OpenPages);
    }

    [Fact]
    public void APageOwnsItsCommandStackAndTheActivePageIsTheOneEditActsOn()
    {
        using Db db = new Db("scratch_editor_ctx_undo");
        Instance? a = db.Database.RootGroup.CreateInstance("a", typeof(BaseAsset).FullName!);
        Assert.NotNull(a);
        EditorContext context = new EditorContext();

        // No active page: nothing to undo anywhere.
        Assert.Null(context.ActivePage);
        _ = context.Pages.Register(new TestPageFactory(typeof(BaseAsset), "base"));
        EditorPage? page = context.OpenPage(a);
        Assert.NotNull(page);

        Flag flag = new Flag();
        Assert.True(page.Commands.Execute(new FlipCommand(flag)));
        Assert.True(flag.Value);

        // A command marks the page dirty.
        Assert.True(page.IsDirty);

        // Edit > Undo and Redo are the edit.undo and edit.redo actions over the active page's stack
        // (the application declares them); the page owns the stack.
        Assert.Equal(page, context.ActivePage);
        Assert.True(page.Commands.CanUndo);
        page.Commands.Undo();
        Assert.False(flag.Value);
        Assert.True(page.Commands.CanRedo);
        page.Commands.Redo();
        Assert.True(flag.Value);
        Assert.True(page.Save().IsOk);
        Assert.False(page.IsDirty);
    }

    [Fact]
    public void SelectionSetsDedupsKeepsAPrimaryAndToggles()
    {
        Selection<int> selection = new Selection<int>();
        int changes = 0;
        selection.OnChanged = () => changes++;
        Assert.True(selection.IsEmpty);
        selection.Set(5);
        Assert.Equal(1, selection.Count);
        Assert.Equal(5, selection.Primary);
        Assert.Equal(1, changes);
        int[] items = [3, 7, 3, 9];
        selection.Set(items);

        // The duplicate 3 removed, the first stays primary.
        Assert.Equal(3, selection.Count);
        Assert.Equal(3, selection.Primary);
        selection.Toggle(7);
        Assert.Equal(2, selection.Count);
        Assert.False(selection.Contains(7));
        selection.Toggle(7);

        // Added at the back, the primary unchanged.
        Assert.True(selection.Contains(7));
        Assert.Equal(3, selection.Primary);
        selection.Clear();
        Assert.True(selection.IsEmpty);
        int after = changes;
        selection.Clear();

        // Clearing an empty selection does not notify.
        Assert.Equal(after, changes);
    }

    /// A copy the user asks for says so; with no clipboard to reach (a headless view) it warns.
    [Fact]
    public void ACopyAnnouncesItselfAndWarnsWithoutAClipboard()
    {
        EditorContext context = new EditorContext();
        List<string> notices = [];
        context.OnNotice = (kind, message) => notices.Add($"{kind}: {message}");
        TestClipboard clipboard = new TestClipboard();

        Assert.True(context.CopyText(clipboard, "1234", "GUID"));
        Assert.Equal("1234", clipboard.Stored);
        Assert.Equal("Success: Copied GUID", notices[^1]);
        Assert.False(context.CopyText(null, "x", "path"));
        Assert.Equal("Warning: Could not copy path to the clipboard", notices[^1]);
        Assert.Equal("1234", clipboard.Stored);
    }

    [Fact]
    public void NotifyRoutesToOnNoticeAndFallsBackToTheStatusBar()
    {
        EditorContext context = new EditorContext();
        List<string> statuses = [];
        context.OnStatus = text => statuses.Add(text);
        context.Notify(NoticeKind.Info, "hello");

        // Unwired OnNotice falls back to status.
        Assert.Single(statuses);
        Assert.Equal("hello", statuses[0]);

        NoticeKind gotKind = NoticeKind.Info;
        string gotMessage = string.Empty;
        context.OnNotice = (kind, message) =>
        {
            gotKind = kind;
            gotMessage = message;
        };
        context.Notify(NoticeKind.Error, "cook failed");
        Assert.Equal(NoticeKind.Error, gotKind);
        Assert.Equal("cook failed", gotMessage);

        // A wired notice does not double post the status.
        Assert.Single(statuses);
    }

    [Fact]
    public void TheScriptExecutionPointSetsClearsAndStampsVersions()
    {
        EditorContext context = new EditorContext();
        Assert.False(context.ScriptExecution.Active);
        ulong v0 = context.ScriptExecutionVersion;
        context.SetScriptExecutionPoint("game.script", 12);
        Assert.True(context.ScriptExecution.Active);
        Assert.Equal("game.script", context.ScriptExecution.File);
        Assert.Equal(12, context.ScriptExecution.Line);
        Assert.NotEqual(v0, context.ScriptExecutionVersion);
        ulong v1 = context.ScriptExecutionVersion;
        context.SetScriptExecutionPoint("game.script", 13);
        Assert.NotEqual(v1, context.ScriptExecutionVersion);
        ulong v2 = context.ScriptExecutionVersion;
        context.ClearScriptExecutionPoint();
        Assert.False(context.ScriptExecution.Active);
        Assert.NotEqual(v2, context.ScriptExecutionVersion);
        ulong v3 = context.ScriptExecutionVersion;
        context.ClearScriptExecutionPoint();

        // Clearing while clear is version quiet.
        Assert.Equal(v3, context.ScriptExecutionVersion);
    }

    [Fact]
    public void TheScriptValueProbeSlot()
    {
        EditorContext context = new EditorContext();

        // Absent by default.
        Assert.Null(context.ScriptValueProbe);
        context.ScriptValueProbe = identifier =>
            (identifier == "speed") ? "4.5 : float" : string.Empty;
        Assert.Equal("4.5 : float", context.ScriptValueProbe("speed"));
        Assert.Equal(string.Empty, context.ScriptValueProbe("unknown"));
        context.ScriptValueProbe = null;
        Assert.Null(context.ScriptValueProbe);
    }

    [Fact]
    public void PendingAssetEditsAreTheirPagesRegisteredReplacedDrainedByItsSave()
    {
        using Db db = new Db("scratch_editor_ctx_assetedit");
        EditorContext context = new EditorContext();
        bool cooked = false;
        context.OnCookRequested = rebuild => cooked = true;
        Guid a = Guid.Parse("00000000-0000-0000-0000-000000000001");
        Guid b = Guid.Parse("00000000-0000-0000-0000-000000000002");
        EditorCommandStack one = new EditorCommandStack();
        EditorCommandStack two = new EditorCommandStack();
        int runsA = 0;
        int runsB = 0;
        int runsTwo = 0;
        Assert.False(context.HasPendingAssetEdits(one));
        context.RegisterAssetEdit(one, a, database =>
        {
            runsA++;
            return Result.Ok;
        });
        context.RegisterAssetEdit(one, a, database =>
        {
            runsA++;
            return Result.Ok;
        });
        context.RegisterAssetEdit(one, b, database =>
        {
            runsB++;
            return Result.Ok;
        });
        context.RegisterAssetEdit(one, Guid.Empty, database => Result.Ok);

        // Another page's edit of the same asset.
        context.RegisterAssetEdit(two, a, database =>
        {
            runsTwo++;
            return Result.Ok;
        });
        Assert.True(context.HasPendingAssetEdits(one));
        Assert.True(context.HasPendingAssetEdits(two));
        Assert.True(context.DrainAssetEdits(db.Database, one).IsOk);

        // The same page and guid replaced, so ran once.
        Assert.Equal(1, runsA);
        Assert.Equal(1, runsB);

        // The other page saves its own.
        Assert.Equal(0, runsTwo);

        // A successful drain requests a recook.
        Assert.True(cooked);
        Assert.False(context.HasPendingAssetEdits(one));
        Assert.True(context.HasPendingAssetEdits(two));
        cooked = false;
        Assert.True(context.DrainAssetEdits(db.Database, one).IsOk);

        // An empty drain is a no-op.
        Assert.False(cooked);

        context.DropAssetEdits(two);
        Assert.False(context.HasPendingAssetEdits(two));

        // Dropped unwritten.
        Assert.Equal(0, runsTwo);
    }

    /// What a page's tools edited live in other assets goes with its save, and its Discard drops it;
    /// a Discard that cannot happen keeps it for the save.
    [Fact]
    public void APagesSaveWritesItsToolsEditsItsDiscardDropsThem()
    {
        string dir = IoPath.Join(FileSystem.CurrentDirectory,
            "scratch_editor_ctx_assetedit_pages");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            EditorContext context = new EditorContext();
            context.SetProject(project);
            TestPage page = new TestPage("Level");
            Guid terrain = Guid.Parse("00000000-0000-0000-0000-000000000003");
            int writes = 0;

            // Save: the page's file, then its tools' edits.
            page.MarkDirty();
            context.RegisterAssetEdit(page.Commands, terrain, database =>
            {
                writes++;
                return Result.Ok;
            });
            Assert.True(context.SavePage(page).IsOk);
            Assert.Equal(1, writes);
            Assert.False(context.HasPendingAssetEdits(page.Commands));

            // Discard: the edits go unwritten.
            Flag flag = new Flag();
            Assert.True(page.Commands.Execute(new FlipCommand(flag)));
            context.RegisterAssetEdit(page.Commands, terrain, database =>
            {
                writes++;
                return Result.Ok;
            });
            Assert.True(context.DiscardPage(page));
            Assert.False(flag.Value);
            Assert.False(context.HasPendingAssetEdits(page.Commands));
            Assert.Equal(1, writes);

            // A Discard that cannot happen keeps them for the save.
            Assert.True(page.Commands.Execute(new FlipCommand(flag)));
            context.RegisterAssetEdit(page.Commands, terrain, database =>
            {
                writes++;
                return Result.Ok;
            });
            page.Commands.IsLocked = true;
            Assert.False(context.DiscardPage(page));
            Assert.True(context.HasPendingAssetEdits(page.Commands));
            page.Commands.IsLocked = false;
            Assert.True(context.SavePage(page).IsOk);
            Assert.Equal(2, writes);
            context.SetProject(null);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void ClosingAPageDropsItsToolsUnsavedEdits()
    {
        using Db db = new Db("scratch_editor_ctx_assetedit_close");
        Instance? a = db.Database.RootGroup.CreateInstance("a", typeof(BaseAsset).FullName!);
        Assert.NotNull(a);
        EditorContext context = new EditorContext();
        _ = context.Pages.Register(new TestPageFactory(typeof(BaseAsset), "base"));
        EditorPage? page = context.OpenPage(a);
        Assert.NotNull(page);
        int writes = 0;

        // Compared by reference after the close, never read.
        EditorCommandStack history = page.Commands;
        context.RegisterAssetEdit(history, Guid.Parse("00000000-0000-0000-0000-000000000004"),
            database =>
            {
                writes++;
                return Result.Ok;
            });
        Assert.True(context.HasPendingAssetEdits(history));
        context.ClosePage(page);
        Assert.False(context.HasPendingAssetEdits(history));
        Assert.Equal(0, writes);
    }

    [Fact]
    public void McpToolContributionsRegisterAtBootAndApplyToAHostsServerInOrder()
    {
        EditorContext context = new EditorContext();
        Assert.Equal(0, context.McpToolContributionCount);
        List<string> order = [];
        context.RegisterMcpToolContribution(server =>
        {
            order.Add("scene");
            server.RegisterTool("selection_get", "x", new SchemaBuilder().Build(),
                ToolAnnotations.ReadOnly,
                (JsonValue arguments, JsonValue outResult, out string outError) =>
                {
                    outError = string.Empty;
                    return ToolOutcome.Answered;
                });
        });
        context.RegisterMcpToolContribution(server => order.Add("other"));
        Assert.Equal(2, context.McpToolContributionCount);

        McpServer server = new McpServer();
        context.ApplyMcpToolContributions(server);
        Assert.Equal(1, server.ToolCount);
        Assert.Equal(2, order.Count);
        Assert.Equal("scene", order[0]);
        Assert.Equal("other", order[1]);

        // Applying to a second host serves the same contributions again (one per project open).
        McpServer another = new McpServer();
        context.ApplyMcpToolContributions(another);
        Assert.Equal(1, another.ToolCount);
    }

    [Fact]
    public void AnAssetChangedOutsideItsPageTellsEveryOpenPageEditingItAndNoOther()
    {
        Guid edited = Guid.Parse("00000000-0000-0000-0000-00000000000a");
        Guid other = Guid.Parse("00000000-0000-0000-0000-00000000000b");
        EditorContext context = new EditorContext();
        WatchingPage first = new WatchingPage(edited);
        WatchingPage second = new WatchingPage(edited);
        WatchingPage elsewhere = new WatchingPage(other);
        _ = context.AdoptPage(first);
        _ = context.AdoptPage(second);
        _ = context.AdoptPage(elsewhere);

        Assert.Equal(2, context.NotifyAssetExternallyModified(edited));
        Assert.Equal(1, first.Told);
        Assert.Equal(1, second.Told);
        Assert.Equal(0, elsewhere.Told);

        // An asset no page edits: nothing told, nothing wrong.
        Assert.Equal(0,
            context.NotifyAssetExternallyModified(
                Guid.Parse("00000000-0000-0000-0000-00000000000c")));
    }

    /// A log reference is followed by its kind's handler: one set replaces the one before, null
    /// removes it, and a kind with none is not followed.
    [Fact]
    public void ALogReferenceIsFollowedByItsKindsHandler()
    {
        EditorContext context = new EditorContext();
        LogReference source = LogReference.ForSource("/p/a.cs", 2);
        LogReference asset = new LogReference(LogReference.Asset);
        Assert.False(context.CanFollow(source));
        Assert.False(context.FollowLogReference(source, false));

        int first = 0;
        int second = 0;
        bool opened = false;
        context.SetLogReferenceHandler(LogReference.Source, (reference, open) => first++);
        context.SetLogReferenceHandler(LogReference.Source, (reference, open) =>
        {
            second++;
            opened = open;
        });
        Assert.True(context.CanFollow(source));
        Assert.False(context.CanFollow(asset));
        Assert.True(context.FollowLogReference(source, true));

        // The second replaced the first.
        Assert.Equal(0, first);
        Assert.Equal(1, second);
        Assert.True(opened);
        Assert.False(context.FollowLogReference(asset, false));

        context.SetLogReferenceHandler(LogReference.Source, null);
        Assert.False(context.CanFollow(source));
    }

    /// A preview factory for one type that shows nothing. Its type is found by full name, as an
    /// importer names it, so the type is marked where it is given.
    private sealed class TestPreviewFactory : IImportPreviewFactory
    {
        public TestPreviewFactory([NeedsAccessors] Type? type) => AssetType = type!;

        public Type AssetType { get; }

        public IImportPreview? Create(ImportPreviewSource file, TaskPool tasks) => null;
    }

    /// The GUI's clipboard, in memory.
    private sealed class TestClipboard : GUI.IClipboard
    {
        public string Stored { get; private set; } = string.Empty;

        public bool HasText => Stored.Length > 0;

        public void GetText(StringBuilder outText) => outText.Append(Stored);

        public void SetText(ReadOnlySpan<char> text) => Stored = new string(text);
    }

    private sealed class WatchingPage : EditorPage
    {
        public WatchingPage(Guid asset) => InstanceId = asset;

        public int Told { get; private set; }

        public override string Title => "watching";

        public override Result Save() => Result.Ok;

        public override void OnAssetExternallyModified() => Told++;
    }

    private sealed class Db : IDisposable
    {
        public Db(string name)
        {
            Dir = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            _ = FileSystem.CreateDirectory(Dir);
            Mount = new NativeFileSystem(Dir);
            Factory = XmlSerializerFactory();
            Database = new ContentDatabase(Mount, Factory, "xasset");
        }

        public string Dir { get; }

        public NativeFileSystem Mount { get; }

        public SerializerFactory Factory { get; }

        public ContentDatabase Database { get; }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(Dir);
    }
}
