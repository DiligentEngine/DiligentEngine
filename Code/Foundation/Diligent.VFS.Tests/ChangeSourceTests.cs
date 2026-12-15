using System.Collections.Generic;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.VFS.Tests;

/// The stat-sweep change source: what hot reload polls.
public class ChangeSourceTests
{
    private const string Scratch = "scratch_vfs_watch";

    private static void Save(NativeFileSystem fs, string path, int size) =>
        Assert.True(fs.Save(path, new byte[size]).IsOk);

    [Fact]
    public void DetectsAddsEditsAndRemovals()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        Save(fs, "a.bin", 4);
        Save(fs, "sub/b.bin", 4);

        IChangeSource watcher = fs.ChangeSource;
        watcher.Track("");

        // Tracking baselines what is already there, so nothing is a change yet.
        List<string> changed = [];
        Assert.False(watcher.Poll(changed)); // pre-existing files are not changes
        Assert.Empty(changed);

        // An add, anywhere in the tree.
        Save(fs, "sub/c.bin", 4);
        Assert.True(watcher.Poll(changed));
        Assert.Contains("sub/c.bin", changed);
        changed.Clear();

        // An edit, seen through the size.
        Save(fs, "a.bin", 16);
        Assert.True(watcher.Poll(changed));
        Assert.Contains("a.bin", changed);
        changed.Clear();

        // A removal.
        Assert.True(fs.Delete("sub/b.bin").IsOk);
        Assert.True(watcher.Poll(changed));
        Assert.Contains("sub/b.bin", changed);
        changed.Clear();

        // And nothing when nothing moved.
        Assert.False(watcher.Poll(changed));
        Assert.Empty(changed);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A folder the source is told to skip is never walked: its files are neither baselined nor
    /// reported, however they change.
    [Fact]
    public void ASkippedFolderIsNotWalked()
    {
        const string root = Scratch + "_skip";
        _ = RemoveDirectoryRecursive(root);
        Assert.True(CreateDirectory(root));
        NativeFileSystem fs = new NativeFileSystem(root);
        Save(fs, "Game/Turret.cs", 4);
        Save(fs, "Game/obj/Generated.cs", 4);

        NativeChangeSource watcher = new NativeChangeSource(fs,
            folder => folder.EndsWith("obj", System.StringComparison.Ordinal));
        watcher.Track("");

        List<string> changed = [];
        Save(fs, "Game/obj/Generated.cs", 16);
        Save(fs, "Game/obj/More.cs", 4);
        Assert.False(watcher.Poll(changed));
        Assert.Empty(changed);

        Save(fs, "Game/Turret.cs", 16);
        Assert.True(watcher.Poll(changed));
        Assert.Equal(["Game/Turret.cs"], changed);

        Assert.True(RemoveDirectoryRecursive(root));
    }

    /// Tracking a subdirectory watches only that subtree, so an editor can watch one content
    /// group without sweeping the whole mount.
    [Fact]
    public void TrackingIsScopedToItsSubtree()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        Save(fs, "watched/a.bin", 4);
        Save(fs, "ignored/b.bin", 4);

        IChangeSource watcher = fs.ChangeSource;
        watcher.Track("watched");

        List<string> changed = [];
        Assert.False(watcher.Poll(changed));

        Save(fs, "ignored/c.bin", 4);
        Assert.False(watcher.Poll(changed)); // outside the tracked subtree

        Save(fs, "watched/d.bin", 4);
        Assert.True(watcher.Poll(changed));
        Assert.Contains("watched/d.bin", changed);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Untracking has to forget the snapshot too, or a later change under a directory nobody is
    /// watching would still be reported.
    [Fact]
    public void UntrackingStopsReporting()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Save(fs, "a.bin", 4);

        IChangeSource watcher = fs.ChangeSource;
        watcher.Track("");

        List<string> changed = [];
        Assert.False(watcher.Poll(changed));

        watcher.Untrack("");
        Save(fs, "b.bin", 4);
        Assert.False(watcher.Poll(changed));
        Assert.Empty(changed);

        // Tracking again re-baselines, so what happened while nobody watched is not news.
        watcher.Track("");
        Assert.False(watcher.Poll(changed));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Tracking the same locator twice must not double the sweep or re-baseline it.
    [Fact]
    public void TrackingIsIdempotent()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Save(fs, "a.bin", 4);

        IChangeSource watcher = fs.ChangeSource;
        watcher.Track("");
        watcher.Track("");

        Save(fs, "b.bin", 4);

        List<string> changed = [];
        Assert.True(watcher.Poll(changed));
        Assert.Single(changed);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// The change source is the mount's own, so asking twice gives the same one rather than a
    /// fresh snapshot that has forgotten everything.
    [Fact]
    public void TheChangeSourceIsStable()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Assert.Same(fs.ChangeSource, fs.ChangeSource);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }
}
