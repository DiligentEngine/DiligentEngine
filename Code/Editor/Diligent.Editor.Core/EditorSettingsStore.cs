using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Editor.Look;
using Diligent.Editor.Project;
using Diligent.VFS;

using static Diligent.Xml.Serialization.XmlFormat;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Core;

/// A content instance's type name is the asset type's FULL name
/// ("Diligent.Geometry.Pipeline.StaticMeshAsset"); the editor's filters, icons and thumbnail
/// generators name asset types by their SHORT name ("StaticMeshAsset"). These bridge the two.
public static class AssetTypeNames
{
    /// The segment after the last dot, or the whole name when it has none.
    public static string Short(string typeName)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        int dot = typeName.LastIndexOf('.');
        return (dot >= 0) ? typeName[(dot + 1)..] : typeName;
    }

    /// Whether an instance's type name names `wanted`, given as its full or its short name.
    public static bool Matches(string instanceTypeName, string wanted) =>
        (instanceTypeName == wanted) || (Short(instanceTypeName) == wanted);
}

/// One preference a domain contributes to the Preferences dialog. The get and set closures keep
/// where the value lives, usually the domain's own section of the user settings, the domain's
/// business.
public sealed class EditorSettingsBoolField
{
    public EditorSettingsBoolField(string label, string description, Func<bool> get,
        Action<bool> set)
    {
        Label = label;
        Description = description;
        Get = get;
        Set = set;
    }

    public string Label { get; }

    /// The tooltip; empty is none.
    public string Description { get; }

    public Func<bool> Get { get; }

    public Action<bool> Set { get; }
}

/// A domain's category of preference fields; the Preferences dialog renders every contribution
/// generically, the app hard coding nothing. Bool fields for now; kinds grow as domains need them.
public sealed class EditorSettingsContribution
{
    public EditorSettingsContribution(string category) => Category = category;

    /// Its Preferences tab, "Navigation"; one tab per category, shared by contributions naming it.
    public string Category { get; }

    public List<EditorSettingsBoolField> Bools { get; } = [];
}

/// The editor's USER LEVEL settings store, &lt;user-data&gt;/editor.settings.xml: the cross project
/// preference sections and the file plumbing. Hand editable XML, like the project files.
/// EditorSerializables.RegisterAll runs first so Load can instantiate the sections.
public static class EditorSettingsStore
{
    public const string FileName = "editor.settings.xml";

    /// The backend a loaded store keeps, so a section of a plugin's type (registered as the project
    /// opens, after the file was read) is read through it when first asked for.
    private static readonly SerializerFactory XmlFactory = XmlSerializerFactory();

    /// NotFound when the file is absent: a first run, the store staying empty and every section
    /// reading as its defaults. A file there that does not read is set aside first
    /// ("&lt;file&gt;.unreadable", UnreadableFiles.SetAside), so the defaults this run saves never write
    /// over the sections it held (the recent projects most painfully); the log says where it went.
    public static Result Load(IFileSystem root, SettingsStore store, string fileName = FileName)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(store);
        Result loaded;
        {
            // Closed before the file may be moved aside below.
            IStream? stream = root.Open(fileName, FileMode.Read);
            if (stream == null)
            {
                return Result.Fail(ErrorCode.NotFound);
            }

            loaded = store.Load(stream, XmlFactory);
            (stream as IDisposable)?.Dispose();
        }

        if (loaded.IsOk)
        {
            return Result.Ok;
        }

        if (UnreadableFiles.SetAside(root, fileName, out string aside).IsOk)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: {fileName} could not be read; it was moved to {aside} and the settings start again");
        }
        else
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: {fileName} could not be read, nor moved aside; the settings are not saved over it");
        }

        return loaded;
    }

    /// True when a settings file is there and does not read: a save refuses to replace it (a load
    /// that could not set it aside leaves it in place, and the sections it held are only there).
    public static bool IsSettingsFileUnreadable(IFileSystem root, string fileName)
    {
        ArgumentNullException.ThrowIfNull(root);
        IStream? stream = root.Open(fileName, FileMode.Read);
        if (stream == null)
        {
            return false;
        }

        SettingsStore probe = new SettingsStore();
        bool unreadable = probe.Load(stream, XmlSerializerFactory()).IsError;
        (stream as IDisposable)?.Dispose();
        return unreadable;
    }

    /// Persists the store to `root` (XML). Refused (AlreadyExists) over a file there that does not
    /// read, and NotSupported for a file system that cannot be written.
    public static Result Save(IFileSystem root, SettingsStore store, string fileName = FileName)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (root is not IWritableFileSystem writable)
        {
            return Result.Fail(ErrorCode.NotSupported);
        }

        if (IsSettingsFileUnreadable(root, fileName))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: {fileName} is there and does not read; not saved over it");
            return Result.Fail(ErrorCode.AlreadyExists);
        }

        MemoryStream buffer = new MemoryStream();
        Result saved = store.Save(buffer, XmlSerializerFactory());
        if (saved.IsError)
        {
            return saved;
        }

        return writable.Save(fileName, buffer.Bytes);
    }

    /// The canonical location, &lt;user-data&gt;/editor.settings.xml; the editor uses these, the tests
    /// the explicit forms above.
    public static Result LoadFromUserData(SettingsStore store) =>
        Load(new NativeFileSystem(SystemPaths.GetUserDataDirectory()), store);

    public static Result SaveToUserData(SettingsStore store)
    {
        string directory = SystemPaths.GetUserDataDirectory();
        _ = FileSystem.CreateDirectory(directory);
        return Save(new NativeFileSystem(directory), store);
    }
}

/// The one registration of every editor settings section type: the editor facing half's, the
/// headless project half's, the project manager's and the look's, each generated from the
/// declarations. A section type lives where its domain lives, but they are all registered here,
/// because a section a store cannot instantiate makes Load abort at that section and silently drop
/// everything after it: the empty project list incident. Once at startup, before the settings load.
public static class EditorSerializables
{
    /// Into the global registry unless another is given.
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        EditorProjectsSerializables.RegisterAll(registry);
        EditorLookSerializables.RegisterAll(registry);
        EditorProjectSerializables.RegisterAll(registry);
        EditorCoreSerializables.RegisterAll(registry);

        // Hand written (it reads the version before its chord was text), so the generated
        // RegisterAll does not see it.
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(ShortcutOverrideEntry.TypeId, () => new ShortcutOverrideEntry());

        // THE BEEF ALSO REGISTERED SIX RENAMES here, for the types that moved from Editor.Core to
        // the headless project half in its own history (the recent projects, the export presets and
        // roots, the template manifests): a payload written before that move names them
        // `Sedulous.Editor.Core.<name>`. This engine has never written one, and decision 5's clean
        // break means no payload of the Beef's reads here at all, so there is nothing for a rename
        // to rescue. They are left out rather than carried as a lie.
    }
}

/// The editor facing half's serializable types (the settings sections), generated.
[SerializableRegistry]
public static partial class EditorCoreSerializables
{
}
