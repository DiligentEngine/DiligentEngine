using System.Globalization;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Projects.Tests;

/// What an editor folder says of itself (a packed one's editor.json, a checkout's version file and
/// build), and editors.xml: listed, marked installed or not, unlisted, read again with a missing
/// one kept as missing, the launcher that ran last, a file that does not read refused and not
/// replaced, and the editor a project's stamp opens with.
public sealed class EditorRegistryTests
{
    private const string Beta =
        """{"version": "0.2.0", "label": "beta", "display": "0.2.0-beta", "buildNumber": 3, "platform": "Linux64", "created": "2026-12-20T12:00:00Z", "dotnet": "11.0", "packages": "0.2.0-beta.7"}""";

    [Fact]
    public void APackedEditorSaysItsVersionAndRunsFromItsRoot()
    {
        string root = Scratch("scratch_editor_info_packed");
        string editor = Packed(root, "Beta", Beta);
        EditorInfo info = new EditorInfo();
        Assert.True(EditorInfo.Read(editor, info).IsOk);
        Assert.Equal("0.2.0", info.Version);
        Assert.Equal("beta", info.Label);
        Assert.Equal("0.2.0-beta", info.Display);
        Assert.Equal(3u, info.BuildNumber);
        Assert.Equal("Linux64", info.Platform);
        Assert.Equal("11.0", info.Dotnet);
        Assert.Equal("0.2.0-beta.7", info.PackageVersion);
        Assert.Equal(EditorRelease.PreRelease, info.Release);
        Assert.False(info.IsCheckout);
        Assert.Equal(CorePath.Join(editor, EditorInfo.ExecutableFile), info.Executable);

        // A display it lacks is composed; a version that is not three numbers, or an executable
        // missing beside editor.json, is no editor.
        string plain = Packed(root, "Final", """{"version": "0.2.0"}""");
        Assert.True(EditorInfo.Read(plain, info).IsOk);
        Assert.Equal("0.2.0", info.Display);
        Assert.Equal(string.Empty, info.Dotnet);
        Assert.Equal("0.2.0", info.PackageVersion);
        Assert.Equal(EditorRelease.Final, info.Release);
        Assert.True(EditorInfo.Read(Packed(root, "Bad", """{"version": "0.2"}"""), info).IsError);
        string bare = Packed(root, "Bare", Beta);
        Assert.True(FileSystem.DeleteFile(CorePath.Join(bare, EditorInfo.ExecutableFile)));
        Assert.True(EditorInfo.Read(bare, info).IsError);
        Assert.True(EditorInfo.Read(CorePath.Join(root, "Nothing"), info).IsError);
        Assert.Equal(string.Empty, info.Root);
    }

