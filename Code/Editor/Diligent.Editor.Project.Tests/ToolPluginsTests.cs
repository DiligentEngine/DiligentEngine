using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// A part of the four-part plugin: records its kind as it loads and unloads.
public sealed class FourPartsPart : PluginPart
{
    private readonly PluginPartKind m_kind;

    public FourPartsPart(PluginPartKind kind) => m_kind = kind;

    public static List<string> Log { get; } = [];

    public override string PluginId => "four_parts";

    public override PluginPartKind Kind => m_kind;

    public override string ManifestXml => ToolPluginsTests.Manifest;

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Log.Add(string.Format(CultureInfo.InvariantCulture, "load:{0}", m_kind));

        // The Pipeline part's builder joins the tool's registry, where it has one.
        if (m_kind == PluginPartKind.Pipeline)
        {
            PipelinePluginServices? services = context.Find<PipelinePluginServices>();
            _ = services?.AddBuilder(new GadgetBuilder());
        }
    }

    public override void Unload(PluginContext context) =>
        Log.Add(string.Format(CultureInfo.InvariantCulture, "unload:{0}", m_kind));
}

/// A plugin's builder.
public sealed class GadgetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(GadgetBuilder);

    public Type ProductType => typeof(GadgetBuilder);

    public Result Build(Asset asset, AssetBuildContext context) =>
        Result.Fail(ErrorCode.NotSupported);
}

/// A headless tool has no application: its plugins run over a subsystem manager of its own, and
/// each tool enables exactly the parts its role takes of the plugins the project enables, unloading
/// them when it goes.
[Collection("EditorProjectContent")]
public sealed class ToolPluginsTests
{
    private static string s_manifest = string.Empty;

    public static string Manifest => s_manifest;

    [Fact]
    public void TheCookTheExporterAndTheMcpHostEachEnableThePartsTheirRoleTakes()
    {
        WriteManifest();
        string dir = IoPath.Join(FileSystem.CurrentDirectory, "scratch_project_tool_plugins");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "Tools").IsOk);
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            project.Settings.Plugins.Add(new EnabledPlugin { Id = "four_parts" });
            List<PluginPart> parts = [];
            for (int i = 0; i < PluginPartKinds.Count; i++)
            {
                parts.Add(new FourPartsPart((PluginPartKind)i));
            }

            Assert.Equal("Engine,Pipeline", LoadsFor(HostRole.Cook, project, parts));
            Assert.Equal("Engine,Pipeline,Tooling", LoadsFor(HostRole.Export, project, parts));
            Assert.Equal("Engine,Pipeline,Tooling", LoadsFor(HostRole.Mcp, project, parts));

            // A Pipeline part adds to the tool's registries and its additions leave with it; the
            // tool's own stay.
            {
                BuilderRegistry builders = new BuilderRegistry();
                using (ToolPlugins plugins = new ToolPlugins(HostRole.Cook, project,
                    parts.ToArray(), new PipelineRegistries(builders, null, null)))
                {
                    Assert.Single(plugins.Report.Loaded);
                    Assert.NotNull(builders.Find(typeof(GadgetBuilder)));
                }

                Assert.Null(builders.Find(typeof(GadgetBuilder)));
                Assert.Equal(0, builders.Count);
            }

            // A plugin this tool does not link stays missing; the project keeps its entry.
            {
                using ToolPlugins plugins = new ToolPlugins(HostRole.Cook, project,
                    ReadOnlySpan<PluginPart>.Empty);
                Assert.NotNull(plugins.Report.FindRefusal("four_parts"));
                Assert.NotNull(project.Settings.FindPlugin("four_parts"));
            }

            FourPartsPart.Log.Clear();
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    private static void WriteManifest()
    {
        if (s_manifest.Length > 0)
        {
            return;
        }

        PluginManifest manifest = new PluginManifest
        {
            Id = "four_parts",
            Name = "Four parts",
            Version = "1.0",
            EngineVersion = EngineVersion.Version,
        };
        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            manifest.Parts.Add(new PluginManifestPart
            {
                Kind = ((PluginPartKind)i).ToString(),
            });
        }

        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });
        Assert.True(manifest.Write().TryGetValue(out string? xml));
        s_manifest = xml!;
    }

    /// The kinds a tool of `role` enabled, comma separated.
    private static string LoadsFor(HostRole role, EditorProject project, List<PluginPart> parts)
    {
        FourPartsPart.Log.Clear();
        using (ToolPlugins plugins = new ToolPlugins(role, project, parts.ToArray()))
        {
            Assert.Single(plugins.Report.Loaded);
            Assert.True(plugins.Host.IsLoaded("four_parts"));
            Assert.Equal(role, plugins.Host.Role);
        }

        List<string> kinds = [];
        bool unloaded = false;
        foreach (string line in FourPartsPart.Log)
        {
            if (line.StartsWith("load:", StringComparison.Ordinal))
            {
                kinds.Add(line[5..]);
            }

            unloaded |= line.StartsWith("unload:", StringComparison.Ordinal);
        }

        Assert.True(unloaded, "the tool's plugins went with it");
        return string.Join(',', kinds);
    }
}

