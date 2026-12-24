using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Editor.Scene;
using Diligent.GUI;
using Diligent.Run;
using Diligent.Runtime.Client;
using Diligent.Scenes;

namespace Dialogue;

/// A page over an asset that is a list of items, each edited apart. The items are a list beside the
/// grid, by name; the list's bar adds an item and removes the chosen one, and its search keeps the
/// items whose name holds the text. The grid shows the chosen item's fields from reflection, its
/// asset slots offering only assets of their kind. Every edit is one undo step; Save writes the
/// asset and requests a cook. The asset's own rows are not shown: the items are the asset.
///   * DialogueCastPage (the package's Data/Editor/Dialogue/CastPage.xml): a cast's speakers, by
///     id.
///   * DialogueAssetsPage (the package's Data/Editor/Dialogue/AssetsPage.xml): a dialogue assets
///     list's entries, by name.
public abstract class DialogueListPage : AssetObjectPage
{
    /// The grid's section the chosen item's rows are in.
    public const string ItemSection = "item";

    private readonly TreeModel m_model = new TreeModel();

    /// The item each list row stands for, by node id.
    private readonly List<int> m_rows = [];

    private readonly string m_itemTitle;

    /// The chosen item's rows.
    private FieldPropertySource? m_values;

    private int m_chosen = -1;

    /// Set while code makes a choice, so it is not taken as the user's.
    private bool m_showing;

    private string m_search = string.Empty;

    /// The markup's: the tree holds it.
    private TreeView? m_list;

    /// The page over `instance`, an asset of `assetType`, from the markup at `markupPath`; the
    /// chosen item's section is titled `title`. It takes `services`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches AssetObjectPage.AssetObjectPage, which reflects; see open question 6.")]
    protected DialogueListPage(EditorContext context, AssetPageServices services,
        Instance instance, Type assetType, string markupPath, string title)
        : base(context, services, instance, assetType, markupPath) => m_itemTitle = title;

    /// The item the grid shows (-1: none).
    public int Chosen => m_chosen;

    /// The chosen item's rows.
    public IPropertySource? ItemRows => m_values;

    /// The type of the asset's items.
    protected abstract Type ItemType { get; }

    protected abstract int ItemCount { get; }

    /// Chooses item `item` (-1: none): the grid shows it and the list selects it.
    public void Choose(int item)
    {
        m_chosen = item;
        Bind();
        ShowList();
    }

    /// Adds an item after the others and chooses it.
    public void Add()
    {
        if (AssetObject == null)
        {
            return;
        }

        EditWhole("edit_dialogue", AddItem);
        Choose(ItemCount - 1);
    }

    /// Removes the chosen item; false when none is chosen.
    public bool RemoveChosen()
    {
        if ((AssetObject == null) || (m_chosen < 0) || (m_chosen >= ItemCount))
        {
            return false;
        }

        int item = m_chosen;
        EditWhole("edit_dialogue", asset => RemoveItem(asset, item));
        return true;
    }

    /// Keeps the items whose name holds `text` (empty: every one).
    public void Search(string text)
    {
        m_search = text.Trim();
        ShowList();
    }

    /// The list's rows, one a line.
    public string List()
    {
        StringBuilder text = new StringBuilder();
        foreach (int item in m_rows)
        {
            if (text.Length != 0)
            {
                _ = text.Append('\n');
            }

            _ = text.Append(ItemLabel(item));
        }

        return text.ToString();
    }

    /// The first of `base`, `base_2`, `base_3`... that `taken` does not answer true for.
    protected static string FreeName(string stem, Func<string, bool> taken)
    {
        ArgumentNullException.ThrowIfNull(taken);

        if (!taken(stem))
        {
            return stem;
        }

        for (int n = 2; ; n++)
        {
            string name = string.Create(CultureInfo.InvariantCulture, $"{stem}_{n}");
            if (!taken(name))
            {
                return name;
            }
        }
    }

