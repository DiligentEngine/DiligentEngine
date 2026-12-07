using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Json;

namespace Diligent.Mcp;

/// The folders a tool may read or write a file in by a path an agent gives it: the open project
/// and the folders outside it the user approved for it, the user's data folder, the temp folder,
/// and folders the user named (the host's start folder, --allow-path, the editor's
/// --mcp-allow-path and MCP allowedFolders). A path anywhere else is refused, so an agent cannot
/// be led to write over, or read, a file the user never put in its reach. Paths are compared by
/// their text (Path.NormalizeLexically): a link inside an allowed folder can still lead out of it.
public sealed class McpPathPolicy
{
    private readonly List<string> m_folders = [];
    private readonly List<string> m_projectFolders = [];
    private string m_project = string.Empty;

    /// The open project's folder, absolute and normalised; empty when none is open.
    public string Project => m_project;

    /// How many folders are allowed beside the project.
    public int FolderCount => m_folders.Count;

    /// The folders outside the open project the user approved for it, absolute and normalised.
    public IReadOnlyList<string> ProjectFolders => m_projectFolders;

    /// The open project's folder, empty when none is open, and the folders outside it the user
    /// approved for it (they go with it when another opens).
    public void SetProject(string folder, IReadOnlyList<string>? projectFolders = null)
    {
        m_project = string.IsNullOrEmpty(folder) ? string.Empty : Resolve(folder);
        m_projectFolders.Clear();
        if (projectFolders == null)
        {
            return;
        }

        foreach (string extra in projectFolders)
        {
            if (!string.IsNullOrEmpty(extra))
            {
                m_projectFolders.Add(Resolve(extra));
            }
        }
    }

    /// Allows folder and everything under it; empty is ignored, and a folder already allowed is
    /// not listed twice.
    public void AddFolder(string folder)
    {
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        string resolved = Resolve(folder);
        foreach (string known in m_folders)
        {
            if (string.Equals(known, resolved, StringComparison.Ordinal))
            {
                return;
            }
        }

        m_folders.Add(resolved);
    }

    /// The user's data folder and the temp folder.
    public void AddStandardFolders()
    {
        AddFolder(Core.SystemPaths.GetUserDataDirectory());
        AddFolder(System.IO.Path.GetTempPath());
    }

    /// Whether path is inside an allowed folder: if so outResolved holds it made absolute (against
    /// the working directory) and normalised; if not outError gets a message naming the folders
    /// that are allowed and how the user allows another.
    public bool Check(string path, out string outResolved, out string outError)
    {
        outResolved = string.Empty;
        if (string.IsNullOrEmpty(path))
        {
            outError = "no path given";
            return false;
        }

        string resolved = Resolve(path);
        if ((m_project.Length != 0) && Core.IO.Path.IsInside(resolved, m_project))
        {
            outResolved = resolved;
            outError = string.Empty;
            return true;
        }

        foreach (string folder in m_projectFolders)
        {
            if (Core.IO.Path.IsInside(resolved, folder))
            {
                outResolved = resolved;
                outError = string.Empty;
                return true;
            }
        }

        foreach (string folder in m_folders)
        {
            if (Core.IO.Path.IsInside(resolved, folder))
            {
                outResolved = resolved;
                outError = string.Empty;
                return true;
            }
        }

        StringBuilder message = new StringBuilder();
        _ = message.Append('\'').Append(path)
            .Append("' is outside the folders this host allows (");
        bool first = true;
        if (m_project.Length != 0)
        {
            _ = message.Append(m_project);
            first = false;
        }

        foreach (string folder in m_projectFolders)
        {
            if (!first)
            {
                _ = message.Append(", ");
            }

            _ = message.Append(folder);
            first = false;
        }

        foreach (string folder in m_folders)
        {
            if (!first)
            {
                _ = message.Append(", ");
            }

            _ = message.Append(folder);
            first = false;
        }

        if (first)
        {
            _ = message.Append("none");
        }

        _ = message.Append("); the user can allow a folder (Diligent.Tools.Mcp --allow-path <dir>,"
            + " the editor's --mcp-allow-path or its MCP allowedFolders setting, or the project's"
            + " mcpFolders once the user approves them in the editor)");
        outError = message.ToString();
        return false;
    }

    /// Check for an optional path argument: true with outResolved empty when arguments has none
    /// (or an empty one, so the tool keeps its default), true with it resolved when it is allowed,
    /// false with the refusal in outError otherwise.
    public bool CheckArgument(JsonValue? arguments, string key, out string outResolved,
        out string outError)
    {
        outResolved = string.Empty;
        outError = string.Empty;
        JsonValue? given = arguments?.Get(key);
        if ((given == null) || (given.AsString().Length == 0))
        {
            return true;
        }

        return Check(given.AsString(), out outResolved, out outError);
    }

    /// path made absolute against the working directory and normalised by its text.
    private static string Resolve(string path) =>
        Core.IO.Path.IsAbsolute(path)
            ? Core.IO.Path.NormalizeLexically(path)
            : Core.IO.Path.NormalizeLexically(Core.IO.Path.Join(Core.IO.FileSystem.CurrentDirectory, path));
}
