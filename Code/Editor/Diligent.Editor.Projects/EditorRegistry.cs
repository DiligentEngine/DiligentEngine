using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using static Diligent.Xml.Serialization.XmlFormat;

using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Project;

/// One editor the registry lists, as EditorRegistry.ReadListed read it.
public sealed class ListedEditor
{
    /// Its root, absolute.
    public string Root = string.Empty;

    /// The launcher installed it into its own folder, which it may delete.
    public bool Managed;

    /// What it says of itself; null when its folder is gone or no longer an editor.
    public EditorInfo? Info;
}

/// The editors this user has: &lt;user-data&gt;/editors.xml, a settings store holding
/// EditorRegistrySettings, in a file of its own so that a launcher and the editors it starts, of
/// any version, share it.
///
/// Nothing is kept between calls: each read reads the file, and each change reads it again just
/// before it writes (whole, through a temporary file moved over it), so a change made by another
/// program meanwhile is kept, and only a true race loses the other's last change. Each editor it
/// lists is read again (EditorInfo.Read) when it is used: one whose folder is gone or no longer an
/// editor is missing, not an error.
public sealed class EditorRegistry
{
    public const string FileName = "editors.xml";

    /// Under the user data folder: where the launcher installs editors, each in its display.
    public const string ManagedFolder = "Editors";

    /// The registry kept in the file at `path` (DefaultPath for the user's own).
    public EditorRegistry(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        Path = path;
    }

    public string Path { get; }

    /// The user's registry file, &lt;user-data&gt;/editors.xml.
    public static string DefaultPath() =>
        CorePath.Join(SystemPaths.GetUserDataDirectory(), FileName);

    /// Where the launcher installs editors, &lt;user-data&gt;/Editors.
    public static string ManagedDirectory() =>
        CorePath.Join(SystemPaths.GetUserDataDirectory(), ManagedFolder);

    /// The file read into `store`, whose EditorRegistrySettings section is the registry; a file
    /// not there yet is an empty registry. Its sections resolve against this library's own types,
    /// so a host need not have registered them; one it does not know passes through a later save.
    public Result Load(SettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (!FileSystem.FileExists(Path))
        {
            return Result.Ok;
        }

        using FileStream stream = new FileStream(Path, FileMode.Read);
        if (!stream.IsValid)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        SerializableRegistry types = new SerializableRegistry();
        EditorProjectsSerializables.Register(types);
        return store.Load(stream, XmlSerializerFactory(), types);
    }

    /// Reads the file, lets `change` change the registry, and writes it back. Refused, the file
    /// left as it is, when it does not read (a damaged registry is not replaced by an empty one)
    /// or cannot be written.
    public Result Change(Action<EditorRegistrySettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        SettingsStore store = new SettingsStore();
        Result loaded = Load(store);
        if (loaded.IsError)
        {
            return loaded;
        }

        change(store.Section<EditorRegistrySettings>());
        MemoryStream buffer = new MemoryStream();
        Result saved = store.Save(buffer, XmlSerializerFactory());
        if (saved.IsError)
        {
            return saved;
        }

        _ = FileSystem.CreateDirectory(new string(CorePath.Parent(Path)));
        return FileSystem.WriteFileAtomic(Path, buffer.Bytes);
    }

    /// Lists the editor at `root` (made absolute), or marks one listed already as `managed` or
    /// not. InvalidArgument when `root` is no editor (EditorInfo.Read).
    public Result Register(string root, bool managed = false)
    {
        EditorInfo info = new EditorInfo();
        if (EditorInfo.Read(root, info).IsError)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        return Change(registry =>
        {
            RegisteredEditor? editor = registry.Find(info.Root);
            if (editor == null)
            {
                editor = new RegisteredEditor { Root = info.Root };
                registry.Editors.Add(editor);
            }

            editor.Managed = managed;
        });
    }

    /// Lists the editor at `root` (made absolute) unless it is listed already, which keeps how it
    /// was listed: a launcher listing the checkout it runs from, which the user may have listed
    /// before. InvalidArgument when `root` is no editor.
    public Result Adopt(string root)
    {
        EditorInfo info = new EditorInfo();
        if (EditorInfo.Read(root, info).IsError)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        return Change(registry =>
        {
            if (registry.Find(info.Root) == null)
            {
                registry.Editors.Add(new RegisteredEditor { Root = info.Root });
            }
        });
    }

    /// Takes the editor at `root` off the list; its folder is not touched. True when it was
    /// listed.
    public Result<bool> Unregister(string root)
    {
        string absolute = EditorInfo.Absolute(root);
        bool removed = false;
        Result changed = Change(registry =>
        {
            RegisteredEditor? editor = registry.Find(absolute);
            if (editor != null)
            {
                _ = registry.Editors.Remove(editor);
                removed = true;
            }
        });
        return changed.IsError ? Result<bool>.Fail(changed.Error) : Result<bool>.Ok(removed);
    }

