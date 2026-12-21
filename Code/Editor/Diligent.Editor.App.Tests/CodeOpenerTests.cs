using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App.Tests;

/// A script asset for the opener's cases: an Asset, so its file name IS its source name, which
/// is how the editor finds the asset a file belongs to. The Beef set the record's source name
/// directly through `using internal`; the record learns it here from the object it holds, as it
/// does for every asset in a real project.
[Serialized]
public sealed partial class OpenerAsset : Asset
{
    public override bool IsCode => true;
}

/// The registry for this suite's serializable types, generated from the declarations.
[SerializableRegistry]
public static partial class EditorAppTestSerializables
{
}

/// Where code opens, over a scratch project with one script asset in Code/: the built-in page at
/// the line by default; an outside editor's command with the location put in when the preference
/// names one; the built-in page, with a warning, when that command does not start; the Code
/// folder in the folder command or the file manager; Open in Built-in Editor whatever the
/// preference; and a file in the Code folder that is no asset as plain text.
public class CodeOpenerTests
{
    [Fact]
    public void WithNoPreferenceAFileOpensItsAssetsPageAtTheLine()
    {
        using Bed bed = new Bed();
        Assert.True(bed.Opener.Open(bed.ScriptFile(), 12, 4));
        Assert.Single(bed.Opened);
        Assert.Same(bed.Script, bed.Opened[0]);
        Assert.Equal(12u, bed.Page.Line);
        Assert.Equal(4u, bed.Page.Column);
        Assert.Empty(bed.Launched);

        // A file no asset names opens nothing, and says so.
        Assert.False(bed.Opener.Open(CorePath.Join(bed.CodeRoot(), "Holdout.csproj"), 0, 0));
        Assert.Single(bed.Warnings);
    }

