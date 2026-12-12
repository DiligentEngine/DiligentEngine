using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Graphics;
using Diligent.GUI;
using Xunit;
using Button = Diligent.GUI.Button;
using KeyCode = Diligent.GUI.KeyCode;
using SettingsStore = Diligent.Settings.Settings;
using Window = Diligent.GUI.Window;

namespace Diligent.Editor.App.Tests;

/// EditorPages: a page docked by its asset's guid in the central stack (and brought forward when
/// opened again), its tab's name, unsaved mark and active mark; a close run at the next frame, a
/// page with unsaved changes asking first (Save, Discard, Cancel); the active page following the
/// dock; the Game tabs; the open pages through the store and back; the unsaved-pages gate before
/// an exit; Save As. Then an asset no page edits, the save and its asset edits, the frame hooks,
/// closing everything, a dirty page with nowhere to ask, a failed save in the question, the
/// restore's progress and a restored place, the cook of what a page lacks, and the hooks and the
/// question let go with the pages; the gate's message, its one question at a time, a failed save
/// and nowhere to ask; Save As's suggestion, its cancel, Enter, a page with no asset or closed
/// under the dialog.
public class EditorPagesTests
{
    [Fact]
    public void APageDocksByItsGuidInTheCentralStackOnceItsTabSaysItsNameUnsavedAndActiveMarks()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_dock");
        UIEditorPage? one = bed.Pages!.Open(bed.One);
        Assert.NotNull(one);

        string panel = PagesBed.PanelId(bed.One);
        Assert.Equal(bed.Layout.CentralStack, bed.Layout.StackOf(panel));
        Assert.Same(one, bed.Context.ActivePage);
        Assert.Same(one.Content, bed.Dock.Controller.Content(panel));

        UIEditorPage? two = bed.Pages.Open(bed.Two);
        Assert.NotNull(two);

        // Open already: brought forward, not opened again.
        Assert.Same(one, bed.Pages.Open(bed.One));
        Assert.Equal(2, bed.Pages.Count);
        Assert.Same(one, bed.Context.ActivePage);

        DockNode central = bed.Layout.FindNode(bed.Layout.CentralStack)!;
        Assert.Equal(panel, central.Panels[(int)central.Active]);

        one.MarkDirty();
        bed.Frame();

        DockPanelDescription? described = bed.Dock.Controller.Describe(panel);
        Assert.NotNull(described);
        Assert.Equal("One *", described.Title);
        Assert.Equal("dirty active", described.TabClasses);
        Assert.Equal(string.Empty,
            bed.Dock.Controller.Describe(PagesBed.PanelId(bed.Two))!.TabClasses);
        Assert.Equal(1, bed.Pages.DirtyCount);

