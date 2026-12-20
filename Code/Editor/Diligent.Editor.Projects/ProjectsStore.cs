using System;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using static Diligent.Xml.Serialization.XmlFormat;

using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Project;

/// The user's recent projects and the list's layout in a file of their own,
/// &lt;user-data&gt;/projects.xml: a settings store holding RecentProjectsSettings, which the launcher and
/// the editors of any version share without one rewriting the other's settings. The list lived in
/// the editor's store, editor.settings.xml, before; the first load with no projects.xml takes it
/// from there, once, and writes projects.xml, so a later load never looks there again.
public sealed class ProjectsStore
{
    public const string FileName = "projects.xml";

    /// The editor's own store under the user data folder, where the list was kept before.
    public const string EditorSettingsFileName = "editor.settings.xml";

    /// The list kept at `path`, taken once from the editor's store at `editorSettingsPath` (empty:
    /// none) while `path` is not there. DefaultPath and DefaultEditorSettingsPath are the user's.
    public ProjectsStore(string path, string editorSettingsPath)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(editorSettingsPath);
        Path = path;
        EditorSettingsPath = editorSettingsPath;
    }

    public string Path { get; }

    public string EditorSettingsPath { get; }

    /// The last Load took the list from the editor's store (and wrote projects.xml).
    public bool Migrated { get; private set; }

    /// &lt;user-data&gt;/projects.xml.
    public static string DefaultPath() =>
        CorePath.Join(SystemPaths.GetUserDataDirectory(), FileName);

    /// &lt;user-data&gt;/editor.settings.xml.
    public static string DefaultEditorSettingsPath() =>
        CorePath.Join(SystemPaths.GetUserDataDirectory(), EditorSettingsFileName);

    /// The user's: DefaultPath, taken once from DefaultEditorSettingsPath.
    public static ProjectsStore ForUser() =>
        new ProjectsStore(DefaultPath(), DefaultEditorSettingsPath());

    /// The file read into `store`. With no file yet, the list is taken from the editor's store when
    /// that has one (Migrated then says so), and projects.xml is written either way, so this
    /// happens once. A file that does not read is refused, not replaced.
    public Result Load(SettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        Migrated = false;
        if (FileSystem.FileExists(Path))
        {
            return Read(Path, store, false);
        }

        if ((EditorSettingsPath.Length > 0) && FileSystem.FileExists(EditorSettingsPath))
        {
            SettingsStore editor = new SettingsStore();
            if (Read(EditorSettingsPath, editor, true).IsOk)
            {
                RecentProjectsSettings? recent = editor.Find<RecentProjectsSettings>();
                if (recent != null)
                {
                    store.Section<RecentProjectsSettings>().CopyFrom(recent);
                    Migrated = true;
                }
            }
            else
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Projects: {EditorSettingsPath} did not read; the recent projects start empty");
            }
        }

        return Save(store);
    }

    /// The store written whole, through a temporary file moved over the old one.
    public Result Save(SettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        MemoryStream buffer = new MemoryStream();
        Result saved = store.Save(buffer, XmlSerializerFactory());
        if (saved.IsError)
        {
            return saved;
        }

        _ = FileSystem.CreateDirectory(new string(CorePath.Parent(Path)));
        return FileSystem.WriteFileAtomic(Path, buffer.Bytes);
    }

    /// A store file read against this library's own types: a section of any other passes through,
    /// expected in the editor's store (`othersExpected`) and warned about in projects.xml.
    internal static Result Read(string path, SettingsStore store, bool othersExpected)
    {
        using FileStream stream = new FileStream(path, FileMode.Read);
        if (!stream.IsValid)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        SerializableRegistry types = new SerializableRegistry();
        EditorProjectsSerializables.Register(types);
        return store.Load(stream, XmlSerializerFactory(), types, othersExpected);
    }

    /// The section `T` (one of this library's) of the editor's store at `editorSettingsPath`, the
    /// rest of the store passed over; null when the file or the section is not there.
    public static T? EditorSection<T>(string editorSettingsPath)
        where T : class, ISerializable
    {
        ArgumentNullException.ThrowIfNull(editorSettingsPath);
        if (!FileSystem.FileExists(editorSettingsPath))
        {
            return null;
        }

        SettingsStore editor = new SettingsStore();
        return Read(editorSettingsPath, editor, true).IsOk ? editor.Find<T>() : null;
    }
}