    /// Builds the list and binds the first item; a derived page's constructor calls it once its own
    /// state is set, since it asks the derived page.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches FieldPropertySource.FieldPropertySource, which reflects; see open question 6.")]
    protected void Start()
    {
        // The asset is its items: the grid shows the chosen one.
        HideAssetRows();
        m_list = Find<TreeView>("dialogue-list");
        Find<ButtonBase>("dialogue-add")?.SetOnClick(Add);
        Find<ButtonBase>("dialogue-remove")?.SetOnClick(() => RemoveChosen());
        Find<TextField>("dialogue-search")?.SetOnTextChanging(text => Search(text.ToString()));
        if (m_list != null)
        {
            m_list.Model = m_model;
            m_list.SetOnSelectionChanged(index =>
            {
                if (m_showing || !index.IsValid)
                {
                    return;
                }

                int node = (int)index.InternalId;
                if ((node >= 0) && (node < m_rows.Count))
                {
                    Choose(m_rows[node]);
                }
            });
        }

        // The chosen item's rows come from reflection, and each edit is one undo step. The item is
        // found again each time: the list moves as items come and go.
        m_values = new FieldPropertySource(ItemType, 1,
            _ => ItemAt(m_chosen),
            apply =>
            {
                int chosen = m_chosen;
                EditWhole("edit_dialogue", _ =>
                {
                    object? item = ItemAt(chosen);
                    if (item != null)
                    {
                        apply(0, item);
                    }
                });
            },
            Context.Resources);
        AddSection(ItemSection, m_itemTitle, m_values);
        Choose((ItemCount > 0) ? 0 : -1);
    }

    /// Item `item`; null when there is none.
    protected abstract object? ItemAt(int item);

    /// The item's name in the list.
    protected abstract string ItemLabel(int item);

    /// Adds a new item to the asset (inside an undo step).
    protected abstract void AddItem(ISerializable asset);

    /// Removes item `item` from the asset (inside an undo step).
    protected abstract void RemoveItem(ISerializable asset, int item);

    protected override void OnObjectChanged()
    {
        // A whole edit, or its undo: the chosen item may be gone, or may have moved.
        if (m_chosen >= ItemCount)
        {
            m_chosen = ItemCount - 1;
        }

        Bind();
        ShowList();
    }

    /// The tree lets go of its model and the grid of its source, which the Beef did in the page's
    /// destructor.
    public override void Detach()
    {
        if (m_list != null)
        {
            m_list.Model = null;
        }

        base.Detach();
    }

    // The item's rows read again (the field source finds the item through its resolver each time).
    private void Bind() => m_values?.Refresh();

    private void ShowList()
    {
        m_showing = true;
        m_model.Clear();
        m_rows.Clear();
        int chosen = -1;
        for (int i = 0; i < ItemCount; i++)
        {
            string label = ItemLabel(i);
            if ((m_search.Length != 0)
                && !label.Contains(m_search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int node = m_model.AddNode(TreeModel.Root, label);
            m_rows.Add(i);
            if (i == m_chosen)
            {
                chosen = node;
            }
        }

        if ((m_list != null) && (chosen >= 0))
        {
            m_list.SetSelectedIds([(ulong)chosen]);
        }

        m_showing = false;
    }
}

/// A cast's speakers, by id (and shown name). A new speaker is `speaker` (`speaker_2`, ...) with a
/// `neutral` mood.
public sealed class DialogueCastPage : DialogueListPage
{
    public const string MarkupPath = "Editor/Dialogue/CastPage.xml";

    /// It takes `services`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches DialogueListPage.DialogueListPage and DialogueListPage.Start, which reflect; see open question 6.")]
    public DialogueCastPage(EditorContext context, AssetPageServices services, Instance instance)
        : base(context, services, instance, typeof(DialogueCastAsset), MarkupPath, "Speaker") =>
        Start();

    protected override Type ItemType => typeof(DialogueSpeaker);

    protected override int ItemCount => ObjectAs<DialogueCastAsset>()?.Speakers.Count ?? 0;

    protected override object? ItemAt(int item)
    {
        DialogueCastAsset? cast = ObjectAs<DialogueCastAsset>();
        return ((cast != null) && (item >= 0) && (item < cast.Speakers.Count))
            ? cast.Speakers[item]
            : null;
    }

    protected override string ItemLabel(int item)
    {
        DialogueSpeaker speaker = ObjectAs<DialogueCastAsset>()!.Speakers[item];
        if ((speaker.ShownName.Length != 0) && (speaker.ShownName != speaker.Id))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{speaker.Id}   {speaker.ShownName}");
        }

        return speaker.Id;
    }

    protected override void AddItem(ISerializable asset)
    {
        List<DialogueSpeaker> speakers = ((DialogueCastAsset)asset).Speakers;
        DialogueSpeaker speaker = new DialogueSpeaker
        {
            Id = FreeName("speaker", id =>
            {
                foreach (DialogueSpeaker other in speakers)
                {
                    if (other.Id == id)
                    {
                        return true;
                    }
                }

                return false;
            }),
        };

        // Every speaker has a default mood.
        speaker.Moods.Add(new DialogueMood("neutral", default));
        speakers.Add(speaker);
    }

    protected override void RemoveItem(ISerializable asset, int item)
    {
        List<DialogueSpeaker> speakers = ((DialogueCastAsset)asset).Speakers;
        if ((item >= 0) && (item < speakers.Count))
        {
            speakers.RemoveAt(item);
        }
    }
}

/// A dialogue assets list's entries, by name, each an asset slot that takes any asset. It has no
/// Cook button: the list has no cooked form.
public sealed class DialogueAssetsPage : DialogueListPage
{
    public const string MarkupPath = "Editor/Dialogue/AssetsPage.xml";

