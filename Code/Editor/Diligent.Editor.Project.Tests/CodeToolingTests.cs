using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Diligent.Core.IO;
using Diligent.Pipeline.Core;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// The tooling files an outside code editor reads in the Code folder: a generated file is written
/// when it differs; a file a user may edit is written when missing and again only while it is what
/// was last written, never over an edit or a file that was there first.
///
/// THE GENERATED FILE IN THE CASE IS A STAND IN. The Beef's was a language's declarations
/// (`as.predefined`), which this engine has none of; the rule being tested is "generated, so
/// written whenever it differs", and it is the same rule whatever the file is.
public sealed class CodeToolingTests
{
    [Fact]
    public void GeneratedFilesFollowAUsersEditIsKeptAFileThereFirstIsTheUsers()
    {
        using Scratch scratch = new Scratch("scratch_code_tooling");
        string code = IoPath.Join(scratch.Path, "Code");
        string ledger = IoPath.Join(scratch.Path, ".cache", CodeTooling.LedgerFile);
        string generated = IoPath.Join(code, "api.generated.json");
        string settingsPath = IoPath.Join(code, ".vscode", "settings.json");
        string extensionsPath = IoPath.Join(code, ".vscode", "extensions.json");

        List<CodeToolingFile> files =
        [
            new CodeToolingFile("api.generated.json", "{ \"a\": [] }\n", false),
            new CodeToolingFile(".vscode/settings.json", "{ \"a\": 1 }\n", true),
            new CodeToolingFile(".vscode/extensions.json", "{ }\n", true),
        ];

        // A user's extensions.json, there before anything was written.
        Assert.True(System.IO.Directory.CreateDirectory(IoPath.Join(code, ".vscode")).Exists);
        File.WriteAllText(extensionsPath, "{ \"mine\": true }\n");

        Assert.Equal(2, CodeTooling.Keep(code, ledger, files));
        Assert.Equal("{ \"a\": [] }\n", File.ReadAllText(generated, Encoding.UTF8));
        Assert.Equal("{ \"a\": 1 }\n", File.ReadAllText(settingsPath, Encoding.UTF8));
        Assert.Equal("{ \"mine\": true }\n", File.ReadAllText(extensionsPath, Encoding.UTF8));
        Assert.Equal(0, CodeTooling.Keep(code, ledger, files));

        // The API changed: the generated file and the settings nobody edited are written again.
        files[0] = new CodeToolingFile("api.generated.json", "{ \"a\": [], \"b\": [] }\n", false);
        files[1] = new CodeToolingFile(".vscode/settings.json", "{ \"a\": 2 }\n", true);
        Assert.Equal(2, CodeTooling.Keep(code, ledger, files));
        Assert.Equal("{ \"a\": 2 }\n", File.ReadAllText(settingsPath, Encoding.UTF8));

        // The user edits both; the generated one is written again, the settings kept.
        File.WriteAllText(generated, "// edited\n");
        File.WriteAllText(settingsPath, "{ \"a\": 2, \"mine\": 3 }\n");
        files[1] = new CodeToolingFile(".vscode/settings.json", "{ \"a\": 3 }\n", true);
        Assert.Equal(1, CodeTooling.Keep(code, ledger, files));
        Assert.Equal(files[0].Text, File.ReadAllText(generated, Encoding.UTF8));
        Assert.Equal("{ \"a\": 2, \"mine\": 3 }\n",
            File.ReadAllText(settingsPath, Encoding.UTF8));

        // A file the user removed is written again.
        File.Delete(settingsPath);
        Assert.Equal(1, CodeTooling.Keep(code, ledger, files));
        Assert.Equal("{ \"a\": 3 }\n", File.ReadAllText(settingsPath, Encoding.UTF8));
    }

    /// The VS Code pair is what `Files` writes, and both are tooling files rather than the
    /// project's code, so a watch never imports them as assets.
    [Fact]
    public void TheVscodePairIsToolingAndNotTheProjectsCode()
    {
        List<CodeToolingFile> files = [];
        CodeTooling.Files(false, files);
        Assert.Empty(files);

        CodeTooling.Files(true, files);
        Assert.Equal(2, files.Count);
        Assert.Equal(".vscode/extensions.json", files[0].Path);
        Assert.Contains(CodeTooling.VscodeExtension, files[0].Text, StringComparison.Ordinal);
        Assert.Equal(".vscode/settings.json", files[1].Path);
        foreach (CodeToolingFile file in files)
        {
            Assert.True(file.UserMay, file.Path);
            Assert.True(CodeTooling.IsToolingFile(file.Path), file.Path);
        }

        Assert.False(CodeTooling.IsToolingFile("Enemies/Boss.cs"));
        Assert.False(CodeTooling.IsToolingFile(".vscode/launch.json"));
    }

    /// A tooling file written under Code/ is not adopted as the project's code, whatever its
    /// extension: the adopt pass asks CodeTooling first.
    [Fact]
    public void AToolingFileIsNotAdoptedAsCode()
    {
        using Scratch scratch = new Scratch("scratch_code_tooling_adopt");
        string dir = IoPath.Join(scratch.Path, "Game");
        Assert.True(EditorProject.Create(dir, "Game").IsOk);
        using EditorProject? project = EditorProject.Open(dir);
        Assert.NotNull(project);
        List<CodeToolingFile> files = [];
        CodeTooling.Files(true, files);
        Assert.Equal(2, CodeTooling.Keep(project.CodeRoot(),
            IoPath.Join(project.CacheRoot(), CodeTooling.LedgerFile), files));

        // Nothing is imported: every path a watch would report here is a tooling file, and the
        // project has no importers wired anyway.
        List<string> changed = [];
        foreach (CodeToolingFile file in files)
        {
            changed.Add($"{SourceGroups.Code}/{file.Path}");
        }

        Assert.Equal(0, project.AdoptNewCode(changed.ToArray(),
            new Pipeline.Importer.ImporterRegistry()));
    }

    /// A scratch folder under the working directory, gone at the end of the case.
    private sealed class Scratch : IDisposable
    {
        public Scratch(string name)
        {
            Path = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Path);
        }

        public string Path { get; }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(Path);
    }
}
