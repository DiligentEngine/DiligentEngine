using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core.Serialization;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Core;

/// Where the editor opens code (Preferences &gt; Code): its own page, or an outside editor started
/// with a command. Editor is "builtin", "vscode" or "command". A command is a program and its
/// arguments, split at spaces outside double quotes, with {file}, {line}, {column} and {folder} (the
/// project's Code/ folder) put in each argument after the split, so a path with spaces stays one
/// argument. FileCommand opens a file at a line; FolderCommand opens the folder (empty: the system's
/// file manager shows it). VS Code is a preset of the two.
[Serialized(1)]
public sealed partial class EditorCodeEditorSettings
{
    public const string BuiltIn = "builtin";

    public const string Command = "command";

    public string Editor = BuiltIn;

    public string FileCommand = string.Empty;

    public string FolderCommand = string.Empty;

    /// A change to the project's code, a save here or in an outside editor, builds and reloads
    /// it; off, the change waits for Project > Build and Reload Code.
    [Appended]
    public bool ReloadOnSave = true;

    /// The user's reload on save preference, on when there is no store or no section yet.
    public static bool ReloadsOnSave(SettingsStore? user)
    {
        EditorCodeEditorSettings? code = user?.Find<EditorCodeEditorSettings>();
        return (code == null) || code.ReloadOnSave;
    }
}

/// A preset of the command preference: an outside editor the Code tab offers by name.
public readonly struct CodeEditorPreset
{
    public CodeEditorPreset(string id, string label, string fileCommand, string folderCommand)
    {
        Id = id;
        Label = label;
        FileCommand = fileCommand;
        FolderCommand = folderCommand;
    }

    /// The stored Editor value.
    public string Id { get; }

    /// What the Code tab shows.
    public string Label { get; }

    public string FileCommand { get; }

    public string FolderCommand { get; }
}

/// Where a code editor opens: a file on disk at a 1-based line and column (0: the start), and the
/// project's Code/ folder.
public readonly struct CodeLocation
{
    public CodeLocation(string file, uint line, uint column, string folder)
    {
        File = file;
        Line = line;
        Column = column;
        Folder = folder;
    }

    public string File { get; }

    public uint Line { get; }

    public uint Column { get; }

    public string Folder { get; }
}

/// The commands the preference names and how one is filled in.
public static class CodeEditorCommands
{
    /// The folder first, so a file opens in the window that has its project.
    public static readonly CodeEditorPreset[] Presets =
    [
        new CodeEditorPreset("vscode", "VS Code", "code {folder} --goto {file}:{line}:{column}",
            "code {folder}"),
    ];

    /// The commands `settings` names, into the two: a preset's, the user's (trimmed) for "command",
    /// and none (both left empty) for the built-in page or an id this build does not know. True when
    /// code opens outside (a file command is set).
    public static bool Of(EditorCodeEditorSettings? settings, out string fileCommand,
        out string folderCommand)
    {
        fileCommand = string.Empty;
        folderCommand = string.Empty;
        if (settings == null)
        {
            return false;
        }

        if (settings.Editor == EditorCodeEditorSettings.Command)
        {
            fileCommand = settings.FileCommand.Trim();
            folderCommand = settings.FolderCommand.Trim();
        }
        else
        {
            foreach (CodeEditorPreset preset in Presets)
            {
                if (settings.Editor == preset.Id)
                {
                    fileCommand = preset.FileCommand;
                    folderCommand = preset.FolderCommand;
                    break;
                }
            }
        }

        return fileCommand.Length > 0;
    }

    /// Splits a command into its program and arguments, appended to `outParts`: at spaces and tabs
    /// outside double quotes, the quotes removed. An empty command gives none.
    public static void Split(string command, List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(outParts);
        StringBuilder? part = null;
        bool quoted = false;
        foreach (char c in command)
        {
            if (c == '"')
            {
                quoted = !quoted;
                part ??= new StringBuilder();
            }
            else if (!quoted && ((c == ' ') || (c == '\t')))
            {
                if (part != null)
                {
                    outParts.Add(part.ToString());
                }

                part = null;
            }
            else
            {
                part ??= new StringBuilder();
                _ = part.Append(c);
            }
        }

        if (part != null)
        {
            outParts.Add(part.ToString());
        }
    }

    /// The command split (Split), the location put in each part's placeholders: the program first,
    /// then its arguments, appended to `outParts`. A line or column of 0 is written 1.
    public static void Expand(string command, CodeLocation at, List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);
        string[] names = ["{file}", "{line}", "{column}", "{folder}"];
        string[] values =
        [
            at.File,
            Math.Max(at.Line, 1).ToString(CultureInfo.InvariantCulture),
            Math.Max(at.Column, 1).ToString(CultureInfo.InvariantCulture),
            at.Folder,
        ];
        int first = outParts.Count;
        Split(command, outParts);
        for (int p = first; p < outParts.Count; p++)
        {
            string text = outParts[p];
            StringBuilder expanded = new StringBuilder();
            int i = 0;
            while (i < text.Length)
            {
                int which = 0;
                while ((which < names.Length)
                    && !text.AsSpan(i).StartsWith(names[which], StringComparison.Ordinal))
                {
                    which++;
                }

                if (which < names.Length)
                {
                    _ = expanded.Append(values[which]);
                    i += names[which].Length;
                }
                else
                {
                    _ = expanded.Append(text[i]);
                    i++;
                }
            }

            outParts[p] = expanded.ToString();
        }
    }
}
