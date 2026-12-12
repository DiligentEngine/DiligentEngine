using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Resource;
using Diligent.Runtime.Client;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App;

/// What an EditorPages works over. The services are borrowed for its life; the delegates are its
/// own.
public sealed class EditorPagesServices
{
    public EditorContext? Context;

    public EditorDock? Dock;

    /// Null: a page's missing products are not cooked.
    public EditorCookService? Cook;

    /// The open project (its sources name the pages' assets); unset or null: none.
    public Func<EditorProject?>? Project;

    /// The project's resources (unresolved references cook with the page); unset or null: none.
    public Func<ResourceManager?>? Resources;

    /// Where its dialogs show; unset or null: none shows (a dirty page then stays open).
    public Func<SceneRoot?>? DialogRoot;

    /// A dialog's markup by its path under the data root (Save As's); unset, or null back: no
    /// dialog.
    public Func<string, Node?>? LoadMarkup;
}

/// The open pages in the dock. A page is a panel of its own, by its asset's guid (a Game tab by its
/// play id: `game-page`, `game-page-1`, ...), the ids a saved layout and the MCP layout tools name;
/// it opens in the central stack, or where a restored layout kept its place. Its tab says its
/// asset's name, a ` *` and the `dirty` class while it has unsaved changes, and the `active` class
/// on the page the editor acts on (Save, the inspector): the chosen tab of the stack the focus was
/// last in. Closing a page with unsaved changes asks first (Save, Discard, Cancel); a close always
/// runs at the next frame, never inside the event that asked for it, and takes the page's panel with
/// it. The open pages and the active one are saved with the project and reopen with it. Before an
/// exit (or a project's close) the unsaved pages are asked about as one: save them all, cancel, or
/// go on without saving. Save As writes a page into a new asset beside its own, named in a dialog of
/// its own markup (Data/Editor/SaveAs.xml); the page edits the new asset after.
public sealed class EditorPages
{
    /// Save As's dialog, under the data root.
    public const string SaveAsPath = "Editor/SaveAs.xml";

    private const float SaveAsWidth = 420.0f;

    private const float SaveAsHeight = 200.0f;

    private readonly EditorPagesServices m_services;

    private readonly List<OpenPage> m_open = [];

    /// Closes asked for, run at the next frame.
    private readonly List<EditorPage> m_closing = [];

    /// The primary Game tab.
    private UIEditorPage? m_gamePage;

    /// The Game tabs beside it, ever.
    private uint m_gamePages;

    /// The last unsaved-changes question: its answer's event runs on the question after its close.
    /// One at a time: it is modal, so only code could ask a second while it is open.
    private MessageBox? m_asking;

    /// The last Save As dialog: its buttons close it from inside their own click. One at a time, as
    /// the questions.
    private Window? m_savingAs;

    /// The dock's active panel and the context's reveal come to it until it goes.
    public EditorPages(EditorPagesServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
        m_services.Dock!.Controller.SetOnActiveChanged(NoteActivePanel);
        m_services.Context!.OnRevealPage = Reveal;
    }

    public int Count => m_open.Count;

    /// How many pages have unsaved changes, or hold unsaved work of their own (a clip).
    public int DirtyCount
    {
        get
        {
            int count = 0;
            foreach (OpenPage open in m_open)
            {
                if (open.Page.HasUnsavedWork)
                {
                    ++count;
                }
            }

            return count;
        }
    }

    private ContentDatabase? Sources => m_services.Project?.Invoke()?.SourceDb;

    /// The panel id of an asset's page: its guid, as the dock's persistence ids were (a saved
    /// layout's places carry over).
    public static string PanelIdOf(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    /// Opens (or brings forward) the page for `instance`; null, said to the user, when no page edits
    /// its type.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public UIEditorPage? Open(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        EditorContext context = m_services.Context!;
        int before = context.OpenPages.Count;
        EditorPage? page = context.OpenPage(instance);
        if (page == null)
        {
            // The toast stays short; the log carries what identifies it, since an unresolvable type
            // is a retired or unregistered identity and its spelling is the clue.
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: no editor page for asset '{instance.Name}', stored type '{instance.TypeName}', guid {instance.Id} (unknown type name, or no page factory registered)");
            context.Notify(NoticeKind.Warning, "No editor registered for this asset type.");
            return null;
        }

        // Every factory in this application makes a UIEditorPage (UIEditorPage's contract); one that
        // broke it has nowhere to show, so it does not stay open unseen.
        if (page is not UIEditorPage uiPage)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: the page factory for '{instance.TypeName}' made a page that is not a UIEditorPage");
            context.ClosePage(page);
            return null;
        }

