using System;
using System.IO;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// An asset whose older saves have no Body: its upgrade reads the Body from the file it names.
/// Each one made is counted, so a test can tell an asset was read.
[Serialized]
public sealed partial class UpgradedAsset : Asset, IUpgradableAsset
{
    public string Body = string.Empty;

    public UpgradedAsset() => Made++;

    public static int Made { get; set; }

    public string UpgradeName => "test-body";

    public bool NeedsUpgrade => Body.Length == 0;

    public Result Upgrade(IFileSystem sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        Result<string> text = AssetSource.ReadText(new AssetBuildContext { Sources = sources },
            FileName.Value);
        if (!text.IsOk)
        {
            return Result.Fail(text.Error);
        }

        Body = text.Value;
        return Result.Ok;
    }
}

/// Opening a project brings older saves up to date in the hosts that write sources
/// (EditorProject.UpgradeAssets).
[Collection("EditorProjectContent")]
public sealed class AssetUpgradeTests
{
    [Fact]
    public void AnUpgradeWritesWhatItCanCarriesOnNextTimeAndIsListedOnceEveryAssetHasIt()
    {
        EditorProjectTestSerializables.RegisterAll();
        string dir = IoPath.Join(FileSystem.CurrentDirectory, "scratch_editor_asset_upgrade");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            string sources = IoPath.Join(dir, ProjectLayout.SourcesDir);
            Guid readyId;
            Guid missingId;
            Guid pluginsId;
            {
                using EditorProject? project = EditorProject.Open(dir);
                Assert.NotNull(project);
                Group root = project.SourceDb.RootGroup;
                readyId = Add(root, "Ready", "ready.txt");
                missingId = Add(root, "Missing", "missing.txt");
                Group? plugin = root.CreateGroup(ProjectLayout.PluginContentGroup)?.CreateGroup("foo");
                pluginsId = Add(plugin, "Theirs", "theirs.txt");
                File.WriteAllText(IoPath.Join(sources, "ready.txt"), "ready");
                File.WriteAllText(IoPath.Join(sources, "theirs.txt"), "theirs");
            }

            // One source is missing: what can be is written, the upgrade is not listed, and the
            // plugin's content is left alone.
            {
                using EditorProject? project = EditorProject.Open(dir);
                Assert.NotNull(project);
                Assert.Equal(1, project.UpgradeAssets());
                Assert.Equal("ready", BodyOf(project, readyId));
                Assert.Equal(string.Empty, BodyOf(project, missingId));
                Assert.Equal(string.Empty, BodyOf(project, pluginsId));
                Assert.Empty(project.Settings.AssetUpgrades);
            }

            // The next open carries on with what is left, and lists the upgrade once it is done.
            File.WriteAllText(IoPath.Join(sources, "missing.txt"), "found");
            {
                using EditorProject? project = EditorProject.Open(dir);
                Assert.NotNull(project);
                Assert.Equal(1, project.UpgradeAssets());
                Assert.Equal("found", BodyOf(project, missingId));
                Assert.Equal(["test-body"], project.Settings.AssetUpgrades);
            }

            // Listed: an open reads no asset to ask again, only makes one to learn the type's name.
            {
                using EditorProject? project = EditorProject.Open(dir);
                Assert.NotNull(project);
                int before = UpgradedAsset.Made;
                Assert.Equal(0, project.UpgradeAssets());
                Assert.Equal(1, UpgradedAsset.Made - before);
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    private static Guid Add(Group? group, string name, string file)
    {
        Assert.NotNull(group);
        Instance? instance = group.CreateInstance(name, typeof(UpgradedAsset).FullName!);
        Assert.NotNull(instance);
        UpgradedAsset asset = new UpgradedAsset();
        asset.FileName.Set(file);
        Assert.True(instance.WriteObject(asset).IsOk);
        return instance.Id;
    }

    private static string BodyOf(EditorProject project, Guid id) =>
        Assert.IsType<UpgradedAsset>(project.SourceDb.GetInstance(id)?.ReadObject()).Body;
}