    [Fact]
    public void ACheckoutSaysTheVersionItsSourcesHaveAndRunsTheEditorBuiltInIt()
    {
        // This checkout's own version file says what the engine's constants say.
        string checkout = new string(CorePath.Parent(DataRoot.FindDataRoot()));
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(checkout, EditorInfo.VersionFile), bytes).IsOk);
        EditorInfo own = new EditorInfo();
        Assert.True(EditorInfo.ParseVersionFile(Encoding.UTF8.GetString([.. bytes]), own).IsOk);
        Assert.Equal(EngineVersion.Version, own.Version);
        Assert.Equal(EngineVersion.Label, own.Label);
        Assert.Equal(EngineVersion.Display, own.Display);
        Assert.Equal(EngineVersion.BuildNumber, own.BuildNumber);

        // A copy of it: no editor built, then a release build, then a debug one, which is taken.
        string root = Scratch("scratch_editor_info_checkout");
        Assert.True(WriteMade(CorePath.Join(root, EditorInfo.VersionFile), [.. bytes]));
        EditorInfo info = new EditorInfo();
        Assert.True(EditorInfo.Read(root, info).IsOk);
        Assert.True(info.IsCheckout);
        Assert.Equal(EngineVersion.Version, info.Version);
        Assert.Equal(string.Empty, info.Executable);
        Assert.Equal(string.Empty, info.Dotnet);

        // The .NET it builds for, from its build settings: this checkout's says what this
        // assembly was built for.
        bytes.Clear();
        Assert.True(FileSystem.ReadFile(CorePath.Join(checkout, EditorInfo.BuildPropsFile), bytes)
            .IsOk);
        Assert.True(WriteMade(CorePath.Join(root, EditorInfo.BuildPropsFile), [.. bytes]));
        Assert.True(EditorInfo.Read(root, info).IsOk);
        System.Version runtime = System.Environment.Version;
        Assert.Equal(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{runtime.Major}.{runtime.Minor}"), info.Dotnet);
        Assert.Equal(string.Empty, EditorInfo.ParseTargetFramework(
            "<TargetFramework>netstandard2.0</TargetFramework>"));
        string release = Build(root, "release");
        Assert.True(EditorInfo.Read(root, info).IsOk);
        Assert.Equal(release, info.Executable);
        string debug = Build(root, "debug");
        Assert.True(EditorInfo.Read(root, info).IsOk);
        Assert.Equal(debug, info.Executable);
    }

    [Fact]
    public void ListedMarkedUnlistedAndReadAgainWithAMissingOneKept()
    {
        string root = Scratch("scratch_editor_registry_list");
        EditorRegistry registry = new EditorRegistry(CorePath.Join(root, EditorRegistry.FileName));
        string beta = Packed(root, "Beta", Beta);
        string final = Packed(root, "Final", """{"version": "0.2.0"}""");

        // A folder that is no editor is refused, and nothing is written for it.
        Assert.True(registry.Register(CorePath.Join(root, "Nothing")).IsError);
        Assert.False(FileSystem.FileExists(registry.Path));

        Assert.True(registry.Register(beta).IsOk);
        Assert.True(registry.Register(final, true).IsOk);

        // Listed again: once, now installed.
        Assert.True(registry.Register(beta, true).IsOk);
        List<ListedEditor> listed = [];
        Assert.True(registry.ReadListed(listed));
        Assert.Equal(2, listed.Count);
        Assert.Equal(beta, listed[0].Root);
        Assert.True(listed[0].Managed);
        Assert.Equal("0.2.0-beta", listed[0].Info!.Display);

        // Its folder gone: still listed, as missing.
        Assert.True(FileSystem.RemoveDirectoryRecursive(final));
        listed.Clear();
        Assert.True(registry.ReadListed(listed));
        Assert.Null(listed[1].Info);

        Assert.True(registry.Unregister(final).Value);
        Assert.False(registry.Unregister(final).Value);
        listed.Clear();
        Assert.True(registry.ReadListed(listed));
        Assert.Single(listed);
    }

    [Fact]
    public void TheLauncherThatRanLastIsKeptBesideTheEditors()
    {
        string root = Scratch("scratch_editor_registry_launcher");
        EditorRegistry registry = new EditorRegistry(CorePath.Join(root, EditorRegistry.FileName));
        Assert.False(registry.LauncherPath(out _));
        string launcher = CorePath.Join(root, "Launcher/Diligent.Tools.Launcher");
        Assert.True(registry.RecordLauncher(launcher).IsOk);
        Assert.True(registry.Register(Packed(root, "Beta", Beta)).IsOk);
        Assert.True(registry.LauncherPath(out string path));
        Assert.Equal(launcher, path);
    }

    [Fact]
    public void AFileThatDoesNotReadIsRefusedNotReplaced()
    {
        string root = Scratch("scratch_editor_registry_unreadable");
        string path = CorePath.Join(root, EditorRegistry.FileName);
        byte[] junk = Encoding.UTF8.GetBytes("<root><not a store");
        Assert.True(FileSystem.WriteFile(path, junk).IsOk);
        EditorRegistry registry = new EditorRegistry(path);
        Assert.True(registry.Register(Packed(root, "Beta", Beta)).IsError);
        Assert.False(registry.ReadListed([]));
        List<byte> after = [];
        Assert.True(FileSystem.ReadFile(path, after).IsOk);
        Assert.Equal(junk, after.ToArray());
    }

    [Fact]
    public void AProjectsStampOpensWithThePreferredEditorOfItsVersionThatRuns()
    {
        string root = Scratch("scratch_editor_registry_pick");
        EditorRegistry registry = new EditorRegistry(CorePath.Join(root, EditorRegistry.FileName));
        string beta = Packed(root, "Beta", Beta);
        string final = Packed(root, "Final", """{"version": "0.2.0", "buildNumber": 1}""");
        string older = Packed(root, "Older", """{"version": "0.1.0"}""");
        Assert.True(registry.Register(beta).IsOk);
        Assert.True(registry.Register(older).IsOk);
        Assert.Equal(beta, registry.Pick("0.2.0")!.Root);

        // A final release before a pre-release of one version.
        Assert.True(registry.Register(final).IsOk);
        Assert.Equal(final, registry.Pick("0.2.0")!.Root);
        Assert.Equal(older, registry.Pick("0.1.0")!.Root);
        Assert.Null(registry.Pick("0.3.0"));
        Assert.Null(registry.Pick(string.Empty));

        // A packed editor before a checkout, and a checkout with no editor built never.
        EditorInfo packed = new EditorInfo { Version = "0.2.0", Label = "dev" };
        EditorInfo checkout = new EditorInfo { Version = "0.2.0", IsCheckout = true };
        Assert.True(EditorInfo.Prefer(packed, checkout));
        Assert.False(EditorInfo.Prefer(checkout, packed));
    }

    [Fact]
    public void AProjectNoEditorMatchesOpensInTheNewestThatRuns()
    {
        string root = Scratch("scratch_editor_registry_newest");
        EditorRegistry registry = new EditorRegistry(CorePath.Join(root, EditorRegistry.FileName));
        Assert.Null(registry.Newest());
        string older = Packed(root, "Older", """{"version": "0.1.9"}""");
        string beta = Packed(root, "Beta", Beta);
        string final = Packed(root, "Final", """{"version": "0.2.0", "buildNumber": 1}""");
        Assert.True(registry.Register(older).IsOk);
        Assert.Equal(older, registry.Newest()!.Root);

        // A higher version, whatever its release; of one version, the preferred.
        Assert.True(registry.Register(beta).IsOk);
        Assert.Equal(beta, registry.Newest()!.Root);
        Assert.True(registry.Register(final).IsOk);
        Assert.Equal(final, registry.Newest()!.Root);

        // A project against the editor it opens in: its version's, else the newest's.
        List<ListedEditor> listed = [];
        Assert.True(registry.ReadListed(listed));
        Assert.Equal(EngineVersionRelation.Same, EditorRegistry.RelationFrom(listed, "0.1.9"));
        Assert.Equal(EngineVersionRelation.ProjectOlder,
            EditorRegistry.RelationFrom(listed, "0.1.0"));
        Assert.Equal(EngineVersionRelation.ProjectNewer,
            EditorRegistry.RelationFrom(listed, "1.0.0"));
        Assert.Equal(EngineVersionRelation.Unstamped,
            EditorRegistry.RelationFrom(listed, string.Empty));
        Assert.Equal(EngineVersionRelation.Same, EditorRegistry.RelationFrom([], "1.0.0"));

        // One that cannot run is passed over: its executable gone.
        Assert.True(FileSystem.DeleteFile(CorePath.Join(final, EditorInfo.ExecutableFile)));
        Assert.True(FileSystem.DeleteFile(CorePath.Join(beta, EditorInfo.ExecutableFile)));
        Assert.Equal(older, registry.Newest()!.Root);
    }

    /// The launcher an editor hands back to: the one --launcher named, else the one that ran
    /// last, else the one at the install's root (a packed editor), else the one built in it (a
    /// checkout); each only when it is there.
    [Fact]
    public void AnEditorFindsTheLauncherThatStartedItElseTheLastElseItsInstalls()
    {
        string root = Scratch("scratch_launcher_location");
        EditorRegistry registry = new EditorRegistry(CorePath.Join(root, EditorRegistry.FileName));
        string install = CorePath.Join(root, "Install");
        string data = CorePath.Join(install, "Data");
        Assert.True(FileSystem.CreateDirectory(data));
        Assert.False(LauncherLocation.Find(string.Empty, registry, data, out string found));
        Assert.Equal(string.Empty, found);

        // Built in the checkout, debug before release.
        string release = CorePath.Join(install, string.Create(CultureInfo.InvariantCulture,
            $"Bin/bin/{LauncherLocation.ExecutableName}/release/{LauncherLocation.ExecutableFile}"));
        Assert.True(WriteMade(release, "#!/bin/sh\n"u8.ToArray()));
        Assert.True(LauncherLocation.Find(string.Empty, registry, data, out found));
        Assert.Equal(release, found);

        // At the install's root, before one built in it.
        string beside = CorePath.Join(install, LauncherLocation.ExecutableFile);
        Assert.True(WriteMade(beside, "#!/bin/sh\n"u8.ToArray()));
        Assert.True(LauncherLocation.Find(string.Empty, registry, data, out found));
        Assert.Equal(beside, found);

        // The one that ran last, before the install's.
        string last = CorePath.Join(CorePath.Join(root, "Last"), LauncherLocation.ExecutableFile);
        Assert.True(WriteMade(last, "#!/bin/sh\n"u8.ToArray()));
        Assert.True(registry.RecordLauncher(last).IsOk);
        Assert.True(LauncherLocation.Find(string.Empty, registry, data, out found));
        Assert.Equal(last, found);

        // The one named, before all; one named that is not there is passed over.
        string named = CorePath.Join(CorePath.Join(root, "Named"), LauncherLocation.ExecutableFile);
        Assert.True(LauncherLocation.Find(named, registry, data, out found));
        Assert.Equal(last, found);
        Assert.True(WriteMade(named, "#!/bin/sh\n"u8.ToArray()));
        Assert.True(LauncherLocation.Find(named, registry, data, out found));
        Assert.Equal(named, found);
    }

    /// A packed editor in `root`/`name`: editor.json holding `json`, and an executable beside it.
    private static string Packed(string root, string name, string json)
    {
        string folder = CorePath.Join(root, name);
        Assert.True(FileSystem.CreateDirectory(folder));
        Assert.True(FileSystem.WriteFile(CorePath.Join(folder, EditorInfo.InfoFile),
            Encoding.UTF8.GetBytes(json)).IsOk);
        Assert.True(FileSystem.WriteFile(CorePath.Join(folder, EditorInfo.ExecutableFile),
            "#!/bin/sh\n"u8).IsOk);
        return folder;
    }

    /// An editor built in the checkout at `root` in `configuration`: its executable's path.
    private static string Build(string root, string configuration)
    {
        string path = CorePath.Join(root,
            $"Bin/bin/{EditorInfo.ExecutableName}/{configuration}/{EditorInfo.ExecutableFile}");
        Assert.True(WriteMade(path, "#!/bin/sh\n"u8.ToArray()));
        return path;
    }

    /// `bytes` written at `path`, its folders made.
    private static bool WriteMade(string path, byte[] bytes) =>
        FileSystem.CreateDirectory(new string(CorePath.Parent(path)))
            && FileSystem.WriteFile(path, bytes).IsOk;

    private static string Scratch(string name)
    {
        string path = CorePath.Join(FileSystem.CurrentDirectory, name);
        _ = FileSystem.RemoveDirectoryRecursive(path);
        Assert.True(FileSystem.CreateDirectory(path));
        return path;
    }
}