    /// It takes `services`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches DialogueListPage.DialogueListPage and DialogueListPage.Start, which reflect; see open question 6.")]
    public DialogueAssetsPage(EditorContext context, AssetPageServices services, Instance instance)
        : base(context, services, instance, typeof(DialogueAssetListAsset), MarkupPath,
            "Dialogue Asset") => Start();

    protected override Type ItemType => typeof(DialogueAssetEntry);

    protected override int ItemCount => ObjectAs<DialogueAssetListAsset>()?.Entries.Count ?? 0;

    protected override object? ItemAt(int item)
    {
        DialogueAssetListAsset? list = ObjectAs<DialogueAssetListAsset>();
        return ((list != null) && (item >= 0) && (item < list.Entries.Count))
            ? list.Entries[item]
            : null;
    }

    protected override string ItemLabel(int item) =>
        ObjectAs<DialogueAssetListAsset>()!.Entries[item].Name;

    protected override void AddItem(ISerializable asset)
    {
        List<DialogueAssetEntry> entries = ((DialogueAssetListAsset)asset).Entries;
        entries.Add(new DialogueAssetEntry
        {
            Name = FreeName("asset", name =>
            {
                foreach (DialogueAssetEntry other in entries)
                {
                    if (other.Name == name)
                    {
                        return true;
                    }
                }

                return false;
            }),
        });
    }

    protected override void RemoveItem(ISerializable asset, int item)
    {
        List<DialogueAssetEntry> entries = ((DialogueAssetListAsset)asset).Entries;
        if ((item >= 0) && (item < entries.Count))
        {
            entries.RemoveAt(item);
        }
    }
}

/// A dialogue file's text in the code editor (the package's Data/Editor/Dialogue/DialoguePage.xml),
/// coloured as dialogue (the package's Data/Editor/Code/dialogue.xml) and checked as the cook
/// checks it a moment after each edit (DialogueCook.CheckDialogueText, its project gathered with
/// the other files read from the sources), the problems in the list and on their lines; an outline
/// of its conversations, which moves the cursor to the one chosen; and the file's own slots, its
/// cast and its dialogue assets, in the grid. Preview plays the chosen conversation, as the text
/// now reads, in the open scene page's Simulate (started when it is not running): a runner of the
/// page's own over the scene page's run, in the stock box, with flags of its own that go when the
/// preview stops. Its pane says what the conversation waits on and takes the advance, the answers
/// and a command's done, since Simulate's pointer is the scene's.
public sealed class DialogueTextPage : CodeAssetPage
{
    public const string MarkupPath = "Editor/Dialogue/DialoguePage.xml";

    /// The plugin's, which outlive the page.
    private readonly DialogueSettings m_settings;

    /// The conversations as the last check found them.
    private readonly List<Entry> m_conversations = [];

    private readonly TreeModel m_model = new TreeModel();

    /// The last check's compiled conversations and texts, for Preview.
    private readonly List<DialogueConversation> m_built = [];

    private readonly List<DialogueLineText> m_builtLines = [];

    /// The markup's.
    private readonly TreeView? m_outline;

    private readonly ButtonBase? m_previewButton;
    private readonly Label? m_previewState;
    private readonly UIWidget? m_previewAnswers;

    /// Set while the check fills the outline, so it is not taken as the user's choice.
    private bool m_showing;