    [Fact]
    public void VSCodeGetsTheFolderAndTheFileAtItsLineACodeAssetOpensThereToo()
    {
        using Bed bed = new Bed();
        bed.Prefer("vscode");

        string file = bed.ScriptFile();
        Assert.True(bed.Opener.Open(file, 7, 0));
        Assert.Single(bed.Launched);

        List<string> call = bed.Launched[0];
        Assert.Equal(4, call.Count);
        Assert.Equal("code", call[0]);
        Assert.Equal(bed.CodeRoot(), call[1]);
        Assert.Equal("--goto", call[2]);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"{file}:7:1"), call[3]);
        Assert.Empty(bed.Opened);

        // The Code folder made ready before the editor starts.
        Assert.Equal(1, bed.BeforeLaunches);

        Assert.True(bed.Opener.OpenAsset(bed.Script));
        Assert.Equal(2, bed.Launched.Count);
        Assert.Empty(bed.Opened);

        // Open in Built-in Editor takes the page whatever is preferred.
        Assert.True(bed.Opener.OpenAsset(bed.Script, true));
        Assert.Equal(2, bed.Launched.Count);
        Assert.Single(bed.Opened);

        // None for the built-in editor.
        Assert.Equal(2, bed.BeforeLaunches);
    }

    [Fact]
    public void ACommandThatDoesNotStartOpensThePageInsteadWithAWarning()
    {
        using Bed bed = new Bed();
        bed.Prefer("command", "\"my editor\" {file} -l {line}");
        bed.LaunchStarts = false;

        Assert.True(bed.Opener.Open(bed.ScriptFile(), 3, 0));
        Assert.Single(bed.Launched);
        Assert.Equal("my editor", bed.Launched[0][0]);
        Assert.Equal("3", bed.Launched[0][3]);
        Assert.Single(bed.Opened);
        Assert.Single(bed.Warnings);
        Assert.StartsWith("my editor", bed.Warnings[0], StringComparison.Ordinal);
    }

    [Fact]
    public void TheCodeFolderOpensInTheFolderCommandElseTheFileManager()
    {
        using Bed bed = new Bed();
        string codeRoot = bed.CodeRoot();

        Assert.True(bed.Opener.Open(string.Empty, 0, 0));
        Assert.Single(bed.ShownFolders);
        Assert.Equal(codeRoot, bed.ShownFolders[0]);

        bed.Prefer("vscode");
        Assert.True(bed.Opener.Open(string.Empty, 0, 0));
        Assert.Single(bed.Launched);
        Assert.Equal(2, bed.Launched[0].Count);
        Assert.Equal(codeRoot, bed.Launched[0][1]);
        Assert.Single(bed.ShownFolders);

        // A command with no folder command shows the folder in the file manager.
        bed.Prefer("command", "ed {file}");
        Assert.True(bed.Opener.Open(string.Empty, 0, 0));
        Assert.Single(bed.Launched);
        Assert.Equal(2, bed.ShownFolders.Count);
    }

    /// A file under a code folder (Code/, Plugins/) that is no asset opens as plain text; one
    /// outside them, or not there, does not.
    [Fact]
    public void AFileInACodeFolderThatIsNoAssetOpensAsPlainText()
    {
        using Bed bed = new Bed();
        List<string> files = [];

        // The bed's opener again, now with a text page to open.
        EditorCodeOpener opener = new EditorCodeOpener(new EditorCodeOpenerServices
        {
            Context = bed.Context,
            OpenPage = _ => bed.Page,
            OpenFile = file =>
            {
                files.Add(file);
                return bed.Page;
            },
        });

        string codeRoot = bed.CodeRoot();
        string project = CorePath.Join(codeRoot, "Opener.csproj");
        Assert.True(FileSystem.CreateDirectory(codeRoot));
        Assert.True(FileSystem.WriteFile(project, Encoding.UTF8.GetBytes("<Project/>")).IsOk);
        Assert.True(opener.Open(project, 2, 0));
        Assert.Single(files);
        Assert.Equal(project, files[0]);
        Assert.Equal(2u, bed.Page.Line);

        // A local plugin's file, under Plugins/.
        string manifest = CorePath.Join(bed.Project.Directory, "Plugins/Weather/Plugin.xml");
        Assert.True(FileSystem.CreateDirectory(CorePath.Join(bed.Project.Directory,
            "Plugins/Weather")));
        Assert.True(FileSystem.WriteFile(manifest, Encoding.UTF8.GetBytes("<root/>")).IsOk);
        Assert.True(opener.Open(manifest, 0, 0));
        Assert.Equal(manifest, files[^1]);

        // A file outside the code folders, or one not there, is not opened.
        string outside = CorePath.Join(bed.Project.SourcesRoot(), "notes.txt");
        Assert.True(FileSystem.WriteFile(outside, Encoding.UTF8.GetBytes("x")).IsOk);
        Assert.False(opener.Open(outside, 0, 0));
        Assert.False(opener.Open(CorePath.Join(codeRoot, "gone.luaurc"), 0, 0));
        Assert.Equal(2, files.Count);
    }

    /// A code page that records where it was asked to show.
    private sealed class LinePage : EditorPage, ICodePage
    {
        public uint Line { get; private set; }

        public uint Column { get; private set; }

        public override string Title => "Player";

        public override Result Save() => Result.Ok;

        public void ShowLine(uint line, uint column)
        {
            Line = line;
            Column = column;
        }
    }

    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_code_opener_project";

        internal Bed()
        {
            EditorAppTestSerializables.RegisterAll();

            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "Opener").IsOk);
            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;

            Instance? script = Project.SourceDb.RootGroup.CreateInstance("Player",
                typeof(OpenerAsset).FullName!);
            Assert.NotNull(script);
            Assert.True(script.WriteObject(new OpenerAsset
            {
                FileName = new SourcePath("Code/Scripts/Player.cs"),
            }).IsOk);
            Script = script;
            Assert.Equal("Code/Scripts/Player.cs", Script.SourceName);

            Context.SetProject(Project);
            Context.UserEditorSettings = User;
            Context.OnNotice = (kind, message) =>
            {
                if (kind == NoticeKind.Warning)
                {
                    Warnings.Add(message);
                }
            };

            Opener = new EditorCodeOpener(new EditorCodeOpenerServices
            {
                Context = Context,
                OpenPage = instance =>
                {
                    Opened.Add(instance);
                    return Page;
                },
                Launch = (program, arguments) =>
                {
                    List<string> call = [program];
                    call.AddRange(arguments);
                    Launched.Add(call);
                    return LaunchStarts;
                },
                ShowFolder = ShownFolders.Add,
                BeforeLaunch = () => BeforeLaunches++,
            });
        }

        internal bool LaunchStarts { get; set; } = true;

        internal EditorContext Context { get; } = new EditorContext();

        internal SettingsStore User { get; } = new SettingsStore();

        internal EditorProject Project { get; }

        internal EditorCodeOpener Opener { get; }

        /// Borrowed from the project's database.
        internal Instance Script { get; }

        internal LinePage Page { get; } = new LinePage();

        /// Borrowed from the project's database.
        internal List<Instance> Opened { get; } = [];

        /// Each start: the program, then its arguments.
        internal List<List<string>> Launched { get; } = [];

        /// How many times the Code folder was asked to be ready for an outside editor.
        internal int BeforeLaunches { get; private set; }

        internal List<string> ShownFolders { get; } = [];

        internal List<string> Warnings { get; } = [];

        internal string ScriptFile() => Project.SourceFile("Code/Scripts/Player.cs");

        internal string CodeRoot() => Project.CodeRoot();

        internal void Prefer(string editorId, string fileCommand = "", string folderCommand = "")
        {
            EditorCodeEditorSettings code = User.Section<EditorCodeEditorSettings>();
            code.Editor = editorId;
            code.FileCommand = fileCommand;
            code.FolderCommand = folderCommand;
        }

        public void Dispose()
        {
            Context.UserEditorSettings = null;
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