        if (context.OpenPages.Count == before)
        {
            // Open already: its tab to front.
            Reveal(uiPage);
            return uiPage;
        }

        Dock(uiPage, PanelIdOf(instance.Id));
        CookMissing(instance);
        return uiPage;
    }

    /// A user's open of the source asset `id` (the browser's, a slot's Open): an editor that claims
    /// it takes it first (the scene page on screen takes a property animation clip into its panel);
    /// else its page opens. False when nothing took it.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public bool OpenForUser(Guid id)
    {
        ContentDatabase? sources = Sources;
        Instance? instance = sources?.GetInstance(id);
        if (instance == null)
        {
            return false;
        }

        if ((m_services.Context != null) && m_services.Context.TryInterceptOpenAsset(instance))
        {
            return true;
        }

        return Open(instance) != null;
    }

    /// Opens (or brings forward) the page for the source asset `id`; null when there is none.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public UIEditorPage? Open(Guid id)
    {
        Instance? instance = Sources?.GetInstance(id);
        return (instance != null) ? Open(instance) : null;
    }

    /// Opens (or brings forward) a page showing `file`, a file on disk that is no asset, as plain
    /// text (a script project's file in the Code folder).
    public UIEditorPage OpenFile(string file)
    {
        string panel = string.Create(CultureInfo.InvariantCulture, $"file:{file}");
        foreach (OpenPage open in m_open)
        {
            if ((open.Panel == panel) && !m_closing.Contains(open.Page))
            {
                Reveal(open.Page);
                return open.Page;
            }
        }

        TextFilePage page = new TextFilePage(file);
        _ = m_services.Context!.AdoptPage(page);
        Dock(page, panel);
        return page;
    }

    /// The Game tab (`newInstance`: another one beside it, with an application run of its own), made
    /// through the context's GamePageFactory, the seam the play library registers.
    public void OpenGame(bool newInstance)
    {
        EditorContext context = m_services.Context!;
        if (!newInstance && (m_gamePage != null))
        {
            Reveal(m_gamePage);
            return;
        }

        if (context.GamePageFactory == null)
        {
            context.Notify(NoticeKind.Info, "No game page registered in this build.");
            return;
        }

        string id = newInstance
            ? string.Create(CultureInfo.InvariantCulture, $"game-page-{m_gamePages + 1}")
            : "game-page";
        EditorPage? made = context.GamePageFactory(newInstance, id);
        if (made is not UIEditorPage page)
        {
            // None, or one with nowhere to show.
            return;
        }

        _ = context.AdoptPage(page);
        if (newInstance)
        {
            ++m_gamePages;
        }
        else
        {
            m_gamePage = page;
        }

        Dock(page, id);
    }

    /// Closes a page as its tab does: one with unsaved changes asks first.
    public void RequestClose(EditorPage page)
    {
        int index = IndexOf(page);
        if (index >= 0)
        {
            _ = m_services.Dock!.Controller.Close(m_open[index].Panel);
        }
    }

    /// Closes a page for good at the next frame, without asking (a deleted asset's, an agent's).
    public void Close(EditorPage page)
    {
        if ((IndexOf(page) >= 0) && !m_closing.Contains(page))
        {
            m_closing.Add(page);
        }
    }

    /// Closes every page editing `asset` now, without asking: what deletes the asset calls it before
    /// the instance goes, outside an event's dispatch. A close asked for one of them is forgotten
    /// with it.
    public void CloseAssetNow(Guid asset)
    {
        List<EditorPage> pages = [];
        foreach (OpenPage open in m_open)
        {
            if (open.Page.InstanceId == asset)
            {
                pages.Add(open.Page);
            }
        }

        foreach (EditorPage page in pages)
        {
            _ = m_closing.Remove(page);
            CloseNow(page);
        }
    }

    /// Closes every page now (the project closing): their resources go while the device lives.
    public void CloseAll()
    {
        m_closing.Clear();
        while (m_open.Count > 0)
        {
            CloseNow(m_open[^1].Page);
        }
    }

    /// Saves a page, with what its tools edited live in other assets (a terrain's heights).
    public void Save(EditorPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        EditorContext context = m_services.Context!;

        // A page whose file went on disk writes it back.
        if (context.SavePage(page).IsOk)
        {
            context.Notify(NoticeKind.Success, string.Create(CultureInfo.InvariantCulture,
                $"Saved '{page.Title}'."));
        }
        else
        {
            context.Notify(NoticeKind.Error, "Save FAILED (see Console).");
        }
    }

    /// The unsaved pages, before `proceed` (an exit; a project's close): with none it runs now; else
    /// the user is asked to save them all, keep working, or go on without saving, the verbs the
    /// caller's (`saveVerb` "Save All and Exit", `discardVerb` "Exit Without Saving"), and it runs
    /// only when they chose to go on and every page saved. With nowhere to ask, or a question showing
    /// already, the unsaved work stays and nothing runs. Answers whether it ran now.
    public bool ConfirmUnsavedThen(string saveVerb, string discardVerb, System.Action proceed)
    {
        ArgumentNullException.ThrowIfNull(proceed);
        if (DirtyCount == 0)
        {
            proceed();
            return true;
        }

        SceneRoot? root = m_services.DialogRoot?.Invoke();
        if ((root == null) || ((m_asking != null) && m_asking.IsOpen))
        {
            // Nothing to ask over, or asking already: the unsaved work stays.
            return false;
        }

        MessageBox question = new MessageBox();
        m_asking = question;

        // Each named, as the page's tab and its panels name them (a count says nothing of where).
        List<string> lines = [];
        foreach (OpenPage open in m_open)
        {
            UnsavedLines(open.Page, lines);
        }

        question.Configure("Unsaved changes", UnsavedText(lines), MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton(discardVerb, "discard", DialogRole.Destructive);
        _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
        _ = question.AddButton(saveVerb, "save", DialogRole.Primary);
        _ = question.AddEventListener(EventType.Changed,
            e => AnsweredUnsaved(question.ResultName, proceed));
        question.OpenModal(root);
        return false;
    }

    /// Saves every page with unsaved changes; false when one failed (the rest still tried).
    public bool SaveAll()
    {
        bool all = true;
        foreach (OpenPage open in m_open)
        {
            if (open.Page.IsDirty && m_services.Context!.SavePage(open.Page).IsError)
            {
                all = false;
            }

            if (open.Page.HasUnsavedWork && open.Page.SaveBesides().IsError)
            {
                // A clip its panel edits.
                all = false;
            }
        }

        return all;
    }

    /// Save As: the page's content into a new asset beside its own, named in a dialog (a name
    /// AssetNames refuses keeps the dialog open, saying why under the field); the page edits the new
    /// asset after, its panel by the new guid. Nothing with nowhere to show the dialog, or with one
    /// open already.
    public void SaveAs(EditorPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        ContentDatabase? sources = Sources;
        Instance? original = (page.InstanceId != Guid.Empty)
            ? sources?.GetInstance(page.InstanceId)
            : null;
        if (original == null)
        {
            m_services.Context!.Notify(NoticeKind.Warning,
                "This page has no source asset to copy.");
            return;
        }

        SceneRoot? root = m_services.DialogRoot?.Invoke();
        if ((root == null) || ((m_savingAs != null) && m_savingAs.IsOpen))
        {
            return;
        }

        Node? body = m_services.LoadMarkup?.Invoke(SaveAsPath);
        if (body == null)
        {
            return;
        }

        Label? error = body.FindElement("save-as-error") as Label;
        Button? cancel = body.FindElement("save-as-cancel") as Button;

        if ((body.FindElement("save-as-name") is not TextField name)
            || (body.FindElement("save-as-save") is not Button save))
        {
            return;
        }

        Group group = original.OwningGroup!;
        StringBuilder suggested = new StringBuilder(string.Create(CultureInfo.InvariantCulture,
            $"{original.Name} Copy"));
        while (group.GetInstance(suggested.ToString()) != null)
        {
            _ = suggested.Append(" Copy");
        }

        if (body.FindElement("save-as-prompt") is Label prompt)
        {
            prompt.Text = string.Create(CultureInfo.InvariantCulture,
                $"A new asset beside '{original.Name}', named:");
        }

        name.Text = suggested.ToString();

        Window window = new Window
        {
            Title = "Save As",
            Size = new Float2(SaveAsWidth, SaveAsHeight),
        };
        m_savingAs = window;
        window.AddClass("save-as-window");
        window.Content.AddChild(body);

        // The page by its asset's guid: it may close, or its asset go, while the dialog shows.
        Guid pageId = page.InstanceId;
        save.SetOnClick(() => CommitSaveAs(pageId, name, error));
        name.SetOnSubmit(text => CommitSaveAs(pageId, name, error));
        cancel?.SetOnClick(window.Close);
        window.OpenModal(root);
        _ = name.FocusElement();
        name.SelectAll();
    }

    /// One frame, after the GUI laid out (viewport rects are current): Tick, then each page's frame
    /// hook.
    public void Update(IApplicationHost host, float dt)
    {
        Tick();
        foreach (OpenPage open in m_open)
        {
            open.Page.OnUpdate(host, dt);
        }
    }

    /// The closes asked for run, and the tabs say each page's name, unsaved mark and active mark.
    public void Tick()
    {
        RunCloses();
        SyncTabs();
    }

    /// Each page's offscreen content, inside the scene renderer's bracket.
    public void Render(IApplicationHost host, ref FrameContext frame)
    {
        foreach (OpenPage open in m_open)
        {
            open.Page.OnRenderWindow(host, ref frame);
        }
    }

    /// Each page's overlays on the composed targets (the Game tab's screen-tier UI), after the
    /// bracket.
    public void AfterSceneRender(IApplicationHost host, ref FrameContext frame)
    {
        foreach (OpenPage open in m_open)
        {
            open.Page.OnAfterSceneRender(host, ref frame);
        }
    }

    /// The open pages with an asset, and the active one, into the store.
    public void Capture(SettingsStore store)
    {
        List<Guid> pages = [];
        Guid active = Guid.Empty;
        foreach (OpenPage open in m_open)
        {
            if (open.Page.InstanceId == Guid.Empty)
            {
                // A Game tab: nothing to reopen.
                continue;
            }

            pages.Add(open.Page.InstanceId);
            if (ReferenceEquals(m_services.Context!.ActivePage, open.Page))
            {
                active = open.Page.InstanceId;
            }
        }

        ProjectEditorSettings.CaptureOpenPages(store,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(pages), active);
    }

    /// The store's open pages opened again (`progress` hears each, its name and the share done
    /// before it: the splash), the active one active. False when none were saved (a project's first
    /// open: the caller opens the default scene).
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public bool Restore(SettingsStore store, System.Action<string, float>? progress = null)
    {
        ContentDatabase? sources = Sources;
        if (sources == null)
        {
            return false;
        }

        List<Guid> pages = [];
        if (ProjectEditorSettings.ApplyOpenPages(store, pages, out Guid active).IsError)
        {
            return false;
        }

        UIEditorPage? toActivate = null;
        for (int i = 0; i < pages.Count; i++)
        {
            Instance? instance = sources.GetInstance(pages[i]);
            if (instance == null)
            {
                // Deleted since.
                continue;
            }

            progress?.Invoke(instance.Name, (float)i / pages.Count);
            UIEditorPage? page = Open(instance);
            if ((page != null) && (pages[i] == active))
            {
                toActivate = page;
            }
        }

        if (toActivate != null)
        {
            Reveal(toActivate);
        }

        return true;
    }

    /// Brings a page's tab to front (a background tab's viewport never renders) and makes it the
    /// active page.
    public void Reveal(EditorPage page)
    {
        int index = IndexOf(page);
        if (index < 0)
        {
            return;
        }

        string panel = m_open[index].Panel;
        _ = m_services.Dock!.Controller.Edit(layout => layout.Activate(panel));
        m_services.Context!.SetActivePage(page);
    }

    /// The panel id a page is docked by; null for a page not open here.
    public string? PanelOf(EditorPage page)
    {
        int index = IndexOf(page);
        return (index >= 0) ? m_open[index].Panel : null;
    }

    /// What the Beef's destructor did: the dock's hook and the context's reveal given back, and an
    /// open question or Save As closed, since they would answer into a gone EditorPages.
    public void Detach()
    {
        m_services.Dock!.Controller.SetOnActiveChanged(null);
        m_services.Context!.OnRevealPage = null;
        if ((m_asking != null) && m_asking.IsOpen)
        {
            m_asking.Close();
        }

        if ((m_savingAs != null) && m_savingAs.IsOpen)
        {
            m_savingAs.Close();
        }
    }

    /// What is unsaved on `page`, a line each: its own changes by its name ("Level1"), the work it
    /// holds besides with its name ("The clip 'Bounce', in Level1").
    private static void UnsavedLines(EditorPage page, List<string> outLines)
    {
        if (page.IsDirty)
        {
            outLines.Add(page.Title);
        }

        List<string> besides = [];
        page.ListUnsavedBesides(besides);
        foreach (string work in besides)
        {
            outLines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{work}, in {page.Title}"));
        }
    }

    /// The prompt's words for `lines`: one in a sentence, several listed.
    private static string UnsavedText(List<string> lines)
    {
        if (lines.Count == 1)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{lines[0]} has unsaved changes.");
        }

        StringBuilder text = new StringBuilder("These have unsaved changes:");
        foreach (string line in lines)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"\n    {line}");
        }

        return text.ToString();
    }

    /// A page's panel: its content the page's, closing it asks the page.
    private void Dock(UIEditorPage page, string panel)
    {
        DockController dock = m_services.Dock!.Controller;
        if (dock.Describe(panel) != null)
        {
            // A page closed this frame, open again.
            _ = dock.Unregister(panel);
        }

        m_open.Add(new OpenPage(page, panel));
        DockPanelDescription description = new DockPanelDescription
        {
            Id = panel,
            Title = page.Title,
            Close = DockClosePolicy.Destroy,

            // The page holds its content.
            Factory = () => page.Content,

            // Closing always comes back here: the page asks (unsaved changes) and goes at the next
            // frame, its panel with it.
            CanClose = () =>
            {
                AskToClose(page);
                return false;
            },
        };
        description.Default = new DockDefault(panel, true, DockSide.Start, 0.0f);
        _ = dock.Register(description);
        if (dock.Layout.StackOf(panel) == Docking.NoDock)
        {
            // Else a restored layout placed it.
            _ = dock.Show(panel);
        }

        Reveal(page);
    }

    private void AskToClose(UIEditorPage page)
    {
        if (!page.HasUnsavedWork)
        {
            Close(page);
            return;
        }

        SceneRoot? root = m_services.DialogRoot?.Invoke();
        if (root == null)
        {
            // Nothing to ask over: it stays open.
            return;
        }

        if ((m_asking != null) && m_asking.IsOpen)
        {
            // Asking already.
            return;
        }

        MessageBox question = new MessageBox();
        m_asking = question;

        // What is unsaved, each named: the page's own changes, the work it holds besides (a clip).
        List<string> lines = [];
        UnsavedLines(page, lines);
        question.Configure("Unsaved changes", UnsavedText(lines), MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton("Discard", "discard", DialogRole.Destructive);
        _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
        _ = question.AddButton("Save", "save", DialogRole.Primary);
        _ = question.AddEventListener(EventType.Changed,
            e => Answered(page, question.ResultName));
        question.OpenModal(root);
    }

    private void Answered(UIEditorPage page, string answer)
    {
        if (IndexOf(page) < 0)
        {
            // Closed meanwhile.
            return;
        }

        if (answer == "save")
        {
            if ((page.IsDirty && m_services.Context!.SavePage(page).IsError)
                || page.SaveBesides().IsError)
            {
                m_services.Context!.Notify(NoticeKind.Error,
                    "Save FAILED (see Console) - the page stays open.");
                return;
            }

            Close(page);
        }
        else if (answer == "discard")
        {
            Close(page);
        }
    }

    /// The unsaved-pages question answered: discard goes on, save goes on once every page saved,
    /// cancel (or the box closed) stays.
    private void AnsweredUnsaved(string answer, System.Action proceed)
    {
        if (answer == "discard")
        {
            proceed();
        }
        else if (answer == "save")
        {
            if (SaveAll())
            {
                proceed();
            }
            else
            {
                m_services.Context!.Notify(NoticeKind.Error,
                    "Save FAILED (see Console) - nothing closed.");
            }
        }
    }

    /// Save As's Save (or Enter in the name): a name AssetNames refuses (empty or taken among them)
    /// is refused under the field, the dialog kept for the retry; else the page saves into the new
    /// asset and the dialog goes.
    private void CommitSaveAs(Guid pageId, TextField name, Label? error)
    {
        Instance? original = Sources?.GetInstance(pageId);
        if (original == null)
        {
            // Its asset gone meanwhile: nothing to save beside.
            m_savingAs!.Close();
            return;
        }

        Group group = original.OwningGroup!;
        string newName = name.Text;

        // The rule Create Asset keeps.
        StringBuilder why = new StringBuilder();
        AssetNames.Refusal(group, newName, why);
        if (why.Length > 0)
        {
            if (error != null)
            {
                error.Text = why.ToString();
            }

            // The dialog stays for the retry.
            return;
        }

        SaveAsNamed(pageId, group, newName);
        m_savingAs!.Close();
    }

    /// The page `pageId` (if still open) saved into a new asset `newName` in `group`, as the pages
    /// write one: the instance made by the original's stored type name, the page rebound to it
    /// (OnSavedAs), its panel by the new guid, then its Save.
    private void SaveAsNamed(Guid pageId, Group group, string newName)
    {
        EditorContext context = m_services.Context!;
        Instance? original = Sources?.GetInstance(pageId);
        int index = -1;
        for (int i = 0; i < m_open.Count; i++)
        {
            if (m_open[i].Page.InstanceId == pageId)
            {
                index = i;
            }
        }

        if ((index < 0) || (original == null))
        {
            // Closed meanwhile.
            return;
        }

        UIEditorPage target = m_open[index].Page;

        // CreateInstance hands back whatever holds a taken name, and the save below would write over
        // it: the dialog refuses one, and this holds the same rule for any caller.
        StringBuilder why = new StringBuilder();
        AssetNames.Refusal(group, newName, why);
        if (why.Length > 0)
        {
            context.Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                $"Not saved: {why}"));
            return;
        }

        Instance? fresh = group.CreateInstance(newName, original.TypeName);
        if (fresh == null)
        {
            context.Notify(NoticeKind.Error, "Not saved: the new asset could not be made.");
            return;
        }

        target.OnSavedAs(fresh);

        // The page's panel follows its new asset: the old one goes, one by the new guid comes.
        string oldPanel = m_open[index].Panel;
        m_open.RemoveAt(index);
        _ = m_services.Dock!.Controller.Unregister(oldPanel);
        Dock(target, PanelIdOf(fresh.Id));
        if (target.Save().IsOk)
        {
            context.Notify(NoticeKind.Success, string.Create(CultureInfo.InvariantCulture,
                $"Saved as '{fresh.Name}'."));
        }
        else
        {
            context.Notify(NoticeKind.Error, "Save As FAILED (see Console).");
        }
    }

    private void RunCloses()
    {
        if (m_closing.Count == 0)
        {
            return;
        }

        // A page's close may ask for another's: that one runs at the frame after.
        List<EditorPage> closing = [.. m_closing];
        m_closing.Clear();
        foreach (EditorPage page in closing)
        {
            CloseNow(page);
        }
    }

    private void CloseNow(EditorPage page)
    {
        int index = IndexOf(page);
        if (index < 0)
        {
            return;
        }

        string panel = m_open[index].Panel;
        UIEditorPage uiPage = m_open[index].Page;
        m_open.RemoveAt(index);
        if (ReferenceEquals(uiPage, m_gamePage))
        {
            m_gamePage = null;
        }

        if (uiPage.IsDirty)
        {
            // Its changes are gone.
            m_services.Context!.SetStatus("Closed page had unsaved changes.");
        }

        // Its content out of the GUI first.
        _ = m_services.Dock!.Controller.Unregister(panel);

        // Its resources while the device and window live.
        uiPage.OnClose();

        // Destroys it.
        m_services.Context!.ClosePage(uiPage);
    }

    private void SyncTabs()
    {
        ContentDatabase? sources = Sources;
        DockController dock = m_services.Dock!.Controller;
        EditorPage? active = m_services.Context!.ActivePage;
        foreach (OpenPage open in m_open)
        {
            // The live asset's name: a rename elsewhere would leave the tab stale.
            Instance? instance = (open.Page.InstanceId != Guid.Empty)
                ? sources?.GetInstance(open.Page.InstanceId)
                : null;
            bool dirty = open.Page.IsDirty;
            string title = (instance != null) ? instance.Name : open.Page.Title;
            if (dirty)
            {
                title += " *";
            }

            _ = dock.SetTitle(open.Panel, title);
            bool isActive = ReferenceEquals(open.Page, active);
            string classes = (dirty && isActive)
                ? "dirty active"
                : dirty ? "dirty" : isActive ? "active" : string.Empty;
            _ = dock.SetTabClasses(open.Panel, classes);
        }
    }

    /// The dock's active panel changed: a page's makes it the active page; another panel's (Assets,
    /// the Console) leaves the active page as it was.
    private void NoteActivePanel(string panel)
    {
        foreach (OpenPage open in m_open)
        {
            if (open.Panel == panel)
            {
                m_services.Context!.SetActivePage(open.Page);
                return;
            }
        }
    }

    /// Its uncooked dependencies cook without a step of the user's: every resource requested in the
    /// page's resolve with no product, and the page's own asset when its cook is missing or failed.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void CookMissing(Instance instance)
    {
        EditorCookService? cook = m_services.Cook;
        if (cook == null)
        {
            return;
        }

        ContentDatabase? sources = Sources;
        List<Guid> roots = [];
        ResourceManager? resources = m_services.Resources?.Invoke();
        if (resources != null)
        {
            List<Guid> unresolved = [];
            resources.CollectUnresolved(unresolved);

            // Only ids with a live source can cook: a reference to a deleted asset stays unresolved,
            // and must not ask for a cook on every open.
            foreach (Guid id in unresolved)
            {
                if (sources?.GetInstance(id) != null)
                {
                    roots.Add(id);
                }
            }

            // The binds that found no product logged nothing each (the resource manager is told they
            // wait for the cook): one line says it, for the page.
            if (roots.Count > 0)
            {
                GlobalLogger.Log(LogLevel.Information,
                    $"Editor: '{instance.Name}': {roots.Count} referenced assets wait for the cook");
            }
        }

        CookBadge badge = cook.BadgeFor(instance);
        if ((badge == CookBadge.Missing) || (badge == CookBadge.Failed))
        {
            roots.Add(instance.Id);
        }

        if (roots.Count > 0)
        {
            cook.RequestCookFor([.. roots], false);
        }
    }

    private int IndexOf(EditorPage page)
    {
        for (int i = 0; i < m_open.Count; i++)
        {
            if (ReferenceEquals(m_open[i].Page, page))
            {
                return i;
            }
        }

        return -1;
    }

    private readonly struct OpenPage
    {
        public OpenPage(UIEditorPage page, string panel)
        {
            Page = page;
            Panel = panel;
        }

        /// The context owns it.
        public UIEditorPage Page { get; }

        /// Its panel's id.
        public string Panel { get; }
    }
}