        // The asset renamed: its tab follows.
        Assert.True(bed.Project.SourceDb.RenameInstance(bed.One.Id, "First").IsOk);
        one.ClearDirty();
        bed.Frame();
        Assert.Equal("First", described.Title);
        Assert.Equal("active", described.TabClasses);
        Assert.Equal(0, bed.Pages.DirtyCount);
        Assert.Equal(panel, bed.Pages.PanelOf(one));
        Assert.Null(bed.Pages.PanelOf(null!));
    }

    [Fact]
    public void ACleanPageClosesAtTheNextFrameWithItsPanelOneWithUnsavedChangesAsks()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_close");
        UIEditorPage? one = bed.Pages!.Open(bed.One);
        Assert.NotNull(one);

        string panel = PagesBed.PanelId(bed.One);

        // Its tab's close: the page decides, and not inside the event.
        Assert.False(bed.Dock.Controller.Close(panel).Ok);
        Assert.Equal(1, bed.Pages.Count);
        bed.Frame();
        Assert.Equal(0, bed.Pages.Count);
        Assert.Equal(1, bed.Counts.Closed);
        Assert.Empty(bed.Context.OpenPages);
        Assert.Null(bed.Dock.Controller.Describe(panel));
        Assert.Equal(Docking.NoDock, bed.Layout.StackOf(panel));

        PagesTestPage? page = (PagesTestPage?)bed.Pages.Open(bed.One);
        Assert.NotNull(page);
        page.MarkDirty();

        MessageBox question = bed.Ask(page);
        Assert.Equal("Unsaved changes", question.Title);
        Assert.Equal("One has unsaved changes.", question.Message);
        Assert.Equal(3, question.ButtonCount);
        Assert.Equal(DialogRole.Destructive, question.GetButtonRole(0));
        Assert.Equal(DialogRole.Cancel, question.GetButtonRole(1));
        Assert.Equal(DialogRole.Primary, question.GetButtonRole(2));
        Assert.True(PagesBed.ButtonNamed(question, "Cancel")!.HandleActivate());
        bed.Frame();
        Assert.Equal(1, bed.Pages.Count);

        question = bed.Ask(page);
        Assert.True(PagesBed.ButtonNamed(question, "Save")!.HandleActivate());
        Assert.Equal(1, page.Saves);
        Assert.Equal(1, bed.Pages.Count);
        bed.Frame();
        Assert.Equal(0, bed.Pages.Count);
        Assert.Equal(2, bed.Counts.Closed);

        page = (PagesTestPage?)bed.Pages.Open(bed.Two);
        Assert.NotNull(page);
        page.MarkDirty();
        question = bed.Ask(page);
        Assert.True(PagesBed.ButtonNamed(question, "Discard")!.HandleActivate());
        Assert.Equal(0, page.Saves);
        bed.Frame();
        Assert.Equal(0, bed.Pages.Count);
        Assert.Equal(3, bed.Counts.Closed);
    }

    [Fact]
    public void APageHoldingUnsavedWorkBesidesItsAssetIsAskedAboutOnCloseAndAtExitThatWorkSavedWithIt()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_besides");
        PagesTestPage? page = (PagesTestPage?)bed.Pages!.Open(bed.One);
        Assert.NotNull(page);
        page.Besides = "The clip 'Bounce'";

        // Its own mark says nothing of the clip.
        Assert.False(page.IsDirty);

        MessageBox question = bed.Ask(page);
        Assert.Equal("The clip 'Bounce', in One has unsaved changes.", question.Message);
        Assert.True(PagesBed.ButtonNamed(question, "Save")!.HandleActivate());
        Assert.Equal(1, page.BesidesSaves);

        // Nothing of its own to save.
        Assert.Equal(0, page.Saves);
        bed.Frame();
        Assert.Equal(0, bed.Pages.Count);

        // Both: the page's and the work's, each saved.
        page = (PagesTestPage?)bed.Pages.Open(bed.Two);
        Assert.NotNull(page);
        page.Besides = "The clip 'Spin'";
        page.MarkDirty();
        question = bed.Ask(page);
        Assert.Equal("These have unsaved changes:\n    Two\n    The clip 'Spin', in Two",
            question.Message);
        Assert.True(PagesBed.ButtonNamed(question, "Cancel")!.HandleActivate());
        bed.Frame();
        Assert.Equal(1, bed.Pages.Count);

        // The exit gate counts it, and Save All saves it: each named, the page's own changes and
        // its clip, never a count of pages.
        question = bed.AskGate();
        Assert.Equal("These have unsaved changes:\n    Two\n    The clip 'Spin', in Two",
            question.Message);
        Assert.True(PagesBed.ButtonNamed(question, "Save All and Exit")!.HandleActivate());
        Assert.Equal(1, page.BesidesSaves);
        Assert.Equal(1, page.Saves);
        Assert.Equal(1, bed.Proceeded);
    }

    [Fact]
    public void TheActivePageFollowsTheDocksActivePanelAnotherPanelLeavesItRevealBringsATabForward()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_active");
        UIEditorPage? one = bed.Pages!.Open(bed.One);
        UIEditorPage? two = bed.Pages.Open(bed.Two);
        Assert.NotNull(one);
        Assert.NotNull(two);
        Assert.Same(two, bed.Context.ActivePage);

        DockController dock = bed.Dock.Controller;
        DockNodeId central = bed.Layout.CentralStack;

        // The focus into the documents: their chosen tab.
        dock.NoteFocused(central);
        dock.NoteActive(PagesBed.PanelId(bed.One));
        Assert.Same(one, bed.Context.ActivePage);

        // The Console: the page stays.
        dock.NoteFocused(bed.Layout.StackOf(EditorDock.PanelConsole));
        Assert.Same(one, bed.Context.ActivePage);

        bed.Context.RevealPage(two);
        DockNode? node = bed.Layout.FindNode(central);
        Assert.NotNull(node);
        Assert.Equal(PagesBed.PanelId(bed.Two), node.Panels[(int)node.Active]);
        Assert.Same(two, bed.Context.ActivePage);
    }

    [Fact]
    public void TheGameTabOpensOnceAndIsBroughtForwardAfterANewInstanceOpensBesideItByItsOwnId()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_game");
        bed.Pages!.OpenGame(false);
        Assert.Equal("No game page registered in this build.", bed.LastSaid);
        Assert.Equal(0, bed.Pages.Count);

        // A factory whose page has nowhere to show: none adopted.
        bed.Context.GamePageFactory = (newInstance, pieId) => new PagesTestHeadlessPage();
        bed.Pages.OpenGame(false);
        Assert.Empty(bed.Context.OpenPages);
        Assert.Equal(Docking.NoDock, bed.Layout.StackOf("game-page"));

        int made = 0;
        List<string> ids = [];
        bed.Context.GamePageFactory = (newInstance, pieId) =>
        {
            made++;
            ids.Add(pieId);
            return new PagesTestPage("Game", null);
        };

        bed.Pages.OpenGame(false);
        bed.Pages.OpenGame(false);
        Assert.Equal(1, made);
        Assert.NotEqual(Docking.NoDock, bed.Layout.StackOf("game-page"));
        Assert.Equal("game-page", ids[0]);

        bed.Pages.OpenGame(true);
        Assert.Equal(2, made);
        Assert.NotEqual(Docking.NoDock, bed.Layout.StackOf("game-page-1"));
        bed.Pages.OpenGame(true);
        Assert.NotEqual(Docking.NoDock, bed.Layout.StackOf("game-page-2"));
        Assert.Equal("game-page-2", ids[2]);

        // The primary closed, Play makes another.
        EditorPage? primary = null;
        foreach (EditorPage page in bed.Context.OpenPages)
        {
            if (bed.Pages.PanelOf(page) == "game-page")
            {
                primary = page;
            }
        }

        Assert.NotNull(primary);
        bed.Pages.Close(primary);
        bed.Frame();
        Assert.Equal(Docking.NoDock, bed.Layout.StackOf("game-page"));
        bed.Pages.OpenGame(false);
        Assert.Equal(4, made);
        Assert.NotEqual(Docking.NoDock, bed.Layout.StackOf("game-page"));

        bed.Pages.CloseAll();
        Assert.Equal(0, bed.Pages.Count);
        Assert.Empty(bed.Context.OpenPages);
    }

    [Fact]
    public void TheOpenPagesAndTheActiveOneThroughTheStoreAndBackGameTabsAreNotSaved()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_store");
        bed.Context.GamePageFactory = (newInstance, pieId) => new PagesTestPage("Game", null);

        SettingsStore store = new SettingsStore();

        // None saved: the caller opens the default.
        Assert.False(bed.Pages!.Restore(store));

        UIEditorPage? one = bed.Pages.Open(bed.One);
        Assert.NotNull(bed.Pages.Open(bed.Two));
        bed.Pages.OpenGame(false);
        bed.Context.RevealPage(one!);
        bed.Pages.Capture(store);

        EditorOpenPagesSettings? section = store.Find<EditorOpenPagesSettings>();
        Assert.NotNull(section);
        Assert.Equal(2, section.Pages.Count);
        Assert.Equal(bed.One.Id, section.Active);

        bed.Pages.CloseAll();
        Assert.Equal(0, bed.Pages.Count);

        Assert.True(bed.Pages.Restore(store));
        Assert.Equal(2, bed.Pages.Count);
        Assert.NotNull(bed.Context.ActivePage);
        Assert.Equal(bed.One.Id, bed.Context.ActivePage.InstanceId);

        // The Game tab active: no asset page is.
        bed.Pages.OpenGame(false);
        bed.Pages.Capture(store);
        Assert.Equal(Guid.Empty, store.Find<EditorOpenPagesSettings>()!.Active);
    }

    [Fact]
    public void AnAssetNoPageEditsSaysSoAndOpensNothingAPageOpensByGuid()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_unpaged");
        Instance? unpaged = bed.Project.SourceDb.RootGroup.CreateInstance("Loose",
            typeof(PagesTestUnpagedAsset).FullName!);
        Assert.NotNull(unpaged);
        Assert.Null(bed.Pages!.Open(unpaged));
        Assert.Equal("No editor registered for this asset type.", bed.LastSaid);
        Assert.Equal(0, bed.Pages.Count);
        Assert.Null(bed.Dock.Controller.Describe(PagesBed.PanelId(unpaged)));

        // A page that is not a UIEditorPage has nowhere to show: it does not stay open unseen.
        Instance? headless = bed.Project.SourceDb.RootGroup.CreateInstance("Headless",
            typeof(PagesTestHeadlessAsset).FullName!);
        Assert.NotNull(headless);
        Assert.Null(bed.Pages.Open(headless));
        Assert.Empty(bed.Context.OpenPages);

        // No such asset.
        Assert.Null(bed.Pages.Open(Guid.NewGuid()));

        UIEditorPage? one = bed.Pages.Open(bed.One.Id);
        Assert.NotNull(one);
        Assert.Equal(bed.One.Id, one.InstanceId);
        Assert.Equal(1, bed.Pages.Count);

        // No project: nothing to open by guid, nothing to restore.
        bed.NoProject = true;
        Assert.Null(bed.Pages.Open(bed.Two.Id));
        SettingsStore store = new SettingsStore();
        bed.Pages.Capture(store);
        Assert.False(bed.Pages.Restore(store));
    }

    [Fact]
    public void SaveSaysHowItWentAndPersistsTheLiveAssetEdits()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_save");
        PagesTestPage page = (PagesTestPage)bed.Pages!.Open(bed.One)!;
        page.MarkDirty();
        bed.Pages.Save(page);
        Assert.Equal(1, page.Saves);
        Assert.Equal("Saved 'One'.", bed.LastSaid);

        page.FailSave = true;
        bed.Pages.Save(page);
        Assert.Equal("Save FAILED (see Console).", bed.LastSaid);

        // What the page's tools edited live goes with its save; a failed persist fails the save.
        int persisted = 0;
        bed.Context.RegisterAssetEdit(page.Commands, bed.Two.Id, db =>
        {
            persisted++;
            return Result.Ok;
        });

        page.FailSave = false;
        bed.Pages.Save(page);
        Assert.Equal(1, persisted);
        Assert.False(bed.Context.HasPendingAssetEdits(page.Commands));
        Assert.Equal("Saved 'One'.", bed.LastSaid);

        bed.Context.RegisterAssetEdit(page.Commands, bed.Two.Id,
            db => Result.Fail(ErrorCode.Unknown));
        bed.Pages.Save(page);
        Assert.Equal("Save FAILED (see Console).", bed.LastSaid);
    }

    [Fact]
    public void EachFrameRunsTheClosesThenEveryPagesHooks()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_frame");
        UIEditorPage? one = bed.Pages!.Open(bed.One);
        Assert.NotNull(bed.Pages.Open(bed.Two));
        bed.Pages.Update(null!, 0.016f);
        Assert.Equal(2, bed.Counts.Updates);

        FrameContext frame = default;
        bed.Pages.Render(null!, ref frame);
        Assert.Equal(2, bed.Counts.Renders);
        bed.Pages.AfterSceneRender(null!, ref frame);
        Assert.Equal(2, bed.Counts.Overlays);

        // A close asked for runs in the frame's update, before the hooks; once, however often
        // asked.
        bed.Pages.Close(one!);
        bed.Pages.Close(one!);
        bed.Pages.Update(null!, 0.016f);
        Assert.Equal(1, bed.Pages.Count);
        Assert.Equal(1, bed.Counts.Closed);
        Assert.Equal(3, bed.Counts.Updates);
    }

    [Fact]
    public void CloseAllClosesEveryPageNowAndForgetsTheClosesAskedFor()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_closeall");
        UIEditorPage? one = bed.Pages!.Open(bed.One);
        Assert.NotNull(bed.Pages.Open(bed.Two));
        bed.Pages.Close(one!);
        bed.Pages.CloseAll();
        Assert.Equal(0, bed.Pages.Count);
        Assert.Equal(2, bed.Counts.Closed);
        Assert.Empty(bed.Context.OpenPages);
        Assert.Null(bed.Dock.Controller.Describe(PagesBed.PanelId(bed.One)));
        Assert.Null(bed.Dock.Controller.Describe(PagesBed.PanelId(bed.Two)));

        // The close asked for before is gone with its page.
        bed.Frame();
        Assert.Equal(2, bed.Counts.Closed);
    }

    /// What deletes an asset closes its pages at once without asking, one with unsaved changes
    /// too (said), a close asked for it forgotten; another asset's page stays, and with none
    /// open nothing closes.
    [Fact]
    public void AnAssetsPagesCloseAtOnceWithoutAskingForItsDelete()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_close_asset");
        UIEditorPage? one = bed.Pages!.Open(bed.One);
        Assert.NotNull(one);
        Assert.NotNull(bed.Pages.Open(bed.Two));
        one.MarkDirty();

        // Asked for, at the next frame.
        bed.Pages.Close(one);
        bed.Pages.CloseAssetNow(bed.One.Id);
        Assert.Equal(1, bed.Pages.Count);
        Assert.Equal(1, bed.Counts.Closed);
        Assert.Null(PagesBed.FindBox(bed.Root));
        Assert.Equal("Closed page had unsaved changes.", bed.Statuses[^1]);
        Assert.Null(bed.Dock.Controller.Describe(PagesBed.PanelId(bed.One)));
        Assert.NotNull(bed.Dock.Controller.Describe(PagesBed.PanelId(bed.Two)));

        // The close asked for went with it.
        bed.Frame();
        Assert.Equal(1, bed.Counts.Closed);

        // None open.
        bed.Pages.CloseAssetNow(bed.One.Id);
        Assert.Equal(1, bed.Pages.Count);
        Assert.Equal(1, bed.Counts.Closed);
        bed.Pages.CloseAll();
    }

    [Fact]
    public void ADirtyPageWithNowhereToAskStaysOpenClosingItWithoutAskingSaysItHadChanges()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_nodialog")
        {
            NoDialogs = true,
        };

        UIEditorPage page = bed.Pages!.Open(bed.One)!;
        page.MarkDirty();
        bed.Pages.RequestClose(page);
        bed.Frame();
        Assert.Null(PagesBed.FindBox(bed.Root));
        Assert.Equal(1, bed.Pages.Count);

        // An agent's close (page_close with discard) does not ask; the status says what went.
        bed.Pages.Close(page);
        Assert.Equal(1, bed.Pages.Count);
        bed.Frame();
        Assert.Equal(0, bed.Pages.Count);
        Assert.Equal("Closed page had unsaved changes.", bed.Statuses[^1]);
    }

    [Fact]
    public void AFailedSaveInTheQuestionKeepsThePageAnAnswerForAClosedPageDoesNothing()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_failedsave");
        PagesTestPage page = (PagesTestPage)bed.Pages!.Open(bed.One)!;
        page.MarkDirty();
        page.FailSave = true;

        MessageBox question = bed.Ask(page);
        Assert.True(PagesBed.ButtonNamed(question, "Save")!.HandleActivate());
        bed.Frame();
        Assert.Equal(1, bed.Pages.Count);
        Assert.Equal("Save FAILED (see Console) - the page stays open.", bed.LastSaid);

        // Asked, then closed by other means before the answer: the answer finds no page. Asked
        // again while it shows, one question stays.
        page.FailSave = false;
        question = bed.Ask(page);
        bed.Pages.RequestClose(page);
        Assert.Equal(1, PagesBed.OpenBoxes(bed.Root));
        bed.Pages.CloseAll();
        Assert.True(PagesBed.ButtonNamed(question, "Save")!.HandleActivate());
        Assert.Equal(1, bed.Counts.Closed);
        bed.Frame();
        Assert.Equal(0, bed.Pages.Count);
    }

    [Fact]
    public void ARestoreTellsItsProgressSkipsADeletedAssetAndKeepsAPlaceTheLayoutGave()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_restore");
        SettingsStore store = new SettingsStore();
        Guid gone = Guid.NewGuid();
        ProjectEditorSettings.CaptureOpenPages(store, [bed.One.Id, gone, bed.Two.Id],
            bed.Two.Id);

        // A restored layout placed One's panel beside Assets.
        string onePanel = PagesBed.PanelId(bed.One);
        DockNodeId assets = bed.Layout.StackOf(EditorDock.PanelAssets);
        Assert.True(bed.Dock.Controller.Edit(layout => layout.InsertTab(onePanel, assets)).Ok);

        List<string> heard = [];
        List<float> shares = [];
        Assert.True(bed.Pages!.Restore(store, (name, done) =>
        {
            heard.Add(name);
            shares.Add(done);
        }));

        Assert.Equal(2, bed.Pages.Count);
        Assert.Equal(2, heard.Count);
        Assert.Equal("One", heard[0]);
        Assert.Equal("Two", heard[1]);
        Assert.Equal(0.0f, shares[0]);
        Assert.True(System.Math.Abs(shares[1] - (2.0f / 3.0f)) < 0.0001f);

        // Where the layout kept it.
        Assert.Equal(assets, bed.Layout.StackOf(onePanel));
        Assert.Equal(bed.Layout.CentralStack, bed.Layout.StackOf(PagesBed.PanelId(bed.Two)));
        Assert.Equal(bed.Two.Id, bed.Context.ActivePage!.InstanceId);
    }

    [Fact]
    public void APageCooksWhatItLacksItsOwnAssetAndTheReferencesWithASource()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_cook", true);

        // No builder for its type and nothing unresolved: no cook.
        bed.Locked = true;
        Assert.NotNull(bed.Pages!.Open(bed.One));
        bed.Locked = false;
        Assert.True(bed.Cook!.IsIdle);

        // A reference to a deleted asset stays unresolved and asks for nothing.
        _ = bed.Resources!.Bind<PagesTestAsset>(Guid.NewGuid());
        bed.Locked = true;
        Assert.NotNull(bed.Pages.Open(bed.Two));
        bed.Locked = false;
        Assert.True(bed.Cook.IsIdle);
        bed.Pages.CloseAll();

        // One with a source does.
        _ = bed.Resources.Bind<PagesTestAsset>(bed.Two.Id);
        bed.Locked = true;
        Assert.NotNull(bed.Pages.Open(bed.One));
        bed.Locked = false;
        Assert.False(bed.Cook.IsIdle);
    }

    [Fact]
    public void APageOfATypeABuilderCooksIsCookedWhenItOpens()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_cookown", true);
        Instance? built = bed.Project.SourceDb.RootGroup.CreateInstance("Built",
            typeof(PagesTestBuiltAsset).FullName!);
        Assert.NotNull(built);
        bed.Locked = true;

        // PagesTestAsset's factory edits it.
        Assert.NotNull(bed.Pages!.Open(built));
        bed.Locked = false;

        // Never cooked: its cook asked for.
        Assert.False(bed.Cook!.IsIdle);
    }

    [Fact]
    public void ThePagesLetTheDockTheContextAndTheirQuestionGoWhenTheyGo()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_unwire");
        UIEditorPage one = bed.Pages!.Open(bed.One)!;
        Assert.NotNull(bed.Context.OnRevealPage);
        one.MarkDirty();
        _ = bed.Ask(one);

        bed.DropPages();
        Assert.Null(bed.Context.OnRevealPage);
        Assert.Null(PagesBed.FindBox(bed.Root));

        // The dock's active panel changing reaches no gone pages.
        bed.Dock.Controller.NoteFocused(bed.Layout.CentralStack);
        bed.Context.RevealPage(one);
        Assert.Same(one, bed.Context.ActivePage);
    }

    [Fact]
    public void TheUnsavedPagesGateGoesOnAtOnceWithNoneWithSomeItAsksCancelStaysTheOtherTwoGoOnSavingFirst()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_gate");
        Assert.True(bed.Gate(), "nothing unsaved: it went on now");
        Assert.Equal(1, bed.Proceeded);
        Assert.Null(PagesBed.FindBox(bed.Root));

        PagesTestPage one = (PagesTestPage)bed.Pages!.Open(bed.One)!;
        PagesTestPage two = (PagesTestPage)bed.Pages.Open(bed.Two)!;
        one.MarkDirty();
        two.MarkDirty();

        MessageBox question = bed.AskGate();
        Assert.Equal("Unsaved changes", question.Title);
        Assert.Equal("These have unsaved changes:\n    One\n    Two", question.Message);
        Assert.Equal(3, question.ButtonCount);
        Assert.Equal(DialogRole.Destructive, question.GetButtonRole(0));
        Assert.Equal(DialogRole.Cancel, question.GetButtonRole(1));
        Assert.Equal(DialogRole.Primary, question.GetButtonRole(2));
        Assert.NotNull(PagesBed.ButtonNamed(question, "Exit Without Saving"));
        Assert.NotNull(PagesBed.ButtonNamed(question, "Save All and Exit"));

        // Asked again while it shows (the window's close button under a modal): one question.
        Assert.False(bed.Gate());
        Assert.Equal(1, PagesBed.OpenBoxes(bed.Root));
        Assert.True(PagesBed.ButtonNamed(question, "Cancel")!.HandleActivate());
        Assert.Equal(1, bed.Proceeded);
        Assert.Equal(0, one.Saves);
        Assert.Equal(0, two.Saves);
        Assert.True(one.IsDirty);
        Assert.True(two.IsDirty);

        question = bed.AskGate();
        Assert.True(PagesBed.ButtonNamed(question, "Save All and Exit")!.HandleActivate());
        Assert.Equal(1, one.Saves);
        Assert.Equal(1, two.Saves);
        Assert.Equal(2, bed.Proceeded);

        one.MarkDirty();
        question = bed.AskGate();
        Assert.Equal("One has unsaved changes.", question.Message);
        Assert.True(PagesBed.ButtonNamed(question, "Exit Without Saving")!.HandleActivate());
        Assert.Equal(1, one.Saves);
        Assert.True(one.IsDirty);
        Assert.Equal(3, bed.Proceeded);

        // A save that fails stops it, the rest still tried.
        one.FailSave = true;
        two.MarkDirty();
        question = bed.AskGate();
        Assert.True(PagesBed.ButtonNamed(question, "Save All and Exit")!.HandleActivate());
        Assert.Equal(2, two.Saves);
        Assert.Equal(3, bed.Proceeded);
        Assert.Equal("Save FAILED (see Console) - nothing closed.", bed.LastSaid);

        // Nowhere to ask: the unsaved work stays, nothing goes on.
        bed.NoDialogs = true;
        Assert.False(bed.Gate());
        Assert.Null(PagesBed.FindBox(bed.Root));
        Assert.Equal(3, bed.Proceeded);
    }

    [Fact]
    public void SaveAsNamesANewAssetBesideThePagesAnEmptyOrTakenNameKeepsTheDialogOpenThePageAndItsPanelFollowTheNewAsset()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_saveas");
        PagesTestPage page = (PagesTestPage)bed.Pages!.Open(bed.One)!;
        Guid original = bed.One.Id;
        string originalPanel = PagesBed.PanelId(bed.One);

        bed.Pages.SaveAs(page);
        bed.Root.UpdateLayout();

        Window? window = PagesBed.FindWindow(bed.Root);
        Assert.NotNull(window);
        Assert.Equal("Save As", window.Title);

        Label prompt = (Label)window.FindElement("save-as-prompt")!;
        TextField name = (TextField)window.FindElement("save-as-name")!;
        Label error = (Label)window.FindElement("save-as-error")!;
        Button save = (Button)window.FindElement("save-as-save")!;
        Assert.Equal("A new asset beside 'One', named:", prompt.Text);
        Assert.Equal("One Copy", name.Text);

        name.Text = string.Empty;
        Assert.True(save.HandleActivate());
        Assert.True(window.IsOpen);
        Assert.Equal("Enter a name.", error.Text);

        // Taken.
        name.Text = "Two";
        Assert.True(save.HandleActivate());
        Assert.True(window.IsOpen);
        Assert.Equal("Two is already in Content.", error.Text);

        // Create Asset's rule, all of it.
        name.Text = "One/Two";
        Assert.True(save.HandleActivate());
        Assert.True(window.IsOpen);
        Assert.Equal("A name cannot hold /.", error.Text);
        Assert.Equal(0, page.Saves);
        Assert.Equal(original, page.InstanceId);

        name.Text = "One Again";
        Assert.True(save.HandleActivate());

        // Closed and let go.
        Assert.Null(PagesBed.FindWindow(bed.Root));

        Instance? made = bed.Project.SourceDb.RootGroup.GetInstance("One Again");
        Assert.NotNull(made);
        Assert.NotEqual(original, made.Id);
        Assert.Equal(bed.One.TypeName, made.TypeName);
        Assert.Equal(made.Id, page.InstanceId);
        Assert.Equal(1, page.Saves);
        Assert.Equal(made.Id, page.SavedInto);
        Assert.Equal("Saved as 'One Again'.", bed.LastSaid);
        Assert.NotNull(bed.Project.SourceDb.GetInstance(original));

        // Its panel by the new guid, the old one gone, the page's content in it.
        string madePanel = PagesBed.PanelId(made);
        Assert.NotEqual(Docking.NoDock, bed.Layout.StackOf(madePanel));
        Assert.Equal(Docking.NoDock, bed.Layout.StackOf(originalPanel));
        Assert.Null(bed.Dock.Controller.Describe(originalPanel));
        Assert.Equal(madePanel, bed.Pages.PanelOf(page));
        Assert.Same(page.Content, bed.Dock.Controller.Content(madePanel));
        Assert.Equal(1, bed.Pages.Count);
        Assert.Same(page, bed.Context.ActivePage);
        bed.Frame();
        Assert.Equal("One Again", bed.Dock.Controller.Describe(madePanel)!.Title);
    }

    [Fact]
    public void SaveAsSuggestsAFreeNameCancelMakesNothingEnterCommitsAndAPageWithNoAssetOrClosedUnderItSavesNothing()
    {
        using PagesBed bed = new PagesBed("scratch_editor_pages_saveas_edges");
        string type = typeof(PagesTestAsset).FullName!;
        Assert.NotNull(bed.Project.SourceDb.RootGroup.CreateInstance("One Copy", type));

        PagesTestPage page = (PagesTestPage)bed.Pages!.Open(bed.One)!;
        bed.Pages.SaveAs(page);
        bed.Root.UpdateLayout();

        Window? window = PagesBed.FindWindow(bed.Root);
        Assert.NotNull(window);
        Assert.Equal("One Copy Copy",
            ((TextField)window.FindElement("save-as-name")!).Text);

        // Asked again while it shows: one dialog.
        bed.Pages.SaveAs(page);
        Assert.Equal(1, PagesBed.OpenWindows(bed.Root));
        Assert.True(((Button)window.FindElement("save-as-cancel")!).HandleActivate());
        Assert.False(window.IsOpen);
        Assert.Null(bed.Project.SourceDb.RootGroup.GetInstance("One Copy Copy"));
        Assert.Equal(0, page.Saves);
        Assert.Equal(bed.One.Id, page.InstanceId);

        // Enter in the name commits as Save does.
        bed.Pages.SaveAs(page);
        bed.Root.UpdateLayout();
        window = PagesBed.FindWindow(bed.Root);
        Assert.NotNull(window);

        TextField name = (TextField)window.FindElement("save-as-name")!;
        Assert.Same(name, bed.Root.EventDispatcher.FocusNode);
        name.Text = "By Enter";
        _ = bed.Root.EventDispatcher.InjectKeyDown((uint)KeyCode.Return, 0);
        Assert.False(window.IsOpen);

        Instance? byEnter = bed.Project.SourceDb.RootGroup.GetInstance("By Enter");
        Assert.NotNull(byEnter);
        Assert.Equal(byEnter.Id, page.InstanceId);
        Assert.Equal(1, page.Saves);

        // The page closed while the dialog shows: the dialog goes, nothing made.
        bed.Pages.SaveAs(page);
        bed.Root.UpdateLayout();
        window = PagesBed.FindWindow(bed.Root);
        Assert.NotNull(window);
        bed.Pages.CloseAll();
        ((TextField)window.FindElement("save-as-name")!).Text = "Too Late";
        Assert.True(((Button)window.FindElement("save-as-save")!).HandleActivate());
        Assert.False(window.IsOpen);
        Assert.Null(bed.Project.SourceDb.RootGroup.GetInstance("Too Late"));

        // A page with no source asset says so; with nowhere to show it, no dialog.
        PagesTestPage loose = new PagesTestPage("Loose", null);
        bed.Pages.SaveAs(loose);
        Assert.Equal("This page has no source asset to copy.", bed.LastSaid);
        Assert.Null(PagesBed.FindWindow(bed.Root));

        UIEditorPage two = bed.Pages.Open(bed.Two)!;
        bed.NoDialogs = true;
        bed.Pages.SaveAs(two);
        Assert.Null(PagesBed.FindWindow(bed.Root));
    }

    [Fact]
    public void AUsersOpenGoesFirstToAnEditorThatClaimsTheAssetElseItsPageOpens()
    {
        using PagesBed bed = new PagesBed("scratch_pages_open_for_user");
        List<Guid> claimed = [];
        Guid two = bed.Two.Id;
        ulong interceptor = bed.Context.AddOpenAssetInterceptor(instance =>
        {
            if (instance.Id != two)
            {
                return false;
            }

            claimed.Add(instance.Id);
            return true;
        });

        Assert.True(bed.Pages!.OpenForUser(bed.Two.Id));
        Assert.Single(claimed);

        // Taken: no page.
        Assert.Equal(0, bed.Pages.Count);
        Assert.True(bed.Pages.OpenForUser(bed.One.Id));

        // Not claimed: its page.
        Assert.Equal(1, bed.Pages.Count);

        // No such asset.
        Assert.False(bed.Pages.OpenForUser(Guid.NewGuid()));
        bed.Context.RemoveOpenAssetInterceptor(interceptor);

        // A page open (MCP's page_open, a restore) is never claimed.
        Assert.NotNull(bed.Pages.Open(bed.Two));
    }
}
