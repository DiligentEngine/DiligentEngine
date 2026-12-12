using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Http;
using Diligent.Http.Client;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App.Tests;

/// The Samples tab's catalog (a release's samples.json) and one sample's download against a
/// loopback server: streamed to a file, checked against its SHA-256, extracted and the zip
/// deleted; a wrong digest, a missing sample and a cancel each leave nothing behind.
public class SampleDownloadsTests
{
    [Fact]
    public void AReleasesListOfSamplesAndWhatRefusesIt()
    {
        SampleCatalog catalog = new SampleCatalog();
        Assert.True(
            SampleCatalog.Parse(
                """
                {"version": "0.1.0", "samples": [{"folder": "Snowline", "name": "Snowline",
                 "description": "A time trial.",
                 "archive": "sample-Snowline.zip", "size": 1234, "unpackedSize": 5678,
                 "sha256": "cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0",
                 "picture": "sample-Snowline.png"}]}
                """,
                catalog, out string error),
            error);
        Assert.Equal("0.1.0", catalog.Version);
        Assert.Single(catalog.Samples);
        Assert.Equal("Snowline", catalog.Samples[0].Name);
        Assert.Equal(1234ul, catalog.Samples[0].Size);
        Assert.Equal(5678ul, catalog.Samples[0].UnpackedSize);

        Assert.False(SampleCatalog.Parse("not json", catalog, out error));
        Assert.Empty(catalog.Samples);

        // A folder or an archive that walks out of where it goes refuses the whole list.
        Assert.False(
            SampleCatalog.Parse(
                """
                {"samples": [{"folder": "../x", "archive": "a.zip",
                 "sha256": "cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0"}]}
                """,
                catalog, out error));
        Assert.False(
            SampleCatalog.Parse(
                "{\"samples\": [{\"folder\": \"x\", \"archive\": \"a.zip\", \"sha256\": \"short\"}]}",
                catalog, out error));
    }

    [Fact]
    public void StreamedCheckedAndUnpackedIntoItsFolderTheZipGoneAfter()
    {
        using Fixture f = new Fixture();
        using LoopbackFiles server = new LoopbackFiles();
        server.Serve("/sample-Game.zip", f.Zip);

        string target = CorePath.Join(f.Root, "Game");
        using SampleDownload download = new SampleDownload(f.Client, f.Sample,
            server.Url("/sample-Game.zip"), target);
        download.Start();
        f.Run(download, server);

        Assert.Equal(SampleDownload.DownloadState.Done, download.State);
        Assert.Equal((ulong)f.Zip.Length, download.Received);
        Assert.True(System.Math.Abs(download.Progress - 1.0f) < 1e-5f);

        // The fixture's own top folder.
        Assert.True(FileSystem.FileExists(CorePath.Join(target, "Game/Project.xml")));
        Assert.False(FileSystem.FileExists(CorePath.Join(f.Root, ".Game.download")));
    }

    [Fact]
    public void AWrongDigestAMissingSampleAndACancelLeaveNothingBehind()
    {
        using Fixture f = new Fixture();
        string target = CorePath.Join(f.Root, "Game");

        using (LoopbackFiles server = new LoopbackFiles())
        {
            server.Serve("/x.zip", f.Zip);
            SampleInfo wrong = new SampleInfo();
            wrong.CopyFrom(f.Sample);
            wrong.Sha256 =
                "0000000000000000000000000000000000000000000000000000000000000000";

            using SampleDownload download = new SampleDownload(f.Client, wrong,
                server.Url("/x.zip"), target);
            download.Start();
            f.Run(download, server);
            Assert.Equal(SampleDownload.DownloadState.Failed, download.State);
            Assert.Contains("checksum", download.Error, StringComparison.OrdinalIgnoreCase);
            Assert.True(f.LeftNothing(target));
        }

        using (LoopbackFiles server = new LoopbackFiles())
        {
            // Serves nothing: a 404.
            using SampleDownload download = new SampleDownload(f.Client, f.Sample,
                server.Url("/x.zip"), target);
            download.Start();
            f.Run(download, server);
            Assert.Equal(SampleDownload.DownloadState.Failed, download.State);
            Assert.Contains("does not have", download.Error, StringComparison.OrdinalIgnoreCase);
            Assert.True(f.LeftNothing(target));
        }

        using (LoopbackFiles server = new LoopbackFiles())
        {
            server.Serve("/x.zip", f.Zip);
            using SampleDownload download = new SampleDownload(f.Client, f.Sample,
                server.Url("/x.zip"), target);
            download.Start();
            download.Cancel();
            Assert.Equal(SampleDownload.DownloadState.Cancelled, download.State);

            // Nothing more arrives for it.
            for (int i = 0; i < 50; i++)
            {
                server.Pump();
                f.Client.Pump();
                Thread.Sleep(1);
            }

            Assert.Equal(SampleDownload.DownloadState.Cancelled, download.State);
            Assert.True(f.LeftNothing(target));
        }
    }

