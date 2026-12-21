using System.Collections.Generic;
using System.IO;
using Xunit;

namespace Diligent.Editor.Project.Tests;

/// The watch on a project's code: what it reports, what it leaves out, and how a burst of saves
/// settles into one change.
public sealed class CodeWatchTests
{
    private const string Scratch = "scratch_editor_codewatch";

    [Fact]
    public void ItReportsTheCodesFilesAndNothingABuildWrites()
    {
        if (Directory.Exists(Scratch))
        {
            Directory.Delete(Scratch, recursive: true);
        }

        Write("Code/Game/Game.Engine/Turret.cs");
        Write("Code/Game/Game.Engine/obj/Generated.cs");
        Write("Plugins/Tools/Plugin.xml");
        CodeWatch watch = new CodeWatch(Scratch);

        // What was there is the baseline.
        List<string> changed = [];
        watch.Sweep(changed, null);
        Assert.Empty(changed);

        // A build's output, a tool's hidden folder, a file that is not code and a folder outside
        // the code are not changes; every file inside the code is a file that changed.
        Write("Code/Game/Game.Engine/obj/Generated.cs", "rewritten");
        Write("Code/Game/Game.Engine/bin/Debug/Game.Engine.dll");
        Write("Code/Game/.vs/State.cs");
        Write("Code/Game/notes.txt");
        Write("Sources/Level.xasset");
        List<string> files = [];
        watch.Sweep(changed, files);
        Assert.Empty(changed);
        Assert.Equal(["Code/Game/notes.txt"], files);

        // A source file, a project file and a package's manifest are.
        Write("Code/Game/Game.Engine/Turret.cs", "edited");
        Write("Code/Game/Game.Engine/Game.Engine.csproj");
        Write("Plugins/Tools/Plugin.xml", "edited");
        watch.Sweep(changed, null);
        changed.Sort(System.StringComparer.Ordinal);
        Assert.Equal(
        [
            "Code/Game/Game.Engine/Game.Engine.csproj",
            "Code/Game/Game.Engine/Turret.cs",
            "Plugins/Tools/Plugin.xml",
        ], changed);

        Directory.Delete(Scratch, recursive: true);
    }

    [Fact]
    public void SavesSettleIntoOneChangeOnceTheyStop()
    {
        CodeWatch watch = new CodeWatch(Path.Combine(Scratch, "settle"));
        Assert.False(watch.Settled(100.0));

        // Saves keep coming: nothing settles while they do.
        watch.Note(1, 10.0);
        watch.Note(2, 10.5);
        Assert.False(watch.Settled(10.5 + (CodeWatch.QuietSeconds / 2)));
        Assert.True(watch.HasPending);

        // Quiet long enough: one change, taken.
        Assert.True(watch.Settled(10.5 + CodeWatch.QuietSeconds));
        Assert.False(watch.HasPending);
        Assert.False(watch.Settled(20.0));

        // A sweep that found nothing notes nothing.
        watch.Note(0, 30.0);
        Assert.False(watch.HasPending);
    }

    private static void Write(string relative, string text = "")
    {
        string path = Path.Combine(Scratch, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
