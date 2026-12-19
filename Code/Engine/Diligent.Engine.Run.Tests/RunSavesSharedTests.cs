using Diligent.Input;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Run.Tests;

/// Two copies of a game on one saves folder (two play-in-editor instances, or a game started twice):
/// each copy's writes to the global store keep what the other wrote since, values and removals
/// alike, and a copy that writes sees the other's values from then on.
public sealed class RunSavesSharedTests
{
    private long m_now = 1000;

    [Fact]
    public void BothCopiesValuesSurviveEachOthersWrites()
    {
        string folder = FreshFolder("both");
        RunSaves a = Open(folder);
        RunSaves b = Open(folder);

        _ = a.Global.Values.SetText("profile.a.name", "Ann");
        _ = b.Global.Values.SetText("profile.b.name", "Bo");
        m_now = 1001;
        Assert.True(a.Flush());
        m_now = 1002;
        Assert.True(b.Flush());

        SaveFile onDisk = Read(folder);
        Assert.Equal("Ann", onDisk.Values.GetText("profile.a.name", string.Empty));
        Assert.Equal("Bo", onDisk.Values.GetText("profile.b.name", string.Empty));

        // The copy that wrote last took the other's in.
        Assert.Equal("Ann", b.Global.Values.GetText("profile.a.name", string.Empty));

        // The first copy sees the other's at its next write, and its own change still wins.
        _ = a.Global.Values.SetText("profile.b.name", "Bob");
        m_now = 1003;
        Assert.True(a.Flush());
        Assert.Equal("Bob", Read(folder).Values.GetText("profile.b.name", string.Empty));
        Assert.Equal("Ann", a.Global.Values.GetText("profile.a.name", string.Empty));
    }

    [Fact]
    public void ARemovalInOneCopyIsNotUndoneByTheOthersWrite()
    {
        string folder = FreshFolder("removal");
        RunSaves first = Open(folder);
        _ = first.Global.Values.SetInt("kept", 1);
        _ = first.Global.Values.SetInt("dropped", 2);
        Assert.True(first.Flush());

        RunSaves a = Open(folder);
        RunSaves b = Open(folder);
        _ = a.Global.Values.Remove("dropped");
        Assert.True(a.Flush());
        _ = b.Global.Values.SetInt("kept", 3);
        Assert.True(b.Flush());

        SaveFile onDisk = Read(folder);
        Assert.False(onDisk.Values.Has("dropped"), "b never touched it, so a's removal stands");
        Assert.Equal(3, onDisk.Values.GetInt("kept", 0));
        Assert.False(b.Global.Values.Has("dropped"));
    }

    [Fact]
    public void BindingsAreTakenFromTheFileUnlessThisCopyChangedThem()
    {
        string folder = FreshFolder("bindings");
        RunSaves a = Open(folder);
        RunSaves b = Open(folder);

        a.Global.Bindings.Set("Gameplay", "Jump", [new Binding()]);
        a.Global.MarkChanged();
        Assert.True(a.Flush());

        // b changed a value only: its write keeps a's bindings, in the section the run holds.
        InputBindingOverrides held = b.Global.Bindings;
        _ = b.Global.Values.SetInt("volume", 7);
        Assert.True(b.Flush());
        Assert.Same(held, b.Global.Bindings);
        Assert.Single(held.Overrides);
        Assert.Single(Read(folder).Bindings.Overrides);

        // A copy that changed its bindings writes its own.
        b.Global.Bindings.Clear("Gameplay", "Jump");
        b.Global.MarkChanged();
        Assert.True(b.Flush());
        Assert.Empty(Read(folder).Bindings.Overrides);
    }

    [Fact]
    public void ACopyWithNothingChangedWritesNothing()
    {
        string folder = FreshFolder("unchanged");
        RunSaves a = Open(folder);
        Assert.True(a.Flush());
        Assert.False(FileExists(Core.IO.Path.Join(folder, "global.save.xml")));
    }

    private RunSaves Open(string folder)
    {
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        saves.Open(folder);
        return saves;
    }

    private static SaveFile Read(string folder)
    {
        SaveFile file = new SaveFile();
        Assert.True(file.Read(Core.IO.Path.Join(folder, "global.save.xml")));
        return file;
    }

    private static string FreshFolder(string name)
    {
        string folder = Core.IO.Path.Join("scratch_saves_shared", name);
        _ = RemoveDirectoryRecursive(folder);
        _ = CreateDirectory("scratch_saves_shared");
        _ = CreateDirectory(folder);
        return folder;
    }
}
