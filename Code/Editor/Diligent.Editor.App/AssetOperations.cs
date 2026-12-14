using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.VFS;
using Diligent.Engine.Project;

namespace Diligent.Editor.App;

// What can be done to the project's assets and groups: rename, duplicate, a move into another group,
// delete, a new group, the export flag, cook. One place for each, so the assets browser's menus,
// keys and drops and an agent's delete over MCP do the same thing: an asset's pages close before it
// goes, the default scene is let go when it does, the cooked mirror follows a rename and a move, and
// nothing changes the databases while a cook reads them (it waits for the cook, saying so). A name
// is checked by AssetNames, Create Asset's and Save As's rule.

/// What an AssetOperations works over.
public sealed class AssetOperationsServices
{
    /// The project, and where what happened is said. Borrowed.
    public EditorContext? Context;

    /// The cook an operation waits for and a duplicate asks of; null: nothing waits (a test).
    /// Borrowed.
    public EditorCookService? Cook;

    /// Closes every page editing an asset, now (EditorPages.CloseAssetNow).
    public System.Action<Guid>? ClosePages { get; set; }

    /// Runs work after the event that asked for it (a confirmation's answer); unset: at once.
    public System.Action<System.Action>? Later { get; set; }
}

public sealed class AssetOperations
{
    private readonly AssetOperationsServices m_services;

    public AssetOperations(AssetOperationsServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
    }

    private EditorContext Context => m_services.Context!;

    private EditorProject? CurrentProject => m_services.Context?.Project;

    /// A cook reads the databases now: what changes them waits.
    private bool Locked => (m_services.Cook != null) && m_services.Cook.MutationLocked;

    /// The assets a group holds, all the way down.
    public static int CountAssets(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        int count = group.Instances.Count;
        foreach (Group child in group.Groups)
        {
            count += CountAssets(child);
        }

        return count;
    }

    /// The assets a group holds, all the way down, added to `outIds`.
    public static void CollectAssets(Group group, List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outIds);
        foreach (Instance instance in group.Instances)
        {
            outIds.Add(instance.Id);
        }

