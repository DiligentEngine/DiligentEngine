using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;

namespace Diligent.Editor.App;

// Export Templates: the player builds this editor exports with, Edit > Export Templates (and
// Export's own button, over it), a window over its markup (Data/Editor/Templates.xml). They are the
// editor's, not a project's: every project shares them. The templates on the left, each by the icon
// its bundle carries, its name, platform, config and engine version, the host build marked as this
// editor's own and one built for another engine warned of; the selected one's details on the right
// (its id, compiler, engine and whether it is this editor's, where it lives, its player, runtime
// files, symbols, notes; an empty one left out), with Reveal and Remove (Delete on the list too),
// which asks first and cannot take the host build. Install from Folder copies a template bundle in;
// Create from Build makes one from a player build folder; with none, it says how to get one. What it
// needs from outside (the registry, the OS folder picker, opening a folder) comes through
// TemplatesDialogSeams, so a test drives it without a window system.

/// What the templates dialog asks of the application.
public sealed class TemplatesDialogSeams
{
    /// The templates root installs and removals go to (Preferences > Export, or the default).
    public Func<string>? TemplatesRoot;

    /// Fills the registry with the templates this host sees (the root's, then the host build).
    public System.Action<TemplateRegistry>? Refresh;

    /// Asks for a folder; `chosen` is called exactly once: with the folder, or empty when the user
    /// cancels.
    public System.Action<System.Action<string>>? PickFolder;

    /// Shows a folder in the OS file manager.
    public System.Action<string>? RevealFolder;
}

/// A template's row (and an export preset's): its icon, its name over its summary, and a warning
/// saying what is wrong when something is (an engine not this editor's, no template here).
public sealed class TemplateRow : UIWidget
{
    // Owned by the tree: the row holds its parts and never lets one go.
    private readonly GUI.Image m_icon;

    private readonly Label m_name;

    private readonly Label m_summary;

    private readonly GUI.Image m_warning;

    public TemplateRow()
    {
        AddClass("template-row");
        m_icon = Part<GUI.Image>(this, "template-row-icon");
        Panel text = Part<Panel>(this, "template-row-text");
        m_name = Part<Label>(text, "row-name");
        m_summary = Part<Label>(text, "template-summary");
        m_warning = Part<GUI.Image>(this, "badge-icon");
        m_warning.AddClass("warning");
        m_warning.Source = "Editor/Icons/warning.svg";
    }

    public bool ShowsWarning => m_warning.Visible;

    public string ShownName => m_name.Text;

    public string ShownSummary => m_summary.Text;

    /// `icon` borrowed (null shows none); `warning` empty: none.
    public void Show(Drawable? icon, string name, string summary, string warning)
    {
        m_icon.SetDrawable(icon);
        m_name.Text = name;
        m_summary.Text = summary;
        m_warning.Tooltip = warning;
        m_warning.Visible = warning.Length > 0;
    }

    /// A part of class `cls` in `into`.
    private static T Part<T>(Node into, string cls)
        where T : UIWidget, new()
    {
        T part = new T();
        part.AddClass(cls);
        into.AddChild(part);
        return part;
    }
}