    [Fact]
    public void AReleaseFolderServesItsFilesByPlainNameAndNothingOutsideIt()
    {
        string folder = CorePath.Join(FileSystem.CurrentDirectory, "scratch_release_folder");
        _ = FileSystem.RemoveDirectoryRecursive(folder);
        try
        {
            Assert.True(FileSystem.CreateDirectory(CorePath.Join(folder, "inner")));
            const string Text = "{\"samples\": []}";
            Assert.True(FileSystem.WriteFile(CorePath.Join(folder, "samples.json"),
                Encoding.UTF8.GetBytes(Text)).IsOk);

            Assert.Equal(200, Get(folder, "/samples.json", out string body));
            Assert.Equal(Text, body);
            Assert.Equal(404, Get(folder, "/missing.zip", out _));
            Assert.Equal(404, Get(folder, "/../secret", out _));
            Assert.Equal(404, Get(folder, "/inner/x", out _));
            Assert.Equal(404, Get(folder, "/", out _));
            Assert.Equal(404, Get(folder, "/samples.json", out _, "POST"));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(folder);
        }
    }

    /// What a release folder answers `method` `target` with: its status, and its body as text.
    private static int Get(string folder, string target, out string outBody,
        string method = "GET")
    {
        HttpRequest request = new HttpRequest
        {
            Method = method,
            Target = target,
        };

        HttpResponse response = ReleaseFolder.Serve(folder, request);
        outBody = response.BodyText;
        return response.Status;
    }

    private sealed class Fixture : IDisposable
    {
        internal Fixture()
        {
            Root = CorePath.Join(FileSystem.CurrentDirectory, "scratch_sample_downloads");
            _ = FileSystem.RemoveDirectoryRecursive(Root);
            Assert.True(FileSystem.CreateDirectory(Root));

            string zipPath = CorePath.Join(DataRoot.FindDataRoot(), "Tests/Zip/project.zip");
            List<byte> zip = [];
            Assert.True(FileSystem.ReadFile(zipPath, zip).IsOk, zipPath);
            Zip = [.. zip];

            Sample = new SampleInfo
            {
                Folder = "Game",
                Name = "Game",
                Archive = "sample-Game.zip",
                Size = (ulong)Zip.Length,
                Sha256 = Diligent.Core.Sha256.Of(Zip).ToString(),
            };
        }

        internal string Root { get; }

        internal byte[] Zip { get; }

        internal SampleInfo Sample { get; }

        internal NativeHttpClient Client { get; } = new NativeHttpClient(null);

        /// Runs `download` to its end, the server and the client pumped together.
        internal void Run(SampleDownload download, LoopbackFiles server)
        {
            for (int i = 0; i < 10000; i++)
            {
                if (download.State != SampleDownload.DownloadState.Downloading)
                {
                    break;
                }

                server.Pump();
                Client.Pump();
                if (download.State == SampleDownload.DownloadState.Downloading)
                {
                    Thread.Sleep(1);
                }
            }
        }

        internal bool LeftNothing(string target) =>
            !FileSystem.DirectoryExists(target)
                && !FileSystem.FileExists(CorePath.Join(Root, ".Game.download"));

        public void Dispose()
        {
            Client.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Root);
        }
    }
}
