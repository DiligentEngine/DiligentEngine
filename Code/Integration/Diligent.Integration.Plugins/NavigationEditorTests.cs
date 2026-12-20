using System;
using System.Runtime.CompilerServices;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Editor.Scene;
using Diligent.Engine.DefaultApp;
using Diligent.Graphics;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Navigation;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Integration.Plugins;

/// The navigation plugin's Editor part in an editor session. Opening a project that enables the
/// plugin adds the Navigation preferences, the zone's gizmo, its Bake Navigation action and the
/// navigation_bake tool on a served MCP server; closing the project takes each back.
///
/// IN THE PLUGIN COLLECTION, with the dialogue cases: this walks the global scene contributions
/// while building its composition, and a case loading another plugin beside it modifies that
/// list mid walk.
[Collection("ProcessPlugins")]
public class NavigationEditorTests
{
    [Fact]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The editor's parts read types by reflection; the editor is never trimmed.")]
    public void InTheEditorThePreferencesGizmoBakeAndToolComeAndGoWithThePlugin()
    {
        LinkNavigationParts();
        EditorAppSerializables.RegisterEditorProjectSettingsTypes();

        string dir = Diligent.Core.IO.Path.Join(System.IO.Directory.GetCurrentDirectory(),
            "scratch_plugins_navigation_editor");
        _ = RemoveDirectoryRecursive(dir);
        try
        {
            // Navigation's tools alone.
            Assert.True(EditorProject.Create(dir, "Navigation Tools",
                ProjectScaffold.NewProjectLanguages, []).IsOk);
            using (EditorProject project = EditorProject.Open(dir)!)
            {
                Assert.NotNull(project);
                project.Settings.Plugins.Add(new EnabledPlugin { Id = "navigation" });
                Assert.True(project.SaveSettings().IsOk);
            }

            using HostOnly host = new HostOnly();
            using DefaultApplication embedded = new DefaultApplication();

            // The host's order: configured, the context started, then the application.
            embedded.Configure(host);
            host.Subsystems.Startup();
            embedded.OnStartup(host);

            EditorContext context = new EditorContext();
            BuilderRegistry builders = new BuilderRegistry();
            using EditorCookService cook = new EditorCookService();
            ThumbnailService thumbnails = new ThumbnailService();
            AssetPageServicesSource pageServices = new AssetPageServicesSource();
            McpPluginServices pluginTools = new McpPluginServices();
            McpServer server = new McpServer();

            // The editor's MCP host, already serving.
            pluginTools.AttachServer(server, null!);
            try
            {
                int providers = GizmoRendererProviders.Count;
                EditorSessionServices services = new EditorSessionServices
                {
                    Context = context,
                    Cook = cook,
                    Builders = builders,
                    Thumbnails = thumbnails,
                    PageServices = pageServices,
                    PluginTools = pluginTools,
                };

                using (EditorSession session = new EditorSession(services))
                {
                    session.SetEmbedded(host, embedded);
                    Assert.False(HasPreferences(context));
                    Assert.Equal(0, ZoneExtras());
                    Assert.False(server.HasTool("navigation_bake"));

                    Assert.True(session.Open(dir));
                    Assert.NotNull(context.Plugins);
                    Assert.True(context.Plugins!.IsLoaded("navigation"));
                    Assert.True(HasPreferences(context), "the Navigation tab");
                    Assert.Equal(providers + 1, GizmoRendererProviders.Count);
                    Assert.Equal(1, ZoneExtras());
                    Assert.True(server.HasTool("navigation_bake"));
                    Assert.True(host.Subsystems.HasSubsystem<NavigationSubsystem>(),
                        "the run's subsystem, the Engine part's");

                    session.Close();
                    Assert.Null(context.Plugins);
                    Assert.False(HasPreferences(context));
                    Assert.Equal(providers, GizmoRendererProviders.Count);
                    Assert.Equal(0, ZoneExtras());
                    Assert.False(server.HasTool("navigation_bake"));
                    Assert.False(host.Subsystems.HasSubsystem<NavigationSubsystem>());
                }
            }
            finally
            {
                pluginTools.DetachServer(server);
            }

            host.Subsystems.Shutdown();
            embedded.OnShutdown(host);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// Every part of the navigation plugin registered, as an editor links them: see PluginParts.
    private static void LinkNavigationParts()
    {
        foreach (Type inAssembly in (Type[])[typeof(NavigationEnginePart),
            typeof(NavigationPipelinePart), typeof(NavigationEditorPart)])
        {
            RuntimeHelpers.RunModuleConstructor(inAssembly.Module.ModuleHandle);
        }
    }

    private static bool HasPreferences(EditorContext context)
    {
        foreach (EditorSettingsContribution contribution in context.EditorSettingsContributions)
        {
            if (contribution.Category == "Navigation")
            {
                return true;
            }
        }

        return false;
    }

    private static int ZoneExtras()
    {
        int count = 0;
        InspectorExtrasRegistry.ForEach(typeof(NavMeshZoneComponent), provider => ++count);
        return count;
    }

    /// An application host with no window or device: enough for a session over a project.
    private sealed class HostOnly : IApplicationHost, IDisposable
    {
        public SubsystemManager Subsystems { get; } = new SubsystemManager();

        public IShell? Shell => null;

        public GraphicsDevice? Graphics => null;

        public RenderWindow? MainRenderWindow => null;

        public RenderWindow? OpenWindow(WindowSettings windowSettings,
            RenderWindowDesc renderDesc) => null;

        public void CloseWindow(RenderWindow? window)
        {
        }

        public void RequestExit(int code = 0)
        {
        }

        public void Dispose() => Subsystems.Dispose();
    }
}
