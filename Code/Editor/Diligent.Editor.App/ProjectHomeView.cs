using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Reflection;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.Settings;

namespace Diligent.Editor.App;

/// The Project panel with a project open, in two columns over its markup
/// (Data/Editor/ProjectHome.xml). On the left the project: its picture, name, location (under ~) and
/// engine version, the settings that sum it up (those carrying a [SettingSummary], by that label,
/// each asset a link that opens it, a missing one in the warning colour), and the player's window;
/// Show in Folder and Project Settings under them. On the right its scenes (the assets of the default
/// scene setting's type), each a card that opens it, with its thumbnail once the thumbnail service
/// has one and its type's icon until then; or, with none, a note with New Scene. Nothing here keeps a
/// list of its own: the rows come from ProjectSettings' reflection (SettingFields).
///
/// Refresh (each frame) fills it again when the settings changed (MarkChanged, from the settings'
/// save), the cook revision moved (assets added, renamed or removed) or the project's picture
/// changed, and asks again for the thumbnails the cards still lack.
public sealed class ProjectHomeView
{
    /// Its frame under the data root.
    public const string MarkupPath = "Editor/ProjectHome.xml";

    /// Borrowed.
    private readonly EditorContext m_context;

    /// Borrowed; null when there is none to watch.
    private readonly EditorCookService? m_cook;

    /// What the picture shows: kept while the view lives.
    private readonly List<Imaging.Image> m_pictures = [];

    private readonly Node? m_content;

    /// Shortens the location to ~.
    private readonly string m_home;

    private readonly List<Guid> m_scenes = [];

    private readonly List<string> m_rows = [];

    private readonly List<Card> m_cards = [];

    private System.Action<Guid>? m_onOpenAsset;

    private System.Action? m_onNewScene;

    private System.Action<string>? m_onShowFolder;

    private System.Action? m_onProjectSettings;

    private bool m_changed;

    private ulong m_cookRevision;

    private long m_thumbnailTime;

    /// Over `context`'s project, its frame `content` (the markup's: its parts by id); `cook`
    /// (nullable) says when the project's assets changed. Null `content` fills nothing.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public ProjectHomeView(EditorContext context, EditorCookService? cook, Node? content)
    {
        ArgumentNullException.ThrowIfNull(context);
        m_context = context;
        m_cook = cook;
        m_content = content;
        m_home = SystemPaths.HomeDirectory;
        Find<Button>("home-show-folder")?.SetOnClick(() =>
        {
            if ((m_onShowFolder != null) && (m_context.Project != null))
            {
                m_onShowFolder(m_context.Project.Directory);
            }
        });
        Find<Button>("home-settings")?.SetOnClick(() => m_onProjectSettings?.Invoke());
        foreach (string id in (string[])["home-new-scene", "home-first-scene"])
        {
            Find<Button>(id)?.SetOnClick(() => m_onNewScene?.Invoke());
        }

        Rebuild();
    }

    /// Its frame.
    public Node? Content => m_content;

    /// What it shows, for tests: the scenes, in order.
    public IReadOnlyList<Guid> Scenes => m_scenes;

    /// Each summary row as "Label: value".
    public IReadOnlyList<string> SummaryRows => m_rows;

    /// How many cards show their thumbnail.
    public int ThumbnailsShown
    {
        get
        {
            int shown = 0;
            foreach (Card card in m_cards)
            {
                shown += card.Shown ? 1 : 0;
            }

            return shown;
        }
    }

    /// Opens the asset with this guid in its page (the application's open path).
    public void SetOnOpenAsset(System.Action<Guid>? open) => m_onOpenAsset = open;

    /// Makes a scene and opens it (File > New Scene).
    public void SetOnNewScene(System.Action? create) => m_onNewScene = create;

    /// Shows the project's folder in the system's file manager.
    public void SetOnShowFolder(System.Action<string>? show) => m_onShowFolder = show;

    /// Opens the Project Settings dialog.
    public void SetOnProjectSettings(System.Action? open) => m_onProjectSettings = open;

    /// The settings changed: filled again at the next Refresh.
    public void MarkChanged() => m_changed = true;