        foreach (Group child in group.Groups)
        {
            CollectAssets(child, outIds);
        }
    }

    /// Why nothing in `group` may change, appended to `outWhy` (nothing when it may): it is a
    /// plugin's content, read-only here (an official plugin's in an editor distribution).
    public static void ReadOnlyRefusal(Group group, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outWhy);
        if (group.Database.IsReadOnly(group))
        {
            _ = outWhy.Append(CultureInfo.InvariantCulture,
                $"{GroupPicker.ShownName(group)} is a plugin's content, read-only in this editor.");
        }
    }

    /// Why `group` may not be renamed, moved or deleted, appended to `outWhy` (nothing when it
    /// may): it is a plugin's content group (Plugins/&lt;id&gt;) or the one that holds them, which
    /// follow the plugins the project enables.
    public static void FixedRefusal(Group group, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outWhy);
        if (group.Database.IsFixed(group))
        {
            _ = outWhy.Append(GroupPicker.ShownName(group)).Append(
                " holds the plugins' content: it follows the plugins Project Settings enables.");
        }
    }

    /// Renames an asset: true when it was (or will be, after a cook), else false with why not
    /// appended to `outWhy`. Its cooked product's name follows, and the default scene's path.
    public bool Rename(Guid id, string name, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(outWhy);
        Instance? instance = Find(id);
        if (instance == null)
        {
            _ = outWhy.Append("That asset is gone.");
            return false;
        }

        if (instance.Name == name)
        {
            return true;
        }

        ReadOnlyRefusal(instance.OwningGroup, outWhy);
        if (outWhy.Length > 0)
        {
            return false;
        }

        AssetNames.Refusal(instance.OwningGroup, name, outWhy);
        if (outWhy.Length > 0)
        {
            return false;
        }

        if (Locked)
        {
            Wait(() => _ = Rename(id, name, new StringBuilder()), "Rename");
            return true;
        }

        // The project's rename, as an agent's asset_rename: the cooked product and the default
        // scene's path mirror follow.
        string oldPath = instance.GetPath();
        if (!CurrentProject!.RenameAsset(id, name, outWhy))
        {
            return false;
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Assets: renamed '{oldPath}' -> '{instance.GetPath()}'");
        return true;
    }

    /// Renames a group (not the top one): true when it was (or will be, after a cook), else false
    /// with why not appended to `outWhy`. The cooked group of its path follows, and the default
    /// scene's path where the scene was in it.
    public bool RenameGroup(Group group, string name, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outWhy);
        if (group.Parent == null)
        {
            _ = outWhy.Append("Content cannot be renamed.");
            return false;
        }

        if (group.Name == name)
        {
            return true;
        }

        FixedRefusal(group, outWhy);
        if (outWhy.Length == 0)
        {
            ReadOnlyRefusal(group, outWhy);
        }

        if (outWhy.Length > 0)
        {
            return false;
        }

        GroupNameRefusal(group.Parent, name, outWhy);
        if (outWhy.Length > 0)
        {
            return false;
        }

        string oldPath = group.GetPath();
        if (Locked)
        {
            Wait(() =>
            {
                ContentDatabase? sources = CurrentProject?.SourceDb;
                Group? found = (sources != null) ? GroupAt(sources, oldPath) : null;
                if (found != null)
                {
                    _ = RenameGroup(found, name, new StringBuilder());
                }
            }, "Rename");
            return true;
        }

        EditorProject project = CurrentProject!;
        if (project.SourceDb.RenameGroup(group, name).IsError)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Assets: rename FAILED for group '{oldPath}'");
            _ = outWhy.Append("The rename failed (see the Console).");
            return false;
        }

        Group? cooked = GroupAt(project.CookedDb, oldPath);
        if (cooked != null)
        {
            _ = project.CookedDb.RenameGroup(cooked, name);
        }

        // Its files follow it to its new folder, its subgroups' too.
        List<Instance> inside = [];
        ExportStaging.CollectAllInstances(group, inside);
        _ = project.PlaceInGroupFolders(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(inside));
        RefreshDefaultScenePath(project);
        MoveDefaultScenePathUnder(project, oldPath, group);
        GlobalLogger.Log(LogLevel.Information,
            $"Assets: renamed group '{oldPath}' -> '{group.GetPath()}'");
        return true;
    }

    /// A copy of an asset beside it ("Crate.2"), cooked so a builder's copy is pickable at once;
    /// null when it could not be made (said) or waits for a cook.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public Instance? Duplicate(Guid id)
    {
        Instance? source = Find(id);
        if (source == null)
        {
            return null;
        }

        {
            StringBuilder refused = new StringBuilder();
            ReadOnlyRefusal(source.OwningGroup, refused);
            if (refused.Length > 0)
            {
                Notify(NoticeKind.Warning, refused.ToString());
                return null;
            }
        }

        if (Locked)
        {
            Wait(() => _ = Duplicate(id), "Duplicate");
            return null;
        }

        string name = source.OwningGroup.UniqueInstanceName(source.Name);
        Instance? copy = CurrentProject!.SourceDb.CloneInstance(id, name);
        if (copy == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Assets: duplicate FAILED for '{source.GetPath()}'");
            Notify(NoticeKind.Error, "The duplicate failed (see the Console).");
            return null;
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Assets: duplicated '{source.GetPath()}' -> '{copy.GetPath()}'");
        Context.SetStatus(string.Create(CultureInfo.InvariantCulture,
            $"Duplicated as {copy.Name}."));
        m_services.Cook?.RequestCook();
        return copy;
    }

    /// A new group in `parent` named `wanted` ("Group", "Group.2" when taken), a folder on disk at
    /// once so it stays while empty; null when it could not be made or waits for a cook (and is
    /// made after it).
    public Group? CreateGroup(Group? parent, string wanted = "Group")
    {
        EditorProject? project = CurrentProject;
        if ((project == null) || (parent == null))
        {
            return null;
        }

        {
            // Nothing new beside the plugins' groups, nor in a read-only one.
            bool aboveLinks = parent.Database.IsFixed(parent) && !parent.Database.IsLinked(parent);
            StringBuilder refused = new StringBuilder();
            if (aboveLinks)
            {
                FixedRefusal(parent, refused);
            }
            else
            {
                ReadOnlyRefusal(parent, refused);
            }

            if (refused.Length > 0)
            {
                Notify(NoticeKind.Warning, refused.ToString());
                return null;
            }
        }

        if (Locked)
        {
            string parentPath = parent.GetPath();
            Wait(() =>
            {
                ContentDatabase? sources = CurrentProject?.SourceDb;
                Group? found = (sources != null) ? GroupAt(sources, parentPath) : null;
                if (found != null)
                {
                    _ = CreateGroup(found, wanted);
                }
            }, "New group");
            return null;
        }

        string name = parent.UniqueGroupName((wanted.Length == 0) ? "Group" : wanted);
        Group? created = parent.CreateGroup(name);
        if (created == null)
        {
            return null;
        }

        // The database is scanned from its folders: an empty group with no folder would vanish.
        string folder = created.GetPath();
        if (project.SourceDb.Mount is IWritableFileSystem writable)
        {
            _ = writable.CreateDirectory(folder);
        }

        GlobalLogger.Log(LogLevel.Information, $"Assets: created group '{folder}'");
        return created;
    }

    /// Whether the assets `ids` can move into `to`; when not, why appended to `outWhy`: they are
    /// all there already, or one's name is taken there. One not in the project is passed by.
    public bool CanMove(ReadOnlySpan<Guid> ids, Group to, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(outWhy);
        ReadOnlyRefusal(to, outWhy);
        if (outWhy.Length > 0)
        {
            return false;
        }

        if (to.Database.IsFixed(to) && !to.Database.IsLinked(to))
        {
            FixedRefusal(to, outWhy);
            return false;
        }

        int moving = 0;
        foreach (Guid id in ids)
        {
            Instance? instance = Find(id);
            if ((instance == null) || (instance.OwningGroup == to))
            {
                continue;
            }

            if (to.GetInstance(instance.Name) != null)
            {
                _ = outWhy.Append(CultureInfo.InvariantCulture,
                    $"{instance.Name} is already in {GroupPicker.ShownName(to)}");
                return false;
            }

            moving++;
        }

        if (moving == 0)
        {
            _ = outWhy.Append(CultureInfo.InvariantCulture,
                $"Already in {GroupPicker.ShownName(to)}");
        }

        return moving > 0;
    }

    /// Moves the assets `ids` into `to`: their files with them (ContentDatabase.MoveInstance), each
    /// cooked product's place in the cooked mirror following, the default scene's path kept true.
    /// One whose name is taken there stays, said; how many moved is said. Waiting for a cook, `to`
    /// is found again by its path when it runs (gone by then: nothing).
    public void MoveTo(ReadOnlySpan<Guid> ids, Group? to)
    {
        EditorProject? project = CurrentProject;
        if ((project == null) || (to == null))
        {
            return;
        }

        if (Locked)
        {
            string path = to.GetPath();
            List<Guid> waiting = [.. ids];
            Wait(() =>
            {
                ContentDatabase? sources = CurrentProject?.SourceDb;
                Group? found = (sources != null) ? GroupAt(sources, path) : null;
                if (found != null)
                {
                    MoveTo(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(waiting),
                        found);
                }
            }, "Move");
            return;
        }

        string shown = GroupPicker.ShownName(to);
        string toPath = to.GetPath();
        ProjectSettings settings = project.Settings;
        int moved = 0;

        // Their files follow them to the group's folder.
        List<Instance> movedAssets = [];
        foreach (Guid id in ids)
        {
            Instance? instance = Find(id);
            if ((instance == null) || (instance.OwningGroup == to))
            {
                continue;
            }

            if (to.GetInstance(instance.Name) != null)
            {
                Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                    $"{instance.Name} stays: {shown} has one of that name."));
                continue;
            }

            {
                StringBuilder refused = new StringBuilder();
                ReadOnlyRefusal(instance.OwningGroup, refused);
                if (refused.Length == 0)
                {
                    ReadOnlyRefusal(to, refused);
                }

                if (refused.Length > 0)
                {
                    Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                        $"{instance.Name} stays: {refused}"));
                    continue;
                }
            }

            string from = instance.GetPath();
            if (project.SourceDb.MoveInstance(id, to).IsError)
            {
                GlobalLogger.Log(LogLevel.Warning, $"Assets: move FAILED for '{from}'");
                Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                    $"{instance.Name} could not be moved (see the Console)."));
                continue;
            }

            moved++;
            movedAssets.Add(instance);
            GlobalLogger.Log(LogLevel.Information,
                $"Assets: moved '{from}' -> '{instance.GetPath()}'");

            // Its product's place in step: everything binds by guid, but the mirror only reads
            // true.
            if (project.CookedDb.GetInstance(id) != null)
            {
                Group? cooked = MakeGroupAt(project.CookedDb, toPath);
                if (cooked != null)
                {
                    _ = project.CookedDb.MoveInstance(id, cooked);
                }
            }

            // A manifest with no guid names the default scene by its path: the one moving from it
            // gives the manifest its guid, so the refresh below finds where it went.
            if ((settings.DefaultSceneId == Guid.Empty) && (settings.DefaultScene == from))
            {
                settings.DefaultSceneId = id;
            }
        }

        _ = project.PlaceInGroupFolders(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(movedAssets));
        RefreshDefaultScenePath(project);
        if (moved > 0)
        {
            Context.SetStatus((moved == 1)
                ? string.Create(CultureInfo.InvariantCulture, $"Moved 1 asset to {shown}.")
                : string.Create(CultureInfo.InvariantCulture,
                    $"Moved {moved} assets to {shown}."));
        }
    }

    /// What a confirmation names for `ids`: "Crate", "Crate and Barrel", "Crate, Barrel and Bell",
    /// "Crate, Barrel and 3 more"; nothing when none is there.
    public string Names(ReadOnlySpan<Guid> ids)
    {
        List<string> names = [];
        foreach (Guid id in ids)
        {
            Instance? instance = Find(id);
            if (instance != null)
            {
                names.Add(instance.Name);
            }
        }

        return names.Count switch
        {
            0 => string.Empty,
            1 => names[0],
            2 => string.Create(CultureInfo.InvariantCulture, $"{names[0]} and {names[1]}"),
            3 => string.Create(CultureInfo.InvariantCulture,
                $"{names[0]}, {names[1]} and {names[2]}"),
            _ => string.Create(CultureInfo.InvariantCulture,
                $"{names[0]}, {names[1]} and {names.Count - 2} more"),
        };
    }

    /// Deletes assets after the event that asked (their pages closed first), waiting for a cook;
    /// how many went is said.
    public void Delete(ReadOnlySpan<Guid> ids)
    {
        List<Guid> targets = [.. ids];
        RunLater(() => DeleteNow(targets));
    }

    /// One asset, now (an agent's delete, which has waited out any cook itself): its page closed,
    /// the default scene let go with it. False when it is not there or did not go.
    public bool DeleteOne(Guid id)
    {
        if ((CurrentProject == null) || !Remove(id))
        {
            return false;
        }

        ClearDefaultSceneIfGone();
        return true;
    }

    /// Deletes a group and all it holds after the event that asked, its assets' pages closed first,
    /// waiting for a cook; `whereNext` hears the group's parent before it goes, so what showed it
    /// moves away first. Nothing for the top group.
    public void DeleteGroup(Group group, System.Action<Group>? whereNext = null)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (group.Parent == null)
        {
            return;
        }

        {
            StringBuilder refused = new StringBuilder();
            FixedRefusal(group, refused);
            if (refused.Length == 0)
            {
                ReadOnlyRefusal(group, refused);
            }

            if (refused.Length > 0)
            {
                Notify(NoticeKind.Warning, refused.ToString());
                return;
            }
        }

        GroupDelete job = new GroupDelete
        {
            Path = group.GetPath(),
            WhereNext = whereNext,
        };
        RunLater(() => DeleteGroupNow(job));
    }

    /// Whether an export takes the asset whatever reaches it ("Always Export").
    public bool IsAlwaysExported(Guid id) =>
        (CurrentProject != null) && CurrentProject.ExportRoots.HasInstance(id);

    /// Whether an export takes everything in the group whatever reaches it.
    public bool IsAlwaysExported(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return (CurrentProject != null)
            && CurrentProject.ExportRoots.HasGroup(group.GetPath());
    }

    /// Flags the asset as always exported, or not; kept with the project at once.
    public void ToggleAlwaysExport(Guid id)
    {
        Instance? instance = Find(id);
        if (instance == null)
        {
            return;
        }

        bool now = CurrentProject!.ExportRoots.ToggleInstance(id);
        SaveExportRoots(now
            ? string.Create(CultureInfo.InvariantCulture,
                $"{instance.Name} is always exported.")
            : string.Create(CultureInfo.InvariantCulture,
                $"{instance.Name} is exported when reached."));
    }

    /// Flags everything in the group as always exported, or not; kept with the project at once.
    public void ToggleAlwaysExport(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (CurrentProject == null)
        {
            return;
        }

        bool now = CurrentProject.ExportRoots.ToggleGroup(group.GetPath());
        SaveExportRoots(now
            ? string.Create(CultureInfo.InvariantCulture,
                $"Everything in {group.Name} is always exported.")
            : string.Create(CultureInfo.InvariantCulture,
                $"{group.Name} is exported when reached."));
    }

    /// Cooks the assets and what they need; `force` rebuilds them.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void Cook(ReadOnlySpan<Guid> ids, bool force)
    {
        if ((m_services.Cook != null) && !ids.IsEmpty)
        {
            m_services.Cook.RequestCookFor(ids, force);
        }
    }

    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void CookGroup(Group group, bool force)
    {
        List<Guid> ids = [];
        CollectAssets(group, ids);
        Cook(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ids), force);
    }

    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void CookAll(bool force) => m_services.Cook?.RequestCook(force);

    /// Why `name` cannot name a group in `parent` (empty, a character a folder cannot hold, taken
    /// there), appended; nothing when it can.
    private static void GroupNameRefusal(Group parent, string name, StringBuilder outWhy)
    {
        if (name.Length == 0)
        {
            _ = outWhy.Append("Enter a name.");
            return;
        }

        foreach (char c in name)
        {
            if (AssetNames.Refused.Contains(c, StringComparison.Ordinal))
            {
                _ = outWhy.Append(CultureInfo.InvariantCulture, $"A name cannot hold {c}.");
                return;
            }
        }

        if (parent.GetGroup(name) != null)
        {
            _ = outWhy.Append(CultureInfo.InvariantCulture, $"{name} is already there.");
        }
    }

    /// The group at `path` in `db` (empty: the top); null when there is none.
    private static Group? GroupAt(ContentDatabase db, string path)
    {
        Group? group = db.RootGroup;
        foreach (string segment in path.Split('/'))
        {
            if (group == null)
            {
                break;
            }

            if (segment.Length > 0)
            {
                group = group.GetGroup(segment);
            }
        }

        return group;
    }

    /// The group at `path` in `db`, each group on the way made where it is not there yet (empty:
    /// the top): where the cooked mirror files a product that moved.
    private static Group? MakeGroupAt(ContentDatabase db, string path)
    {
        Group? group = db.RootGroup;
        foreach (string segment in path.Split('/'))
        {
            if (segment.Length > 0)
            {
                group = group?.CreateGroup(segment);
            }
        }

        return group;
    }

    /// The default scene's path mirror, from its guid, after the scene may have moved (a group's
    /// rename, a move), saved when it changed; nothing for a manifest with no guid.
    private static void RefreshDefaultScenePath(EditorProject project)
    {
        ProjectSettings settings = project.Settings;
        if (settings.DefaultSceneId == Guid.Empty)
        {
            return;
        }

        Instance? scene = project.SourceDb.GetInstance(settings.DefaultSceneId);
        if (scene == null)
        {
            return;
        }

        string path = scene.GetPath();
        if (settings.DefaultScene != path)
        {
            settings.DefaultScene = path;
            _ = project.SaveSettings();
        }
    }

    /// After a group's rename from `oldPath`, in a manifest with no guid: the default scene's path
    /// moved with the group when it was under it.
    private static void MoveDefaultScenePathUnder(EditorProject project, string oldPath,
        Group renamed)
    {
        ProjectSettings settings = project.Settings;
        if (settings.DefaultSceneId != Guid.Empty)
        {
            return;
        }

        string scene = settings.DefaultScene;
        if ((scene.Length > oldPath.Length)
            && scene.StartsWith(oldPath, StringComparison.Ordinal)
            && (scene[oldPath.Length] == '/'))
        {
            settings.DefaultScene = renamed.GetPath() + scene[oldPath.Length..];
            _ = project.SaveSettings();
        }
    }

    private Instance? Find(Guid id) => CurrentProject?.SourceDb.GetInstance(id);

    private void Notify(NoticeKind kind, string text) => Context.Notify(kind, text);

    private void RunLater(System.Action work)
    {
        if (m_services.Later != null)
        {
            m_services.Later(work);
            return;
        }

        work();
    }

    /// `work` again once the cook is idle, said.
    private void Wait(System.Action work, string what)
    {
        m_services.Cook!.RunWhenIdle(work);
        Notify(NoticeKind.Info, string.Create(CultureInfo.InvariantCulture,
            $"{what} waits for the cook to finish."));
    }

    private void DeleteNow(List<Guid> ids)
    {
        if (CurrentProject == null)
        {
            return;
        }

        if (Locked)
        {
            List<Guid> waiting = [.. ids];
            Wait(() => DeleteNow(waiting), "Delete");
            return;
        }

        int gone = 0;
        foreach (Guid id in ids)
        {
            if (Remove(id))
            {
                gone++;
            }
        }

        ClearDefaultSceneIfGone();

        // The next cook sweeps their products.
        Context.SetStatus((gone == 1)
            ? "Deleted 1 asset."
            : string.Create(CultureInfo.InvariantCulture, $"Deleted {gone} assets."));
    }

    private void DeleteGroupNow(GroupDelete job)
    {
        EditorProject? project = CurrentProject;
        if (project == null)
        {
            return;
        }

        if (Locked)
        {
            GroupDelete waiting = new GroupDelete
            {
                Path = job.Path,
                WhereNext = job.WhereNext,
            };
            job.WhereNext = null;
            Wait(() => DeleteGroupNow(waiting), "Delete");
            return;
        }

        Group? group = GroupAt(project.SourceDb, job.Path);
        if ((group == null) || (group.Parent == null))
        {
            return;
        }

        List<Guid> ids = [];
        CollectAssets(group, ids);
        if (m_services.ClosePages != null)
        {
            foreach (Guid id in ids)
            {
                m_services.ClosePages(id);
            }
        }

        // Away before the group goes.
        job.WhereNext?.Invoke(group.Parent);

        // DeleteGroup drops the group and all it holds: nothing of it is reached after.
        if (project.SourceDb.DeleteGroup(group).IsOk)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Assets: deleted group '{job.Path}' ({ids.Count} asset(s))");
            Context.SetStatus(string.Create(CultureInfo.InvariantCulture,
                $"Deleted {job.Path}."));
        }
        else
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Assets: delete FAILED for group '{job.Path}'");
            Notify(NoticeKind.Error, "The group's delete failed (see the Console).");
        }

        ClearDefaultSceneIfGone();
    }

    /// One asset: its pages closed first, then the instance deleted and logged.
    private bool Remove(Guid id)
    {
        Instance? instance = Find(id);
        if (instance == null)
        {
            return false;
        }

        {
            StringBuilder refused = new StringBuilder();
            ReadOnlyRefusal(instance.OwningGroup, refused);
            if (refused.Length > 0)
            {
                Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                    $"{instance.Name} stays: {refused}"));
                return false;
            }
        }

        string path = instance.GetPath();
        m_services.ClosePages?.Invoke(id);
        if (CurrentProject!.SourceDb.DeleteInstance(id).IsError)
        {
            GlobalLogger.Log(LogLevel.Warning, $"Assets: delete FAILED for '{path}'");
            return false;
        }

        // The next cook sweeps its product.
        GlobalLogger.Log(LogLevel.Information, $"Assets: deleted '{path}'");
        return true;
    }

    /// A delete may have taken the default scene with it: the manifest lets it go rather than keep
    /// a guid the player would fail on.
    private void ClearDefaultSceneIfGone()
    {
        EditorProject? project = CurrentProject;
        if ((project == null) || ((project.Settings.DefaultSceneId == Guid.Empty)
            && (project.Settings.DefaultScene.Length == 0)))
        {
            return;
        }

        bool there = (project.Settings.DefaultSceneId != Guid.Empty)
            ? (project.SourceDb.GetInstance(project.Settings.DefaultSceneId) != null)
            : (project.SourceDb.GetInstanceByPath(project.Settings.DefaultScene) != null);
        if (there)
        {
            return;
        }

        project.Settings.DefaultSceneId = Guid.Empty;
        project.Settings.DefaultScene = string.Empty;
        _ = project.SaveSettings();
        GlobalLogger.Log(LogLevel.Information,
            $"Assets: the default scene was deleted: cleared in the manifest");
    }

    private void SaveExportRoots(string said)
    {
        if (CurrentProject!.SaveExportRoots().IsError)
        {
            Notify(NoticeKind.Error, "The export roots could not be saved (export_roots.xml).");
            return;
        }

        Notify(NoticeKind.Info, said);
    }

    /// A group's delete waiting to run: the group by its path (found again when it runs, so a group
    /// gone meanwhile is never reached), and who hears where to go first.
    private sealed class GroupDelete
    {
        public string Path = string.Empty;

        public System.Action<Group>? WhereNext;
    }
}
