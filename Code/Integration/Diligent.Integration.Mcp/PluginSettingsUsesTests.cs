using System;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Editor.Mcp;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Registration;
using Diligent.Runtime;
using Diligent.Scenes.Resource;
using Diligent.Settings;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// A fixture plugin's settings naming assets, as the dialogue's name its cast.
public sealed class BellSettings : ISerializable
{
    [Setting("Tone", "SceneDocument", "(none)", "Bell")]
    public Guid ToneId;

    [Setting("Echo", "SceneDocument", "(none)", "Bell")]
    public Guid EchoId;

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);
        Serializing.SerializeValue(ar, "toneId", ref ToneId);
        Serializing.SerializeValue(ar, "echoId", ref EchoId);
    }
}

/// The bell plugin's part, which reads its settings as it loads.
internal sealed class BellPart : PluginPart
{
    public BellSettings? Settings;

    public override string PluginId => "bell";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Settings = context.Settings<BellSettings>();
    }

    public override void Unload(PluginContext context) => Settings = null;
}

/// An asset a loaded plugin's settings name is in use: asset_uses names the setting as
/// `&lt;plugin&gt;.&lt;setting&gt;`, asset_delete refuses over it, and project_health reports the
/// setting when what it names is gone.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class PluginSettingsUsesTests
{
    [Fact]
    public void AnAssetALoadedPluginsSettingsNameIsAUseAndADanglingOneAHealthFinding()
    {
        string dir = Scratch("mcp_plugins_uses");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            McpServer server = new McpServer();
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty);
            AssetUsesTool.Register(server, session, builders);
            AssetDeleteTool.Register(server, session, builders, operations);
            ProjectHealthTool.Register(server, session, builders, BehaviorClassCatalog.Shared);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Uses"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            Instance tone = session.Project!.SourceDb.RootGroup.CreateInstance("Tone",
                typeof(SceneDocument).FullName!)!;
            Assert.True(tone.WriteObject(new SceneDocument()).IsOk);
            Guid ghost = Guid.NewGuid(); // names no asset

            ProjectSettings settings = session.Project.Settings;
            EnabledPlugin bell = new EnabledPlugin { Id = "bell" };
            bell.Platforms.Add(PluginHost.HostPlatform);
            settings.Plugins.Add(bell);

            PluginManifest manifest = new PluginManifest
            {
                Id = "bell",
                Name = "Bell",
                Version = "1.0.0",
                EngineVersion = EngineVersion.Version,
            };
            manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
            manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });
            using SubsystemManager subsystems = new SubsystemManager();
            using PluginHost host = new PluginHost(subsystems, HostRole.Mcp, EngineVersion.Version);
            BellPart bellPart = new BellPart();
            Assert.True(host.AddLinked(manifest.Write().Value, new PluginPart[] { bellPart }).IsOk);
            host.Load(settings.Plugins, new PluginLoadReport());
            Assert.NotNull(bellPart.Settings);
            bellPart.Settings!.ToneId = tone.Id;
            bellPart.Settings.EchoId = ghost;
            PluginHost? before = session.Plugins;
            session.Plugins = host;
            try
            {
                JsonValue uses = CallOk(server, "asset_uses",
                    With(Obj(), "guid", tone.Id.ToString()));
                JsonValue named = uses.Get("projectSettingsUses")!;
                Assert.True((named.Count == 1) && (named.At(0)!.AsString() == "bell.toneId"));

                string refused = CallErr(server, "asset_delete",
                    With(Obj(), "guid", tone.Id.ToString()));
                Assert.Contains("by the project settings: bell.toneId", refused,
                    StringComparison.Ordinal);
                Assert.NotNull(session.Project.SourceDb.GetInstance(tone.Id));

                JsonValue health = CallOk(server, "project_health", Obj());
                JsonValue dangling = health.Get("projectSettingsDangling")!;
                Assert.True((dangling.Count == 1)
                    && (dangling.At(0)!.AsString() == "bell.echoId"));
            }
            finally
            {
                session.Plugins = before;
                host.Unload();
            }

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }
}