    /// Fills it again when something it shows changed (see the class comment), and shows the scene
    /// thumbnails that have become ready.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void Refresh()
    {
        ulong revision = (m_cook != null) ? m_cook.Revision : 0;
        if (m_changed || (revision != m_cookRevision) || (ThumbnailTime() != m_thumbnailTime))
        {
            Rebuild();
        }

        ShowThumbnails();
    }

    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void Rebuild()
    {
        m_changed = false;
        m_cookRevision = (m_cook != null) ? m_cook.Revision : 0;
        m_thumbnailTime = ThumbnailTime();
        m_scenes.Clear();
        m_rows.Clear();
        m_cards.Clear();
        EditorProject? project = m_context.Project;
        if ((m_content == null) || (project == null))
        {
            return;
        }

        Side(project);
        SceneCards(project);
        ShowThumbnails();
    }

    /// A label of `text` with the sheet's `classes`.
    private static Label Text(string text, string classes = "")
    {
        Label label = new Label
        {
            Text = text,
        };
        if (classes.Length > 0)
        {
            label.AddClasses(classes);
        }

        return label;
    }

    private static void CollectInstances(Group group, string typeName,
        List<Instance> outInstances)
    {
        foreach (Instance instance in group.Instances)
        {
            if (AssetTypeNames.Matches(instance.TypeName, typeName))
            {
                outInstances.Add(instance);
            }
        }

        foreach (Group child in group.Groups)
        {
            CollectInstances(child, typeName, outInstances);
        }
    }

    /// The frame's part with this id, as a T; null when it has none.
    private T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    private long ThumbnailTime()
    {
        EditorProject? project = m_context.Project;
        if (project == null)
        {
            return 0;
        }

        return FileSystem.TryStat(ProjectScaffold.ThumbnailPath(project.Directory), out _,
            out long time)
            ? time
            : 0;
    }

    private void OpenAsset(Guid id) => m_onOpenAsset?.Invoke(id);

    /// An asset setting's value: a link that opens the asset, its empty text when unset, or a
    /// warning when the asset is gone; `outText` gets what it says.
    private Node AssetValue(Guid id, string emptyText, out string outText)
    {
        if (id == Guid.Empty)
        {
            outText = emptyText;
            return Text(emptyText, "home-value dim");
        }

        Instance? instance = m_context.Project!.SourceDb.GetInstance(id);
        if (instance == null)
        {
            outText = "(missing)";
            return Text(outText, "home-value missing");
        }

        outText = instance.Name;
        Button link = new Button
        {
            Text = instance.Name,
            Tooltip = instance.GetPath(),
        };
        link.AddClass("link");
        link.SetOnClick(() => OpenAsset(id));
        return link;
    }

    /// A summary row: its label, its value, and "Label: text" for the tests.
    private void AddRow(Node summary, string label, Node value, string text)
    {
        Panel row = new Panel();
        row.AddClass("home-row");
        row.AddChild(Text(label, "home-label"));
        row.AddChild(value);
        summary.AddChild(row);
        m_rows.Add(string.Create(CultureInfo.InvariantCulture, $"{label}: {text}"));
    }

    /// The left column: the picture, the name, and the summary.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void Side(EditorProject project)
    {
        ProjectSettings settings = project.Settings;
        Node? slot = Find<Node>("home-picture");
        if (slot != null)
        {
            // The pictures it showed go before their images.
            slot.RemoveAllChildren();
            m_pictures.Clear();
            slot.AddChild(ProjectPicture.Make(project.Directory, settings.Name, "home-picture",
                m_pictures));
        }

        Label? name = Find<Label>("home-name");
        if (name != null)
        {
            name.Text = (settings.Name.Length == 0) ? "(unnamed)" : settings.Name;
        }

        Node? summary = Find<Node>("home-summary");
        if (summary == null)
        {
            return;
        }

        summary.RemoveAllChildren();
        StringBuilder shortened = new StringBuilder();
        RecentProjects.ShortenHomePath(project.Directory, m_home, shortened);
        string location = shortened.ToString();
        Label place = Text(location, "home-value");
        place.Tooltip = project.Directory;
        AddRow(summary, "Location", place, location);
        AddRow(summary, "Engine version", Text(settings.EngineVersion, "home-value"),
            settings.EngineVersion);
        List<FieldAccessor> fields = [];
        SettingFields.Of(typeof(ProjectSettings), fields);
        foreach (FieldAccessor field in fields)
        {
            string? label = SettingFields.Summary(field);
            if (label == null)
            {
                continue;
            }

            _ = SettingFields.KindOf(field, out SettingKind kind);
            if (kind == SettingKind.Text)
            {
                // A name the setting holds, as the run behavior's class.
                string named = (field.GetBoxed(settings) as string) ?? string.Empty;
                string written = (named.Length != 0) ? named : "(none)";
                AddRow(summary, label,
                    Text(written, (named.Length != 0) ? "home-value" : "home-value dim"), written);
                continue;
            }

            if (kind != SettingKind.Asset)
            {
                // The summary names assets and names; the window has its own row.
                continue;
            }

            SettingAttribute setting = SettingFields.Setting(field)!;
            Guid id = (field.GetBoxed(settings) is Guid value) ? value : Guid.Empty;
            Node shown = AssetValue(id, setting.EmptyText ?? "Not set", out string text);
            AddRow(summary, label, shown, text);
        }

        string window = settings.WindowSummary();
        AddRow(summary, "Window", Text(window, "home-value"), window);
    }

