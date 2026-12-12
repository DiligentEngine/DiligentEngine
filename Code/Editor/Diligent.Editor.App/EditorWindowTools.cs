using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Diligent.Core.IO;
using Diligent.Editor.Mcp;
using Diligent.Json;
using Diligent.Mcp;

using CorePath = Diligent.Core.IO.Path;
using Diligent.Core;

namespace Diligent.Editor.App;

/// The live editor's windows, as the screenshot tool sees them, and the call in flight.
public sealed class WindowToolSeams
{
    /// A capture requested; the tool is re-entered until it lands.
    public bool Pending;

    public uint Pumps;

    /// The ids of the editor's windows that can draw a frame now (open, not minimised), the main
    /// window first; empty is nothing to capture.
    public System.Action<List<uint>>? Windows { get; set; }

    /// Arms a capture of each.
    public RequestShots? Request { get; set; }

    /// Where the latest request's captures stand, borrowed until the next request.
    public System.Action<List<WindowShot>>? Shots { get; set; }

    /// Arms a capture of each window the requests name.
    public delegate void RequestShots(ReadOnlySpan<WindowShotRequest> requests);
}

/// editor_screenshot: the whole editor window as the user sees it (the panels, the pages, the menus,
/// the dialogs, the toasts), where viewport_screenshot and pie_screenshot show one viewport.
/// Re-entered each pump until every capture is written.
public static class EditorWindowTools
{
    /// How many tools Register registers; a tripwire like PageToolCount.
    public const int WindowToolCount = 1;

    /// Frames: ten seconds at 60 Hz, then the tool gives up.
    private const uint CapturePumpLimit = 600;

    private static readonly string[] WindowChoices = ["main", "all"];

    /// Main thread only: the tool's pump and the View &gt; Screenshot action both run there.
    private static uint s_serial;

    /// A new PNG path under &lt;user-data&gt;/screenshots for `stem`, the directory made if needed:
    /// &lt;stem&gt;-&lt;pid&gt;-&lt;n&gt;.png, n counting up across every caller in the process, so the tool and
    /// the View &gt; Screenshot action never pick one name. False when the directory cannot be made.
    public static bool NewScreenshotPath(string stem, out string outPath)
    {
        outPath = string.Empty;
        string directory = CorePath.Join(SystemPaths.GetUserDataDirectory(), "screenshots");
        if (!FileSystem.CreateDirectory(directory))
        {
            return false;
        }

        s_serial++;
        outPath = CorePath.Join(directory, string.Create(CultureInfo.InvariantCulture,
            $"{stem}-{Environment.ProcessId}-{s_serial}.png"));
        return true;
    }

    public static void Register(McpServer server, WindowToolSeams seams)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(seams);
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Enum("window", WindowChoices, "\"main\" (default) or \"all\" its windows");
        _ = schema.Str("path",
            "the PNG to write (default: a new file under <user-data>/screenshots)");
        McpPathPolicy allowed = server.Paths;
        server.RegisterTool("editor_screenshot",
            "The whole editor window as the user sees it, as a PNG: the panels, the pages, the menus, the dialogs and the toasts, where viewport_screenshot and pie_screenshot show one viewport. `window` \"main\" (the default) is the main window; \"all\" also writes each floating window, beside the first file with -window<id> before its extension. Waits for the next frame and the GPU, then returns {path, shots: [{window, main, path, width, height}]}; read the file. `path` is where to write the main window (its directory must exist; default: <user-data>/screenshots/editor-<pid>-<n>.png). Gives up after ten seconds without a frame (a minimised editor draws none).",
            schema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                Screenshot(seams, allowed, arguments, outResult, out outError));
    }

    private static ToolOutcome Screenshot(WindowToolSeams seams, McpPathPolicy allowed,
        JsonValue arguments, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (seams.Pending)
        {
            return Waiting(seams, outResult, out outError);
        }

        List<uint> windows = [];
        seams.Windows?.Invoke(windows);
        if (windows.Count == 0)
        {
            outError = "the editor has no window that can draw a frame (minimised?)";
            return ToolOutcome.Failed;
        }

        bool all = McpTools.ArgString(arguments, "window") == "all";
        string path = McpTools.ArgString(arguments, "path");

        // A given path only where the tools may write.
        if (!allowed.CheckArgument(arguments, "path", out _, out outError))
        {
            return ToolOutcome.Failed;
        }

        if ((path.Length == 0) && !NewScreenshotPath("editor", out path))
        {
            outError = "could not create <user-data>/screenshots";
            return ToolOutcome.Failed;
        }

        int count = all ? windows.Count : 1;
        List<WindowShotRequest> requests = [];
        for (int i = 0; i < count; i++)
        {
            string shotPath = (i == 0) ? path : SecondaryPath(path, windows[i]);
            requests.Add(new WindowShotRequest(windows[i], i == 0, shotPath));
        }

        seams.Request?.Invoke(System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(requests));
        seams.Pending = true;
        seams.Pumps = 0;
        return ToolOutcome.NotFinished;
    }

    /// Re-entered: the same call, one pump later.
    private static ToolOutcome Waiting(WindowToolSeams seams, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        seams.Pumps++;
        List<WindowShot> shots = [];
        seams.Shots?.Invoke(shots);
        bool done = shots.Count > 0;
        foreach (WindowShot shot in shots)
        {
            if (shot.State == WindowCaptureState.Failed)
            {
                seams.Pending = false;
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"the capture of window {shot.Window} failed (log_read, category Screenshot, says why; a window closed before it drew fails too)");
                return ToolOutcome.Failed;
            }

            done &= shot.State == WindowCaptureState.Written;
        }

        if (done)
        {
            seams.Pending = false;
            JsonValue list = JsonValue.MakeArray();
            foreach (WindowShot shot in shots)
            {
                list.Add(ShotJson(shot));
            }

            outResult.Set("path", JsonValue.MakeString(shots[0].Path));
            outResult.Set("shots", list);
            return ToolOutcome.Answered;
        }

        if (seams.Pumps > CapturePumpLimit)
        {
            seams.Pending = false;
            outError =
                "the editor drew no frame in ten seconds - is its window minimised or hidden?";
            return ToolOutcome.Failed;
        }

        return ToolOutcome.NotFinished;
    }

    /// The PNG for a window after the first: the first's path with -window&lt;id&gt; before its
    /// extension.
    private static string SecondaryPath(string first, uint window)
    {
        string stem = first.EndsWith(".png", StringComparison.Ordinal) ? first[..^4] : first;
        return string.Create(CultureInfo.InvariantCulture, $"{stem}-window{window}.png");
    }

    private static JsonValue ShotJson(WindowShot shot)
    {
        JsonValue json = JsonValue.MakeObject();
        json.Set("window", JsonValue.MakeNumber(shot.Window));
        json.Set("main", JsonValue.MakeBool(shot.Main));
        json.Set("path", JsonValue.MakeString(shot.Path));
        json.Set("width", JsonValue.MakeNumber(shot.Width));
        json.Set("height", JsonValue.MakeNumber(shot.Height));
        return json;
    }
}
