using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Pipeline.Core;
using Diligent.VFS;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

// EditorCodeOpener: where the editor opens code, by the user's Code Editor preference
// (EditorCodeEditorSettings). An outside editor gets its command with the file, line, column and the
// project's Code/ folder put in; the built-in editor opens the asset's page at the line, and a file
// in the project's code folders (Code/, Plugins/) that is no asset (a .csproj) as plain text. A command that does not start falls
// back to the built-in editor, saying so. The Code folder opens in the outside editor's folder
// command, or the system's file manager. Every way the user opens code comes here (the Assets
// browser, a log line, the menu); an agent's page_open keeps its page.

/// What an EditorCodeOpener works over. The context is borrowed; the callbacks are its own.
public sealed class EditorCodeOpenerServices
{
    /// The project, the user's store, notices.
    public EditorContext? Context;

    /// Opens (or brings forward) the page for an asset; null when it has none.
    public Func<Instance, EditorPage?>? OpenPage { get; set; }

    /// Opens a page showing a file that is no asset as plain text; null when it cannot.
    public Func<string, EditorPage?>? OpenFile { get; set; }

    /// Starts a program and leaves it running; Process.LaunchDetached unless a test records it.
    public Func<string, IReadOnlyList<string>, bool>? Launch { get; set; }

    /// Shows a folder in the system's file manager.
    public System.Action<string>? ShowFolder { get; set; }

    /// Called before an outside editor starts, so the Code folder holds what it reads.
    public System.Action? BeforeLaunch { get; set; }
}

public sealed class EditorCodeOpener
{
    private readonly EditorCodeOpenerServices m_services;

    public EditorCodeOpener(EditorCodeOpenerServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
        m_services.Launch ??= static (program, arguments) =>
            Process.LaunchDetached(program, arguments);
    }

    /// Whether the asset's file is code (it lives in the project's Code/ folder).
    public static bool IsCode(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return SourcePath.AfterFolder(instance.SourceName, SourceGroups.Code,
            out ReadOnlySpan<char> rest) && !rest.IsEmpty;
    }

    /// Opens `file` (a path on disk) at `line` and `column` (1-based; 0 is the start) where the
    /// preference says, or in the built-in editor when `builtIn`. An empty `file` opens the
    /// project's Code/ folder. False when nothing opened.
    public bool Open(string file, uint line, uint column, bool builtIn = false)
    {
        EditorProject? project = m_services.Context?.Project;
        if (project == null)
        {
            return false;
        }

        string folder = project.CodeRoot();
        bool outside = CodeEditorCommands.Of(Preference(), out string fileCommand,
            out string folderCommand);
        if (string.IsNullOrEmpty(file))
        {
            if (!builtIn && (folderCommand.Length > 0)
                && Launch(folderCommand, new CodeLocation(string.Empty, 0, 0, folder)))
            {
                return true;
            }

            if (m_services.ShowFolder == null)
            {
                return false;
            }

            m_services.ShowFolder(folder);
            return true;
        }

        if (!builtIn && outside)
        {
            if (Launch(fileCommand, new CodeLocation(file, line, column, folder)))
            {
                return true;
            }

            Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                $"{ProgramOf(fileCommand)} did not start; the file opens here instead."));
        }

        return OpenBuiltIn(project, file, line, column);
    }

    /// Opens a code asset where the preference says (the Assets browser's Open), or in the built-in
    /// editor when `builtIn`. False when it is not code, or nothing opened.
    public bool OpenAsset(Instance instance, bool builtIn = false)
    {
        ArgumentNullException.ThrowIfNull(instance);
        EditorProject? project = m_services.Context?.Project;
        return (project != null) && IsCode(instance)
            && Open(project.SourceFile(instance.SourceName), 0, 0, builtIn);
    }

    /// Whether the preference is an outside editor: false for the built-in page.
    public bool OpensOutside =>
        (m_services.Context != null) && CodeEditorCommands.Of(Preference(), out _, out _);

    /// The program a command starts (its first part).
    private static string ProgramOf(string command)
    {
        List<string> parts = [];
        CodeEditorCommands.Split(command, parts);
        return (parts.Count == 0) ? command : parts[0];
    }

    // The source path a file on disk has: Code/ and its place under the code folder, or its place
    // under Sources/. Empty when it is under neither.
    private static string SourceNameOf(EditorProject project, string file)
    {
        string path = file.Replace('\\', '/');
        string code = project.CodeRoot().Replace('\\', '/');
        if (SourcePath.AfterFolder(path, code, out ReadOnlySpan<char> codeRest)
            && !codeRest.IsEmpty)
        {
            return CorePath.Join(SourceGroups.Code, codeRest);
        }

        string sources = project.SourcesRoot().Replace('\\', '/');
        return (SourcePath.AfterFolder(path, sources, out ReadOnlySpan<char> sourcesRest)
            && !sourcesRest.IsEmpty)
            ? new string(sourcesRest)
            : string.Empty;
    }

    // Whether a file on disk is under one of the project's code folders.
    private static bool InCodeFolder(EditorProject project, string file)
    {
        string path = file.Replace('\\', '/');
        foreach (string folder in CodeTree.Folders)
        {
            string root = CorePath.Join(project.Directory, folder).Replace('\\', '/');
            if (SourcePath.AfterFolder(path, root, out ReadOnlySpan<char> rest) && !rest.IsEmpty)
            {
                return true;
            }
        }

        return false;
    }

    private static Instance? FindBySource(Group? group, string name)
    {
        if (group == null)
        {
            return null;
        }

        foreach (Instance instance in group.Instances)
        {
            if (instance.SourceName == name)
            {
                return instance;
            }
        }

        foreach (Group child in group.Groups)
        {
            Instance? found = FindBySource(child, name);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private EditorCodeEditorSettings? Preference() =>
        m_services.Context!.UserEditorSettings?.Find<EditorCodeEditorSettings>();

    private bool Launch(string command, CodeLocation at)
    {
        List<string> parts = [];
        CodeEditorCommands.Expand(command, at, parts);
        if (parts.Count == 0)
        {
            return false;
        }

        m_services.BeforeLaunch?.Invoke();
        List<string> arguments = [];
        for (int i = 1; i < parts.Count; i++)
        {
            arguments.Add(parts[i]);
        }

        if (m_services.Launch!(parts[0], arguments))
        {
            return true;
        }

        GlobalLogger.Log(LogLevel.Warning,
            $"Editor: the code editor command did not start: {command}");
        return false;
    }

    // The asset whose file `file` is opens its page at the line; another file in the project's code
    // folders (Code/, Plugins/) opens as plain text.
    private bool OpenBuiltIn(EditorProject project, string file, uint line, uint column)
    {
        string name = SourceNameOf(project, file);
        Instance? instance = (name.Length == 0)
            ? null
            : FindBySource(project.SourceDb.RootGroup, name);
        EditorPage? page = null;
        if ((instance != null) && (m_services.OpenPage != null))
        {
            page = m_services.OpenPage(instance);
        }
        else if ((instance == null) && (m_services.OpenFile != null)
            && InCodeFolder(project, file) && FileSystem.FileExists(file))
        {
            page = m_services.OpenFile(file);
        }

        if (page == null)
        {
            Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                $"No page here opens {new string(CorePath.Filename(file))}."));
            return false;
        }

        if ((line > 0) && (page is ICodePage code))
        {
            code.ShowLine(line, column);
        }

        return true;
    }

    private void Notify(NoticeKind kind, string message) =>
        m_services.Context?.Notify(kind, message);
}