    /// The right column: a card per scene, or the note for a project with none.
    private void SceneCards(EditorProject project)
    {
        ProjectSettings settings = project.Settings;
        Node? grid = Find<Node>("home-scenes");
        if (grid == null)
        {
            return;
        }

        grid.RemoveAllChildren();
        string sceneType = string.Empty;
        FieldAccessor? defaultScene = FieldAccessors.Find(typeof(ProjectSettings), "DefaultSceneId");
        if (defaultScene != null)
        {
            SettingAttribute? setting = SettingFields.Setting(defaultScene);
            if (setting?.AssetType != null)
            {
                sceneType = setting.AssetType;
            }
        }

        List<Instance> scenes = [];
        if (sceneType.Length > 0)
        {
            // A group keeps its instances and its groups in name order, so the walk is in order.
            CollectInstances(project.SourceDb.RootGroup, sceneType, scenes);
        }

        Label? count = Find<Label>("home-scene-count");
        if (count != null)
        {
            count.Text = string.Create(CultureInfo.InvariantCulture, $"{scenes.Count}");
        }

        bool any = scenes.Count > 0;
        grid.Displayed = any;
        Node? none = Find<Node>("home-no-scenes");
        if (none != null)
        {
            none.Displayed = !any;
        }

        Node? create = Find<Node>("home-new-scene");
        if (create != null)
        {
            // With none, the note has its own.
            create.Displayed = any;
        }

        string icon = string.Create(CultureInfo.InvariantCulture,
            $"Editor/Icons/Types/{((sceneType.Length == 0) ? "Asset" : sceneType)}.svg");
        foreach (Instance scene in scenes)
        {
            Guid id = scene.Id;
            Button card = new Button
            {
                Tooltip = scene.GetPath(),
            };
            card.AddClass("home-scene");
            card.SetOnClick(() => OpenAsset(id));
            Panel picture = new Panel
            {
                HitTestVisible = false,
            };
            picture.AddClass("home-scene-picture");
            GUI.Image stand = new GUI.Image
            {
                Source = icon,
            };
            stand.AddClass("home-scene-icon");
            picture.AddChild(stand);
            if (id == settings.DefaultSceneId)
            {
                picture.AddChild(Text("Default", "badge info"));
            }

            card.AddChild(picture);
            Panel body = new Panel
            {
                HitTestVisible = false,
            };
            body.AddClass("home-scene-body");
            body.AddChild(Text(scene.Name, "home-scene-name"));
            body.AddChild(Text(scene.GetPath(), "home-scene-path"));
            card.AddChild(body);
            grid.AddChild(card);
            m_scenes.Add(id);
            m_cards.Add(new Card
            {
                Id = id,
                Picture = picture,
                Icon = stand,
            });
        }
    }

    /// Puts each ready thumbnail in its card, in place of the type's icon.
    private void ShowThumbnails()
    {
        ThumbnailService? thumbnails = m_context.Thumbnails;
        if (thumbnails == null)
        {
            return;
        }

        foreach (Card card in m_cards)
        {
            if (card.Shown)
            {
                continue;
            }

            Drawable? drawable = thumbnails.Get(card.Id);
            if (drawable == null)
            {
                continue;
            }

            GUI.Image thumb = new GUI.Image
            {
                Fit = ObjectFit.Cover,
            };
            thumb.AddClass("home-scene-thumb");
            thumb.SetDrawable(drawable);
            card.Icon!.Displayed = false;
            card.Picture!.AddChildAt(thumb, 0);
            card.Shown = true;
        }
    }

    /// A scene's card: where its thumbnail goes, and the icon shown until then (both the tree's).
    private sealed class Card
    {
        public Guid Id;

        public Panel? Picture;

        public GUI.Image? Icon;

        public bool Shown;
    }
}
