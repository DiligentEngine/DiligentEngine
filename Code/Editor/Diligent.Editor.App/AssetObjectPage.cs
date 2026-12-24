using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Pipeline.Core;
using Diligent.Runtime.Client;

using PropertyInfo = Diligent.GUI.PropertyInfo;
using Diligent.Editor.Project;

namespace Diligent.Editor.App;

// What a page over one asset does whatever its asset is, so a page adds only what is its own (a
// picture, a preview). It reads the asset when it opens; its markup (the page's) has the kit's bar,
// whose `page-save`, `page-undo`, `page-redo`, `page-discard`, `page-cook` and `page-rebuild` it
// binds to the actions over the page, a grid (`page-grid`) and the state a page shows when its asset
// did not read (`page-state`, in place of the grid), and names its asset's kind in `page-kind`. The
// grid holds the asset's fields under its type's name (through FieldPropertySource, the user's
// ruling) and, under "Source", what the page says of it as read-only rows (a file, a size), never as
// fields that do nothing when typed into. A page that lays out its own rows (a material's, by its
// shader) hides the asset's (HideAssetRows) and clears its own sections to lay them again
// (ClearSections). Every edit is one undo step on the page's stack, the asset's whole state before
// and after, after which, and after its undo and redo, the page is told (OnObjectChanged) so its
// preview follows; an edit made by code (a preset) is one step too (EditWhole), and so is an edit a
// page follows with more (FollowEdit: a texture's usage sets its colour space). What a page warns of
// (a texture's data stored as sRGB) is a notice row over the rest, shown while it has something to
// say (SetNotice). Save writes the asset and asks for a cook, so what uses it takes the new one;
// something else writing it (a scene's save writing a profile) has it read again (ReadAgain).

/// An asset's source file as its row shows it: the path as the asset names it (the page that holds
/// the asset says it), never typed (a typo would cook a dangling reference); with `browse`, a Browse
/// button picking another file of the project's (a font's source, relinked).
public sealed class SourcePathEditor : PropertyEditor
{
    public const string Hint = "SourcePath";

    private readonly Func<string>? m_path;

    private readonly System.Action? m_browse;

    private readonly Label m_text;

    private readonly Button m_button;

    /// Takes `path`, which says the path, and `browse` (null: no Browse).
    public SourcePathEditor(Func<string>? path, System.Action? browse = null)
    {
        m_path = path;
        m_browse = browse;
        AddClass("source-path");
        EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Center;
            s.ColumnGap = 6.0f;
        });
        m_text = new Label();
        m_text.AddClass("source-path-text");
        m_text.EditLayoutStyle(s =>
        {
            s.Grow = 1.0f;
            s.Shrink = 1.0f;
        });
        AddChild(m_text);
        m_button = new Button
        {
            Text = "Browse...",
            Tooltip = "Pick another file of the project's as its source",
        };
        m_button.AddClass("source-path-browse");
        m_button.SetOnClick(() => m_browse?.Invoke());
        m_button.Displayed = m_browse != null;
        AddChild(m_button);
    }

    public string Text => m_text.Text;

    /// Its Browse; null when it has none.
    public Button? BrowseButton => (m_browse != null) ? m_button : null;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_text.Text = m_path?.Invoke() ?? string.Empty;
        m_button.Enabled = !IsReadOnly;
    }

    protected override void OnTextStyleChange()
    {
        ShareTextStyle(m_text);
        ShareTextStyle(m_button);
    }
}

public abstract class AssetObjectPage : UIEditorPage
{
    public const string FactsTitle = "Source";

    public const string NoticesTitle = "Check";

    private readonly EditorContext m_context;

    private readonly AssetPageServices m_services;

    private readonly string m_title;

    private readonly Node? m_content;

    /// The markup's: the tree holds it.
    private readonly PropertyGrid? m_grid;

    private readonly PageActionBar? m_bar;

    private readonly PropertyBag m_facts = new PropertyBag();

    private readonly PropertyBag m_notices = new PropertyBag();

    private readonly PropertySections m_sections = new PropertySections();

    /// The asset as the last step left it: a followed edit's before, and an edit made by code's.
    private readonly List<byte> m_baseline = [];

    /// The page's sections (AddSection).
    private readonly List<OwnSection> m_own = [];

    /// Null when the read failed.
    private ISerializable? m_object;

    private readonly FieldPropertySource? m_properties;

    private readonly string m_assetTitle = string.Empty;

    /// False once a page lays out its own rows (HideAssetRows).
    private bool m_showsAssetRows = true;

