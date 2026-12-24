using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Scene;
using Diligent.Engine.Behavior;
using Diligent.Input;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Scenes;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Play;

/// pie_run, the playtest primitive: one call plays a device-level input timeline into one running
/// PIE instance for a stretch of run time, and answers what happened: probe samples (entity fields
/// and the behaviours' tunables) at the asked times, screenshots at the asked times, and whether an
/// `until` condition ended it early.
///
/// The call is re-entered every pump until the run ends. One run per instance at a time: the run is
/// found again by its instance, so instances run side by side, a host and a client scripted over
/// the same seconds.
public static class PieRunTool
{
    /// The longest run one call takes, in run seconds.
    public const double MaxDuration = 600;

    /// The sampling period when probes are given without `every` or `sampleAt`.
    public const double DefaultEvery = 0.5;

    /// The most samples one run takes.
    public const int MaxSamples = 5000;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches PieRunTool.Handle, which reflects; see open question 6.")]
    public static void Register(McpServer server, EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(context);

        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("pie",
            "the PIE instance's id, as pie_list reports it (default: the primary, `game-page`)");
        _ = schema.Number("duration", "run seconds to run, up to 600", true);

        SchemaBuilder inputEntry = new SchemaBuilder();
        _ = inputEntry.Number("at", "run seconds since the run starts", true);
        _ = inputEntry.Str("key", "a KeyCode name");
        _ = inputEntry.Str("mouseButton", "Left, Middle, Right, X1 or X2");
        _ = inputEntry.Arr("mouseMove", "number", "[x, y], render resolution pixels");
        _ = inputEntry.Arr("wheel", "number", "[x, y]");
        _ = inputEntry.Integer("gamepad", "which pad (default 0)");
        _ = inputEntry.Str("button", "a gamepad button");
        _ = inputEntry.Str("axis", "a gamepad axis");
        _ = inputEntry.Number("value", "the axis value, -1 to 1");
        _ = inputEntry.Boolean("down", "pressed (default true) or released");
        _ = inputEntry.Str("text", "text typed into the focused text field");
        _ = schema.ObjectArr("input", inputEntry,
            "the timeline: entries {at, key, down} | {at, mouseButton, down} | {at, mouseMove: "
            + "[x, y]} | {at, wheel: [x, y]} | {at, gamepad, button, down} | {at, gamepad, axis, "
            + "value} | {at, text}; `at` is run seconds since the run starts, `down` defaults to "
            + "true, `gamepad` to 0; `text` is typed into the focused text field (click it first), "
            + "as a keyboard's text input types, its keys not pressed; mouseMove is in the game's render resolution pixels (a scaled screenshot's "
            + "divided by its scale)");

        SchemaBuilder probe = new SchemaBuilder();
        _ = probe.Str("entity", "the entity, by guid, name or slash path");
        _ = probe.Arr("fields", "string", "its field paths (default [\"worldPosition\"])");
        _ = probe.Str("runBehavior", "or a tunable of the run behavior");
        _ = probe.Str("sceneBehavior", "or a tunable of the scene's behavior");
        _ = schema.ObjectArr("probes", probe,
            "what to read: {entity, fields} (entity by guid, name or slash path; fields default "
            + "[\"worldPosition\"]), {runBehavior: \"<a tunable of the run behavior>\"} or "
            + "{sceneBehavior: \"<a tunable of the scene's behavior>\"}");
        _ = schema.Number("every", "sample the probes every N run seconds (default 0.5)");
        _ = schema.Arr("sampleAt", "number", "or sample at these run times instead");
        _ = schema.Arr("screenshots", "number", "run times at which to write a PNG of the tab");
        _ = schema.Str("screenshotDir",
            "an existing directory for the screenshots (default: <user-data>/screenshots)");

        SchemaBuilder untilSchema = new SchemaBuilder();
        _ = untilSchema.Str("entity", "the entity, by guid, name or slash path");
        _ = untilSchema.Str("field",
            "its field path, as in probes (default worldPosition; worldPosition.y for the height)");
        _ = untilSchema.Str("runBehavior", "or a tunable of the run behavior");
        _ = untilSchema.Str("sceneBehavior", "or a tunable of the scene's behavior");
        _ = untilSchema.Str("op", "<, <=, >, >=, == or !=");
        _ = untilSchema.Any("value",
            "the value to cross: a number, or with == and != a boolean or a string");
        _ = schema.Obj("until", untilSchema,
            "end the run early when one value crosses: {entity, field, op, value}, {runBehavior, "
            + "op, value} or {sceneBehavior, op, value}; `value` is a number, or with == and != a "
            + "boolean or a string");

        Runs runs = new Runs();
        McpPathPolicy allowed = server.Paths;
        server.RegisterTool("pie_run",
            "Playtest one running PIE instance (pie_start first): play a device-level input "
            + "timeline into it for `duration` run seconds and answer what happened. The timeline "
            + "replaces that tab's real input for the run (the user's mouse and keys do not reach "
            + "it; other instances keep theirs) and goes through the project's input map as a "
            + "player's would: keys by KeyCode name (\"D\", \"Space\", \"LeftShift\"), mouse "
            + "buttons (\"Left\"), gamepad buttons (\"South\", \"DPadUp\") and axes (\"LeftX\", -1 "
            + "to 1). Held keys are let go when the run ends. `probes` read entity fields (the "
            + "paths are `worldPosition`, `position`, `rotation`, `scale`, `active`, or "
            + "`<component>.<property>` as entity_inspect names them, then `.x`/`.y`/`.z` or a key "
            + "or index to go inside), the run behavior's tunables (`runBehavior`) and the scene "
            + "behavior's (`sceneBehavior`), sampled `every` N seconds or at `sampleAt` times, one "
            + "row per sample {t, frame, values} with a final row at the end; an entity missing at "
            + "a sample reads null. `screenshots` writes the tab at those run times. `until` ends "
            + "the run when its value crosses (\"player worldPosition.y < -10\", \"runBehavior "
            + "score >= 3\"). Returns {pie, endedBy: duration | until | stopped | timeout, "
            + "runTime, frames, samples, screenshots, until, state}. Runs are real frames: a time "
            + "lands within a frame of where it was asked, so compare with tolerances. Start from "
            + "pie_start for a reproducible run. One run per instance at a time.",
            schema.Build(), ToolAnnotations.Adjusts,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                // A given folder only where the tools may write, checked as the run starts.
                if (!call.IsReentry
                    && !allowed.CheckArgument(arguments, "screenshotDir", out _, out outError))
                {
                    return ToolOutcome.Failed;
                }

                return Handle(context, runs, call, arguments, outResult, out outError);
            });
    }

    /// A field path's value: the transform names, then the component and its property (the component by
    /// type id or type name, which may hold dots), then keys and indices inside. Null with the
    /// reason when it cannot be read.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches FieldJson.ValueJson and Type.GetField, which reflect; see open question 6.")]
    public static JsonValue? FieldValue(Diligent.Scenes.Scene scene, EntityHandle handle,
        string entityText, string path, out string outError)
    {
        ArgumentNullException.ThrowIfNull(scene);

        outError = string.Empty;
        string[] segments = path.Split('.');
        JsonValue? root = null;
        int rest = 1;
        switch (segments[0])
        {
            case "worldPosition":
                root = FieldJson.ValueJson(typeof(Float3), scene.GetWorldPosition(handle));
                break;

            case "position":
                root = FieldJson.ValueJson(typeof(Float3),
                    scene.GetLocalTransform(handle).Position);
                break;

            case "rotation":
                root = FieldJson.ValueJson(typeof(Quaternion),
                    scene.GetLocalTransform(handle).Rotation);
                break;

            case "scale":
                root = FieldJson.ValueJson(typeof(Float3), scene.GetLocalTransform(handle).Scale);
                break;

            case "active":
                root = JsonValue.MakeBool(scene.IsActive(handle));
                break;

            default:
                // A running behaviour's tunable: `<ClassName>.<name>`.
                if ((segments.Length > 1)
                    && BehaviorField(scene, handle, segments[0], segments[1], out JsonValue? live))
                {
                    root = live;
                    rest = 2;
                    break;
                }

                for (int k = 1; k < segments.Length; k++)
                {
                    string component = string.Join('.', segments, 0, k);
                    ComponentManagerBase? manager =
                        SceneMcpTools.FindComponentManager(scene, handle, component);
                    if (manager?.ComponentType == null)
                    {
                        continue;
                    }

                    FieldInfo? field = manager.ComponentType.GetField(segments[k]);
                    if ((field == null) || !FieldJson.IsShown(field))
                    {
                        continue;
                    }

                    object? boxed = manager.GetComponentBoxed(handle);
                    if (boxed == null)
                    {
                        continue;
                    }

                    root = FieldJson.ValueJson(field.FieldType, field.GetValue(boxed));
                    rest = k + 1;
                    break;
                }

                break;
        }

        if (root == null)
        {
            outError = $"entity '{entityText}' has no field '{path}' (worldPosition, position, "
                + "rotation, scale, active, <component>.<property> as entity_inspect names them, "
                + "or <BehaviorClass>.<tunable> of a behaviour running on it)";
            return null;
        }

        JsonValue node = root;
        for (int s = rest; s < segments.Length; s++)
        {
            string segment = segments[s];
            JsonValue? next = null;
            if (node.IsObject)
            {
                next = node.Get(segment);
            }
            else if (node.IsArray)
            {
                int index = segment switch
                {
                    "x" => 0,
                    "y" => 1,
                    "z" => 2,
                    "w" => 3,
                    _ => int.TryParse(segment, CultureInfo.InvariantCulture, out int parsed)
                        ? parsed
                        : -1,
                };

                if ((index >= 0) && (index < node.Count))
                {
                    next = node.At(index);
                }
            }

            if (next == null)
            {
                outError = $"'{path}' of entity '{entityText}': nothing at '{segment}'";
                return null;
            }

            node = next;
        }

        return node;
    }

    /// The tunable of a running behaviour of `className` on the entity; false when the entity has
    /// no such behaviour running, or its class no such tunable.
    ///
    /// THE CLASS IS MATCHED BY THE INSTANCE'S TYPE NAME, where the Beef asked the script object for
    /// its class name: a behaviour is a C# class here, so its type is the name an author knows it
    /// by. The read goes through the declared tunables (BehaviorProperties), not the script object
    /// model.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ComponentJson.BehaviorJson, which reflects; see open question 6.")]
    public static bool BehaviorField(Diligent.Scenes.Scene scene, EntityHandle handle,
        string className, string field, out JsonValue? outValue)
    {
        ArgumentNullException.ThrowIfNull(scene);

        outValue = null;
        BehaviorComponentManager? behaviors = scene.GetSystem<BehaviorComponentManager>();
        if ((behaviors == null) || !behaviors.Has(handle))
        {
            return false;
        }

        List<AttachedBehavior>? attached = behaviors.Get(handle).Behaviors;
        if (attached == null)
        {
            return false;
        }

        foreach (AttachedBehavior behavior in attached)
        {
            Diligent.Behavior.Behavior? instance = behavior.Instance;
            if ((instance == null) || (instance.GetType().Name != className))
            {
                continue;
            }

            if (!instance.Properties.TryRead(field, out BehaviorValue value))
            {
                return false;
            }

            outValue = ComponentJson.BehaviorJson(value, scene);
            return true;
        }

        return false;
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches PieRunTool.Step and PieRunTool.Begin, which reflect; see open question 6.")]
    private static ToolOutcome Handle(EditorContext context, Runs runs, ToolCall call,
        JsonValue arguments, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (call.State is Run reentered)
        {
            // Re-entered: this run, one pump later.
            if (!ListHasPage(context.OpenPages, reentered.Page))
            {
                outError = "the Game tab closed during the run";
                return ToolOutcome.Failed;
            }

            return Step(context, reentered, outResult, out outError);
        }

        IPieInstancePage? pie = PieMcpTools.ResolvePie(context, arguments, out outError);
        if (pie == null)
        {
            return ToolOutcome.Failed;
        }

        foreach (Run active in runs.Active)
        {
            if (ReferenceEquals(active.Page, pie))
            {
                outError = $"PIE instance '{pie.PieId}' is already in a pie_run; one run per "
                    + "instance at a time";
                return ToolOutcome.Failed;
            }
        }

        return Begin(context, runs, call, pie, arguments, out outError);
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches PieRunTool.ProbeValue, which reflects; see open question 6.")]
    private static ToolOutcome Begin(EditorContext context, Runs runs, ToolCall call,
        IPieInstancePage pie, JsonValue arguments, out string outError)
    {
        outError = string.Empty;
        if (!pie.IsRunning)
        {
            outError = $"PIE instance '{pie.PieId}' is not running (pie_start runs it)";
            return ToolOutcome.Failed;
        }

        JsonValue? durationArg = arguments?.Get("duration");
        if ((durationArg == null) || !durationArg.IsNumber || (durationArg.AsNumber() <= 0)
            || (durationArg.AsNumber() > MaxDuration))
        {
            outError = $"`duration` takes run seconds, above 0 and at most {MaxDuration}";
            return ToolOutcome.Failed;
        }

        Run run = new Run
        {
            Page = (EditorPage)pie,
            Context = context,
            Owner = runs,
            Duration = durationArg.AsNumber(),
        };

        ScriptedInputSource source = new ScriptedInputSource();
        JsonValue? input = arguments!.Get("input");
        if (input != null)
        {
            System.Text.StringBuilder error = new System.Text.StringBuilder();
            if (!ScriptedInputJson.AddScriptedTimeline(input, run.Duration, source, error))
            {
                outError = error.ToString();
                return ToolOutcome.Failed;
            }
        }

        run.InputCount = source.Count;

        // Probes, checked against the scene the game is in now: a typo fails here, not as a column
        // of nulls.
        JsonValue? probes = arguments.Get("probes");
        if (probes != null)
        {
            if (!probes.IsArray)
            {
                outError = "`probes` takes an array";
                return ToolOutcome.Failed;
            }

            for (int i = 0; i < probes.Count; i++)
            {
                if (!ParseProbes(probes.At(i), i, run.Probes, out outError))
                {
                    return ToolOutcome.Failed;
                }
            }

            foreach (Probe entry in run.Probes)
            {
                if (ProbeValue(pie, entry, out outError) == null)
                {
                    return ToolOutcome.Failed;
                }
            }
        }

        if ((run.Probes.Count != 0) && !SampleTimes(arguments, run, out outError))
        {
            return ToolOutcome.Failed;
        }

        JsonValue? shots = arguments.Get("screenshots");
        if (shots != null)
        {
            if (!shots.IsArray)
            {
                outError = "`screenshots` takes an array of run times";
                return ToolOutcome.Failed;
            }

            for (int i = 0; i < shots.Count; i++)
            {
                JsonValue at = shots.At(i)!;
                if (!at.IsNumber || (at.AsNumber() < 0) || (at.AsNumber() > run.Duration))
                {
                    outError = $"screenshots[{i}]: a run time from 0 to the duration "
                        + $"({run.Duration})";
                    return ToolOutcome.Failed;
                }

                run.ShotTimes.Add(at.AsNumber());
            }

            run.ShotTimes.Sort();
            if (run.ShotTimes.Count != 0)
            {
                string given = McpTools.ArgString(arguments, "screenshotDir");
                if (given.Length != 0)
                {
                    run.ShotDirectory = given;
                }
                else
                {
                    run.ShotDirectory = CorePath.Join(Diligent.Core.SystemPaths.GetUserDataDirectory(),
                        "screenshots");
                    if (!FileSystem.CreateDirectory(run.ShotDirectory))
                    {
                        outError = $"could not create '{run.ShotDirectory}'";
                        return ToolOutcome.Failed;
                    }
                }
            }
        }

        JsonValue? until = arguments.Get("until");
        if (until != null)
        {
            if (!ParseUntil(until, run, out outError))
            {
                return ToolOutcome.Failed;
            }

            if (ProbeValue(pie, run.Until!, out outError) == null)
            {
                return ToolOutcome.Failed;
            }
        }

        run.Start = pie.RunTime;
        run.StartFrames = pie.FrameCount;
        run.Serial = ++runs.Serial;
        run.Clock.Start();
        pie.BeginScriptedInput(source);
        run.Scripted = true;
        runs.Active.Add(run);
        call.State = run;
        return ToolOutcome.NotFinished;
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches PieRunTool.ProbeValue, which reflects; see open question 6.")]
    private static ToolOutcome Step(EditorContext context, Run run, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        IPieInstancePage pie = (IPieInstancePage)run.Page;
        double t = pie.RunTime - run.Start;
        if (!pie.IsRunning)
        {
            return Finish(run, "stopped", t, outResult);
        }

        if (run.ShotInFlight)
        {
            ViewportCapture capture = pie.LastViewportCapture;
            if (capture.Path != run.ShotPath)
            {
                // Another call's capture replaced the shot: once that one is done, ask again.
                if (capture.State != ViewportCaptureState.Pending)
                {
                    pie.RequestViewportCapture(run.ShotPath);
                }
            }
            else if ((capture.State == ViewportCaptureState.Written)
                || (capture.State == ViewportCaptureState.Failed))
            {
                JsonValue shot = JsonValue.MakeObject();
                shot.Set("at", JsonValue.MakeNumber(run.ShotAt));
                if (capture.State == ViewportCaptureState.Written)
                {
                    shot.Set("path", JsonValue.MakeString(capture.Path));
                    PieMcpTools.WriteCaptureSize(shot, capture);
                }
                else
                {
                    shot.Set("error", JsonValue.MakeString(
                        "the capture failed (log_read, category Screenshot, says why)"));
                }

                run.Shots.Add(shot);
                run.ShotInFlight = false;
            }
        }

        // Every sample time passed since the last pump is one row, read now.
        if ((run.NextSample < run.SampleTimes.Count) && (run.SampleTimes[run.NextSample] <= t))
        {
            while ((run.NextSample < run.SampleTimes.Count)
                && (run.SampleTimes[run.NextSample] <= t))
            {
                run.NextSample++;
            }

            TakeSample(pie, run, t);
        }

        if (run.Until != null)
        {
            JsonValue? value = ProbeValue(pie, run.Until, out _);
            if ((value != null) && Crosses(value, run.UntilOp, run.UntilValue!))
            {
                JsonValue hit = JsonValue.MakeObject();
                hit.Set("probe", JsonValue.MakeString(run.Until.Label));
                hit.Set("op", JsonValue.MakeString(run.UntilOp));
                hit.Set("value", value);
                hit.Set("t", JsonValue.MakeNumber(t));
                run.UntilHit = hit;
                return Finish(run, "until", t, outResult);
            }
        }

        if (!run.ShotInFlight && (run.NextShot < run.ShotTimes.Count)
            && (run.ShotTimes[run.NextShot] <= t))
        {
            run.ShotAt = run.ShotTimes[run.NextShot++];
            string path = CorePath.Join(run.ShotDirectory,
                string.Create(CultureInfo.InvariantCulture,
                    $"{pie.PieId}-{Environment.ProcessId}-run{run.Serial}-{run.ShotAt:F2}.png"));

            // A hidden tab never renders.
            context.RevealPage(run.Page);
            pie.RequestViewportCapture(path);
            run.ShotPath = path;
            run.ShotInFlight = true;
        }

        if ((t >= run.Duration) && !run.ShotInFlight && (run.NextShot >= run.ShotTimes.Count))
        {
            return Finish(run, "duration", t, outResult);
        }

        // The game clock stood still: the editor is not ticking.
        if (run.Clock.Elapsed.TotalSeconds > ((run.Duration * 4) + 30))
        {
            return Finish(run, "timeout", t, outResult);
        }

        return ToolOutcome.NotFinished;
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches PieRunTool.TakeSample, which reflects; see open question 6.")]
    private static ToolOutcome Finish(Run run, string endedBy, double t, JsonValue outResult)
    {
        IPieInstancePage pie = (IPieInstancePage)run.Page;
        if (pie.IsRunning && (run.Probes.Count != 0) && (run.LastSampleTime < t))
        {
            TakeSample(pie, run, t);
        }

        pie.EndScriptedInput();
        run.Scripted = false;
        run.Owner.Active.Remove(run);

        outResult.Set("pie", JsonValue.MakeString(pie.PieId));
        outResult.Set("endedBy", JsonValue.MakeString(endedBy));
        outResult.Set("runTime", JsonValue.MakeNumber(t));
        outResult.Set("frames", JsonValue.MakeNumber(pie.FrameCount - run.StartFrames));
        outResult.Set("inputs", JsonValue.MakeNumber(run.InputCount));
        outResult.Set("samples", run.Samples);
        outResult.Set("screenshots", run.Shots);
        outResult.Set("until", run.UntilHit ?? JsonValue.MakeNull());

        JsonValue state = JsonValue.MakeObject();
        PieMcpTools.WriteState(pie, state);
        outResult.Set("state", state);

        // The run goes with the call.
        return ToolOutcome.Answered;
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches PieRunTool.ProbeValue, which reflects; see open question 6.")]
    private static void TakeSample(IPieInstancePage pie, Run run, double t)
    {
        JsonValue row = JsonValue.MakeObject();
        row.Set("t", JsonValue.MakeNumber(t));
        row.Set("frame", JsonValue.MakeNumber(pie.FrameCount - run.StartFrames));

        JsonValue values = JsonValue.MakeObject();
        foreach (Probe probe in run.Probes)
        {
            values.Set(probe.Label, ProbeValue(pie, probe, out _) ?? JsonValue.MakeNull());
        }

        row.Set("values", values);
        run.Samples.Add(row);
        run.LastSampleTime = t;
    }

    private static bool SampleTimes(JsonValue arguments, Run run, out string outError)
    {
        outError = string.Empty;
        JsonValue? at = arguments.Get("sampleAt");
        if (at != null)
        {
            if (!at.IsArray || (at.Count == 0))
            {
                outError = "`sampleAt` takes a non-empty array of run times";
                return false;
            }

            for (int i = 0; i < at.Count; i++)
            {
                JsonValue time = at.At(i)!;
                if (!time.IsNumber || (time.AsNumber() < 0) || (time.AsNumber() > run.Duration))
                {
                    outError = $"sampleAt[{i}]: a run time from 0 to the duration "
                        + $"({run.Duration})";
                    return false;
                }

                run.SampleTimes.Add(time.AsNumber());
            }

            run.SampleTimes.Sort();
            return true;
        }

        double every = DefaultEvery;
        JsonValue? everyArg = arguments.Get("every");
        if (everyArg != null)
        {
            if (!everyArg.IsNumber || (everyArg.AsNumber() <= 0))
            {
                outError = "`every` takes run seconds above 0";
                return false;
            }

            every = everyArg.AsNumber();
        }

        if ((run.Duration / every) > MaxSamples)
        {
            outError = $"`every` {every} over {run.Duration} seconds is more than {MaxSamples} "
                + "samples";
            return false;
        }

        for (int i = 0; (i * every) <= run.Duration; i++)
        {
            run.SampleTimes.Add(i * every);
        }

        return true;
    }

    private static bool ParseProbes(JsonValue? entry, int i, List<Probe> outProbes,
        out string outError)
    {
        outError = string.Empty;
        if ((entry == null) || !entry.IsObject)
        {
            outError = $"probes[{i}]: an object";
            return false;
        }

        JsonValue? behavior = entry.Get("runBehavior");
        if (behavior != null)
        {
            outProbes.Add(new Probe
            {
                RunBehavior = behavior.AsString(),
                Label = $"runBehavior.{behavior.AsString()}",
            });

            return true;
        }

        JsonValue? level = entry.Get("sceneBehavior");
        if (level != null)
        {
            outProbes.Add(new Probe
            {
                SceneBehavior = level.AsString(),
                Label = $"sceneBehavior.{level.AsString()}",
            });

            return true;
        }

        JsonValue? entity = entry.Get("entity");
        if ((entity == null) || !entity.IsString || (entity.AsString().Length == 0))
        {
            outError = $"probes[{i}]: name an `entity` (guid, name or slash path), a `runBehavior` "
                + "tunable or a `sceneBehavior` tunable";
            return false;
        }

        JsonValue? fields = entry.Get("fields");
        if ((fields != null) && (!fields.IsArray || (fields.Count == 0)))
        {
            outError = $"probes[{i}]: `fields` takes a non-empty array of paths";
            return false;
        }

        int count = fields?.Count ?? 1;
        for (int f = 0; f < count; f++)
        {
            string field = (fields != null) ? fields.At(f)!.AsString() : "worldPosition";
            outProbes.Add(new Probe
            {
                Entity = entity.AsString(),
                Field = field,
                Label = $"{entity.AsString()}.{field}",
            });
        }

        return true;
    }

    private static bool ParseUntil(JsonValue until, Run run, out string outError)
    {
        outError = string.Empty;
        if (!until.IsObject)
        {
            outError = "`until` takes {entity, field, op, value}, {runBehavior, op, value} or "
                + "{sceneBehavior, op, value}";
            return false;
        }

        Probe probe = new Probe();
        run.Until = probe;

        JsonValue? behavior = until.Get("runBehavior");
        JsonValue? level = until.Get("sceneBehavior");
        if (behavior != null)
        {
            probe.RunBehavior = behavior.AsString();
            probe.Label = $"runBehavior.{probe.RunBehavior}";
        }
        else if (level != null)
        {
            probe.SceneBehavior = level.AsString();
            probe.Label = $"sceneBehavior.{probe.SceneBehavior}";
        }
        else
        {
            JsonValue? entity = until.Get("entity");
            if ((entity == null) || !entity.IsString || (entity.AsString().Length == 0))
            {
                outError = "`until` names an `entity` (with a `field`), a `runBehavior` tunable or "
                    + "a `sceneBehavior` tunable";
                return false;
            }

            probe.Entity = entity.AsString();
            JsonValue? field = until.Get("field");
            probe.Field = ((field != null) && field.IsString)
                ? field.AsString()
                : "worldPosition";
            probe.Label = $"{probe.Entity}.{probe.Field}";
        }

        JsonValue? op = until.Get("op");
        string opText = ((op != null) && op.IsString) ? op.AsString() : string.Empty;
        if ((opText != "<") && (opText != "<=") && (opText != ">") && (opText != ">=")
            && (opText != "==") && (opText != "!="))
        {
            outError = "`until.op` takes <, <=, >, >=, == or !=";
            return false;
        }

        run.UntilOp = opText;
        JsonValue? value = until.Get("value");
        if ((value == null) || !(value.IsNumber || value.IsBool || value.IsString))
        {
            outError = "`until.value` takes a number (or, with == and !=, a boolean or a string)";
            return false;
        }

        if (!value.IsNumber && (opText != "==") && (opText != "!="))
        {
            outError = "`until` compares a boolean or a string with == or != only";
            return false;
        }

        run.UntilValue = value.Clone();
        return true;
    }

    /// Whether `value` stands in `op` to `target`: numbers compare, anything else is equal or not
    /// by its text.
    private static bool Crosses(JsonValue value, string op, JsonValue target)
    {
        if (value.IsNumber && target.IsNumber)
        {
            double a = value.AsNumber();
            double b = target.AsNumber();
            return op switch
            {
                "<" => a < b,
                "<=" => a <= b,
                ">" => a > b,
                ">=" => a >= b,
                "==" => a == b,
                "!=" => a != b,
                _ => false,
            };
        }

        string left = value.ToString();
        string right = target.ToString();
        return op switch
        {
            "==" => left == right,
            "!=" => left != right,
            _ => false,
        };
    }

    /// The probe's value now; null with the reason when it cannot be read.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ComponentJson.BehaviorJson, which reflects; see open question 6.")]
    private static JsonValue? ProbeValue(IPieInstancePage pie, Probe probe, out string outError)
    {
        outError = string.Empty;
        if (probe.RunBehavior.Length != 0)
        {
            if (!pie.TryGetRunBehaviorProperty(probe.RunBehavior, out BehaviorValue value))
            {
                outError = $"the run behavior of PIE instance '{pie.PieId}' has no tunable "
                    + $"'{probe.RunBehavior}' (or none runs)";
                return null;
            }

            return ComponentJson.BehaviorJson(value, pie.RunningScene!);
        }

        if (probe.SceneBehavior.Length != 0)
        {
            if (!pie.TryGetLevelProperty(probe.SceneBehavior, out BehaviorValue value))
            {
                outError = $"the scene behavior of PIE instance '{pie.PieId}' has no tunable "
                    + $"'{probe.SceneBehavior}' (or its scene runs none)";
                return null;
            }

            return ComponentJson.BehaviorJson(value, pie.RunningScene!);
        }

        Diligent.Scenes.Scene? scene = pie.RunningScene;
        if (scene == null)
        {
            outError = $"PIE instance '{pie.PieId}' has no scene";
            return null;
        }

        EntityHandle handle = ComponentJson.FindEntity(scene, probe.Entity);
        if (!scene.IsValid(handle))
        {
            outError = $"no entity '{probe.Entity}' in PIE instance '{pie.PieId}''s scene "
                + $"'{scene.Name}'";
            return null;
        }

        return FieldValue(scene, handle, probe.Entity, probe.Field, out outError);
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

    /// One value a run reads: a field of an entity, of the run behavior, or of the scene's
    /// behavior.
    private sealed class Probe
    {
        /// A guid, a name or a slash path; empty for a behaviour probe.
        public string Entity = string.Empty;
        public string Field = string.Empty;

        /// The run behavior's tunable; empty otherwise.
        public string RunBehavior = string.Empty;

        /// The scene behavior's tunable; empty otherwise.
        public string SceneBehavior = string.Empty;

        public string Label = string.Empty;
    }

    /// One pie_run in flight, the call's state: dropped when the call answers or its caller leaves,
    /// and then the tab's input goes back to the user.
    ///
    /// THE BEEF PUT THAT CLEANUP IN A DESTRUCTOR; the port's server disposes a dropped call's state,
    /// so it is Dispose here, and the same work Finish does when the run ends normally.
    private sealed class Run : IDisposable
    {
        /// BORROWED, as are the context and the list; the page is checked against the open pages
        /// before every use.
        public EditorPage Page = null!;
        public EditorContext Context = null!;
        public Runs Owner = null!;

        /// The timeline drives the tab's input until the run ends.
        public bool Scripted;

        public double Start;
        public ulong StartFrames;
        public double Duration;
        public List<double> SampleTimes { get; } = [];
        public int NextSample;
        public double LastSampleTime = -1;
        public List<Probe> Probes { get; } = [];
        public Probe? Until;
        public string UntilOp = string.Empty;
        public JsonValue? UntilValue;
        public List<double> ShotTimes { get; } = [];
        public int NextShot;
        public bool ShotInFlight;
        public double ShotAt;

        /// Where the shot in flight writes: a pie_screenshot of the same tab can replace it.
        public string ShotPath = string.Empty;
        public string ShotDirectory = string.Empty;
        public int Serial;
        public JsonValue Samples { get; } = JsonValue.MakeArray();
        public JsonValue Shots { get; } = JsonValue.MakeArray();
        public JsonValue? UntilHit;
        public int InputCount;
        public Stopwatch Clock { get; } = new Stopwatch();

        public void Dispose()
        {
            Owner.Active.Remove(this);
            if (Scripted && ListHasPage(Context.OpenPages, Page))
            {
                ((IPieInstancePage)Page).EndScriptedInput();
                Scripted = false;
            }
        }
    }

    /// The runs in flight, one per instance. BORROWED: each run is its call's.
    private sealed class Runs
    {
        public List<Run> Active { get; } = [];
        public int Serial;
    }
}
