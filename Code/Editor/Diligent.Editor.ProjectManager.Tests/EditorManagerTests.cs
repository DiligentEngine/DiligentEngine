using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Http.Client;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.ProjectManager.Tests;

/// The launcher's editors: those listed, each with how it was listed and the projects that open
/// with it; a folder added and removed (unlisted, its files kept) and an installed one removed (its
/// folder deleted); what the releases offer, read from a releases list and each release's index on
/// a loopback server, newest first, a bad index passed by; and an install, unpacked runnable and
/// listed, or refused, failed or cancelled with nothing kept.
public sealed class EditorManagerTests
{
    private const string Beta =
        """{"version": "0.2.0", "label": "beta", "display": "0.2.0-beta", "platform": "Linux64"}""";

    [Fact]
    public void EachListedEditorWithHowItWasListedAndTheProjectsThatOpenWithIt()
    {
        using Bed bed = new Bed("scratch_editors_listed");
        string installed = Bed.Packed(CorePath.Join(bed.EditorsDirectory, "0.2.0-beta"), Beta);
        string folder = Bed.Packed(CorePath.Join(bed.Root, "Unpacked"),
            """{"version": "0.1.0", "platform": "Linux64"}""");
        Assert.True(bed.Registry.Register(installed, true).IsOk);
        Assert.True(bed.Registry.Register(folder).IsOk);
        bed.Recent("Harbour", "0.2.0");
        bed.Recent("Meadow", "0.1.0");
        bed.Recent("Quarry", "0.2.0");
        bed.Recent("Orchard", "0.3.0");

        bed.Manager.ReadInstalled();
        Assert.Equal(2, bed.Manager.Installed.Count);
        InstalledEditor beta = bed.Manager.Find(installed)!;
        Assert.Equal(EditorKind.Installed, beta.Kind);
        Assert.Equal("Editor 0.2.0-beta", beta.Name);
        Assert.Equal(["Quarry", "Harbour"], beta.Projects);
        InstalledEditor unpacked = bed.Manager.Find(folder)!;
        Assert.Equal(EditorKind.Folder, unpacked.Kind);
        Assert.Equal(["Meadow"], unpacked.Projects);

        // Its folder gone: still listed, as missing, named by its folder.
        Assert.True(FileSystem.RemoveDirectoryRecursive(folder));
        bed.Manager.ReadInstalled();
        Assert.True(bed.Manager.Find(folder)!.Missing);
        Assert.Equal("Unpacked", bed.Manager.Find(folder)!.Name);
    }

    [Fact]
    public void AFolderAddedThenRemovedKeepsItsFilesAnInstalledOneIsDeleted()
    {
        using Bed bed = new Bed("scratch_editors_remove");
        Assert.False(bed.Manager.AddFolder(CorePath.Join(bed.Root, "Nothing"), out string why));
        Assert.Contains("not an editor", why, StringComparison.Ordinal);

        string folder = Bed.Packed(CorePath.Join(bed.Root, "Unpacked"), Beta);
        Assert.True(bed.Manager.AddFolder(folder, out why), why);
        Assert.Equal(EditorKind.Folder, bed.Manager.Find(folder)!.Kind);
        bed.Recent("Harbour", "0.2.0");
        bed.Manager.ReadInstalled();
        Assert.True(bed.Manager.RemovalQuestion(folder, out string title, out string body));
        Assert.Equal("Remove Editor 0.2.0-beta?", title);
        Assert.Contains("its files are not touched", body, StringComparison.Ordinal);
        Assert.Contains("This project opens with it: Harbour.", body, StringComparison.Ordinal);
        Assert.True(bed.Manager.Remove(folder, out why), why);
        Assert.Empty(bed.Manager.Installed);
        Assert.True(FileSystem.FileExists(CorePath.Join(folder, EditorInfo.InfoFile)));

        string installed = Bed.Packed(CorePath.Join(bed.EditorsDirectory, "0.2.0-beta"), Beta);
        Assert.True(bed.Registry.Register(installed, true).IsOk);
        bed.Manager.ReadInstalled();
        Assert.True(bed.Manager.RemovalQuestion(installed, out _, out body));
        Assert.Contains("is deleted", body, StringComparison.Ordinal);
        Assert.True(bed.Manager.Remove(installed, out why), why);
        Assert.False(FileSystem.DirectoryExists(installed));
        Assert.False(bed.Manager.Remove(installed, out why));
        Assert.Equal("That editor is not listed.", why);
    }