    /// Records `executable` (made absolute) as the launcher that ran last.
    public Result RecordLauncher(string executable)
    {
        string absolute = EditorInfo.Absolute(executable);
        return Change(registry => registry.LauncherPath = absolute);
    }

    /// The launcher that ran last, whether or not it is still there; false when none is recorded
    /// or the file does not read.
    public bool LauncherPath(out string path)
    {
        path = string.Empty;
        SettingsStore store = new SettingsStore();
        if (Load(store).IsError)
        {
            return false;
        }

        path = store.Section<EditorRegistrySettings>().LauncherPath;
        return path.Length > 0;
    }

    /// Each listed editor in the list's order into `listed`: its root, how it was listed, and what
    /// it says of itself read again (null when it is gone or no longer an editor). False when the
    /// file does not read.
    public bool ReadListed(List<ListedEditor> listed)
    {
        ArgumentNullException.ThrowIfNull(listed);
        SettingsStore store = new SettingsStore();
        if (Load(store).IsError)
        {
            return false;
        }

        foreach (RegisteredEditor editor in store.Section<EditorRegistrySettings>().Editors)
        {
            EditorInfo info = new EditorInfo();
            listed.Add(new ListedEditor
            {
                Root = editor.Root,
                Managed = editor.Managed,
                Info = EditorInfo.Read(editor.Root, info).IsOk ? info : null,
            });
        }

        return true;
    }

    /// The editor the registry gives a project stamped `stamp` ("major.minor.patch"): the
    /// preferred (EditorInfo.Prefer) of the listed editors of that version that can run (a
    /// checkout's built). Null when there is none, or the file does not read.
    public EditorInfo? Pick(string stamp)
    {
        if (string.IsNullOrEmpty(stamp))
        {
            return null;
        }

        List<ListedEditor> listed = [];
        return ReadListed(listed) ? PickFrom(listed, stamp) : null;
    }

    /// The newest editor listed that can run (NewestFrom); null when there is none, or the file
    /// does not read.
    public EditorInfo? Newest()
    {
        List<ListedEditor> listed = [];
        return ReadListed(listed) ? NewestFrom(listed) : null;
    }

    /// Of the editors in `listed` that can run, the one of the highest version, and of those the
    /// preferred (EditorInfo.Prefer): what a project no listed editor matches can open in. Null
    /// when none can run.
    public static EditorInfo? NewestFrom(List<ListedEditor> listed)
    {
        ArgumentNullException.ThrowIfNull(listed);
        EditorInfo? best = null;
        foreach (ListedEditor editor in listed)
        {
            EditorInfo? info = editor.Info;
            if ((info == null) || (info.Executable.Length == 0))
            {
                continue;
            }

            if (best == null)
            {
                best = info;
                continue;
            }

            EngineVersionRelation relation =
                ProjectRegistry.CompareEngineVersions(info.Version, best.Version);
            if ((relation == EngineVersionRelation.ProjectNewer)
                || ((relation == EngineVersionRelation.Same) && EditorInfo.Prefer(info, best)))
            {
                best = info;
            }
        }

        return best;
    }

    /// A project stamped `stamp` against the editor it opens in, over `listed`: Same when an
    /// editor of its version runs; else the stamp against the newest that runs (ProjectOlder, it
    /// upgrades there; ProjectNewer, a newer engine than any listed made it; Unstamped); Same when
    /// none runs, there being nothing to compare it with.
    public static EngineVersionRelation RelationFrom(List<ListedEditor> listed, string stamp)
    {
        ArgumentNullException.ThrowIfNull(listed);
        if (PickFrom(listed, stamp) != null)
        {
            return EngineVersionRelation.Same;
        }

        EditorInfo? newest = NewestFrom(listed);
        return (newest == null)
            ? EngineVersionRelation.Same
            : ProjectRegistry.CompareEngineVersions(stamp ?? string.Empty, newest.Version);
    }

    /// Pick over `listed`, as ReadListed read it: the preferred editor of version `stamp` that can
    /// run; null when there is none.
    public static EditorInfo? PickFrom(List<ListedEditor> listed, string stamp)
    {
        ArgumentNullException.ThrowIfNull(listed);
        if (string.IsNullOrEmpty(stamp))
        {
            return null;
        }

        EditorInfo? best = null;
        foreach (ListedEditor editor in listed)
        {
            EditorInfo? info = editor.Info;
            if ((info != null) && (info.Version == stamp) && (info.Executable.Length > 0)
                && ((best == null) || EditorInfo.Prefer(info, best)))
            {
                best = info;
            }
        }

        return best;
    }
}