    /// Whether the last check found no error.
    private bool m_builds;

    /// The conversation Preview plays.
    private int m_chosen;

    private DialogueRunService? m_preview;

    /// The scene page the preview plays in, BORROWED while it is open.
    private EditorPage? m_previewPage;

    private bool m_startedSimulation;

    /// What the pane shows, so it is shown again when it changes.
    private int m_shownAnswers;

    private DialogueWait m_shownWait = DialogueWait.Nothing;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches CodeAssetPage.CodeAssetPage, which reflects; see open question 6.")]
    public DialogueTextPage(EditorContext context, AssetPageServices services, Instance instance,
        DialogueSettings settings)
        : base(context, services, instance, typeof(DialogueAsset), MarkupPath)
    {
        m_settings = settings;
        m_outline = Find<TreeView>("dialogue-outline");
        if (m_outline != null)
        {
            m_outline.Model = m_model;
            m_outline.SetOnSelectionChanged(index =>
            {
                if (!m_showing && index.IsValid)
                {
                    GoToConversation((int)index.InternalId);
                }
            });
        }

        m_previewButton = Find<ButtonBase>("dialogue-preview");
        m_previewState = Find<Label>("dialogue-preview-state");
        m_previewAnswers = Find<UIWidget>("dialogue-preview-answers");
        m_previewButton?.SetOnClick(() =>
        {
            if (IsPreviewing)
            {
                StopPreview();
            }
            else
            {
                _ = StartPreview();
            }
        });

        Find<ButtonBase>("dialogue-preview-advance")?.SetOnClick(() => m_preview?.Advance());
        Find<ButtonBase>("dialogue-preview-done")?.SetOnClick(() => m_preview?.Done());
        OpenCode("dialogue");
        ShowPreview();
    }

    public bool IsPreviewing => m_preview != null;

    /// The preview's runner; null when no preview plays.
    public DialogueRunService? PreviewRunner => m_preview;

    /// Moves the cursor to conversation `index` of the last check, and chooses it for Preview.
    public void GoToConversation(int index)
    {
        if ((index >= 0) && (index < m_conversations.Count))
        {
            m_chosen = index;
            ShowLine(m_conversations[index].Line, 1);
        }
    }

    /// Plays the chosen conversation in `scenePage`'s Simulate (null: the first open scene page),
    /// started for it when it is not running. False, told, when there is no scene page or the text
    /// does not build.
    public bool StartPreview(ISceneEditorPage? scenePage = null)
    {
        StopPreview();
        EditorPage? page = (scenePage != null) ? FindOpen(scenePage) : null;
        if (scenePage == null)
        {
            foreach (EditorPage open in Context.OpenPages)
            {
                if (open is ISceneEditorPage)
                {
                    page = open;
                    break;
                }
            }
        }

        if (page is not ISceneEditorPage found)
        {
            Context.Notify(NoticeKind.Warning,
                "Preview: open a scene to play the conversation in");
            ShowPreview();
            return false;
        }

        m_startedSimulation = !found.IsSimulating;
        if (m_startedSimulation)
        {
            found.StartSimulation();
        }

        Scene? scene = found.EditContext.Scene;
        if ((scene?.Run is not RunBase run) || !found.IsSimulating)
        {
            Context.Notify(NoticeKind.Warning, "Preview: the scene did not start");
            if (m_startedSimulation)
            {
                found.StopSimulation();
            }

            m_startedSimulation = false;
            ShowPreview();
            return false;
        }

        m_previewPage = page;
        if (!PlayPreview(scene!, run))
        {
            StopPreview();
            return false;
        }

        return true;
    }

    /// Plays the chosen conversation in `scene` of `run` (what StartPreview does once the scene
    /// page simulates); false, told, when the text does not build.
    public bool PlayPreview(Scene scene, RunBase run)
    {
        m_preview = null;
        CheckNow();
        if (!m_builds || (m_built.Count == 0))
        {
            Context.Notify(NoticeKind.Warning,
                "Preview: the dialogue has errors, or no conversation");
            ShowPreview();
            return false;
        }

        // The text as it reads now, as the file the runner plays.
        DialogueResource file = new DialogueResource();
        file.Conversations.AddRange(m_built);
        file.Lines.AddRange(m_builtLines);
        DialogueAsset? asset = ObjectAs<DialogueAsset>();
        if (asset != null)
        {
            file.Cast = asset.Cast;
        }

        string conversation = (m_chosen < file.Conversations.Count)
            ? file.Conversations[m_chosen].Id
            : string.Empty;
        DialogueRunService preview = new DialogueRunService(m_settings, run);
        preview.HostServices.ShowStockBox(true);
        preview.HostServices.SetDialogue(InstanceId, file);
        preview.HostServices.SetScene(scene);
        if (!preview.Play(InstanceId, conversation))
        {
            ShowPreview();
            return false;
        }

        m_preview = preview;
        ShowPreview();
        return true;
    }