    [Fact]
    public void WhatTheReleasesOfferNewestFirstABadIndexPassedBy()
    {
        using Bed bed = new Bed("scratch_editors_available");
        string index = EditorReleases.IndexFile;
        bed.Server.Serve("/releases", Releases(
            ("v0.1.0", [index]), ("v0.2.0-beta", [index]), ("v0.3.0", [index]),
            ("v0.0.9", ["other.zip"])));
        bed.Server.Serve("/v0.1.0/" + index, Index("0.1.0", string.Empty));
        bed.Server.Serve("/v0.2.0-beta/" + index, Index("0.2.0", "beta"));
        bed.Server.Serve("/v0.3.0/" + index, """{"version": "three"}""");

        bed.Manager.FetchAvailable();
        Assert.Equal(EditorManager.ListState.Fetching, bed.Manager.AvailableState);
        bed.Run(() => bed.Manager.AvailableState != EditorManager.ListState.Fetching);
        Assert.Equal(EditorManager.ListState.Loaded, bed.Manager.AvailableState);
        Assert.Equal(2, bed.Manager.Available.Count);
        Assert.Equal("0.2.0-beta", bed.Manager.Available[0].Display);
        Assert.Equal("v0.2.0-beta", bed.Manager.Available[0].Tag);
        Assert.Equal(bed.Server.Url("/v0.2.0-beta/editor-0.2.0-beta.zip"),
            bed.Manager.Available[0].ArchiveUrl);
        Assert.Equal("0.1.0", bed.Manager.Available[1].Display);

        // Not reached, or not a list: said.
        bed.Server.Serve("/releases", "not json");
        bed.Manager.FetchAvailable();
        bed.Run(() => bed.Manager.AvailableState != EditorManager.ListState.Fetching);
        Assert.Equal(EditorManager.ListState.Failed, bed.Manager.AvailableState);
        Assert.Contains("could not be read", bed.Manager.AvailableError, StringComparison.Ordinal);
    }

    [Fact]
    public void AnInstallIsUnpackedRunnableAndListedOrKeepsNothing()
    {
        using Bed bed = new Bed("scratch_editors_install");
        List<byte> zip = [];
        string zipPath = CorePath.Join(DataRoot.FindDataRoot(), "Tests/Zip/editor.zip");
        Assert.True(FileSystem.ReadFile(zipPath, zip).IsOk, zipPath);
        byte[] bytes = [.. zip];
        bed.Server.Serve("/editor.zip", bytes);
        AvailableEditor offered = new AvailableEditor
        {
            Tag = "v0.2.0-beta",
            Version = "0.2.0",
            Label = "beta",
            Display = "0.2.0-beta",
            Platform = "Linux64",
            Archive = "editor.zip",
            Sha256 = Sha256.Of(bytes).ToString(),
            Size = (ulong)bytes.Length,
            ArchiveUrl = bed.Server.Url("/editor.zip"),
        };
        string target = CorePath.Join(bed.EditorsDirectory, "0.2.0-beta");

        // A wrong digest: nothing kept, nothing listed.
        AvailableEditor wrong = new AvailableEditor();
        wrong.CopyFrom(offered);
        wrong.Sha256 = new string('0', 64);
        Assert.True(bed.Manager.Install(wrong, out string why), why);
        bed.Run(() => bed.Manager.InstallOf("0.2.0-beta") == null);
        Assert.True(bed.Manager.MessageIsProblem);
        Assert.Contains("checksum", bed.Manager.Message, StringComparison.Ordinal);
        Assert.False(FileSystem.DirectoryExists(target));
        Assert.Empty(bed.Manager.Installed);

        // Cancelled: nothing kept.
        Assert.True(bed.Manager.Install(offered, out why), why);
        Assert.False(bed.Manager.Install(offered, out why));
        Assert.Contains("being installed already", why, StringComparison.Ordinal);
        bed.Manager.CancelInstall("0.2.0-beta");
        bed.Manager.Tick();
        Assert.Contains("cancelled", bed.Manager.Message, StringComparison.Ordinal);
        Assert.False(FileSystem.DirectoryExists(target));

        // The index says another version than the editor it fetches: nothing kept.
        AvailableEditor other = new AvailableEditor();
        other.CopyFrom(offered);
        other.Version = "0.3.0";
        Assert.True(bed.Manager.Install(other, out why), why);
        bed.Run(() => bed.Manager.InstallOf("0.2.0-beta") == null);
        Assert.Contains("holds no editor of that version", bed.Manager.Message,
            StringComparison.Ordinal);
        Assert.False(FileSystem.DirectoryExists(target));

        Assert.True(bed.Manager.Install(offered, out why), why);
        bed.Run(() => bed.Manager.InstallOf("0.2.0-beta") == null);
        Assert.False(bed.Manager.MessageIsProblem, bed.Manager.Message);
        InstalledEditor installed = Assert.Single(bed.Manager.Installed);
        Assert.Equal(EditorKind.Installed, installed.Kind);
        Assert.True(bed.Manager.IsInstalled(offered));
        Assert.True(FileSystem.FileExists(installed.Info!.Executable));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(System.IO.UnixFileMode.UserExecute,
                System.IO.File.GetUnixFileMode(installed.Info.Executable)
                    & System.IO.UnixFileMode.UserExecute);
        }

