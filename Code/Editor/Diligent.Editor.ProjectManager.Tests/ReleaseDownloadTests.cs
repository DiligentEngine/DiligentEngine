using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Http.Client;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.ProjectManager.Tests;

/// A release file kept as a file rather than extracted (an index, a picture): it takes its
/// target's name once its digest checks, replacing what was there; a wrong digest leaves what was
/// there and nothing beside it. And a zip unpacked with the modes it keeps, as an editor's
/// executables need. The sample's own download is SampleDownloadsTests'.
public class ReleaseDownloadTests
{
    [Fact]
    public void AFileKeptAsAFileTakesItsTargetsNameOnceItsDigestChecks()
    {
        string root = CorePath.Join(FileSystem.CurrentDirectory, "scratch_release_download");
        _ = FileSystem.RemoveDirectoryRecursive(root);
        Assert.True(FileSystem.CreateDirectory(root));
        try
        {
            string target = CorePath.Join(root, "editors-linux64.json");
            string partial = CorePath.Join(root, ".editors-linux64.json.download");
            const string Before = "{\"version\": \"0.1.0\"}";
            Assert.True(FileSystem.WriteFile(target, Encoding.UTF8.GetBytes(Before)).IsOk);
            const string Body = "{\"version\": \"0.2.0\"}";
            byte[] bytes = Encoding.UTF8.GetBytes(Body);
            string digest = Sha256.Of(bytes).ToString();
            using NativeHttpClient client = new NativeHttpClient(null);
            using LoopbackFiles server = new LoopbackFiles();
            server.Serve("/editors-linux64.json", Body);
            string url = server.Url("/editors-linux64.json");

            // A wrong digest: what was there stays, and nothing is beside it.
            using (ReleaseDownload wrong = new ReleaseDownload(client, url,
                "0000000000000000000000000000000000000000000000000000000000000000",
                (ulong)bytes.Length, target, false))
            {
                wrong.Start();
                Run(wrong, client, server);
                Assert.Equal(ReleaseDownload.DownloadState.Failed, wrong.State);
                Assert.Contains("checksum", wrong.Error, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(Before, Text(target));
                Assert.False(FileSystem.FileExists(partial));
            }

            using ReleaseDownload fetched = new ReleaseDownload(client, url, digest,
                (ulong)bytes.Length, target, false);
            fetched.Start();
            Run(fetched, client, server);
            Assert.Equal(ReleaseDownload.DownloadState.Done, fetched.State);
            Assert.Equal((ulong)bytes.Length, fetched.Received);

            // Replaced by what was fetched; a file, not unpacked.
            Assert.Equal(Body, Text(target));
            Assert.False(FileSystem.FileExists(partial));
            Assert.False(FileSystem.DirectoryExists(target));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    [Fact]
    public void AnUnpackedZipKeepsItsExecutables()
    {
        string root = CorePath.Join(FileSystem.CurrentDirectory, "scratch_release_download_modes");
        _ = FileSystem.RemoveDirectoryRecursive(root);
        Assert.True(FileSystem.CreateDirectory(root));
        try
        {
            List<byte> zip = [];
            string zipPath = CorePath.Join(DataRoot.FindDataRoot(), "Tests/Zip/modes.zip");
            Assert.True(FileSystem.ReadFile(zipPath, zip).IsOk, zipPath);
            byte[] bytes = [.. zip];
            using NativeHttpClient client = new NativeHttpClient(null);
            using LoopbackFiles server = new LoopbackFiles();
            server.Serve("/editor.zip", bytes);

            string target = CorePath.Join(root, "Editor");
            using ReleaseDownload download = new ReleaseDownload(client,
                server.Url("/editor.zip"), Sha256.Of(bytes).ToString(), (ulong)bytes.Length,
                target);
            download.Start();
            Run(download, client, server);
            Assert.Equal(ReleaseDownload.DownloadState.Done, download.State);
            string tool = CorePath.Join(target, "bin/tool");
            Assert.Equal("#!/bin/sh\necho tool\n", Text(tool));
            Assert.False(FileSystem.FileExists(CorePath.Join(root, ".Editor.download")));
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(System.IO.UnixFileMode.UserExecute,
                    System.IO.File.GetUnixFileMode(tool) & System.IO.UnixFileMode.UserExecute);
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    private static void Run(ReleaseDownload download, NativeHttpClient client,
        LoopbackFiles server)
    {
        for (int i = 0; i < 10000; i++)
        {
            if (download.State != ReleaseDownload.DownloadState.Downloading)
            {
                break;
            }

            server.Pump();
            client.Pump();
            if (download.State == ReleaseDownload.DownloadState.Downloading)
            {
                Thread.Sleep(1);
            }
        }
    }

    private static string Text(string path)
    {
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(path, bytes).IsOk, path);
        return Encoding.UTF8.GetString([.. bytes]);
    }
}
