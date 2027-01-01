using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.VFS;
using Xunit;

using static Diligent.Xml.Serialization.XmlFormat;
using FileSystem = Diligent.Core.IO.FileSystem;
using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// An enabled plugin's content is the group Plugins/&lt;id&gt; of the project's source database:
/// read and written through the link, fixed in place, gone when the plugin is turned off, and
/// second to the project's own record of one guid.
[Collection("EditorProjectContent")]
public sealed class PluginContentTests
{
    private static readonly string EnvelopeExtension = ProjectLayout.SourceAssetExtension;

    /// A plugin package's content: one record, `name`, in `&lt;package&gt;/Content`, written as
    /// the project's source database writes its own. Its guid.
    private static Guid WritePackageRecord(string package, string name, int shininess)
    {
        NativeFileSystem mount = new NativeFileSystem(IoPath.Join(package, "Content"));
        SerializerFactory factory = XmlSerializerFactory();
        ContentDatabase database = new ContentDatabase(mount, factory,
            ProjectLayout.SourceAssetExtension);
        Instance? record = database.RootGroup.CreateInstance(name,
            typeof(TestMaterial).FullName!);
        Assert.NotNull(record);
        Assert.True(record.WriteObject(new TestMaterial { Shininess = shininess }).IsOk);
        return record.Id;
    }

    [Fact]
    public void AnEnabledPackagesContentIsLinkedEditedInThePackageAndUnlinkedWhenOff()
    {
        EditorProjectTestSerializables.RegisterAll();
        using Scratch scratch = new Scratch("scratch_editor_plugin_content");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);
        string package = IoPath.Join(dir, "Plugins/Lamp");
        Guid id = WritePackageRecord(package, "Shade", 3);
        {
            using EditorProject? first = EditorProject.Open(dir);
            Assert.NotNull(first);
            Assert.Null(first.SourceDb.GetInstance(id)); // not enabled yet
            first.Settings.EnablePlugin("lamp").Path = "Plugins/Lamp";
            Assert.True(first.SaveSettings().IsOk);
            ContentChanges changes = new ContentChanges();
            first.RelinkPluginContent(changes);
            Assert.Single(changes.Added);
            Assert.Equal(id, changes.Added[0]);
        }

        using EditorProject? project = EditorProject.Open(dir);
        Assert.NotNull(project);
        Assert.Single(project.PluginLinks);
        Assert.False(project.PluginLinks[0].ReadOnly);
        Instance? record = project.SourceDb.GetInstance(id);
        Assert.NotNull(record);
        Assert.Equal("Plugins/lamp/Shade", record.GetPath());
        Assert.Same(record, project.SourceDb.GetInstanceByPath("Plugins/lamp/Shade"));

        // An edit writes into the package; nothing appears under the project's own Content/.
        Assert.True(record.WriteObject(new TestMaterial { Shininess = 9 }).IsOk);
        string packageFile = IoPath.Join(package, $"Content/Shade.{EnvelopeExtension}");
        List<byte> written = [];
        Assert.True(FileSystem.ReadFile(packageFile, written).IsOk);
        Assert.Contains("9", Encoding.UTF8.GetString(written.ToArray()), StringComparison.Ordinal);
        Assert.False(FileSystem.DirectoryExists(IoPath.Join(dir, "Content/Plugins")));

        // The link's group and the one above it stay where they are.
        Group? plugins = project.SourceDb.RootGroup.GetGroup("Plugins");
        Assert.NotNull(plugins);
        Group? lamp = plugins.GetGroup("lamp");
        Assert.NotNull(lamp);
        Assert.Equal(ErrorCode.NotSupported, project.SourceDb.RenameGroup(lamp, "torch").Error);
        Assert.Equal(ErrorCode.NotSupported, project.SourceDb.DeleteGroup(lamp).Error);
        Assert.Equal(ErrorCode.NotSupported, project.SourceDb.DeleteGroup(plugins).Error);
        Assert.True(FileSystem.FileExists(packageFile));