        // Its folder taken: another install there is refused.
        Assert.False(bed.Manager.Install(offered, out why));
        Assert.Contains("is there already", why, StringComparison.Ordinal);
    }

    /// GitHub's releases list for `releases`: each tag with its assets, the URL of each on the
    /// loopback server under the tag.
    private static string Releases(params (string Tag, string[] Assets)[] releases)
    {
        StringBuilder json = new StringBuilder("[");
        for (int i = 0; i < releases.Length; i++)
        {
            _ = json.Append(CultureInfo.InvariantCulture,
                $$"""{{(i > 0 ? "," : "")}}{"tag_name": "{{releases[i].Tag}}", "draft": false, "prerelease": false, "assets": [""");
            for (int a = 0; a < releases[i].Assets.Length; a++)
            {
                _ = json.Append(CultureInfo.InvariantCulture,
                    $$"""{{(a > 0 ? "," : "")}}{"name": "{{releases[i].Assets[a]}}", "size": 1}""");
            }

            _ = json.Append("]}");
        }

        return json.Append(']').ToString();
    }

    private static string Index(string version, string label)
    {
        string display = (label.Length == 0) ? version : version + "-" + label;
        return string.Create(CultureInfo.InvariantCulture,
            $$"""{"version": "{{version}}", "label": "{{label}}", "platform": "Linux64", "archive": "editor-{{display}}.zip", "sha256": "{{new string('a', 64)}}", "size": 10}""");
    }

    private sealed class Bed : IDisposable
    {
        private readonly SettingsStore m_recent = new SettingsStore();

        private long m_clock = 1000;

        internal Bed(string name)
        {
            Root = CorePath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Root);
            Assert.True(FileSystem.CreateDirectory(Root));
            EditorsDirectory = CorePath.Join(Root, "Editors");
            Registry = new EditorRegistry(CorePath.Join(Root, EditorRegistry.FileName));
            Controller = new ProjectManagerController(m_recent);
            Manager = new EditorManager(
                new EditorManagerConfig
                {
                    Http = () => Client,
                    ReleasesUrl = Server.Url("/releases"),

                    // The release folder of each tag, on the loopback server.
                    AssetUrl = (tag, file, published) => Server.Url("/" + tag + "/" + file),
                    EditorsDirectory = EditorsDirectory,
                },
                Registry, Controller);
        }

        internal string Root { get; }

        internal string EditorsDirectory { get; }

        internal EditorRegistry Registry { get; }

        internal ProjectManagerController Controller { get; }

        internal EditorManager Manager { get; }

        internal NativeHttpClient Client { get; } = new NativeHttpClient(null);

        internal LoopbackFiles Server { get; } = new LoopbackFiles();

        /// A packed editor at `folder`: editor.json holding `json`, and the editor beside it.
        internal static string Packed(string folder, string json)
        {
            Assert.True(FileSystem.CreateDirectory(folder));
            Assert.True(FileSystem.WriteFile(CorePath.Join(folder, EditorInfo.InfoFile),
                Encoding.UTF8.GetBytes(json)).IsOk);
            Assert.True(FileSystem.WriteFile(CorePath.Join(folder, EditorInfo.ExecutableFile),
                "#!/bin/sh\n"u8).IsOk);
            return folder;
        }

        /// A project in the recent list, stamped `version`, opened after the ones before it.
        internal void Recent(string name, string version) =>
            ProjectRegistry.TouchRecentProject(m_recent, CorePath.Join(Root, name), name, version,
                m_clock++);

        /// The server, the client and the manager pumped until `done`.
        internal void Run(Func<bool> done)
        {
            for (int i = 0; (i < 10000) && !done(); i++)
            {
                Server.Pump();
                Client.Pump();
                Manager.Tick();
                if (!done())
                {
                    Thread.Sleep(1);
                }
            }

            Assert.True(done());
        }

        public void Dispose()
        {
            Manager.Dispose();
            Client.Dispose();
            Server.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Root);
        }
    }
}
