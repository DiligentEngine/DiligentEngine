using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Pipeline.Core;

namespace Diligent.Editor.App;

/// What an EditorAssetCreation works over. The services are borrowed for its life; the callbacks are
/// its own.
public sealed class EditorAssetCreationServices
{
    /// Where a create that cannot run says why.
    public EditorContext? Context;

    /// The mutation gate a create waits on, and the cook a builder-backed asset gets.
    public EditorCookService? Cook;

    public BuilderRegistry? Builders;

    /// Opens the new asset's page.
    public System.Action<Instance>? OnOpenPage { get; set; }

    /// A new asset exists: the assets view rebuilds to show its row, since the File menu's path
    /// bypasses the view's own rebuild.
    public System.Action<Instance>? OnCreated { get; set; }
}

/// File &gt; New's create-and-open, out of the application. A creator writes the new asset into a
/// group (its default group, else the root, when none is picked); a scene becomes the project's
/// default when the settings name none; the assets view shows the new row and an asset a builder
/// cooks is cooked at once, so it can be picked; then its page opens. While a cook reads the
/// databases (their structure frozen) the create waits and runs when the cook is done.
///
/// A queued create holds this object and its creator, so the owner shuts the cook service down
/// (which drops the queue) before either goes.
public sealed class EditorAssetCreation
{
    private readonly EditorAssetCreationServices m_services;

    /// Borrowed: the session's.
    private EditorProject? m_project;

    public EditorAssetCreation(EditorAssetCreationServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
    }

    /// The creators as menu items, File &gt; New's and the assets browser's New: `add` puts each into
    /// `menu` (a creator with no category, in registration order) or into the submenu of its
    /// category (`inCategory`), the categories after the plain items (`separated`: past a
    /// separator), by name, each holding its creators in registration order.
    public static void AddCreatorItems(Menu menu, AssetCreatorRegistry creators, bool separated,
        System.Action<Menu, AssetCreator, bool> add)
    {
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(creators);
        ArgumentNullException.ThrowIfNull(add);
        List<string> categories = [];
        foreach (AssetCreator creator in creators)
        {
            if (creator.Category.Length == 0)
            {
                add(menu, creator, false);
                continue;
            }

            if (!categories.Contains(creator.Category))
            {
                categories.Add(creator.Category);
            }
        }

        categories.Sort(StringComparer.Ordinal);
        if (separated && (categories.Count > 0))
        {
            menu.AddSeparator();
        }

        foreach (string category in categories)
        {
            Menu submenu = menu.AddSubMenu(category);
            foreach (AssetCreator creator in creators)
            {
                if (creator.Category == category)
                {
                    add(submenu, creator, true);
                }
            }
        }
    }

    /// The project assets are created in; null between projects.
    public void SetProject(EditorProject? project) => m_project = project;

    /// `creator` writes a new asset into `group` (the creator's choice when null) and its page
    /// opens.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void CreateAndOpen(AssetCreator creator, Group? group = null, string name = "")
    {
        ArgumentNullException.ThrowIfNull(creator);
        EditorContext context = m_services.Context!;

        // The cook gate: the plan worker reads the databases with their structure frozen.
        if (m_services.Cook!.MutationLocked)
        {
            m_services.Cook.RunWhenIdle(() => CreateAndOpen(creator, group, name));
            context.Notify(NoticeKind.Info, "Create queued until the current cook finishes.");
            return;
        }

        if (m_project == null)
        {
            context.Notify(NoticeKind.Error, "Create failed: no project is open.");
            return;
        }

        Instance? instance = creator.Create(group, m_project.SourceDb.RootGroup,
            m_project.SourcesRoot(), name, m_project.CodeRoot());
        if (instance == null)
        {
            context.Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                $"Create failed: the {creator.Label} could not be written."));
            return;
        }

        AfterCreate(creator, instance);
        m_services.OnOpenPage?.Invoke(instance);
    }

    /// File &gt; New &lt;creator&gt;: an item per creator of the context's registry, in registration
    /// order, each creating and opening; a creator with a category goes in a submenu of that name
    /// (the categories after the plain items, by name). The menu bar's File menu leads with these.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void AddNewItems(Menu file) =>
        AddCreatorItems(file, m_services.Context!.Creators, false, (into, creator, inCategory) =>
            _ = into.AddItem(
                inCategory
                    ? creator.Label
                    : string.Create(CultureInfo.InvariantCulture, $"New {creator.Label}"),
                () => CreateAndOpen(creator)));

    /// What follows every creation, File &gt; New's and asset_create's alike: a first scene becomes
    /// the project's default, the assets view shows the new row, and a type a builder cooks is
    /// cooked so it is pickable at once.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void AfterCreate(AssetCreator creator, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(creator);
        ArgumentNullException.ThrowIfNull(instance);
        if (creator.SetsDefaultScene && (m_project != null)
            && (m_project.Settings.DefaultSceneId == Guid.Empty)
            && (m_project.Settings.DefaultScene.Length == 0))
        {
            m_project.Settings.DefaultSceneId = instance.Id;
            m_project.Settings.DefaultScene = instance.GetPath();
            _ = m_project.SaveSettings();
        }

        m_services.OnCreated?.Invoke(instance);
        if (m_services.Builders!.FindByTypeName(instance.TypeName) != null)
        {
            m_services.Cook!.RequestCook();
        }
    }
}
