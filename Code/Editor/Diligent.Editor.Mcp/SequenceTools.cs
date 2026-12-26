using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Engine.Composition;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.PropertyAnimation;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Sequencing;
using Diligent.Sequencing.Pipeline;

using SequenceObject = Diligent.Sequencing.Sequence;

namespace Diligent.Editor.Mcp;

/// sequence_read / sequence_edit: a sequence asset for an agent, whatever its track kinds. The read
/// gives its parts, its markers and each track: its kind (by type name and by the name the editor
/// shows), its part, its key channels with their keys, its sections, and its reflected fields. The
/// edit takes a list of edits, applies them in order to the sequence as stored and writes it once; a
/// refused edit refuses the call and nothing is written. Kinds are the registered ones
/// (SequenceTracks.Kinds), and keys and sections go through each kind's own editing calls, so a kind
/// a domain or a plugin adds is read and edited with no list here. A field is read and set by its
/// reflected path ("Sections.0.Clip", "Keys.1.Name", "Color"), the fields the inspector edits.
///
/// WHERE THE BEEF WALKED ADDRESSES, THIS WALKS VALUES. `SetPath` took a pointer into the track and
/// offset it by each field, so writing a field of a struct inside a list wrote straight into the
/// list's storage. Here every step is a boxed value: a class is reached by reference, a struct is
/// taken out, changed and PUT BACK where it came from, which is what the recursion below does.
public static class SequenceTools
{
    /// How many tools Register registers (part of EngineTools.EngineToolCount).
    public const int ToolCount = 2;

    public static void Register(McpServer server, ProjectSession session)
    {
        ArgumentNullException.ThrowIfNull(server);
        SchemaBuilder readSchema = new SchemaBuilder();
        _ = readSchema.Str("guid", "the sequence's guid (asset_list: type SequenceAsset)", true);
        server.RegisterTool("sequence_read",
            "A sequence asset (a cutscene timeline): its length and frame rate, its parts (the cast's names, filled when it plays), its markers (a hold stops the playhead until the game resumes it), and each track by index: its kind (type name, and the name the editor shows), its part (null: the whole sequence), a property track's source, target and property, its key channels with their keys (a curve's with values), its sections, and its reflected `fields` (the paths sequence_edit's `set` takes, such as Sections.0.Clip). `kinds` lists every registered kind.",
            readSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                Instance? instance = Resolve(session, arguments, out outError);
                if (instance == null)
                {
                    return ToolOutcome.Failed;
                }

                SequenceAsset? asset = ReadAsset(instance, out outError);
                if (asset == null)
                {
                    return ToolOutcome.Failed;
                }

                SequenceJson(instance, asset.Source.Sequence, outResult);
                return ToolOutcome.Answered;
            });

