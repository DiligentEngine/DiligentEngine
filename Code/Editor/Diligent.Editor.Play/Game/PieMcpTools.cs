using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Scene;
using Diligent.Json;
using Diligent.Mcp;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Play;

/// The play-in-editor tools the editor's MCP host serves through the scene editor's tool
/// contribution: pie_start, pie_stop, pie_state, pie_list, pie_resolution, pie_quality,
/// pie_screenshot and pie_run (PieRunTool). PIE is not one game: every Game tab runs its own
/// instance, so every call addresses ONE by its `pie` id (`game-page` for the primary,
/// `game-page-1`, ... for Play New Instance's), defaulting to the primary, and every answer names
/// the instance it is about.
public static class PieMcpTools
{
    /// How many tools Register registers; a tripwire like the scene tools'.
    public const int PieToolCount = 8;

    private const string PieArgument =
        "the PIE instance's id, as pie_list reports it (default: the primary, `game-page`)";

    /// Frames: five minutes at 60 Hz, the cook Play waits on included, then pie_start gives up.
    private const int StartPumpLimit = 18000;

    /// Frames: ten seconds at 60 Hz, then pie_screenshot gives up.
    private const int CapturePumpLimit = 600;

    public static void Register(McpServer server, EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(context);

        SchemaBuilder startSchema = new SchemaBuilder();
        _ = startSchema.Boolean("newInstance",
            "open another Game tab with an instance of its own (Play New Instance) instead of the "
            + "primary");
        server.RegisterTool("pie_start",
            "Start playing the project in the editor (PIE): the primary Game tab, or with "
            + "`newInstance` another tab running an instance of its own - a host and a client, say. "
            + "Cooks first, as Play does, loads the default scene and the run behavior, and answers "
            + "once the instance's first frame has rendered, with its state as pie_state gives it; "
            + "`pie` is the id every other PIE tool takes. A primary already running is answered as "
            + "it is, with `alreadyRunning`. A run that fails to start (a default scene that does "
            + "not load) is an error; log_read says why.",
            startSchema.Build(), ToolAnnotations.Adjusts,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
                Start(context, call, arguments, outResult, out outError));

        SchemaBuilder stopSchema = new SchemaBuilder();
        _ = stopSchema.Str("pie", PieArgument);
        _ = stopSchema.Boolean("all", "stop every instance");
        server.RegisterTool("pie_stop",
            "Stop one PIE instance's run (or with `all`, every one's); its tab stays open, and the "
            + "others keep running. Returns the ids stopped.",
            stopSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                Stop(context, arguments, outResult, out outError));

        SchemaBuilder stateSchema = new SchemaBuilder();
        _ = stateSchema.Str("pie", PieArgument);
        server.RegisterTool("pie_state",
            "One PIE instance's state: whether it is running (or starting, waiting on the cook), "
            + "the scene it is in, `runTime`, the seconds of frames since it started (unscaled: it "
            + "keeps going while the game pauses its scene at time scale 0, as behind a menu), the "
            + "frames rendered since, and its run behavior's state, `runBehavior` (`none`, "
            + "`running`, or `faulted` with the reason).",
            stateSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                IPieInstancePage? instance = ResolvePie(context, arguments, out outError);
                if (instance == null)
                {
                    return ToolOutcome.Failed;
                }

                WriteState(instance, outResult);
                return ToolOutcome.Answered;
            });