[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class TemplatesDialog
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/Templates.xml";

    private const float Width = 760.0f;

    private const float Height = 460.0f;

    /// Borrowed.
    private readonly EditorContext m_context;

    private readonly TemplatesDialogSeams m_seams;

    private readonly Node? m_body;

    private readonly Window? m_window;

    private readonly TemplateRegistry m_registry = new TemplateRegistry();

    /// One drawable each, by template id and folder (a reinstall may carry a new icon).
    private readonly Dictionary<string, Drawable?> m_icons = [];

    private readonly List<Detail> m_details = [];

    private readonly Model m_model;

    // The body's: the tree holds them.
    private readonly ListView? m_list;

    private readonly Button? m_reveal;

    private readonly Button? m_remove;

    /// BORROWED: what it opened over (its confirms open there too).
    private Node? m_root;

    /// Told once when it closes, however it closes.
    private System.Action? m_closed;

    /// The question Remove asks, while it is asked.
    private MessageBox? m_asking;

    private readonly uint m_keyListener;

    /// The dialog over `body` (the markup's controls by id). Borrows `context`; null `body` makes a
    /// dialog that never opens.
    public TemplatesDialog(EditorContext context, TemplatesDialogSeams seams, Node? body)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(seams);
        m_context = context;
        m_seams = seams;
        m_body = body;
        m_model = new Model(this);
        if (m_body == null)
        {
            return;
        }

        m_window = new Window
        {
            Title = "Export Templates",
            Size = new Float2(Width, Height),
        };
        m_window.AddClass("templates-window");
        m_window.Content.AddChild(m_body);
        m_list = Find<ListView>("templates-list");
        if (m_list != null)
        {
            RowFactory rows = new RowFactory
            {
                Create = type => new TemplateRow(),
                Bind = (row, index) => BindRow(row, index.Row),
            };
            m_list.SetRowFactory(rows);
            m_list.Model = m_model;
            m_list.SetOnSelectionChanged(index => ShowDetails());
            m_keyListener = m_list.AddEventListener(EventType.KeyDown, e =>
            {
                KeyEvent key = (KeyEvent)e;
                if (((KeyCode)key.KeyCode == KeyCode.Delete) && (key.Modifiers == 0))
                {
                    RemoveSelected();
                    e.Handled = true;
                }
            });
        }

        BuildDetails();
        m_reveal = Find<Button>("templates-reveal");
        m_remove = Find<Button>("templates-remove");
        m_reveal?.SetOnClick(() =>
        {
            ExportTemplate? template = Selected;
            if ((template != null) && (m_seams.RevealFolder != null))
            {
                m_seams.RevealFolder(template.Directory);
            }
        });
        m_remove?.SetOnClick(() => RemoveSelected());
        Button? install = Find<Button>("templates-install");
        if (install != null)
        {
            install.Tooltip = "Copy in a template bundle (a folder holding a template.xml)";
            install.SetOnClick(InstallFromFolder);
        }

        Button? create = Find<Button>("templates-create");
        if (create != null)
        {
            create.Tooltip =
                "Make a template from a player build folder (a built desktop player's folder)";
            create.SetOnClick(CreateFromBuild);
        }

        Find<Button>("templates-close")?.SetOnClick(Close);

        // However it closes (Close, its close button, Escape), its owner hears.
        m_window.SetOnClose(() =>
        {
            System.Action? closed = m_closed;
            m_closed = null;
            closed?.Invoke();
        });
    }

    public bool IsOpen => (m_window != null) && m_window.IsOpen;

    /// The templates listed, in the registry's order.
    public int TemplateCount => m_registry.Count;

    /// The selected template, or null. Borrowed.
    public ExportTemplate? Selected => TemplateAt((m_list != null) ? m_list.SelectedItem : -1);

    /// The detail actions, for tests: Remove asks first (RemoveSelected(true) answers).
    public Button? RemoveButton => m_remove;

    public Button? RevealButton => m_reveal;

    /// Whether the state saying there are no templates shows.
    public bool ShowsEmpty
    {
        get
        {
            UIWidget? empty = Find<UIWidget>("templates-empty");
            return (empty != null) && empty.Displayed;
        }
    }

    /// The window (its controls by id, for a test); null with no markup. The dialog's.
    public Window? Window => m_window;

    /// The list; null with no markup. The body's.
    public ListView? List => m_list;

    /// Opens it over `root`, the templates read again; `closed` hears when it closes (Export reads
    /// them again). False with no markup or one open.
    public bool Open(Node root, System.Action? closed = null)
    {
        if ((m_window == null) || m_window.IsOpen)
        {
            return false;
        }

        m_root = root;
        m_closed = closed;
        Refresh();
        m_window.OpenModal(root);
        return true;
    }

    public void Close()
    {
        if (IsOpen)
        {
            m_window!.Close();
        }
    }

    /// Re-reads the templates, keeping the selected one selected while it is there.
    public void Refresh()
    {
        string selectedId = Selected?.Id ?? string.Empty;
        m_seams.Refresh?.Invoke(m_registry);

        // A reinstall may carry a new icon.
        m_icons.Clear();
        m_model.Reset();
        int select = 0;
        for (int i = 0; i < m_registry.Count; i++)
        {
            if (m_registry.At(i).Id == selectedId)
            {
                select = i;
            }
        }

        Select(select);
        ShowDetails();
    }

    /// Borrowed; null out of range.
    public ExportTemplate? TemplateAt(int index) =>
        ((index >= 0) && (index < m_registry.Count)) ? m_registry.At(index) : null;

    public void Select(int index)
    {
        if (m_list == null)
        {
            return;
        }

        if ((index >= 0) && (index < m_registry.Count))
        {
            m_list.SelectedItem = index;
        }
        else
        {
            m_list.ClearSelection();
        }

        ShowDetails();
    }

    /// A detail's value by its label ("Engine", "Folder"); empty when it is left out.
    public string DetailText(string label)
    {
        Detail? detail = DetailFor(label);
        return ((detail != null) && detail.Value!.Displayed)
            ? detail.Value.Text
            : string.Empty;
    }

    /// A detail's value label by its caption (the dialog's); null with none.
    public Label? DetailValue(string label) => DetailFor(label)?.Value;

    /// Whether any of a detail's row shows (its caption or its value); an empty one is left out,
    /// both of them.
    public bool ShowsDetail(string label)
    {
        Detail? detail = DetailFor(label);
        return (detail != null) && (detail.Caption!.Displayed || detail.Value!.Displayed);
    }

    /// Whether a detail's value is marked as a warning (the engine, when not this editor's).
    public bool DetailWarns(string label)
    {
        Detail? detail = DetailFor(label);
        return (detail != null) && detail.Value!.HasClass("warning");
    }

    /// Copies a template bundle in from a folder the user picks, then lists and selects it.
    public void InstallFromFolder() => PickFolderThen(folder =>
    {
        if (ExportTemplates.Import(folder, Root(), out string id).IsOk)
        {
            m_context.Notify(NoticeKind.Success, string.Create(CultureInfo.InvariantCulture,
                $"Installed template '{id}'."));
            RefreshTo(id);
        }
        else
        {
            m_context.Notify(NoticeKind.Error,
                "That folder holds no template (no valid template.xml).");
        }
    });

    /// Makes a template from a player build folder the user picks, then lists and selects it.
    public void CreateFromBuild() => PickFolderThen(folder =>
    {
        if (ExportTemplates.Create(folder, Root(), TemplateOutput.Install, out string id,
            out _).IsOk)
        {
            m_context.Notify(NoticeKind.Success, string.Create(CultureInfo.InvariantCulture,
                $"Created template '{id}'."));
            RefreshTo(id);
        }
        else
        {
            m_context.Notify(NoticeKind.Error,
                "No player build there: pick a built desktop player's folder.");
        }
    });

    /// Removes the selected template once the user confirms (`confirmed` skips the question); the
    /// host build is never removed.
    public void RemoveSelected(bool confirmed = false)
    {
        ExportTemplate? template = Selected;
        if ((template == null) || template.IsHost)
        {
            return;
        }

        if (!confirmed)
        {
            if ((m_root == null) || ((m_asking != null) && m_asking.IsOpen))
            {
                // Nothing to ask over, or asking already.
                return;
            }

            MessageBox question = new MessageBox();
            m_asking = question;
            question.Configure("Remove Template", string.Create(CultureInfo.InvariantCulture,
                $"Remove '{template.Name}'? Its folder is deleted; presets that pick it fall back to another template for their platform."),
                MessageBox.Buttons.Ok);
            question.ClearButtons();
            _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
            _ = question.AddButton("Remove", "remove", DialogRole.Destructive);
            string askedId = template.Id;
            _ = question.AddEventListener(EventType.Changed, e =>
            {
                // The one asked about, still the selected one.
                ExportTemplate? now = Selected;
                if ((question.ResultName == "remove") && (now != null) && (now.Id == askedId))
                {
                    RemoveSelected(true);
                }
            });
            question.OpenModal(m_root);
            return;
        }

        string id = template.Id;
        if (ExportTemplates.Remove(Root(), id).IsOk)
        {
            m_context.Notify(NoticeKind.Success, string.Create(CultureInfo.InvariantCulture,
                $"Removed template '{id}'."));
        }
        else
        {
            m_context.Notify(NoticeKind.Error,
                "Removing the template failed (see the Console).");
        }

        Refresh();
    }

    /// What the Beef's destructor did: the body may outlive this, so what of it calls back here
    /// goes first.
    public void Detach()
    {
        if ((m_asking != null) && m_asking.IsOpen)
        {
            m_asking.Close();
        }

        Close();
        if (m_list != null)
        {
            _ = m_list.RemoveEventListener(m_keyListener);
            m_list.Model = null;
            m_list.SetRowFactory(null);
        }
    }

    /// "Linux64 · Release · 0.1.0", the line under a template's name.
    private static string SummaryOf(ExportTemplate template)
    {
        StringBuilder text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture,
            $"{template.Platform} · {template.EffectiveConfig}");
        if (template.EngineVersion.Length > 0)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" · {template.EngineVersion}");
        }

        if (template.IsHost)
        {
            _ = text.Append(" · this editor's own");
        }

        return text.ToString();
    }

    private T? Find<T>(string id)
        where T : Node => m_body?.FindElement(id) as T;

    /// The icon a template is shown by, made once per template and folder (a reinstall). Borrowed:
    /// the cache holds it.
    private Drawable? IconFor(ExportTemplate template)
    {
        string key = string.Create(CultureInfo.InvariantCulture,
            $"{template.Id}|{template.Directory}");
        if (m_icons.TryGetValue(key, out Drawable? known))
        {
            return known;
        }

        Drawable? icon = SvgDrawable.FromText(TemplateIcons.SvgFor(template));
        m_icons[key] = icon;
        return icon;
    }

    private void BindRow(Node node, int row)
    {
        ExportTemplate? template = TemplateAt(row);
        if ((node is not TemplateRow shown) || (template == null))
        {
            return;
        }

        shown.Show(IconFor(template), template.Name, SummaryOf(template),
            ExportTemplates.EngineMatches(template)
                ? string.Empty
                : "Built for another engine version");
    }

    private void RefreshTo(string id)
    {
        Refresh();
        for (int i = 0; i < m_registry.Count; i++)
        {
            if (m_registry.At(i).Id == id)
            {
                Select(i);
            }
        }
    }

    /// Asks the seam for a folder and runs `then` with it, unless the user cancels.
    private void PickFolderThen(System.Action<string> then)
    {
        if (m_seams.PickFolder == null)
        {
            return;
        }

        m_seams.PickFolder(folder =>
        {
            if (folder.Length > 0)
            {
                then(folder);
            }
        });
    }

    private string Root() => m_seams.TemplatesRoot?.Invoke() ?? string.Empty;

    // A caption and a value per detail, in the form's two columns.
    private void BuildDetails()
    {
        UIWidget? fields = Find<UIWidget>("templates-fields");
        if (fields == null)
        {
            return;
        }

        string[] labels = ["Platform", "Config", "Compiler", "Engine", "Source", "Folder",
            "Player", "Runtime files", "Symbols", "Notes"];
        foreach (string label in labels)
        {
            Label caption = new Label
            {
                Text = label,
            };
            caption.AddClass("form-label");
            Label value = new Label();
            value.AddClass("template-value");
            fields.AddChild(caption);
            fields.AddChild(value);
            m_details.Add(new Detail
            {
                Label = label,
                Caption = caption,
                Value = value,
            });
        }
    }

    private Detail? DetailFor(string label)
    {
        foreach (Detail detail in m_details)
        {
            if (detail.Label == label)
            {
                return detail;
            }
        }

        return null;
    }

    // A detail's value; an empty one leaves its row out.
    private void SetDetail(string label, string text)
    {
        Detail? detail = DetailFor(label);
        if (detail == null)
        {
            return;
        }

        detail.Value!.Text = text;
        detail.Caption!.Displayed = text.Length > 0;
        detail.Value.Displayed = text.Length > 0;
    }

    private void ShowDetails()
    {
        ExportTemplate? template = Selected;
        UIWidget? empty = Find<UIWidget>("templates-empty");
        if (empty != null)
        {
            empty.Displayed = m_registry.Count == 0;
        }

        UIWidget? detailPane = Find<UIWidget>("templates-detail");
        if (detailPane != null)
        {
            detailPane.Displayed = template != null;
        }

        if (template == null)
        {
            return;
        }

        Find<GUI.Image>("templates-icon")?.SetDrawable(IconFor(template));
        Label? name = Find<Label>("templates-name");
        if (name != null)
        {
            name.Text = template.Name;
        }

        Label? id = Find<Label>("templates-id");
        if (id != null)
        {
            id.Text = template.Id;
        }

        SetDetail("Platform", template.Platform);
        SetDetail("Config", template.EffectiveConfig);
        SetDetail("Compiler", template.Compiler);
        bool matches = ExportTemplates.EngineMatches(template);
        StringBuilder engine = new StringBuilder((template.EngineVersion.Length == 0)
            ? "unstamped"
            : template.EngineVersion);
        if (!matches)
        {
            _ = engine.Append(CultureInfo.InvariantCulture,
                $" (this editor is {EngineVersion.Version}; an export still runs)");
        }

        SetDetail("Engine", engine.ToString());
        Detail? engineDetail = DetailFor("Engine");
        if (engineDetail != null)
        {
            if (matches)
            {
                engineDetail.Value!.RemoveClass("warning");
            }
            else
            {
                engineDetail.Value!.AddClass("warning");
            }
        }

        SetDetail("Source", template.IsHost
            ? "This editor's own player build (always available)"
            : "Installed in the templates folder");
        SetDetail("Folder", template.Directory);
        SetDetail("Player", template.PlayerBinary);
        string files = string.Join(", ", template.Sidecars);
        SetDetail("Runtime files", (files.Length == 0) ? "none" : files);
        SetDetail("Symbols", (template.Symbols.Count == 0)
            ? "none"
            : string.Create(CultureInfo.InvariantCulture,
                $"{template.Symbols.Count} file(s), staged when a preset asks"));
        SetDetail("Notes", template.Notes);

        // The host build is this editor's own, never on disk as a bundle: it cannot be removed.
        if (m_remove != null)
        {
            m_remove.Enabled = !template.IsHost;
            m_remove.Tooltip = template.IsHost
                ? "This editor's own build cannot be removed"
                : "Delete this template's folder";
        }

        if (m_reveal != null)
        {
            m_reveal.Enabled = template.Directory.Length > 0;
        }
    }

    /// A detail's label, its caption and the label showing its value (borrowed from the body).
    private sealed class Detail
    {
        public string Label = string.Empty;

        public Label? Caption;

        public Label? Value;
    }

    /// The templates as the list's model: a template's id names its row, so the selection stays on
    /// it as the list is read again.
    private sealed class Model : IModel
    {
        private readonly TemplatesDialog m_dialog;

        public Model(TemplatesDialog dialog) => m_dialog = dialog;

        public override int RowCount(ModelIndex parent) =>
            parent.IsValid ? 0 : m_dialog.m_registry.Count;

        public override int ColumnCount() => 1;

        public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display)
        {
            ExportTemplate? template = m_dialog.TemplateAt(index.Row);
            return ((role == ModelRole.Display) && (template != null))
                ? new Variant(template.Name)
                : default;
        }

        public override ulong IdOf(ModelIndex index)
        {
            ExportTemplate? template = m_dialog.TemplateAt(index.Row);
            return (template != null)
                ? (ulong)(uint)template.Id.GetHashCode(StringComparison.Ordinal)
                : NoItem;
        }

        public void Reset() => NotifyReset();
    }
}