    /// Ends the preview, and the Simulate it started.
    public void StopPreview()
    {
        bool was = m_preview != null;

        // The box and the fade go with its host.
        m_preview?.HostServices.Detach();
        m_preview = null;
        if (m_startedSimulation && (m_previewPage is ISceneEditorPage scenePage)
            && (FindOpen(scenePage) != null))
        {
            scenePage.StopSimulation();
        }

        m_previewPage = null;
        m_startedSimulation = false;
        if (was)
        {
            ShowPreview();
        }
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        base.OnUpdate(host, dt);
        if (m_preview == null)
        {
            return;
        }

        if (m_previewPage != null)
        {
            if (FindOpen(m_previewPage as ISceneEditorPage) is not ISceneEditorPage scenePage
                || !scenePage.IsSimulating)
            {
                // It closed or stopped on its own: nothing of it to stop.
                m_startedSimulation = false;
                StopPreview();
                return;
            }

            if (!scenePage.IsPaused)
            {
                m_preview.Update(dt);
            }
        }
        else
        {
            m_preview.Update(dt);
        }

        if ((m_preview != null) && ((m_preview.Waiting != m_shownWait)
            || (m_preview.Box.AnswerCount != m_shownAnswers)))
        {
            ShowPreview();
        }
    }

    public override void OnClose()
    {
        StopPreview();
        base.OnClose();
    }

    // === For tests ===

    /// What the preview's pane says.
    public string PreviewState()
    {
        if (m_preview == null)
        {
            return "Not playing";
        }

        return m_preview.Waiting switch
        {
            DialogueWait.Line => "A line shows: Advance goes on",
            DialogueWait.Choice => "A choice: take an answer",
            DialogueWait.Time => "Waiting",
            DialogueWait.Staging => "Staging: waiting for it to end",
            DialogueWait.Command => "A command waits: Done goes on",
            _ => m_preview.IsPlaying ? "Playing" : "Ended",
        };
    }

    /// The outline's rows, one a line.
    public string Outline()
    {
        StringBuilder text = new StringBuilder();
        foreach (Entry entry in m_conversations)
        {
            _ = text.Append(entry.Id);
            _ = text.Append('\n');
        }

        return text.ToString();
    }

    /// The line conversation `index`'s header is on (from 1); 0 when there is none.
    public uint ConversationLine(int index) =>
        ((index >= 0) && (index < m_conversations.Count)) ? m_conversations[index].Line : 0;

    protected override void CheckCode(string text, List<CodeProblem> outProblems)
    {
        ArgumentNullException.ThrowIfNull(outProblems);

        m_conversations.Clear();
        m_builds = false;
        EditorProject? project = Context.Project;
        if (project == null)
        {
            return;
        }

        Result<string> Read(string fileName)
        {
            List<byte> bytes = [];
            if (FileSystem.ReadFile(project.SourceFile(fileName), bytes).IsError)
            {
                return Result<string>.Fail(ErrorCode.NotFound);
            }

            return Result<string>.Ok(Encoding.UTF8.GetString(bytes.ToArray()));
        }

        DialogueParse parse = new DialogueParse();
        DialogueCook.CheckDialogueText(text, m_settings, InstanceId, project.SourceDb, Read,
            parse);
        m_builds = parse.Ok;
        foreach (DialogueProblem problem in parse.Problems)
        {
            outProblems.Add(new CodeProblem(
                problem.Warning ? CodeSeverity.Warning : CodeSeverity.Error,
                problem.Message, string.Empty, (problem.Line > 0) ? problem.Line - 1 : 0, 0,
                false));
        }

        foreach (DialogueConversation conversation in parse.Conversations)
        {
            m_conversations.Add(new Entry
            {
                Id = conversation.Id,

                // Its header's line, which its End (the last step) carries.
                Line = (conversation.Steps.Count == 0) ? 0 : conversation.Steps[^1].SourceLine,
            });
        }

        m_built.Clear();
        m_builtLines.Clear();
        m_built.AddRange(parse.Conversations);
        m_builtLines.AddRange(parse.Lines);
    }

