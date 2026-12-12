using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

// The files an outside code editor reads in a project's Code folder, so it completes and checks the
// game's code against the engine's API. For VS Code, .vscode/extensions.json recommends the
// language's extension and .vscode/settings.json carries what it needs.
//
// They are generated, so they are written whenever they differ. A file a user may edit (the VS
// Code ones) is written when it is missing, and afterwards only while it is still what was last
// written: a ledger in the project's cache keeps the hash of each file written, and a file whose
// hash differs, or that was there before the ledger knew it, is the user's and is left.
//
// WHAT WENT WITH THE SCRIPT LANGUAGES. The Beef asked each registered script language for its
// DECLARATIONS (AngelScript's as.predefined, generated from the API its checks use) and for the
// VS Code extension and settings that read them. This engine's game code is C#, which an outside
// editor reads from the project's own .csproj: there is nothing for the engine to generate, and
// nothing to point an extension at. So `Files` is the VS Code pair alone, recommending the C#
// extension, and `IsDeclarationsFile` has no language to ask.
//
// `Keep` is unchanged and is the half that matters: it is the write-when-it-differs,
// leave-what-the-user-edited rule, and it is language neutral.

/// One tooling file: its path under the Code folder (forward slashes), its text, and whether a user
/// may edit it (then it is not written over their edit).
public sealed class CodeToolingFile
{
    public CodeToolingFile(string path, string text, bool userMay)
    {
        Path = path;
        Text = text;
        UserMay = userMay;
    }

    public string Path { get; }

    public string Text { get; }

    public bool UserMay { get; }
}

public static class CodeTooling
{
    /// Where Keep keeps what it wrote, in a project's cache folder.
    public const string LedgerFile = "code-tooling.txt";

    /// The extension an outside VS Code is asked to install for the project's code: C# is what a
    /// game is written in here.
    public const string VscodeExtension = "ms-dotnettools.csharp";

    private const string VscodeExtensions = ".vscode/extensions.json";

    private const string VscodeSettings = ".vscode/settings.json";

    /// Whether `pathInCode`, a path under the Code folder with forward slashes
    /// (".vscode/settings.json"), is a file written here for an outside editor. It is not the
    /// project's code, whatever its extension.
    public static bool IsToolingFile(string pathInCode) =>
        (pathInCode == VscodeExtensions) || (pathInCode == VscodeSettings);

    /// The tooling files, appended to `outFiles`: with `vscode` the two VS Code files, and nothing
    /// otherwise (see the note above: no language here generates declarations).
    public static void Files(bool vscode, List<CodeToolingFile> outFiles)
    {
        ArgumentNullException.ThrowIfNull(outFiles);
        if (!vscode)
        {
            return;
        }

        List<string> extensions = [VscodeExtension];

        // "key": value, one per entry. None today; the shape stays because a setting an editor
        // needs is a line here and nothing else.
        List<string> settings = [];
        string recommendations = AppendList(extensions, "[", "    ]", "        ", true);
        outFiles.Add(new CodeToolingFile(VscodeExtensions,
            $"{{\n    \"recommendations\": {recommendations}\n}}\n", true));
        outFiles.Add(new CodeToolingFile(VscodeSettings,
            AppendList(settings, "{", "}\n", "    ", false), true));
    }