        SchemaBuilder editSchema = new SchemaBuilder();
        _ = editSchema.Str("guid", "the sequence's guid", true);
        _ = editSchema.Arr("edits", "object", "the edits, in order", true);
        server.RegisterTool("sequence_edit",
            "Edit a sequence asset: `edits` is a list applied in order, then the sequence is written once; a refused edit refuses the call and nothing is written. Each edit is an object with `op`: length {seconds}; add_part {name}; remove_part {name}; add_track {kind (a kind's type or editor name), part (when the kind plays on one), name?, and for a property track source? (component, the default: a part's component; settings: the scene's settings, no part; or a plugin's), target (a component's type name, as LightComponent, or Transform; a settings id such as environment), property (a field path), valueKind? (Float, Float3, Color, Quat: the field's own when it is found; a field named in another case is corrected and the result says so, an unknown one refused with the target's animatable fields)}; remove_track {track}; key {track, channel (name or index; omit for one), time, value? (a curve's number, or a rotation channel's [x, y, z, w]), degrees? (a rotation as {yaw, pitch, roll}), fields? (the key's own fields by name: an event's Name and Value), interpolation? (Constant, Linear, Cubic), tangent? (Auto, Smooth, Flat, Broken)}; remove_key {track, channel, time}; section {track, start, length?, fields? (the section's fields by name: Clip, Offset, Speed...)}; remove_section {track, section}; marker {time, name?, hold?}; remove_marker {marker}; set {track, path (a field's path from sequence_read, or part), value}. Returns each edit's result (the index it made) and the sequence as sequence_read gives it. An open sequence panel shows the write when it holds no unsaved edits; asset_cook before a game plays it.",
            editSchema.Build(), ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Edit(session, arguments, outResult, out outError)));
    }

    /// The name a kind shows in the editor (its DisplayName), else its type name.
    public static string KindLabel(Type kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        return TypeAttributeTable.Get<DisplayNameAttribute>(kind)?.Name ?? kind.Name;
    }

    private static bool Edit(ProjectSession session, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        Instance? instance = Resolve(session, arguments, out outError);
        if (instance == null)
        {
            return false;
        }

        SequenceAsset? asset = ReadAsset(instance, out outError);
        if (asset == null)
        {
            return false;
        }

        SequenceObject sequence = asset.Source.Sequence;
        JsonValue? edits = arguments.Get("edits");
        JsonValue results = JsonValue.MakeArray();
        int count = ((edits != null) && edits.IsArray) ? edits.Count : 0;
        for (int i = 0; i < count; i++)
        {
            JsonValue result = JsonValue.MakeObject();
            if (!Apply(sequence, edits!.At(i), result, out string reason))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"edit {i} refused - {reason}. Nothing was written.");
                return false;
            }

            results.Add(result);
        }

        // It never cuts off what it holds.
        sequence.Duration = System.Math.Max(sequence.Duration, sequence.ComputeDuration());
        if (instance.WriteObject(asset).IsError)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"could not write '{instance.Name}'");
            return false;
        }

        session.OnAssetWritten?.Invoke(instance.Id);
        SequenceJson(instance, sequence, outResult);
        outResult.Set("results", results);
        return true;
    }

    private static void SequenceJson(Instance instance, SequenceObject sequence,
        JsonValue outResult)
    {
        outResult.Set("guid", McpTools.GuidToJson(instance.Id));
        outResult.Set("name", JsonValue.MakeString(instance.Name));
        outResult.Set("length", JsonValue.MakeNumber(
            System.Math.Max(sequence.Duration, sequence.ComputeDuration())));
        outResult.Set("frameRate", JsonValue.MakeNumber(sequence.FrameRate));
        JsonValue parts = JsonValue.MakeArray();
        foreach (SequenceBinding binding in sequence.Bindings)
        {
            parts.Add(JsonValue.MakeString(binding.Name));
        }

        outResult.Set("parts", parts);
        JsonValue markers = JsonValue.MakeArray();
        foreach (SequenceMarker marker in sequence.Markers)
        {
            JsonValue m = JsonValue.MakeObject();
            m.Set("time", JsonValue.MakeNumber(marker.Time));
            m.Set("name", JsonValue.MakeString(marker.Name));
            m.Set("hold", JsonValue.MakeBool(marker.Hold));
            markers.Add(m);
        }

        outResult.Set("markers", markers);
        JsonValue tracks = JsonValue.MakeArray();
        for (int t = 0; t < sequence.Tracks.Count; t++)
        {
            tracks.Add(TrackJson(sequence, t));
        }

        outResult.Set("tracks", tracks);
        JsonValue kinds = JsonValue.MakeArray();
        foreach (Type kind in SequenceTracks.Kinds)
        {
            JsonValue k = JsonValue.MakeObject();
            k.Set("kind", JsonValue.MakeString(kind.Name));
            k.Set("kindName", JsonValue.MakeString(KindLabel(kind)));
            kinds.Add(k);
        }

        outResult.Set("kinds", kinds);
    }

    private static JsonValue TrackJson(SequenceObject sequence, int index)
    {
        SequenceTrack track = sequence.Tracks[index];
        JsonValue json = JsonValue.MakeObject();
        json.Set("index", JsonValue.MakeNumber(index));
        json.Set("kind", JsonValue.MakeString(track.GetType().Name));
        json.Set("kindName", JsonValue.MakeString(KindLabel(track.GetType())));
        json.Set("name", JsonValue.MakeString(track.Name));
        bool bound = (track.Binding >= 0) && (track.Binding < sequence.Bindings.Count);
        json.Set("part", bound
            ? JsonValue.MakeString(sequence.Bindings[track.Binding].Name)
            : JsonValue.MakeNull());
        json.Set("muted", JsonValue.MakeBool(track.Muted));
        if (track is PropertySequenceTrack property)
        {
            json.Set("source", JsonValue.MakeString(property.Property.Source));
            json.Set("target", JsonValue.MakeString(property.Property.Target));
            json.Set("property", JsonValue.MakeString(property.Property.PropertyPath));
        }

        JsonValue channels = JsonValue.MakeArray();
        List<float> times = [];
        for (int c = 0; c < track.KeyChannelCount; c++)
        {
            JsonValue channel = JsonValue.MakeObject();
            channel.Set("name", JsonValue.MakeString(track.GetKeyChannelName(c)));
            JsonValue keys = JsonValue.MakeArray();
            Curve? curve = track.KeyCurve(c);
            if (curve != null)
            {
                foreach (CurveKey key in curve.Keys)
                {
                    JsonValue k = JsonValue.MakeObject();
                    k.Set("time", JsonValue.MakeNumber(key.Time));
                    k.Set("value", JsonValue.MakeNumber(key.Value));
                    k.Set("interpolation", JsonValue.MakeString(key.Interpolation.ToString()));
                    k.Set("tangent", JsonValue.MakeString(key.TangentMode.ToString()));
                    keys.Add(k);
                }
            }
            else
            {
                times.Clear();
                track.GetKeyTimes(c, times);
                for (int i = 0; i < times.Count; i++)
                {
                    JsonValue k = JsonValue.MakeObject();
                    k.Set("time", JsonValue.MakeNumber(times[i]));
                    if (track.TryGetKeyRotation(c, i, out Quaternion rotation))
                    {
                        k.Set("value", FieldJson.ValueJson(typeof(Quaternion), rotation));
                        Diligent.Core.Math.ToYawPitchRoll(rotation, out float yaw, out float pitch,
                            out float roll);
                        JsonValue degrees = JsonValue.MakeObject();
                        degrees.Set("yaw", JsonValue.MakeNumber(Diligent.Core.Math.RadiansToDegrees(yaw)));
                        degrees.Set("pitch", JsonValue.MakeNumber(Diligent.Core.Math.RadiansToDegrees(pitch)));
                        degrees.Set("roll", JsonValue.MakeNumber(Diligent.Core.Math.RadiansToDegrees(roll)));
                        k.Set("degrees", degrees);
                    }

                    object? fields = track.KeyFields(c, i);
                    if (fields != null)
                    {
                        k.Set("fields", FieldJson.FieldsJson(fields.GetType(), fields));
                    }

                    keys.Add(k);
                }
            }

            channel.Set("keys", keys);
            channels.Add(channel);
        }

        json.Set("channels", channels);
        JsonValue sections = JsonValue.MakeArray();
        for (int i = 0; i < track.SectionCount; i++)
        {
            track.GetSection(i, out float start, out float length, out string label);
            JsonValue section = JsonValue.MakeObject();
            section.Set("start", JsonValue.MakeNumber(start));
            section.Set("length", JsonValue.MakeNumber(length));
            section.Set("label", JsonValue.MakeString(label));
            sections.Add(section);
        }

        json.Set("sections", sections);
        json.Set("fields", FieldJson.FieldsJson(track.GetType(), track));
        return json;
    }

    private static Instance? Resolve(ProjectSession session, JsonValue arguments,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return null;
        }

        StringBuilder error = new StringBuilder();
        if (!McpTools.ParseGuid(McpTools.ArgString(arguments, "guid"), error, out Guid id))
        {
            outError = error.ToString();
            return null;
        }

        Instance? instance = session.Project!.SourceDb.GetInstance(id);
        if (instance == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no asset with guid {id} in the open project");
        }

        return instance;
    }

    /// The sequence asset `instance` stores; null (and why) when it is not one.
    private static SequenceAsset? ReadAsset(Instance instance, out string outError)
    {
        outError = string.Empty;
        if (instance.ReadObject() is SequenceAsset asset)
        {
            return asset;
        }

        outError = string.Create(CultureInfo.InvariantCulture,
            $"'{instance.Name}' is not a sequence (asset_list's type SequenceAsset)");
        return null;
    }

    private static SequenceTrack? TrackArg(SequenceObject sequence, JsonValue edit,
        out string outError)
    {
        outError = string.Empty;
        JsonValue? arg = edit.Get("track");
        long index = (arg != null) ? arg.AsInt(-1) : -1;
        if ((arg == null) || !arg.IsNumber || (index < 0) || (index >= sequence.Tracks.Count))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"`track` is a track's index (0 to {sequence.Tracks.Count - 1})");
            return null;
        }

        return sequence.Tracks[(int)index];
    }

    private static bool ChannelArg(SequenceTrack track, JsonValue edit, out int channel,
        out string outError)
    {
        channel = 0;
        outError = string.Empty;
        JsonValue? arg = edit.Get("channel");
        if (((arg == null) || arg.IsNull) && (track.KeyChannelCount == 1))
        {
            return true;
        }

        if ((arg != null) && arg.IsNumber && (arg.AsInt() >= 0)
            && (arg.AsInt() < track.KeyChannelCount))
        {
            channel = (int)arg.AsInt();
            return true;
        }

        StringBuilder names = new StringBuilder();
        for (int c = 0; c < track.KeyChannelCount; c++)
        {
            string name = track.GetKeyChannelName(c);
            if ((arg != null) && arg.IsString && (arg.AsString() == name))
            {
                channel = c;
                return true;
            }

            if (c != 0)
            {
                _ = names.Append(", ");
            }

            _ = names.Append(name);
        }

        outError = (track.KeyChannelCount == 0)
            ? "this track holds sections, not keys"
            : string.Create(CultureInfo.InvariantCulture,
                $"`channel` is one of: {names} (or its index)");
        return false;
    }

    private static Type? FindKind(string name)
    {
        foreach (Type kind in SequenceTracks.Kinds)
        {
            if ((kind.Name == name) || (KindLabel(kind) == name))
            {
                return kind;
            }
        }

        return null;
    }

    private static string KindNames()
    {
        StringBuilder names = new StringBuilder();
        foreach (Type kind in SequenceTracks.Kinds)
        {
            if (names.Length > 0)
            {
                _ = names.Append(", ");
            }

            _ = names.Append(KindLabel(kind));
        }

        return names.ToString();
    }

    private static float Number(JsonValue edit, string key) =>
        (edit.Get(key) != null) ? (float)edit.Get(key)!.AsNumber() : 0.0f;

    private static string Text(JsonValue edit, string key) =>
        (edit.Get(key) != null) ? edit.Get(key)!.AsString() : string.Empty;

    private static bool Given(JsonValue edit, string key) =>
        (edit.Get(key) != null) && !edit.Get(key)!.IsNull;

    /// Applies one edit; fills `result` with what it made (an index). False, and why, when refused.
    private static bool Apply(SequenceObject sequence, JsonValue? edit, JsonValue result,
        out string outError)
    {
        outError = string.Empty;
        if ((edit == null) || !edit.IsObject)
        {
            outError = "each edit is an object with `op`";
            return false;
        }

        string op = Text(edit, "op");
        switch (op)
        {
            case "length":
                sequence.Duration = System.Math.Max(0.0f, Number(edit, "seconds"));
                return true;

            case "add_part":
                return AddPart(sequence, edit, result, out outError);

            case "remove_part":
                return RemovePart(sequence, edit, out outError);

            case "add_track":
                return AddTrack(sequence, edit, result, out outError);

            case "remove_track":
            {
                if (TrackArg(sequence, edit, out outError) == null)
                {
                    return false;
                }

                sequence.Tracks.RemoveAt((int)edit.Get("track")!.AsInt());
                return true;
            }

            case "key":
                return Key(sequence, edit, result, out outError);

            case "remove_key":
                return RemoveKey(sequence, edit, out outError);

            case "section":
                return Section(sequence, edit, result, out outError);

            case "remove_section":
                return RemoveSection(sequence, edit, out outError);

            case "marker":
            {
                float time = System.Math.Max(0.0f, Number(edit, "time"));
                int at = 0;
                while ((at < sequence.Markers.Count) && (sequence.Markers[at].Time <= time))
                {
                    at++;
                }

                string name = Given(edit, "name") ? Text(edit, "name") : "marker";
                bool hold = (edit.Get("hold") != null) && edit.Get("hold")!.AsBool();
                sequence.Markers.Insert(at, new SequenceMarker(time, name, hold));
                result.Set("marker", JsonValue.MakeNumber(at));
                return true;
            }

            case "remove_marker":
            {
                long index = (edit.Get("marker") != null) ? edit.Get("marker")!.AsInt(-1) : -1;
                if ((index < 0) || (index >= sequence.Markers.Count))
                {
                    outError = string.Create(CultureInfo.InvariantCulture,
                        $"remove_marker: `marker` is an index (0 to {sequence.Markers.Count - 1})");
                    return false;
                }

                sequence.Markers.RemoveAt((int)index);
                return true;
            }

            case "set":
                return Set(sequence, edit, out outError);

            default:
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"`op` '{op}' is not one of: length, add_part, remove_part, add_track, remove_track, key, remove_key, section, remove_section, marker, remove_marker, set");
                return false;
        }
    }

    private static bool AddPart(SequenceObject sequence, JsonValue edit, JsonValue result,
        out string outError)
    {
        outError = string.Empty;
        string name = Text(edit, "name");
        if ((name.Length == 0) || (sequence.FindBinding(name) >= 0))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"add_part needs a `name` not already a part ('{name}')");
            return false;
        }

        sequence.Bindings.Add(new SequenceBinding(name));
        result.Set("part", JsonValue.MakeNumber(sequence.Bindings.Count - 1));
        return true;
    }

    private static bool RemovePart(SequenceObject sequence, JsonValue edit, out string outError)
    {
        outError = string.Empty;
        int part = sequence.FindBinding(Text(edit, "name"));
        if (part < 0)
        {
            outError = "remove_part: no part of that `name`";
            return false;
        }

        sequence.Bindings.RemoveAt(part);
        foreach (SequenceTrack track in sequence.Tracks)
        {
            track.Binding = (track.Binding == part)
                ? -1
                : ((track.Binding > part) ? (track.Binding - 1) : track.Binding);
        }

        return true;
    }

    private static bool Key(SequenceObject sequence, JsonValue edit, JsonValue result,
        out string outError)
    {
        SequenceTrack? track = TrackArg(sequence, edit, out outError);
        if (track == null)
        {
            return false;
        }

        if (!ChannelArg(track, edit, out int channel, out outError))
        {
            return false;
        }

        int index = track.InsertKey(channel, Number(edit, "time"));
        if (index < 0)
        {
            outError = "key: the channel takes no key";
            return false;
        }

        if (!KeyOwnValue(track, channel, index, edit, out outError))
        {
            return false;
        }

        bool hasValue = (edit.Get("value") != null) && edit.Get("value")!.IsNumber;
        if (hasValue || Given(edit, "interpolation") || Given(edit, "tangent"))
        {
            Curve? curve = track.KeyCurve(channel);
            if (curve == null)
            {
                outError = "key: this channel's keys hold no number (set its fields instead)";
                return false;
            }

            CurveKey key = curve.Keys[index];
            if (hasValue)
            {
                key.Value = Number(edit, "value");
            }

            if (Given(edit, "interpolation"))
            {
                if (!Enum.TryParse(Text(edit, "interpolation"), out CurveKeyInterpolation parsed))
                {
                    outError = "key: `interpolation` is one of: Constant, Linear, Cubic";
                    return false;
                }

                key.Interpolation = parsed;
            }

            if (Given(edit, "tangent"))
            {
                if (!Enum.TryParse(Text(edit, "tangent"), out CurveTangentMode tangent))
                {
                    outError = "key: `tangent` is one of: Broken, Auto, Smooth, Flat";
                    return false;
                }

                key.TangentMode = tangent;
            }

            curve.Keys[index] = key;
            curve.ApplyTangentModes();
        }

        result.Set("key", JsonValue.MakeNumber(index));
        return true;
    }

    /// What a key holds besides a curve's number: a rotation (`value` as [x, y, z, w], or `degrees`
    /// as {yaw, pitch, roll}) and the key's own fields by name (an event's Name and Value). Each
    /// is refused on a channel whose keys hold no such thing.
    private static bool KeyOwnValue(SequenceTrack track, int channel, int index, JsonValue edit,
        out string outError)
    {
        outError = string.Empty;
        JsonValue? value = edit.Get("value");
        JsonValue? degrees = edit.Get("degrees");
        bool rotation = ((value != null) && value.IsArray) || ((degrees != null) && degrees.IsObject);
        if (rotation)
        {
            Quaternion q;
            if ((value != null) && value.IsArray)
            {
                if (!FieldJson.TryLeafValue(typeof(Quaternion), value, out object? leaf)
                    || (leaf is not Quaternion given))
                {
                    outError = "key: a rotation `value` is [x, y, z, w]";
                    return false;
                }

                q = given;
            }
            else
            {
                q = Diligent.Core.Math.FromYawPitchRoll(
                    Diligent.Core.Math.DegreesToRadians(Number(degrees!, "yaw")),
                    Diligent.Core.Math.DegreesToRadians(Number(degrees!, "pitch")),
                    Diligent.Core.Math.DegreesToRadians(Number(degrees!, "roll")));
            }

            if (!track.SetKeyRotation(channel, index, q))
            {
                outError = "key: this channel's keys hold no rotation";
                return false;
            }
        }

        JsonValue? fields = edit.Get("fields");
        if ((fields != null) && fields.IsObject)
        {
            object? key = track.KeyFields(channel, index);
            if (key == null)
            {
                outError = "key: this channel's keys have no fields (give `value`)";
                return false;
            }

            for (int i = 0; i < fields.Count; i++)
            {
                string name = new string(fields.KeyAt(i));
                if (!SetUnder(key, [name], 0, fields.Get(name), name, out outError))
                {
                    outError = "key: " + outError;
                    return false;
                }
            }
        }

        return true;
    }

    private static bool RemoveKey(SequenceObject sequence, JsonValue edit, out string outError)
    {
        SequenceTrack? track = TrackArg(sequence, edit, out outError);
        if (track == null)
        {
            return false;
        }

        if (!ChannelArg(track, edit, out int channel, out outError))
        {
            return false;
        }

        List<float> times = [];
        track.GetKeyTimes(channel, times);
        float time = Number(edit, "time");
        for (int i = 0; i < times.Count; i++)
        {
            if (System.Math.Abs(times[i] - time) < 1e-4f)
            {
                track.DeleteKeys(channel, [i]);
                return true;
            }
        }

        outError = string.Create(CultureInfo.InvariantCulture,
            $"remove_key: no key at {time} on that channel");
        return false;
    }

    private static bool Section(SequenceObject sequence, JsonValue edit, JsonValue result,
        out string outError)
    {
        SequenceTrack? track = TrackArg(sequence, edit, out outError);
        if (track == null)
        {
            return false;
        }

        if (track.KeyChannelCount != 0)
        {
            outError = "section: this track holds keys, not sections";
            return false;
        }

        float start = Number(edit, "start");
        int index = track.AddSection(start);
        if (index < 0)
        {
            outError = "section: this kind takes no more sections (set its fields instead)";
            return false;
        }

        if ((edit.Get("length") != null) && edit.Get("length")!.IsNumber)
        {
            track.SetSection(index, start, Number(edit, "length"));
        }

        JsonValue? fields = edit.Get("fields");
        if ((fields != null) && fields.IsObject)
        {
            for (int i = 0; i < fields.Count; i++)
            {
                string key = new string(fields.KeyAt(i));
                string path = string.Create(CultureInfo.InvariantCulture,
                    $"Sections.{index}.{key}");
                if (!SetPath(track, path, fields.Get(key), out outError))
                {
                    return false;
                }
            }
        }

        result.Set("section", JsonValue.MakeNumber(index));
        return true;
    }

    private static bool RemoveSection(SequenceObject sequence, JsonValue edit, out string outError)
    {
        SequenceTrack? track = TrackArg(sequence, edit, out outError);
        if (track == null)
        {
            return false;
        }

        long index = (edit.Get("section") != null) ? edit.Get("section")!.AsInt(-1) : -1;
        int before = track.SectionCount;
        if ((index < 0) || (index >= before))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"remove_section: `section` is an index (0 to {before - 1})");
            return false;
        }

        track.RemoveSection((int)index);
        if (track.SectionCount == before)
        {
            outError = "remove_section: this kind keeps its section";
            return false;
        }

        return true;
    }

    private static bool Set(SequenceObject sequence, JsonValue edit, out string outError)
    {
        SequenceTrack? track = TrackArg(sequence, edit, out outError);
        if (track == null)
        {
            return false;
        }

        if (Text(edit, "path") == "part")
        {
            JsonValue? value = edit.Get("value");
            bool named = (value != null) && !value.IsNull;
            track.Binding = named ? sequence.FindBinding(value!.AsString()) : -1;
            if (named && (track.Binding < 0))
            {
                outError = "set part: no part of that name";
                return false;
            }

            return true;
        }

        return SetPath(track, Text(edit, "path"), edit.Get("value"), out outError);
    }

    private static bool AddTrack(SequenceObject sequence, JsonValue edit, JsonValue result,
        out string outError)
    {
        outError = string.Empty;
        Type? kind = FindKind(Text(edit, "kind"));
        if (kind == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"add_track: `kind` is one of: {KindNames()}");
            return false;
        }

        ISerializable? made = GlobalSerializableRegistry.Current.Create(
            TypeId.Of(kind.FullName ?? kind.Name));
        if (made is not SequenceTrack track)
        {
            outError = "add_track: the kind could not be made";
            return false;
        }

        if (track is PropertySequenceTrack property)
        {
            string source = Text(edit, "source");
            property.Property.Source = (source.Length == 0)
                ? PropertyTargetSources.Component
                : source;
            property.Property.Target = Text(edit, "target");
            property.Property.PropertyPath = Text(edit, "property");
            if (PropertyTargetSources.Find(property.Property.Source) == null)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"add_track: no target source '{property.Property.Source}' (component, settings, or one a plugin registers)");
                return false;
            }

            if ((property.Property.Target.Length == 0)
                || (property.Property.PropertyPath.Length == 0))
            {
                outError =
                    "add_track: a property track needs `target` (a component's type name or Transform; a settings id with source settings) and `property`";
                return false;
            }

            if ((property.Property.Source == PropertyTargetSources.Component)
                && !CheckComponentTarget(property.Property.Target, out outError))
            {
                return false;
            }

            TrackValueKind? given = null;
            switch (Text(edit, "valueKind"))
            {
                case "":
                    break;
                case "Float":
                    given = TrackValueKind.Float;
                    break;
                case "Float3":
                    given = TrackValueKind.Float3;
                    break;
                case "Color":
                    given = TrackValueKind.Color;
                    break;
                case "Quat":
                    given = TrackValueKind.Quat;
                    break;
                default:
                    outError = "add_track: `valueKind` is one of Float, Float3, Color or Quat";
                    return false;
            }

            if (!ResolveTrackField(property.Property, given, result, out outError))
            {
                return false;
            }
        }

        // Whether it plays on a part is the kind's, and a property track's source's, so it is asked
        // once the source is known.
        if (Given(edit, "part"))
        {
            track.Binding = sequence.FindBinding(Text(edit, "part"));
            if (track.Binding < 0)
            {
                outError = "add_track: no part of that `part` name (add_part first)";
                return false;
            }
        }
        else if (track.NeedsBinding)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"add_track: a {KindLabel(kind)} track plays on a part: give `part`");
            return false;
        }

        if (Given(edit, "name"))
        {
            track.Name = Text(edit, "name");
        }

        sequence.Tracks.Add(track);
        result.Set("track", JsonValue.MakeNumber(sequence.Tracks.Count - 1));
        return true;
    }

    /// The property track's field as playback finds it (TrackTargets.Resolve), and its kind from the
    /// field's type. A path that differs from a field's only in case is corrected to it, and the
    /// result says so (`property`, `corrected`); any other unknown path is refused with the target's
    /// animatable fields, as a track made of it would be skipped when the sequence plays. A target
    /// this scene cannot reach (a plugin's source) is taken as given, its kind `valueKind`.
    private static bool ResolveTrackField(PropertyTrack property, TrackValueKind? given,
        JsonValue result, out string outError)
    {
        outError = string.Empty;
        using Scene every = new Scene("targets");
        EngineSceneComposition.AddAllSceneManagers(every);
        TrackTarget target = new TrackTarget();
        TrackTargets.Resolve(every, property.Source, property.Target, property.PropertyPath, target);
        if (target.Type == null)
        {
            if (!given.HasValue)
            {
                outError = "add_track: give `valueKind` (Float, Float3, Color or Quat) for the property";
                return false;
            }

            property.Kind = given.Value;
            return true;
        }

        List<AnimatablePropertyInfo> fields = [];
        AnimatableProperties.Collect(property.Source, property.Target, target.Type, fields);
        AnimatablePropertyInfo? field = null;
        foreach (AnimatablePropertyInfo candidate in fields)
        {
            if (string.Equals(candidate.PropertyPath, property.PropertyPath,
                StringComparison.Ordinal))
            {
                field = candidate;
                break;
            }

            if ((field == null) && string.Equals(candidate.PropertyPath, property.PropertyPath,
                StringComparison.OrdinalIgnoreCase))
            {
                field = candidate;
            }
        }

        if (field == null)
        {
            List<string> names = [];
            foreach (AnimatablePropertyInfo candidate in fields)
            {
                names.Add(candidate.PropertyPath);
            }

            outError = (names.Count == 0)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"add_track: '{property.Target}' has no animatable field (float, Float3, Color or Quaternion)")
                : string.Create(CultureInfo.InvariantCulture,
                    $"add_track: '{property.Target}' has no animatable field '{property.PropertyPath}'; its animatable fields: {string.Join(", ", names)}");
            return false;
        }

        if (given.HasValue && (given.Value != field.Kind))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"add_track: '{property.Target}.{field.PropertyPath}' is a {field.Kind}, not a {given.Value}");
            return false;
        }

        if (field.PropertyPath != property.PropertyPath)
        {
            result.Set("corrected", JsonValue.MakeString(string.Create(CultureInfo.InvariantCulture,
                $"'{property.PropertyPath}' is the field '{field.PropertyPath}'")));
            property.PropertyPath = field.PropertyPath;
        }

        property.Kind = field.Kind;
        result.Set("property", JsonValue.MakeString(field.PropertyPath));
        result.Set("valueKind", JsonValue.MakeString(field.Kind.ToString()));
        return true;
    }

    /// Sets the field at `path` under `track` ("Sections.0.Clip"): fields by name, list elements by
    /// index; the value in the shape sequence_read shows it.
    private static bool SetPath(SequenceTrack track, string path, JsonValue? value,
        out string outError)
    {
        string[] segments = path.Split('.');
        if ((segments.Length == 0) || (path.Length == 0))
        {
            outError = string.Create(CultureInfo.InvariantCulture, $"'{path}' names no field");
            return false;
        }

        return SetUnder(track, segments, 0, value, path, out outError);
    }

    /// One step of the walk: `node` is the class instance or the BOXED struct the segment at `at`
    /// names a member of. A struct taken out of a field or a list is put back after the step under
    /// it, which is what the Beef got from writing through an address.
    private static bool SetUnder(object node, string[] segments, int at, JsonValue? value,
        string path, out string outError)
    {
        string segment = segments[at];
        bool last = at == (segments.Length - 1);
        if (node is IList list)
        {
            Type? element = FieldJson.ListElement(node.GetType());
            if (!int.TryParse(segment, CultureInfo.InvariantCulture, out int index)
                || (index < 0) || (index >= list.Count) || (element == null))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"'{path}': '{segment}' is not an element's index (0 to {list.Count - 1})");
                return false;
            }

            if (last)
            {
                if (!WriteLeaf(element, list[index], value, path, out object? written,
                    out outError))
                {
                    return false;
                }

                list[index] = written;
                return true;
            }

            object? held = list[index];
            if (held == null)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"'{path}': nothing at '{segment}'");
                return false;
            }

            if (!SetUnder(held, segments, at + 1, value, path, out outError))
            {
                return false;
            }

            // A struct came out as a copy: the change goes back into the list.
            if (element.IsValueType)
            {
                list[index] = held;
            }

            return true;
        }

        FieldAccessor? field = FieldAccessors.Find(node.GetType(), segment);
        if ((field == null) || !FieldJson.IsShown(field))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"'{path}': no field '{segment}' (sequence_read's `fields` names them)");
            return false;
        }

        if (last)
        {
            if (!WriteLeaf(field.FieldType, field.GetBoxed(node), value, path, out object? written,
                out outError))
            {
                return false;
            }

            _ = field.SetBoxed(node, written);
            return true;
        }

        object? child = field.GetBoxed(node);
        if (child == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"'{path}': nothing at '{segment}'");
            return false;
        }

        if (!SetUnder(child, segments, at + 1, value, path, out outError))
        {
            return false;
        }

        // Same as a list's element: a struct's change goes back into the field it came from.
        if (field.FieldType.IsValueType)
        {
            _ = field.SetBoxed(node, child);
        }

        return true;
    }

    /// The value to store for a leaf of `type`, given what is there now (a reference's box is
    /// changed and handed back). False, and why, when the JSON has the wrong shape.
    private static bool WriteLeaf(Type type, object? current, JsonValue? value, string path,
        out object? written, out string outError)
    {
        written = current;
        outError = string.Empty;
        if (ReferenceShape.Is(type))
        {
            Guid id = Guid.Empty;
            if ((value != null) && !value.IsNull
                && !(value.IsString && Guid.TryParse(value.AsString(), out id)))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"'{path}' is an asset reference: give an asset guid, or null");
                return false;
            }

            object? box = current ?? TypeTable.Make(type);
            if (box == null)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"'{path}' is a reference no reference can be made for");
                return false;
            }

            _ = ReferenceShape.Assign(box, id, null);
            written = box;
            return true;
        }

        if (type == typeof(EntityRef))
        {
            Guid id = Guid.Empty;
            if ((value != null) && !value.IsNull
                && !(value.IsString && Guid.TryParse(value.AsString(), out id)))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"'{path}' is an entity reference: give an entity guid, or null");
                return false;
            }

            written = new EntityRef(id);
            return true;
        }

        if (type.IsEnum)
        {
            if (!FieldJson.EnumValueOf(type, value, out long raw))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"'{path}' takes one of: {FieldJson.EnumNames(type)}");
                return false;
            }

            written = Enum.ToObject(type, raw);
            return true;
        }

        if (!FieldJson.TryLeafValue(type, value, out object? leaf))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"'{path}' is a {type.Name}: give it in the shape sequence_read shows");
            return false;
        }

        written = leaf;
        return true;
    }

    /// Whether a component source's `target` names a component (by its type name, as a scene finds
    /// it) or the Transform. The reason otherwise, pointing a shown name ("Light") at its type name
    /// ("LightComponent").
    private static bool CheckComponentTarget(string target, out string outError)
    {
        outError = string.Empty;
        if (target == TrackTargets.Transform)
        {
            return true;
        }

        using Scene every = new Scene("targets");
        EngineSceneComposition.AddAllSceneManagers(every);
        if (every.FindManagerByComponentName(target) != null)
        {
            return true;
        }

        string meant = string.Empty;
        every.ForEachManager(manager =>
        {
            if ((meant.Length > 0) || (manager.ComponentType == null))
            {
                return;
            }

            DisplayNameAttribute? shown =
                TypeAttributeTable.Get<DisplayNameAttribute>(manager.ComponentType);
            if ((shown != null) && (shown.Name == target))
            {
                meant = manager.ComponentType.Name;
            }
        });

        outError = (meant.Length > 0)
            ? string.Create(CultureInfo.InvariantCulture,
                $"add_track: no component '{target}' by that name; a target names the component's type: '{meant}'")
            : string.Create(CultureInfo.InvariantCulture,
                $"add_track: no component '{target}' (a target names a component's type, as LightComponent, or Transform)");
        return false;
    }
}