        // Turned off, its records leave; turned on again, they come back.
        Assert.True(project.Settings.DisablePlugin("lamp"));
        ContentChanges off = new ContentChanges();
        project.RelinkPluginContent(off);
        Assert.Single(off.Removed);
        Assert.Null(project.SourceDb.GetInstance(id));
        _ = project.Settings.EnablePlugin("lamp");
        ContentChanges on = new ContentChanges();
        project.RelinkPluginContent(on);
        Assert.Single(on.Added);
        Assert.NotNull(project.SourceDb.GetInstance(id));
    }

    /// A record of the project's own and a plugin's with one guid: a reference reaches the
    /// project's, whichever the scan reads first, and the clash is named.
    /// The recipe salt every cook of the project is given: a plugin's content is salted with its
    /// plugin's version, the project's own records with 0, which folds nothing. A salt taken before
    /// the plugin is turned off keeps answering as it did, for a cook already under way.
    [Fact]
    public void TheRecipeSaltSaltsAPluginsContentAndNotTheProjectsOwn()
    {
        EditorProjectTestSerializables.RegisterAll();
        using Scratch scratch = new Scratch("scratch_editor_plugin_salt");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);
        Guid shade = WritePackageRecord(IoPath.Join(dir, "Plugins/Lamp"), "Shade", 3);
        using EditorProject? project = EditorProject.Open(dir);
        Assert.NotNull(project);
        project.Settings.EnablePlugin("lamp").Path = "Plugins/Lamp";
        project.RelinkPluginContent(new ContentChanges());
        Instance? own = project.SourceDb.RootGroup.CreateInstance("Own",
            typeof(TestMaterial).FullName!);
        Assert.NotNull(own);
        Instance? plugin = project.SourceDb.GetInstance(shade);
        Assert.NotNull(plugin);

        Func<Instance, ulong> salt = project.RecipeSalt();
        Assert.Equal(0UL, salt(own));
        Assert.NotEqual(0UL, salt(plugin));
        Assert.Equal(salt(plugin), project.RecipeSalt()(plugin)); // the same for every cook

        Assert.True(project.Settings.DisablePlugin("lamp"));
        project.RelinkPluginContent(new ContentChanges());
        Assert.NotEqual(0UL, salt(plugin));
    }

    [Fact]
    public void TheProjectsOwnRecordAnswersAGuidAPluginsRecordHoldsToo()
    {
        EditorProjectTestSerializables.RegisterAll();
        using Scratch scratch = new Scratch("scratch_editor_plugin_clash");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);
        string package = IoPath.Join(dir, "Plugins/Lamp");
        Guid id = WritePackageRecord(package, "Shade", 3);
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(
            IoPath.Join(package, $"Content/Shade.{EnvelopeExtension}"), bytes).IsOk);
        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            project.Settings.EnablePlugin("lamp").Path = "Plugins/Lamp";
            Assert.True(project.SaveSettings().IsOk);
        }

        // The project's copy in a group the scan reads before Plugins, and in one it reads after.
        foreach (string group in new[] { "Alder", "Zinc" })
        {
            string copy = IoPath.Join(dir, $"Content/{group}/Shade.{EnvelopeExtension}");
            Assert.True(FileSystem.CreateDirectory(IoPath.Join(dir, $"Content/{group}")));
            Assert.True(FileSystem.WriteFile(copy, bytes.ToArray()).IsOk);
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Instance? answering = project.SourceDb.GetInstance(id);
            Assert.NotNull(answering);
            Assert.Equal($"{group}/Shade", answering.GetPath());
            Assert.Single(project.SourceDb.DuplicateIds);
            Assert.Equal("Plugins/lamp/Shade", project.SourceDb.DuplicateIds[0].Other);
            Assert.True(FileSystem.DeleteFile(copy));
        }

        // The project's copy arriving after the plugin's record was read (an edit seen by the
        // watcher): it answers all the same.
        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Assert.Equal("Plugins/lamp/Shade", project.SourceDb.GetInstance(id)!.GetPath());
            string name = $"Late/Shade.{EnvelopeExtension}";
            Assert.True(FileSystem.CreateDirectory(IoPath.Join(dir, "Content/Late")));
            Assert.True(FileSystem.WriteFile(IoPath.Join(dir, $"Content/{name}"),
                bytes.ToArray()).IsOk);
            ContentChanges changes = new ContentChanges();
            project.SourceDb.Refresh([name], changes);
            Assert.Equal("Late/Shade", project.SourceDb.GetInstance(id)!.GetPath());
        }
    }

    /// A project with a content group of its own named Plugins: enabling a plugin with content is
    /// refused, naming the group, and nothing is linked over it; one with no content is not
    /// refused.
    [Fact]
    public void APluginWithContentIsNotEnabledWhileTheProjectHasItsOwnPluginsGroup()
    {
        EditorProjectTestSerializables.RegisterAll();
        using Scratch scratch = new Scratch("scratch_editor_plugin_own_group");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);
        _ = WritePackageRecord(IoPath.Join(dir, "Plugins/Lamp"), "Shade", 3);

        // A package with no content.
        Assert.True(FileSystem.CreateDirectory(IoPath.Join(dir, "Plugins/Bare")));
        Assert.True(FileSystem.CreateDirectory(IoPath.Join(dir, "Content/Plugins")));

        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            string refusal = project.PluginEnableRefusal("lamp", "Plugins/Lamp");
            Assert.True(refusal.Contains("'lamp'", StringComparison.Ordinal)
                && refusal.Contains("'Plugins'", StringComparison.Ordinal), refusal);
            Assert.Empty(project.PluginEnableRefusal("bare", "Plugins/Bare"));

            // An older project that enabled it already opens with nothing linked over its group.
            project.Settings.EnablePlugin("lamp").Path = "Plugins/Lamp";
            Assert.True(project.SaveSettings().IsOk);
        }

        using EditorProject? reopened = EditorProject.Open(dir);
        Assert.NotNull(reopened);
        Assert.Empty(reopened.PluginLinks);
    }

    /// An official plugin's content in an editor distribution is linked read-only: renaming one of
    /// its records is refused, saying it is a plugin's read-only content, and nothing changes.
    [Fact]
    public void ARenameOfAReadOnlyPluginRecordIsRefusedSayingSo()
    {
        EditorProjectTestSerializables.RegisterAll();
        using Scratch scratch = new Scratch("scratch_editor_plugin_readonly");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);
        string package = IoPath.Join(dir, "Torch");
        Guid id = WritePackageRecord(package, "Flame", 3);

        using EditorProject? project = EditorProject.Open(dir);
        Assert.NotNull(project);

        // Linked as a distribution links an official plugin's copy.
        NativeFileSystem mount = (NativeFileSystem)project.SourceDb.Mount;
        mount.Link("Plugins/torch", IoPath.Join(package, "Content"), true);
        ContentChanges changes = new ContentChanges();
        project.SourceDb.Refresh([$"Plugins/torch/Flame.{EnvelopeExtension}"], changes);
        Assert.NotNull(project.SourceDb.GetInstance(id));

        StringBuilder refused = new StringBuilder();
        Assert.False(project.RenameAsset(id, "Ember", refused));
        Assert.Contains("read-only", refused.ToString(), StringComparison.Ordinal);
        Assert.Equal("Flame", project.SourceDb.GetInstance(id)!.Name);
        Assert.True(FileSystem.FileExists(
            IoPath.Join(package, $"Content/Flame.{EnvelopeExtension}")));
    }

    /// A plugin's sources are linked at Plugins/&lt;id&gt; too: a source name there resolves into
    /// its package's Sources/, for the project and for an import into the plugin's group.
    [Fact]
    public void ASourceNameUnderAPluginsGroupResolvesIntoItsPackagesSources()
    {
        using Scratch scratch = new Scratch("scratch_editor_plugin_sources");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);
        Assert.True(FileSystem.CreateDirectory(IoPath.Join(dir, "Plugins/Lamp/Content")));
        Assert.True(FileSystem.CreateDirectory(IoPath.Join(dir, "Plugins/Lamp/Sources")));
        {
            using EditorProject? first = EditorProject.Open(dir);
            Assert.NotNull(first);
            first.Settings.EnablePlugin("lamp").Path = "Plugins/Lamp";
            Assert.True(first.SaveSettings().IsOk);
        }

        using EditorProject? project = EditorProject.Open(dir);
        Assert.NotNull(project);
        string expected = IoPath.Join(dir, "Plugins/Lamp/Sources/Shades/red.css");
        Assert.Equal(expected, project.SourceFile("Plugins/lamp/Shades/red.css"));
        Assert.Equal(IoPath.Join(dir, "Sources/Models/a.glb"), project.SourceFile("Models/a.glb"));
        Pipeline.Importer.ImportContext context =
            new Pipeline.Importer.ImportContext(project.SourcesMount);
        Assert.Equal(expected, context.FileOf("Plugins/lamp/Shades/red.css"));
    }

    private sealed class Scratch : IDisposable
    {
        public Scratch(string name)
        {
            Path = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Path);
        }

        public string Path { get; }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(Path);
    }
}
