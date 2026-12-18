using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Diligent.Behavior;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.DefaultApp;
using Diligent.Graphics;
using Diligent.Pipeline.Core;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Diligent.VFS;
using Xunit;

namespace Diligent.Integration.Plugins;

/// A reload of the project's own code in the editor, with the old code still held: the new code
/// loads beside it, in the project that was open, and the request is answered. Reopening the
/// project in its place took the MCP host with it, and code_reload's agent never heard back.
[Collection("ProcessPlugins")]
public class CodeReloadTests
{
    /// A build of the sample's code takes from seconds to a couple of minutes.
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(5);

    [Fact]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The editor loads the project's code at run time; it is never trimmed.")]
    public void AReloadWithTheOldCodeHeldLoadsTheNewInTheSameProjectAndAnswers()
    {
        PluginParts.Link();
        EditorAppSerializables.RegisterEditorProjectSettingsTypes();

        string dir = Path.Join(Directory.GetCurrentDirectory(), "scratch_plugins_code_reload");
        CopySample(dir);
        try
        {
            using HostOnly host = new HostOnly();
            using DefaultApplication embedded = new DefaultApplication();
            embedded.Configure(host);
            host.Subsystems.Startup();
            embedded.OnStartup(host);

            EditorContext context = new EditorContext();
            using EditorCookService cook = new EditorCookService();
            EditorSessionServices services = new EditorSessionServices
            {
                Context = context,
                Cook = cook,
                Builders = new BuilderRegistry(),
                Thumbnails = new ThumbnailService(),
                PageServices = new AssetPageServicesSource(),
            };

            using EditorSession session = new EditorSession(services);
            session.SetEmbedded(host, embedded);
            Assert.True(session.Open(dir));
            EditorProject? opened = context.Project;
            Assert.NotNull(opened);

            // The code the open builds, in.
            Assert.True(PumpUntil(context, () => BehaviorRegistry.Shared.Create("Bobber") != null),
                "the project's code never loaded");

            // Something keeps a type of the old code: the reload cannot let it go.
            Diligent.Behavior.Behavior? held = BehaviorRegistry.Shared.Create("Bobber");
            Assert.NotNull(held);

            int request = session.RequestCodeReload(true, out string why);
            Assert.True(request != 0, why);
            bool loaded = false;
            string message = string.Empty;
            Assert.True(PumpUntil(context,
                () => session.CodeReloadAnswered(request, out loaded, out message)),
                "the reload was never answered");

            Assert.True(loaded, message);
            Assert.Contains("still holds", message, StringComparison.Ordinal);

            // The same project, not a reopened one, and the new code beside the old.
            Assert.Same(opened, context.Project);
            Diligent.Behavior.Behavior? made = BehaviorRegistry.Shared.Create("Bobber");
            Assert.NotNull(made);
            Assert.NotSame(held!.GetType(), made!.GetType());
            GC.KeepAlive(held);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    /// Pumps the editor's task completions, as its frame does, until `done` or the patience runs
    /// out.
    private static bool PumpUntil(EditorContext context, Func<bool> done)
    {
        Stopwatch clock = Stopwatch.StartNew();
        while (clock.Elapsed < Patience)
        {
            context.Tasks.Pump((task, line) => { });
            if (done())
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return false;
    }

    /// NativeSample, copied without what its builds and cooks made: a scratch the reload may build
    /// into.
    private static void CopySample(string to)
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.False(string.IsNullOrEmpty(dataRoot));
        string from = Path.Join(dataRoot, "SampleProjects", "NativeSample");
        if (Directory.Exists(to))
        {
            Directory.Delete(to, recursive: true);
        }

        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(from, file);
            string[] parts = relative.Split(Path.DirectorySeparatorChar);
            if (Array.Exists(parts, p => p is "bin" or "obj" or "Cooked" or ".cache" or "Editor"))
            {
                continue;
            }

            string target = Path.Join(to, relative);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    /// An application host that is only its subsystems: no shell, no graphics, no window.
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