    /// Writes `files` under `codeRoot` as the rules above say, keeping their hashes in the ledger
    /// at `ledgerPath`. Returns how many it wrote.
    public static int Keep(string codeRoot, string ledgerPath, IReadOnlyList<CodeToolingFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        // The ledger: a line per file written, its hash, a space, its path.
        List<(string Path, string Hash)> ledger = [];
        if (TryReadText(ledgerPath, out string ledgerText))
        {
            foreach (string line in ledgerText.Split('\n'))
            {
                int space = line.IndexOf(' ', StringComparison.Ordinal);
                if (space > 0)
                {
                    ledger.Add((line[(space + 1)..], line[..space]));
                }
            }
        }

        int written = 0;
        bool changed = false;
        foreach (CodeToolingFile file in files)
        {
            string onDisk = IoPath.Join(codeRoot, file.Path);
            string wanted = HashOf(file.Text);
            int known = -1;
            for (int i = 0; i < ledger.Count; i++)
            {
                if (ledger[i].Path == file.Path)
                {
                    known = i;
                }
            }

            if (TryReadText(onDisk, out string there))
            {
                string present = HashOf(there);
                if (present == wanted)
                {
                    if (known < 0)
                    {
                        // As it would have been written.
                        ledger.Add((file.Path, wanted));
                        changed = true;
                    }

                    continue;
                }

                // The user's: edited since it was written, or there before the ledger knew it.
                if (file.UserMay && ((known < 0) || (ledger[known].Hash != present)))
                {
                    continue;
                }
            }

            string? parent = IoPath.GetDirectoryName(onDisk);
            if (!string.IsNullOrEmpty(parent))
            {
                _ = MakeDirectories(parent);
            }

            if (!TryWriteText(onDisk, file.Text))
            {
                GlobalLogger.Log(LogLevel.Warning, $"Project: {onDisk} could not be written");
                continue;
            }

            written++;
            changed = true;
            if (known >= 0)
            {
                ledger[known] = (ledger[known].Path, wanted);
            }
            else
            {
                ledger.Add((file.Path, wanted));
            }
        }

        if (changed)
        {
            StringBuilder text = new StringBuilder();
            foreach ((string Path, string Hash) entry in ledger)
            {
                _ = text.AppendFormat(CultureInfo.InvariantCulture, "{0} {1}\n", entry.Hash,
                    entry.Path);
            }

            string? parent = IoPath.GetDirectoryName(ledgerPath);
            if (!string.IsNullOrEmpty(parent))
            {
                _ = MakeDirectories(parent);
            }

            if (!TryWriteText(ledgerPath, text.ToString()))
            {
                GlobalLogger.Log(LogLevel.Warning, $"Project: {ledgerPath} could not be written");
            }
        }

        return written;
    }

    /// `items` as a JSON list or object body: each on its own line after `open`, indented, then
    /// `close`; `quoted` puts each in quotes.
    private static string AppendList(List<string> items, string open, string close, string indent,
        bool quoted)
    {
        StringBuilder text = new StringBuilder();
        _ = text.Append(open);
        for (int i = 0; i < items.Count; i++)
        {
            _ = text.Append((i == 0) ? "\n" : ",\n");
            _ = text.Append(indent);
            if (quoted)
            {
                _ = text.Append('"');
            }

            _ = text.Append(items[i]);
            if (quoted)
            {
                _ = text.Append('"');
            }
        }

        if (items.Count > 0)
        {
            _ = text.Append('\n');
        }

        _ = text.Append(close);
        return text.ToString();
    }

    private static string HashOf(string text) =>
        Sha256.Of(Encoding.UTF8.GetBytes(text)).ToString();

    private static bool TryReadText(string path, out string text)
    {
        List<byte> bytes = [];
        if (FileSystem.ReadFile(path, bytes).IsError)
        {
            text = string.Empty;
            return false;
        }

        text = Encoding.UTF8.GetString(bytes.ToArray());
        return true;
    }

    private static bool TryWriteText(string path, string text) =>
        FileSystem.WriteFile(path, Encoding.UTF8.GetBytes(text)).IsOk;

    private static bool MakeDirectories(string directory)
    {
        if (string.IsNullOrEmpty(directory) || FileSystem.DirectoryExists(directory))
        {
            return true;
        }

        string? parent = IoPath.GetDirectoryName(directory);
        if (!string.IsNullOrEmpty(parent) && !MakeDirectories(parent))
        {
            return false;
        }

        return FileSystem.CreateDirectory(directory) || FileSystem.DirectoryExists(directory);
    }
}
