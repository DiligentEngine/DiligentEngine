using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.VFS.Tests;

/// Folders laid over a base and read as one tree: what a plugin package's Data/ is to the data root.
public class LayeredFileSystemTests
{
    /// A folder of files on disk: `files` written with one byte each.
    private static void WriteTree(string root, params string[] files)
    {
        NativeFileSystem disk = new NativeFileSystem(root);
        foreach (string file in files)
        {
            Assert.True(disk.Save(file, [1]).IsOk);
        }
    }

    /// Whether listing `folder` names `name` exactly once.
    private static bool Lists(LayeredFileSystem fs, string folder, string name)
    {
        List<DirEntry> entries = [];
        if (fs.Enumerate(folder, entries).IsError)
        {
            return false;
        }

        int count = 0;
        foreach (DirEntry entry in entries)
        {
            count += (entry.Name == name) ? 1 : 0;
        }

        return count == 1;
    }

    [Fact]
    public void ALayersFilesAreReadAtTheirPathsInTheBaseAndLeaveWithIt()
    {
        const string root = "scratch_vfs_layers";
        _ = RemoveDirectoryRecursive(root);
        try
        {
            WriteTree("scratch_vfs_layers/Data", "Engine/Shaders/forward.hlsl",
                "Editor/Code/xml.xml");
            WriteTree("scratch_vfs_layers/Lamp/Data", "Engine/Shaders/lamp.hlsl",
                "Editor/Lamp/Page.xml");

            LayeredFileSystem data = new LayeredFileSystem(
                new NativeFileSystem("scratch_vfs_layers/Data"), "the data root");
            Assert.False(data.Exists("Engine/Shaders/lamp.hlsl"));
            Assert.True(data.AddLayer("lamp",
                new NativeFileSystem("scratch_vfs_layers/Lamp/Data")).IsOk);
            Assert.True(data.HasLayer("lamp"));
            Assert.True(data.Exists("Engine/Shaders/lamp.hlsl"));
            Assert.True(data.Exists("Engine/Shaders/forward.hlsl"));
            IStream? stream = data.Open("Editor/Lamp/Page.xml", FileMode.Read);
            Assert.NotNull(stream);
            (stream as System.IDisposable)?.Dispose();

            Assert.True(data.Stat("Engine/Shaders/lamp.hlsl", out FileStatInfo info));
            Assert.Equal(1, info.Size);

            // A folder both hold is listed once, with the files of each.
            Assert.True(Lists(data, "", "Engine"));
            Assert.True(Lists(data, "Engine/Shaders", "forward.hlsl"));
            Assert.True(Lists(data, "Engine/Shaders", "lamp.hlsl"));
            Assert.True(Lists(data, "Editor", "Lamp"));

            // A write lands where the path is held; a new file goes to the base.
            Assert.True(data.Save("Editor/Lamp/Page.xml", [2, 2]).IsOk);
            Assert.True(FileExists("scratch_vfs_layers/Lamp/Data/Editor/Lamp/Page.xml"));
            Assert.False(FileExists("scratch_vfs_layers/Data/Editor/Lamp/Page.xml"));
            Assert.True(data.Save("Editor/new.xml", [2, 2]).IsOk);
            Assert.True(FileExists("scratch_vfs_layers/Data/Editor/new.xml"));

            Assert.True(data.RemoveLayer("lamp"));
            Assert.False(data.RemoveLayer("lamp"));
            Assert.False(data.Exists("Engine/Shaders/lamp.hlsl"));
            Assert.False(Lists(data, "Editor", "Lamp"));
            Assert.True(data.Exists("Engine/Shaders/forward.hlsl"));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    [Fact]
    public void ALayerHoldingAPathAlreadyHeldIsRefusedNamingBoth()
    {
        const string root = "scratch_vfs_clash";
        _ = RemoveDirectoryRecursive(root);
        try
        {
            WriteTree("scratch_vfs_clash/Data", "Engine/Shaders/forward.hlsl");
            WriteTree("scratch_vfs_clash/Lamp", "Engine/Shaders/lamp.hlsl");
            WriteTree("scratch_vfs_clash/Torch", "Engine/Shaders/lamp.hlsl");
            WriteTree("scratch_vfs_clash/Bad", "Engine/Shaders/forward.hlsl");

            LayeredFileSystem data = new LayeredFileSystem(
                new NativeFileSystem("scratch_vfs_clash/Data"), "the data root");
            Assert.True(data.AddLayer("lamp", new NativeFileSystem("scratch_vfs_clash/Lamp")).IsOk);

            Result torch = data.AddLayer("torch", new NativeFileSystem("scratch_vfs_clash/Torch"),
                out string refusal);
            Assert.True(torch.IsError);
            Assert.Equal(ErrorCode.AlreadyExists, torch.Error);
            Assert.Equal("'Engine/Shaders/lamp.hlsl' is in both torch and lamp", refusal);
            Assert.False(data.HasLayer("torch"));

            Result bad = data.AddLayer("bad", new NativeFileSystem("scratch_vfs_clash/Bad"),
                out refusal);
            Assert.Equal(ErrorCode.AlreadyExists, bad.Error);
            Assert.Equal("'Engine/Shaders/forward.hlsl' is in both bad and the data root", refusal);

            // A second layer of a name already laid is refused too.
            Result again = data.AddLayer("lamp", new NativeFileSystem("scratch_vfs_clash/Torch"),
                out refusal);
            Assert.Equal(ErrorCode.InvalidArgument, again.Error);
            Assert.Equal(1, data.LayerCount);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    [Fact]
    public void ALayeredMountsWatchSeesAChangeInALayerLaidAfterTheWatchBegan()
    {
        const string root = "scratch_vfs_layer_watch";
        _ = RemoveDirectoryRecursive(root);
        try
        {
            WriteTree("scratch_vfs_layer_watch/Data", "Engine/Shaders/forward.hlsl");
            WriteTree("scratch_vfs_layer_watch/Lamp", "Engine/Shaders/lamp.hlsl");

            LayeredFileSystem data = new LayeredFileSystem(
                new NativeFileSystem("scratch_vfs_layer_watch/Data"), "the data root");
            IChangeSource changes = data.ChangeSource;
            Assert.NotNull(changes);
            changes.Track("Engine/Shaders");
            Assert.True(data.AddLayer("lamp",
                new NativeFileSystem("scratch_vfs_layer_watch/Lamp")).IsOk);
            List<string> changed = [];
            Assert.False(changes.Poll(changed), "what was there when it was laid is no change");

            WriteTree("scratch_vfs_layer_watch/Lamp", "Engine/Shaders/lamp_extra.hlsl");
            Assert.True(changes.Poll(changed));
            Assert.Contains("Engine/Shaders/lamp_extra.hlsl", changed);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }
}