/// What the script languages left behind in the project half.
///
/// THE BEEF HAD THREE CASES HERE (`EditorProjectLanguageTests`), each about AngelScript: a new
/// project enabling it, an older project enabling it when its scripts used it, and
/// `LinkedScriptLanguages` finding the language plugins a build links. This engine has no script
/// language, so what is left to assert is that the question answers EMPTY, which is what these two
/// pin: a reader who expects the Beef's behaviour finds out here that it is gone on purpose. The
/// middle case has no counterpart at all, since `ProjectSettings.LanguagesBecamePlugins` is empty
/// and nothing can walk it.
[Collection("EditorProjectContent")]
public sealed class ScriptLanguageTests
{
    /// A new project enables the languages it is given and none by default, beside physics and
    /// audio with their backends: the Beef's default was AngelScript, and this engine's
    /// `NewProjectLanguages` is empty.
    [Fact]
    public void ANewProjectEnablesTheLanguagesItIsGivenAndNoneByDefault()
    {
        string dir = IoPath.Join(FileSystem.CurrentDirectory, "scratch_project_languages_new");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.Empty(EditorProject.NewProjectLanguages);
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);

            // Physics and audio with their backends, as every new project has them; no language.
            Assert.Equal(4, project.Settings.Plugins.Count);
            Assert.NotNull(project.Settings.FindPlugin("physics_jolt"));
            Assert.NotNull(project.Settings.FindPlugin("physics"));
            Assert.NotNull(project.Settings.FindPlugin("audio_miniaudio"));
            Assert.NotNull(project.Settings.FindPlugin("audio"));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }

        // One asked for by id is enabled, whatever it is: the mechanism stands for a language
        // plugin a later engine may have.
        string named = IoPath.Join(FileSystem.CurrentDirectory, "scratch_project_languages_named");
        _ = FileSystem.RemoveDirectoryRecursive(named);
        try
        {
            Assert.True(EditorProject.Create(named, "Q", ["somelanguage"]).IsOk);
            using EditorProject? project = EditorProject.Open(named);
            Assert.NotNull(project);
            Assert.Equal(5, project.Settings.Plugins.Count);
            Assert.NotNull(project.Settings.FindPlugin("somelanguage"));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(named);
        }
    }

    /// No linked part is a language plugin here, so New Project offers none: the table it is
    /// matched against is empty.
    [Fact]
    public void NoLinkedPartIsALanguagePluginInThisEngine()
    {
        Assert.Empty(ProjectSettings.LanguagesBecamePlugins.ToArray());
        List<PluginPart> linked = [new FourPartsPart(PluginPartKind.Engine)];
        List<ScriptLanguageChoice> languages = [];
        EditorProject.LinkedScriptLanguages(linked.ToArray(), languages);
        Assert.Empty(languages);
        EditorProject.LinkedScriptLanguages(ReadOnlySpan<PluginPart>.Empty, languages);
        Assert.Empty(languages);
    }
}