    /// The page over `instance`, an asset of `type` (or one derived from it), from the markup at
    /// `markupPath`. It takes `services`.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.FieldPropertySource, which reflects; see open question 6.")]
    protected AssetObjectPage(EditorContext context, AssetPageServices services, Instance instance,
        Type type, string markupPath)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(type);
        m_context = context;
        m_services = services;
        m_title = instance.Name;
        InstanceId = instance.Id;
        ISerializable? read = instance.ReadObject();
        if ((read != null) && type.IsInstanceOfType(read))
        {
            m_object = read;
        }
        else
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: asset '{m_title}' failed to read, its page shows why");
        }

        if (m_object != null)
        {
            Type objectType = m_object.GetType();
            m_properties = new FieldPropertySource(objectType, 1,
                index => m_object, apply => Changed(apply), context.Resources);
            m_assetTitle = objectType.GetCustomAttribute<DisplayNameAttribute>()?.Name
                ?? "Properties";
            StackSections();
            ObjectSnapshot.Take(m_object, m_baseline);
        }

        m_content = m_services.LoadMarkup?.Invoke(markupPath);
        if (m_content == null)
        {
            return;
        }

        m_bar = new PageActionBar(context.Actions, this);
        m_bar.Bind(Find<ButtonBase>("page-save"), "file.save");
        m_bar.Bind(Find<ButtonBase>("page-undo"), "edit.undo");
        m_bar.Bind(Find<ButtonBase>("page-redo"), "edit.redo");
        m_bar.Bind(Find<ButtonBase>("page-discard"), "page.discardChanges");
        m_bar.Bind(Find<ButtonBase>("page-cook"), "build.cookPage");
        m_bar.Bind(Find<ButtonBase>("page-rebuild"), "build.rebuildPage");
        Label? kind = Find<Label>("page-kind");
        if (kind != null)
        {
            kind.Text = (m_object != null) ? m_assetTitle : string.Empty;
        }

        Node? state = Find<Node>("page-state");
        if (state != null)
        {
            state.Displayed = m_object == null;
        }

        m_grid = Find<PropertyGrid>("page-grid");
        if (m_grid != null)
        {
            m_grid.Displayed = m_object != null;
            if (m_services.Refs != null)
            {
                ResourceRefEditor.Register(m_grid.Editors, m_services.Refs);
            }

            // The notices.
            PropertyExtras.Register(m_grid.Editors);
            m_grid.Editors.RegisterHint(SourcePathEditor.Hint, () =>
            {
                List<string> kinds = [];
                SourceExtensions(kinds);
                System.Action? browse = null;
                if ((kinds.Count > 0) && (m_services.Pick != null))
                {
                    browse = BrowseSource;
                }

                return new SourcePathEditor(SourceFile, browse);
            }, true);
            m_grid.Source = m_sections;
        }
    }

    public override string Title => m_title;

    public override Node Content => m_content!;

    public bool LoadFailed => m_object == null;

    public ISerializable? AssetObject => m_object;

    public PropertyGrid? Grid => m_grid;

    /// The kit's bar: Save, Undo, Redo, Discard Changes, Cook and Rebuild, each an action over the
    /// page.
    public PageActionBar? Bar => m_bar;

    /// The asset's rows; null when it did not read.
    public FieldPropertySource? Properties => m_properties;

    public PropertyBag Facts => m_facts;

    public PropertySections Sections => m_sections;

    protected EditorContext Context => m_context;

    protected AssetPageServices Services => m_services;

    public override void OnUpdate(IApplicationHost host, float dt) => Refresh();

    /// The asset written outside the page (an agent's asset_data_write, page_reload): a clean page
    /// shows what is stored now, its undo let go; one with unsaved edits keeps them and says so, as
    /// the scene page does.
    public override void OnAssetExternallyModified()
    {
        if (IsDirty)
        {
            m_context.Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                $"'{m_title}' changed on disk but has unsaved edits here - not refreshed."));
            return;
        }

        _ = ReadAgain();
    }

    /// Discard's read of the file: the asset as stored now.
    public override bool ReloadFromSource() => ReadAgain();

    public override Result Save()
    {
        if ((m_object == null) || (m_context.Project == null))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        Instance? instance = m_context.Project.SourceDb.GetInstance(InstanceId);
        if (instance == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        Result saved = instance.WriteObject(m_object);
        if (saved.IsOk)
        {
            ClearDirty();
            m_context.RequestCook(false);
            GlobalLogger.Log(LogLevel.Information, $"Editor: saved asset '{m_title}'");
        }

        return saved;
    }

    /// Once a frame: the bar as the actions are over the page.
    public virtual void Refresh() => m_bar?.Sync();

    /// The asset's source file as its row says it ("Not set": embedded, or not a source asset).
    public string SourceFile()
    {
        return ((m_object is Asset asset) && !asset.FileName.IsEmpty)
            ? asset.FileName.Value
            : "Not set";
    }

    /// The kinds of file its source may be relinked to (".ttf"), appended; none: its source row
    /// only says it (the default).
    public virtual void SourceExtensions(List<string> outExtensions)
    {
    }

    /// The source row's Browse: the files under the project's sources of those kinds, the current
    /// one checked; a pick relinks it.
    public void BrowseSource()
    {
        EditorProject? project = m_context.Project;
        if ((m_object is not Asset asset) || (m_services.Pick == null) || (project == null))
        {
            return;
        }

        List<string> kinds = [];
        SourceExtensions(kinds);
        PickerRequest request = PathPicker.Request(project.SourcesRoot(), [.. kinds],
            asset.FileName.Value);
        request.OnPicked = RelinkSource;
        m_services.Pick(request);
    }

    /// Names `path` (under the project's sources) as the asset's source, one undo step; the page's
    /// rows read it again.
    public void RelinkSource(string path)
    {
        if ((m_object is not Asset) || string.IsNullOrEmpty(path))
        {
            return;
        }

        EditWhole("asset_page.source", value =>
        {
            if (value is Asset asset)
            {
                asset.FileName.Set(path);
            }
        });
    }

    /// What the notice `key` says (empty when it is not shown).
    public string Notice(string key)
    {
        string path = FactPath(key);
        PropertyInfo? info = m_notices.FindInfo(path);
        return ((info == null) || !info.Visible)
            ? string.Empty
            : m_notices.GetValue(path, 0).AsString;
    }

    /// The value of the read-only row `name` (empty when there is none).
    public string Fact(string name) => m_facts.GetValue(FactPath(name), 0).AsString;

    /// An edit of the asset's property `path` to `write`, as the grid commits one.
    public void Edit(string path, PropertyWrite write)
    {
        if (m_properties == null)
        {
            return;
        }

        m_properties.BeginEdit(path);
        m_properties.CommitEdit(path, write);
    }

    /// What the Beef's destructor did: the grid lets go of the sections before they go.
    public virtual void Detach()
    {
        if (m_grid != null)
        {
            m_grid.Source = null;
        }
    }

    protected T? ObjectAs<T>()
        where T : class => m_object as T;

    /// A button of the page's own bound to the action `id` over the page, as the kit's bar's are (a
    /// clip's transport to the playback actions): enabled, checked and its tooltip following the
    /// action each frame.
    protected void BindAction(ButtonBase? button, string id) => m_bar?.Bind(button, id);

    /// The content's part with this id, as a T; null when it has none.
    protected T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    /// Shows `value` in the read-only row `name` under "Source", in the order first set.
    protected void SetFact(string name, string value)
    {
        string path = FactPath(name);
        if (m_facts.FindInfo(path) == null)
        {
            PropertyInfo info = m_facts.Add(path, PropertyKind.String, new Variant(value));
            info.DisplayName = name;
            info.ReadOnly = true;

            // Add told the grid before its name was set.
            m_facts.PropertiesChanged();
            return;
        }

        if (m_facts.GetValue(path, 0).AsString != value)
        {
            m_facts.SetValue(path, 0, new Variant(value));
        }
    }

    /// A section of the page's own (rows the asset's fields do not show: a font's size ramp) after
    /// the asset's and before the facts; `source` is the page's and outlives it.
    protected void AddSection(string key, string title, IPropertySource source)
    {
        m_own.Add(new OwnSection
        {
            Key = key,
            Title = title,
            Source = source,
        });
        if (m_object != null)
        {
            StackSections();
        }
    }

    /// The asset read again from its source (something else wrote it: a scene's save writing a
    /// profile's values); its undo let go, as its steps named the asset it had. False when it did
    /// not read, the page keeping what it had.
    protected bool ReadAgain()
    {
        EditorProject? project = m_context.Project;
        Instance? instance = project?.SourceDb.GetInstance(InstanceId);
        ISerializable? read = instance?.ReadObject();
        if ((m_object == null) || (read == null) || (read.GetType() != m_object.GetType()))
        {
            return false;
        }

        // The field source reads it through its resolver.
        m_object = read;
        m_properties!.Refresh();
        ObjectSnapshot.Take(m_object, m_baseline);
        Commands.Clear();
        ClearDirty();
        OnObjectChanged();
        return true;
    }

    /// The page's own sections let go (they are laid out again: a material's rows follow its
    /// shader). A page whose sources go before this base calls it as it detaches, so the sections
    /// never reach a source that has gone.
    protected void ClearSections()
    {
        m_own.Clear();
        if (m_object != null)
        {
            StackSections();
        }
        else
        {
            m_sections.Clear();
        }
    }

    /// The asset's own rows left out: a page whose asset holds what no row should show (a
    /// material's source, a property table in parallel arrays) gives the grid its own.
    protected void HideAssetRows()
    {
        m_showsAssetRows = false;
        if (m_object != null)
        {
            StackSections();
        }
    }

    /// Shows `text` as the notice `key` (a warning over the asset's rows); empty hides it.
    protected void SetNotice(string key, string text)
    {
        string path = FactPath(key);
        PropertyInfo? info = m_notices.FindInfo(path);
        if (info == null)
        {
            PropertyInfo added = m_notices.Add(path, PropertyKind.String, new Variant(text));
            added.Hint = NoticePropertyEditor.Hint;
            added.ReadOnly = true;
            added.Visible = text.Length > 0;

            // Add told the grid before the rest was set.
            m_notices.PropertiesChanged();
            return;
        }

        if (info.Visible != (text.Length > 0))
        {
            info.Visible = text.Length > 0;
            m_notices.PropertiesChanged();
        }

        if (m_notices.GetValue(path, 0).AsString != text)
        {
            m_notices.SetValue(path, 0, new Variant(text));
        }
    }

    /// An edit of `path` (the grid's) has just landed in `object`: a page that follows it with more
    /// (a texture's usage setting its colour space) does so here and says true, and the whole of it
    /// is one undo step.
    protected virtual bool FollowEdit(string path, ISerializable value) => false;

    /// An edit made by code that moves many values at once (a preset): `mutate` changes the asset,
    /// the whole of it before and after kept as one undo step.
    protected void EditWhole(string typeId, System.Action<ISerializable> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        if (m_object == null)
        {
            return;
        }

        // The asset as it is (not the last step of the base's own: a page's own rows edit it too).
        List<byte> before = [];
        ObjectSnapshot.Take(m_object, before);
        mutate(m_object);
        Step(typeId, before);
    }

    /// The asset changed: an edit, its undo or redo. The page's preview follows it.
    protected virtual void OnObjectChanged()
    {
    }

    // A row's path: its name without what a path may not hold.
    private static string FactPath(string name)
    {
        StringBuilder path = new StringBuilder();
        foreach (char c in name)
        {
            if ((c != '.') && (c != '/') && (c != ' '))
            {
                _ = path.Append(c);
            }
        }

        return path.ToString();
    }

    // The field source's commit: `apply` writes the edit into the asset, which a page may follow
    // with more; the whole of it one step.
    private void Changed(System.Action<int, object> apply)
    {
        if (m_object == null)
        {
            return;
        }

        string path = m_properties!.EditPath;
        apply(0, m_object);
        _ = FollowEdit(path, m_object);

        // The step is what makes the page unsaved.
        Step("asset_properties");
    }

    // The asset as it is now, after the baseline, as one undo step (its Execute puts back what is
    // already there, then tells the page).
    private void Step(string typeId) => Step(typeId, m_baseline);

    // The asset as it is now, after `before`, as one undo step.
    private void Step(string typeId, IReadOnlyList<byte> before)
    {
        List<byte> after = [];
        ObjectSnapshot.Take(m_object!, after);
        _ = Commands.Execute(new ObjectSnapshotCommand(() => m_object, [.. before], [.. after],
            typeId, Applied));
    }

    // The sections in their order: the notices, the asset's, the page's own, the facts.
    private void StackSections()
    {
        m_sections.Clear();
        m_sections.Add("notices", NoticesTitle, m_notices);
        if (m_showsAssetRows && (m_properties != null))
        {
            m_sections.Add("asset", m_assetTitle, m_properties);
        }

        foreach (OwnSection own in m_own)
        {
            m_sections.Add(own.Key, own.Title, own.Source!);
        }

        m_sections.Add("facts", FactsTitle, m_facts);
    }

    private void Applied()
    {
        // What the next step starts from.
        ObjectSnapshot.Take(m_object!, m_baseline);

        // An undo or a preset wrote it behind the source.
        m_properties!.Refresh();
        OnObjectChanged();
    }

    private struct OwnSection
    {
        public string Key;

        public string Title;

        /// The page's, which outlives its sections.
        public IPropertySource? Source;
    }
}
