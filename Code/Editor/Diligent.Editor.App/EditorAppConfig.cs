using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Runtime.Client;

namespace Diligent.Editor.App;

/// What the executable hands the editor application: the data root, the project to open, the log
/// capture, the smoke-test aids, and the assembly seams through which the executable composes the
/// engine and the per-subsystem editor plugins, since this library never links them. The editor's
/// own faces are its sheet's, through its resources (EditorWindow); the splash's are the
/// executable's.
public sealed class EditorAppConfig
{
    /// The data root, resolved by main; the editor mounts it once for the GUI's shaders and the
    /// editor's files, the embedded runtime and the export's shader cook. Required.
    public string DataRoot = string.Empty;

    /// Opened on startup; scaffolded if no manifest yet.
    public string ProjectDirectory = string.Empty;

    /// The name used when scaffolding.
    public string ProjectName = "Untitled";

    /// The log capture registered on the global logger by main before anything else runs, so early
    /// startup logs reach the console. Borrowed; main owns it.
    public EditorLogBuffer? LogBuffer;

    /// Start on the project manager screen instead of opening ProjectDirectory (main sets it when
    /// no project was given).
    public bool StartInProjectManager;

    /// CLI: when the project directory has no manifest and gets scaffolded, also seed the starter
    /// content the manager's New Project flow seeds.
    public bool SeedOnScaffold;

    /// A smoke-test aid: a clean shutdown after this many seconds (0 never), exercising the real
    /// teardown path.
    public float AutoExitSeconds;

    /// A smoke-test aid: Build &gt; Rebuild All after this many seconds (0 never).
    public float AutoRebuildSeconds;

    /// A smoke-test aid: the main window's backbuffer written as a PNG to this path (empty never),
    /// once ScreenshotAfterSeconds have run, so a run proves what it drew.
    public string ScreenshotPath = string.Empty;

    public float ScreenshotAfterSeconds;

    /// Every page's scene views and every Game tab draw plain meshes from retained mesh scenes (the
    /// render subsystem's MeshScenes), the default; --no-mesh-scene draws them from each frame's
    /// extraction.
    public bool MeshScenes = true;

    /// --screenshot-exit: request the clean shutdown once that capture is written (or has failed),
    /// the player's flag of the same name, so a capture run needs no --exit-after guess.
    public bool ScreenshotExit;

    /// The MCP host for THIS run: --mcp enables it regardless of the preference, --mcp-port &lt;n&gt;
    /// picks its port (0 is the preference's), so an agent that launches the editor itself needs no
    /// UI, and each --mcp-allow-path &lt;dir&gt; lets its tools reach a folder for this run, beside the
    /// ones the preference allows. EditorMcpSettings is the persisted preference.
    public bool McpEnabled;

    public uint McpPort;

    /// --release-files &lt;url or folder&gt;: where the Samples tab reads this version's release files
    /// instead of GitHub: a base URL, or a folder the sample packing script wrote, served on
    /// loopback (to try the tab before a release carries samples). Empty: the release itself.
    public string ReleaseFiles = string.Empty;

    public List<string> McpAllowedFolders { get; } = [];

    /// From Configure: registers the engine subsystems.
    public Action<IApplicationHost>? ConfigureEngine { get; set; }

    /// During OnStartup: the per-subsystem editor registrations, plus wiring the app to the engine
    /// interfaces it drives (SetSceneRenderer). The host is the EMBEDDED one: every page's scenes
    /// live there.
    public Action<EditorApplication, IApplicationHost>? RegisterEditors { get; set; }

    /// Seeds starter content into a project the manager just created, once, right after the fresh
    /// project opens; the exe composes it because only the exe links every asset type. Null means
    /// new projects start empty.
    public Action<EditorContext, EditorProject>? SeedNewProject { get; set; }

    /// Startup's progress, for the splash main shows until the editor is ready: what it is doing
    /// now and how far along (0 to 1). Null: no splash.
    public Action<string, float>? StartupProgress { get; set; }

    /// Called once at the end of OnStartup, the editor ready: main closes the splash and shows the
    /// main window (created hidden while the splash is up). Null: nothing to do.
    public Action? StartupFinished { get; set; }

    /// The arguments that start another editor on `projectDirectory` as this run is: its data root,
    /// and the MCP host as this run serves it (--mcp, --mcp-port, each --mcp-allow-path), so a
    /// project opened in its own build answers an agent on the same port.
    public void RelaunchArgs(string projectDirectory, List<string> outArgs)
    {
        ArgumentNullException.ThrowIfNull(outArgs);
        outArgs.Add("--project");
        outArgs.Add(projectDirectory);
        outArgs.Add("--data-root");
        outArgs.Add(DataRoot);
        if (McpEnabled)
        {
            outArgs.Add("--mcp");
        }

        if (McpPort != 0)
        {
            outArgs.Add("--mcp-port");
            outArgs.Add(McpPort.ToString(CultureInfo.InvariantCulture));
        }

        foreach (string folder in McpAllowedFolders)
        {
            outArgs.Add("--mcp-allow-path");
            outArgs.Add(folder);
        }
    }
}
