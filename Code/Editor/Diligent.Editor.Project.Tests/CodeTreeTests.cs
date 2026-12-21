using System.Collections.Generic;
using System.IO;
using Xunit;

namespace Diligent.Editor.Project.Tests;

/// The project's code folders as a tree: what is listed and in what order, and how it follows the
/// files a sweep of the code watch finds changed.
public sealed class CodeTreeTests
{
    private const string Scratch = "scratch_editor_codetree";

    /// Code/ is listed folders first, each by name, without what the watch skips; Plugins/ is no
    /// tree while the project has no such folder.
    [Fact]
    public void ItListsTheCodeFolderFoldersFirstWithoutWhatTheWatchSkips()
    {
        Reset();
        Write("Code/Game/Plugin.xml");
        Write("Code/Game/Game.Engine/Turret.cs");
        Write("Code/Game/Game.Engine/Game.Engine.csproj");
        Write("Code/Game/Game.Engine/obj/Generated.cs");
        Write("Code/Game/Game.Engine/bin/Debug/Game.Engine.dll");
        Write("Code/Game/.vs/State.json");
        Write("Code/Game/.editorconfig");
        Write("Code/README.md");
        Write("Code/aardvark.txt");

        CodeTree tree = new CodeTree(Scratch);
        tree.Load();
        Assert.Null(tree.Root("Plugins"));
        CodeEntry? code = tree.Root("Code");
        Assert.NotNull(code);
        Assert.Equal(["Game", "aardvark.txt", "README.md"], Names(code));
        CodeEntry game = code.Children[0];
        Assert.True(game.IsFolder);
        Assert.Equal("Code/Game", game.Path);
        Assert.Equal(["Game.Engine", "Plugin.xml"], Names(game));
        Assert.Equal(["Game.Engine.csproj", "Turret.cs"], Names(game.Children[0]));
        Assert.Same(game, tree.Find("Code/Game/Game.Engine/Turret.cs")!.Parent!.Parent);
        Assert.Null(tree.Find("Code/Game/Game.Engine/obj/Generated.cs"));
        Directory.Delete(Scratch, recursive: true);
    }

    /// What a sweep finds is applied: a file in a new folder brings the folder, Plugins/ appears
    /// with its first file, a file gone goes, and a folder gone from disk goes with its files. A
    /// skipped path, or nothing, changes nothing.
    [Fact]
    public void ItFollowsWhatTheWatchFinds()
    {
        Reset();
        Write("Code/Game/Plugin.xml");
        Write("Code/Game/Game.Engine/Turret.cs");
        Write("Code/Game/Game.Engine/Shield.cs");
        Write("Code/README.md");
        CodeWatch watch = new CodeWatch(Scratch);
        CodeTree tree = new CodeTree(Scratch);
        tree.Load();
        int version = tree.Version;

        Write("Code/Game/Game.Editor/Panel.cs");
        Write("Plugins/Weather/Plugin.xml");
        Write("Code/Game/Game.Engine/obj/Generated.cs");
        File.Delete(Path.Combine(Scratch, "Code/README.md"));
        Directory.Delete(Path.Combine(Scratch, "Code/Game/Game.Engine"), recursive: true);
        Assert.True(tree.Apply(Swept(watch)));
        Assert.True(tree.Version > version);

        CodeEntry code = tree.Root("Code")!;
        Assert.Equal(["Game"], Names(code));
        Assert.Equal(["Game.Editor", "Plugin.xml"], Names(code.Children[0]));
        Assert.Equal("Code/Game/Game.Editor/Panel.cs", tree.Find("Code/Game/Game.Editor/Panel.cs")!.Path);
        CodeEntry? plugins = tree.Root("Plugins");
        Assert.NotNull(plugins);
        Assert.Equal(["Weather"], Names(plugins));

        // The last file of Plugins/ gone with the folder: no tree again.
        Directory.Delete(Path.Combine(Scratch, "Plugins"), recursive: true);
        Assert.True(tree.Apply(Swept(watch)));
        Assert.Null(tree.Root("Plugins"));

        // A file emptied out of a folder still there keeps the folder.
        File.Delete(Path.Combine(Scratch, "Code/Game/Game.Editor/Panel.cs"));
        Assert.True(tree.Apply(Swept(watch)));
        Assert.Empty(tree.Find("Code/Game/Game.Editor")!.Children);

        version = tree.Version;
        Assert.False(tree.Apply(["Code/Game/obj/Generated.cs", "Sources/Level.xasset", "Code"]));
        Assert.False(tree.Apply([]));
        Assert.Equal(version, tree.Version);
        Directory.Delete(Scratch, recursive: true);
    }

    private static List<string> Swept(CodeWatch watch)
    {
        List<string> code = [];
        List<string> files = [];
        watch.Sweep(code, files);
        return files;
    }

    private static List<string> Names(CodeEntry folder) =>
        folder.Children.ConvertAll(c => c.Name);

    private static void Reset()
    {
        if (Directory.Exists(Scratch))
        {
            Directory.Delete(Scratch, recursive: true);
        }
    }

    private static void Write(string relative, string text = "")
    {
        string path = Path.Combine(Scratch, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