    protected override void OnCodeChecked()
    {
        m_showing = true;
        m_model.Clear();
        foreach (Entry entry in m_conversations)
        {
            _ = m_model.AddNode(TreeModel.Root, entry.Id);
        }

        m_showing = false;
    }

    protected override string CleanSummary() => (m_conversations.Count == 1)
        ? "No problems: 1 conversation"
        : string.Create(CultureInfo.InvariantCulture,
            $"No problems: {m_conversations.Count} conversations");

    // The open page that is `scenePage`, or null when it has closed.
    private EditorPage? FindOpen(ISceneEditorPage? scenePage)
    {
        if (scenePage == null)
        {
            return null;
        }

        foreach (EditorPage open in Context.OpenPages)
        {
            if (ReferenceEquals(open, scenePage))
            {
                return open;
            }
        }

        return null;
    }

    // The preview's pane, after each step: what it waits on and the answers to take.
    private void ShowPreview()
    {
        if (m_previewButton != null)
        {
            m_previewButton.Checked = IsPreviewing;
        }

        if (m_previewState != null)
        {
            m_previewState.Text = PreviewState();
        }

        m_shownWait = (m_preview != null) ? m_preview.Waiting : DialogueWait.Nothing;
        m_shownAnswers = (m_preview != null) ? m_preview.Box.AnswerCount : 0;
        if (m_previewAnswers == null)
        {
            return;
        }

        m_previewAnswers.RemoveAllChildren();
        for (int i = 0; i < m_shownAnswers; i++)
        {
            if (m_previewAnswers.AddElement("Button") is not Button button)
            {
                continue;
            }

            button.Text = m_preview!.Box.AnswerText(i);
            int index = i;
            button.SetOnClick(() => m_preview?.Choose(index));
        }
    }

    private sealed class Entry
    {
        public string Id = string.Empty;

        /// From 1.
        public uint Line;
    }
}

/// Opens a DialogueAsset in the text page, checking against the plugin's settings; a page asks for
/// its services when it is made.
public sealed class DialogueTextPageFactory : IEditorPageFactory
{
    /// Borrowed, both: the editor's (or a test's) services and the plugin's settings, which
    /// outlive it.
    private readonly AssetPageServicesSource m_services;

    private readonly DialogueSettings m_settings;

    public DialogueTextPageFactory(AssetPageServicesSource services, DialogueSettings settings)
    {
        m_services = services;
        m_settings = settings;
    }

    public Type PrimaryType => typeof(DialogueAsset);

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches DialogueTextPage.DialogueTextPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new DialogueTextPage(context, m_services.Make(), instance, m_settings);
}

/// Opens a DialogueCastAsset in the cast page; a page asks for its services when it is made.
public sealed class DialogueCastPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    public DialogueCastPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(DialogueCastAsset);

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches DialogueCastPage.DialogueCastPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new DialogueCastPage(context, m_services.Make(), instance);
}

/// Opens a DialogueAssetListAsset in the dialogue assets page; a page asks for its services when it
/// is made.
public sealed class DialogueAssetsPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    public DialogueAssetsPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(DialogueAssetListAsset);

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches DialogueAssetsPage.DialogueAssetsPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new DialogueAssetsPage(context, m_services.Make(), instance);
}

public static class DialoguePages
{
    /// Adds the dialogue's pages to the editor's page registry, the text page checking against
    /// `settings`; their keys, to remove them by, are appended to `outKeys`. `services` and
    /// `settings` (the plugin's) are borrowed and outlive the pages.
    public static void Register(EditorContext context, AssetPageServicesSource services,
        DialogueSettings settings, List<ulong> outKeys)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(outKeys);

        outKeys.Add(context.Pages.Register(new DialogueTextPageFactory(services, settings)));
        outKeys.Add(context.Pages.Register(new DialogueCastPageFactory(services)));
        outKeys.Add(context.Pages.Register(new DialogueAssetsPageFactory(services)));
    }
}