        server.RegisterTool("pie_list",
            "Every open PIE instance, each with its state as pie_state gives it: what the user "
            + "started as well as what an agent did.",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                JsonValue items = JsonValue.MakeArray();
                foreach (EditorPage page in context.OpenPages)
                {
                    if (page is IPieInstancePage pie)
                    {
                        JsonValue item = JsonValue.MakeObject();
                        WriteState(pie, item);
                        items.Add(item);
                    }
                }

                outResult.Set("count", JsonValue.MakeNumber(items.Count));
                outResult.Set("instances", items);
                return ToolOutcome.Answered;
            });

        SchemaBuilder resolutionSchema = new SchemaBuilder();
        _ = resolutionSchema.Str("pie", PieArgument);
        _ = resolutionSchema.Str("resolution",
            "the entry to choose: a key, a label or a size like 1280x720");
        _ = resolutionSchema.Boolean("phone", "preview a phone held upright (the Phone toggle)");
        server.RegisterTool("pie_resolution",
            "The resolution one Game tab draws the game at, as its dropdown sets it, and its Phone "
            + "toggle (a phone held upright). Without `resolution` or `phone`, reads them. "
            + "`resolution` chooses an entry by its key (`project`, `export:<preset>`, "
            + "`preset:<name>`, `panel`), its label as the dropdown shows it (any case), or a size "
            + "(`1280x720`, the first entry of that size); `phone` sets the toggle. A choice is the "
            + "dropdown's own: shown there, kept for the project (every Game tab opens at it), "
            + "applied at once, running or not. Returns {pie, resolution, phone, choices}, each "
            + "entry {key, label, width, height} (0 x 0: the panel's size). An entry that matches "
            + "nothing is an error listing the choices.",
            resolutionSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                Resolution(context, arguments, outResult, out outError));

        SchemaBuilder qualitySchema = new SchemaBuilder();
        _ = qualitySchema.Str("pie", PieArgument);
        _ = qualitySchema.Str("level",
            "the entry to choose: `preset`, a level's guid or its asset path");
        server.RegisterTool("pie_quality",
            "The quality level one Game tab plays the game at, as its quality dropdown sets it. "
            + "Without `level`, reads it. `level` chooses an entry by its key (`preset`: the "
            + "previewed export preset's level, else the project's starting one; or a level's guid) "
            + "or its label (the level's asset path, any case). The choice lasts the session and "
            + "applies at once, running or not. Returns {pie, level, choices}, each entry {key, "
            + "label}. An entry that matches nothing is an error listing the choices.",
            qualitySchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                Quality(context, arguments, outResult, out outError));

        SchemaBuilder shotSchema = new SchemaBuilder();
        _ = shotSchema.Str("pie", PieArgument);
        _ = shotSchema.Str("path",
            "the PNG to write (default: a new file under <user-data>/screenshots)");
        CaptureSerial serial = new CaptureSerial();
        McpPathPolicy allowed = server.Paths;
        server.RegisterTool("pie_screenshot",
            "What one running PIE instance's Game tab renders, as a PNG: the game through its own "
            + "camera, with its UI and overlays, without the letterbox bars, as the pixels the tab "
            + "drew. Brings the tab to front (a hidden viewport never renders), waits for the next "
            + "frame and the GPU, then returns {pie, path, width, height}; read the file. When the "
            + "tab is smaller than the game's render resolution it draws the game scaled down, and "
            + "the answer adds renderWidth, renderHeight and scale (width / renderWidth): the PNG "
            + "is that scaled image, so soft text there is the scale, and pie_run's mouse positions "
            + "(render resolution pixels) are its pixels divided by scale. `path` is where to write "
            + "(an existing directory; default: "
            + "<user-data>/screenshots/<pie>-<pid>-<n>.png). Refused for a stopped instance; gives "
            + "up after ten seconds without a rendered frame.",
            shotSchema.Build(), ToolAnnotations.ReadOnly,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                // A given path only where the tools may write, checked as the call starts.
                if (!call.IsReentry
                    && !allowed.CheckArgument(arguments, "path", out _, out outError))
                {
                    return ToolOutcome.Failed;
                }

                return Screenshot(context, serial, call, arguments, outResult, out outError);
            });

        PieRunTool.Register(server, context);
    }

    /// The entry an agent asks for (pie_resolution): by its key ("preset:HD"), by its label as the
    /// dropdown shows it, in any case ("hd 1280x720"), or by a size ("1280x720", the first entry of
    /// that size). -1 when none matches.
    public static int MatchResolution(List<GameResolutionChoice> choices, string asked)
    {
        ArgumentNullException.ThrowIfNull(choices);

        for (int i = 0; i < choices.Count; i++)
        {
            if (choices[i].Key == asked)
            {
                return i;
            }
        }

        for (int i = 0; i < choices.Count; i++)
        {
            if (string.Equals(choices[i].Label, asked, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        for (int i = 0; i < choices.Count; i++)
        {
            if (choices[i].Width == 0)
            {
                continue;
            }

            string size = string.Create(CultureInfo.InvariantCulture,
                $"{choices[i].Width}x{choices[i].Height}");
            if (size == asked)
            {
                return i;
            }
        }

        return -1;
    }

    /// A written capture's size into a tool's answer: the PNG's (`width`, `height`, the pixels the
    /// tab drew) and the game's render resolution with the scale it was drawn at, when they differ.
    public static void WriteCaptureSize(JsonValue outJson, ViewportCapture capture)
    {
        ArgumentNullException.ThrowIfNull(outJson);
        ArgumentNullException.ThrowIfNull(capture);

        outJson.Set("width", JsonValue.MakeNumber(capture.Width));
        outJson.Set("height", JsonValue.MakeNumber(capture.Height));
        if ((capture.RenderWidth > 0) && (capture.RenderHeight > 0))
        {
            outJson.Set("renderWidth", JsonValue.MakeNumber(capture.RenderWidth));
            outJson.Set("renderHeight", JsonValue.MakeNumber(capture.RenderHeight));
            outJson.Set("scale",
                JsonValue.MakeNumber((double)capture.Width / capture.RenderWidth));
        }
    }

    /// Whether `pages` holds `page`: the context hands out a read only list, which has no Contains
    /// of its own.
    private static bool ListHasPage(IReadOnlyList<EditorPage> pages, EditorPage page)
    {
        for (int i = 0; i < pages.Count; i++)
        {
            if (ReferenceEquals(pages[i], page))
            {
                return true;
            }
        }

        return false;
    }

    /// The open Game page with this PIE id, or null.
    public static IPieInstancePage? FindPie(EditorContext context, string id)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (EditorPage page in context.OpenPages)
        {
            if ((page is IPieInstancePage pie) && (pie.PieId == id))
            {
                return pie;
            }
        }

        return null;
    }

    /// The instance a call addresses: `pie`, or the primary.
    public static IPieInstancePage? ResolvePie(EditorContext context, JsonValue? arguments,
        out string outError)
    {
        outError = string.Empty;
        string id = (arguments != null) ? McpTools.ArgString(arguments, "pie") : string.Empty;
        if (id.Length == 0)
        {
            id = GameScenePages.PrimaryPieId;
        }

        IPieInstancePage? pie = FindPie(context, id);
        if (pie != null)
        {
            return pie;
        }

        outError = (id == GameScenePages.PrimaryPieId)
            ? "no Game tab is open (pie_start opens and runs one)"
            : $"no PIE instance '{id}' (pie_list names them)";
        return null;
    }

    public static void WriteState(IPieInstancePage pie, JsonValue outResult)
    {
        ArgumentNullException.ThrowIfNull(pie);
        ArgumentNullException.ThrowIfNull(outResult);

        outResult.Set("pie", JsonValue.MakeString(pie.PieId));
        outResult.Set("running", JsonValue.MakeBool(pie.IsRunning));
        outResult.Set("starting", JsonValue.MakeBool(pie.IsStarting));
        outResult.Set("scene", JsonValue.MakeString(pie.SceneName));
        outResult.Set("runTime", JsonValue.MakeNumber(pie.RunTime));
        outResult.Set("frames", JsonValue.MakeNumber(pie.FrameCount));

        JsonValue behavior = JsonValue.MakeObject();
        switch (pie.RunBehaviorState)
        {
            case PieRunBehaviorState.Running:
                behavior.Set("state", JsonValue.MakeString("running"));
                break;

            case PieRunBehaviorState.Faulted:
                behavior.Set("state", JsonValue.MakeString("faulted"));
                behavior.Set("fault", JsonValue.MakeString(pie.RunBehaviorFault));
                break;

            default:
                behavior.Set("state", JsonValue.MakeString("none"));
                break;
        }

        outResult.Set("runBehavior", behavior);
    }

    private static ToolOutcome Resolution(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        IPieInstancePage? pie = ResolvePie(context, arguments, out outError);
        if (pie == null)
        {
            return ToolOutcome.Failed;
        }

        string asked = McpTools.ArgString(arguments, "resolution");
        if (asked.Length != 0)
        {
            List<GameResolutionChoice> offered = pie.ResolutionChoices();
            int match = MatchResolution(offered, asked);
            if (match < 0)
            {
                outError = ListedRefusal($"no resolution '{asked}' in {pie.PieId}'s dropdown; "
                    + "it offers: ", offered.ConvertAll(c => (c.Key, c.Label)));
                return ToolOutcome.Failed;
            }

            _ = pie.SelectResolution(offered[match].Key);
        }

        JsonValue? phone = arguments?.Get("phone");
        if ((phone != null) && phone.IsBool)
        {
            pie.SelectPhonePreview(phone.AsBool());
        }

        List<GameResolutionChoice> choices = pie.ResolutionChoices();
        JsonValue items = JsonValue.MakeArray();
        JsonValue? chosen = null;
        foreach (GameResolutionChoice choice in choices)
        {
            JsonValue item = JsonValue.MakeObject();
            item.Set("key", JsonValue.MakeString(choice.Key));
            item.Set("label", JsonValue.MakeString(choice.Label));
            item.Set("width", JsonValue.MakeNumber(choice.Width));
            item.Set("height", JsonValue.MakeNumber(choice.Height));
            items.Add(item);
            if ((chosen == null) && (choice.Key == pie.ResolutionKey))
            {
                chosen = item.Clone();
            }
        }

        outResult.Set("pie", JsonValue.MakeString(pie.PieId));
        outResult.Set("resolution", chosen ?? JsonValue.MakeNull());
        outResult.Set("phone", JsonValue.MakeBool(pie.PhonePreview));
        outResult.Set("choices", items);
        return ToolOutcome.Answered;
    }

    private static ToolOutcome Quality(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        IPieInstancePage? pie = ResolvePie(context, arguments, out outError);
        if (pie == null)
        {
            return ToolOutcome.Failed;
        }

        string asked = McpTools.ArgString(arguments, "level");
        if (asked.Length != 0)
        {
            List<GameQualityChoice> offered = pie.QualityChoices();
            int match = -1;
            for (int i = 0; i < offered.Count; i++)
            {
                if ((offered[i].Key == asked)
                    || string.Equals(offered[i].Label, asked, StringComparison.OrdinalIgnoreCase))
                {
                    match = i;
                    break;
                }
            }

            if (match < 0)
            {
                outError = ListedRefusal($"no quality level '{asked}' in {pie.PieId}'s dropdown; "
                    + "it offers: ", offered.ConvertAll(c => (c.Key, c.Label)));
                return ToolOutcome.Failed;
            }

            _ = pie.SelectQuality(offered[match].Key);
        }

        List<GameQualityChoice> choices = pie.QualityChoices();
        JsonValue items = JsonValue.MakeArray();
        JsonValue? chosen = null;
        foreach (GameQualityChoice choice in choices)
        {
            JsonValue item = JsonValue.MakeObject();
            item.Set("key", JsonValue.MakeString(choice.Key));
            item.Set("label", JsonValue.MakeString(choice.Label));
            items.Add(item);
            if ((chosen == null) && (choice.Key == pie.QualityKey))
            {
                chosen = item.Clone();
            }
        }

        outResult.Set("pie", JsonValue.MakeString(pie.PieId));
        outResult.Set("level", chosen ?? JsonValue.MakeNull());
        outResult.Set("choices", items);
        return ToolOutcome.Answered;
    }

    /// A refusal that lists what the dropdown offers, "key (label)" each.
    private static string ListedRefusal(string head, List<(string Key, string Label)> offered)
    {
        StringBuilder text = new StringBuilder(head);
        for (int i = 0; i < offered.Count; i++)
        {
            _ = text.Append(CultureInfo.InvariantCulture,
                $"{((i > 0) ? ", " : string.Empty)}{offered[i].Key} ({offered[i].Label})");
        }

        return text.ToString();
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A run loads scenes, which read their components by reflection; the editor is not trimmed.")]
    private static ToolOutcome Start(EditorContext context, ToolCall call, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (call.State is StartWait wait)
        {
            // Re-entered: this call, one pump later.
            wait.Pumps++;
            if (!ListHasPage(context.OpenPages, wait.Page))
            {
                outError = "the Game tab closed while starting";
                return ToolOutcome.Failed;
            }

            IPieInstancePage pie = (IPieInstancePage)wait.Page;
            if (pie.IsRunning && (pie.FrameCount > 0))
            {
                WriteState(pie, outResult);
                outResult.Set("alreadyRunning", JsonValue.MakeBool(false));
                return ToolOutcome.Answered;
            }

            if (!pie.IsRunning && !pie.IsStarting)
            {
                outError = $"PIE instance '{pie.PieId}' did not start (log_read says why)";
                return ToolOutcome.Failed;
            }

            // A tab behind another never renders its first frame: to front, unless the front is
            // another start's tab still waiting for its own (they take turns, not fight).
            if (pie.IsRunning && (context.ActivePage != wait.Page))
            {
                if ((context.ActivePage is not IPieInstancePage front) || !front.IsRunning
                    || (front.FrameCount > 0))
                {
                    context.RevealPage(wait.Page);
                }
            }

            if (wait.Pumps > StartPumpLimit)
            {
                outError = $"PIE instance '{pie.PieId}' rendered no frame in five minutes - a cook "
                    + "still running, or its tab hidden (an editor window minimised)?";
                return ToolOutcome.Failed;
            }

            return ToolOutcome.NotFinished;
        }

        JsonValue? newInstanceArg = arguments?.Get("newInstance");
        bool newInstance = (newInstanceArg != null) && newInstanceArg.AsBool();
        if (!newInstance)
        {
            IPieInstancePage? primary = FindPie(context, GameScenePages.PrimaryPieId);
            if (primary != null)
            {
                if (primary.IsRunning)
                {
                    WriteState(primary, outResult);
                    outResult.Set("alreadyRunning", JsonValue.MakeBool(true));
                    return ToolOutcome.Answered;
                }

                if (primary.IsStarting)
                {
                    // Another call started it: this one waits for the same first frame.
                    call.State = new StartWait
                    {
                        Page = (EditorPage)primary,
                    };

                    return ToolOutcome.NotFinished;
                }
            }
        }

        // The editor's own Play path opens (or reveals) the tab; the new one is the Game page that
        // was not open before.
        List<EditorPage> before = [];
        foreach (EditorPage page in context.OpenPages)
        {
            if (page is IPieInstancePage)
            {
                before.Add(page);
            }
        }

        string actionId = newInstance ? "game.playNewInstance" : "game.play";
        Result executed = context.Actions.Execute(actionId);
        if (executed.IsError)
        {
            outError = (executed.Error == ErrorCode.NotSupported)
                ? $"the editor refused '{actionId}': it plays only with a project open"
                : $"the editor has no '{actionId}' action ({executed.Error})";
            return ToolOutcome.Failed;
        }

        EditorPage? target = null;
        foreach (EditorPage page in context.OpenPages)
        {
            if (page is not IPieInstancePage pie)
            {
                continue;
            }

            if (newInstance
                ? !before.Contains(page)
                : (pie.PieId == GameScenePages.PrimaryPieId))
            {
                target = page;
                break;
            }
        }

        if (target == null)
        {
            outError = "no Game tab opened: this editor build has no play-in-editor";
            return ToolOutcome.Failed;
        }

        ((IPieInstancePage)target).Play();
        call.State = new StartWait
        {
            Page = target,
        };

        return ToolOutcome.NotFinished;
    }

    private static ToolOutcome Stop(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        JsonValue stopped = JsonValue.MakeArray();
        JsonValue? allArg = arguments?.Get("all");
        if ((allArg != null) && allArg.AsBool())
        {
            foreach (EditorPage page in context.OpenPages)
            {
                if (page is not IPieInstancePage pie)
                {
                    continue;
                }

                if (pie.IsRunning || pie.IsStarting)
                {
                    stopped.Add(JsonValue.MakeString(pie.PieId));
                }

                pie.StopRun();
            }
        }
        else
        {
            IPieInstancePage? pie = ResolvePie(context, arguments, out outError);
            if (pie == null)
            {
                return ToolOutcome.Failed;
            }

            if (pie.IsRunning || pie.IsStarting)
            {
                stopped.Add(JsonValue.MakeString(pie.PieId));
            }

            pie.StopRun();
        }

        outResult.Set("stopped", stopped);
        return ToolOutcome.Answered;
    }

    private static ToolOutcome Screenshot(EditorContext context, CaptureSerial serial,
        ToolCall call, JsonValue arguments, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (call.State is CaptureWait wait)
        {
            // Re-entered: this call, one pump later.
            wait.Pumps++;
            if (!ListHasPage(context.OpenPages, wait.Page))
            {
                outError = "the Game tab closed before a frame was captured";
                return ToolOutcome.Failed;
            }

            IPieInstancePage pie = (IPieInstancePage)wait.Page;
            ViewportCapture capture = pie.LastViewportCapture;
            bool ours = capture.Path == wait.Path;
            if (ours && (capture.State == ViewportCaptureState.Written))
            {
                outResult.Set("pie", JsonValue.MakeString(pie.PieId));
                outResult.Set("path", JsonValue.MakeString(capture.Path));
                WriteCaptureSize(outResult, capture);
                return ToolOutcome.Answered;
            }

            if (ours && (capture.State == ViewportCaptureState.Failed))
            {
                outError = $"the capture of PIE instance '{pie.PieId}' failed (log_read, category "
                    + "Screenshot, says why)";
                return ToolOutcome.Failed;
            }

            if (!pie.IsRunning)
            {
                outError = $"PIE instance '{pie.PieId}' stopped before a frame was captured";
                return ToolOutcome.Failed;
            }

            if (wait.Pumps > CapturePumpLimit)
            {
                outError = $"PIE instance '{pie.PieId}' rendered no frame in ten seconds - is its "
                    + "tab visible (an editor window minimised or hidden)?";
                return ToolOutcome.Failed;
            }

            // Another call's request replaced this one: once that one is done, ask again.
            if (!ours && (capture.State != ViewportCaptureState.Pending))
            {
                pie.RequestViewportCapture(wait.Path);
            }

            return ToolOutcome.NotFinished;
        }

        IPieInstancePage? instance = ResolvePie(context, arguments, out outError);
        if (instance == null)
        {
            return ToolOutcome.Failed;
        }

        if (!instance.IsRunning)
        {
            outError = $"PIE instance '{instance.PieId}' is not running (pie_start runs it)";
            return ToolOutcome.Failed;
        }

        string path = McpTools.ArgString(arguments, "path");
        if (path.Length == 0)
        {
            string directory = CorePath.Join(Diligent.Core.SystemPaths.GetUserDataDirectory(), "screenshots");
            if (!FileSystem.CreateDirectory(directory))
            {
                outError = $"could not create '{directory}'";
                return ToolOutcome.Failed;
            }

            serial.Value++;
            path = CorePath.Join(directory, string.Create(CultureInfo.InvariantCulture,
                $"{instance.PieId}-{System.Environment.ProcessId}-{serial.Value}.png"));
        }

        // To front: a background tab's viewport never renders.
        EditorPage page = (EditorPage)instance;
        context.RevealPage(page);
        instance.RequestViewportCapture(path);
        call.State = new CaptureWait
        {
            Page = page,
            Path = path,
        };

        return ToolOutcome.NotFinished;
    }

    /// One pie_start in flight, the call's state: the tab it started and the pumps it has waited.
    /// Two identical starts (two agents each opening a new instance) each keep their own.
    private sealed class StartWait
    {
        /// BORROWED; checked against the open pages before every use.
        public EditorPage Page = null!;
        public int Pumps;
    }

    /// One pie_screenshot in flight, the call's state.
    private sealed class CaptureWait
    {
        /// BORROWED; checked against the open pages before every use.
        public EditorPage Page = null!;
        public int Pumps;

        /// Where this call's capture writes; a tab holds one request at a time, so a call whose
        /// request another replaced asks again once that one is done.
        public string Path = string.Empty;
    }

    /// Per host, so two captures of one instance never share a default name.
    private sealed class CaptureSerial
    {
        public int Value;
    }
}
