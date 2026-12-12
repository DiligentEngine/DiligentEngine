using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.VFS;

using static Diligent.Xml.Serialization.XmlFormat;
using IoPath = System.IO.Path;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Editor.Project;

/// One answer: whether the user lets MCP tools reach `Folder` for the project at `Project` (both
/// absolute and normalised).
[Serialized(1)]
public sealed partial class McpFolderAnswer
{
    public string Project = string.Empty;

    public string Folder = string.Empty;

    public bool Allowed;
}

/// The user's answers on the folders outside a project its MCP tools may reach, one per project and
/// folder: a settings section of &lt;user-data&gt;/mcp-folders.xml.
[Serialized(1)]
public sealed partial class McpFolderAnswers
{
    public List<McpFolderAnswer> Answers = [];

    /// The answer for `folder` of `project`, or null when the user has given none.
    public McpFolderAnswer? Find(string project, string folder)
    {
        foreach (McpFolderAnswer answer in Answers)
        {
            if ((answer.Project == project) && (answer.Folder == folder))
            {
                return answer;
            }
        }

        return null;
    }

    /// Records the user's answer for `folder` of `project`, replacing an earlier one.
    public void Record(string project, string folder, bool allowed)
    {
        McpFolderAnswer? existing = Find(project, folder);
        if (existing != null)
        {
            existing.Allowed = allowed;
            return;
        }

        Answers.Add(new McpFolderAnswer
        {
            Project = project,
            Folder = folder,
            Allowed = allowed,
        });
    }
}

/// A project's listed folders split by the user's answers: those approved, and those not yet
/// answered (a folder the user refused is in neither).
public sealed class McpFolderStanding
{
    public List<string> Approved { get; } = [];

    public List<string> Unanswered { get; } = [];
}

/// A project may list folders outside it that its MCP tools work in (ProjectSettings.McpFolders, a
/// game's sources beside it as "../Game"). The list grants nothing by itself: a project is a file
/// anyone can hand the user, and opening it must not widen what an agent may read and write. A host
/// lets its tools reach a listed folder only once the user has approved that folder for that
/// project. The answers, yes or no, are the user's, kept in their data (mcp-folders.xml), never in
/// the project; the editor asks for a folder not yet answered, and a headless host, with no one to
/// ask, applies only the approved ones.
public static class McpFolders
{
    /// The file in the user's data folder that holds the answers.
    public const string FileName = "mcp-folders.xml";

    /// Reads the answers from `root`'s FileName into `store`; none when the file is not there.
    /// Against a registry of this library's own sections, so a host that registered none (the
    /// headless one) still reads the answers rather than keeping them verbatim.
    public static Result Load(IFileSystem root, Diligent.Settings.Settings store)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(store);
        IStream? stream = root.Open(FileName, FileMode.Read);
        if (stream == null)
        {
            return Result.Ok;
        }

        SerializableRegistry registry = new SerializableRegistry();
        EditorProjectSerializables.RegisterAll(registry);
        Result loaded = store.Load(stream, XmlSerializerFactory(), registry);
        (stream as IDisposable)?.Dispose();
        return loaded;
    }

    /// Writes `store` to `root`'s FileName.
    public static Result Save(IFileSystem root, Diligent.Settings.Settings store)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (root is not IWritableFileSystem writable)
        {
            return Result.Fail(ErrorCode.NotSupported);
        }

        MemoryStream buffer = new MemoryStream();
        Result saved = store.Save(buffer, XmlSerializerFactory());
        if (saved.IsError)
        {
            return saved;
        }

        return writable.Save(FileName, buffer.Bytes);
    }

    /// `directory` made absolute against the working directory and normalised, as the answers name
    /// a project.
    public static string ProjectKey(string directory)
    {
        if (Path.IsAbsolute(directory))
        {
            return Path.NormalizeLexically(directory);
        }

        return Path.NormalizeLexically(IoPath.Join(FileSystem.CurrentDirectory, directory));
    }

    /// A project's listed folders, made absolute against its folder and normalised, as the answers
    /// and the path checks name them, appended. Empty entries are skipped.
    public static void Resolve(string projectDirectory, ProjectSettings settings,
        List<string> outFolders)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(outFolders);
        string project = ProjectKey(projectDirectory);
        foreach (string folder in settings.McpFolders)
        {
            if (folder.Length == 0)
            {
                continue;
            }

            // An absolute entry stands as it is; a relative one is the project's.
            string joined = Path.IsAbsolute(folder) ? folder : IoPath.Join(project, folder);
            outFolders.Add(Path.NormalizeLexically(joined));
        }
    }

    /// The project's listed folders split by `answers` into `outStanding`.
    public static void Stand(McpFolderAnswers answers, string projectDirectory,
        ProjectSettings settings, McpFolderStanding outStanding)
    {
        ArgumentNullException.ThrowIfNull(answers);
        ArgumentNullException.ThrowIfNull(outStanding);
        string project = ProjectKey(projectDirectory);
        List<string> listed = [];
        Resolve(projectDirectory, settings, listed);
        foreach (string folder in listed)
        {
            McpFolderAnswer? answer = answers.Find(project, folder);
            if (answer == null)
            {
                outStanding.Unanswered.Add(folder);
            }
            else if (answer.Allowed)
            {
                outStanding.Approved.Add(folder);
            }
        }
    }

    /// Stand over the answers kept in `answersDirectory` (the user's data folder; a test's own).
    /// With no file there, every listed folder is unanswered.
    public static void Stand(string answersDirectory, string projectDirectory,
        ProjectSettings settings, McpFolderStanding outStanding)
    {
        NativeFileSystem root = new NativeFileSystem(answersDirectory);
        Diligent.Settings.Settings store = new Diligent.Settings.Settings();
        if (Load(root, store).IsError)
        {
            // Whatever it read before it failed is not trusted: no folder is approved.
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: {FileName} does not read; no folder outside the project is approved");
            Stand(new McpFolderAnswers(), projectDirectory, settings, outStanding);
            return;
        }

        Stand(store.Section<McpFolderAnswers>(), projectDirectory, settings, outStanding);
    }
}
