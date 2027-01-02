namespace Diligent.Editor.Mcp;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Sprites;
using Diligent.Sprites.Pipeline;

/// sprite_atlas_read / sprite_atlas_edit: a sprite atlas for an agent. The read gives the atlas's
/// texture and scale, the frames its sheet names, and its clips. The edit adds, replaces and
/// removes clips and sets the scale, then writes the atlas once; a clip naming a frame the sheet
/// does not have refuses the call and nothing is written.
public static class SpriteAtlasTools
{
    /// How many tools Register registers (part of EngineTools.EngineToolCount).
    public const int ToolCount = 2;

    public static void Register(McpServer server, ProjectSession session)
    {
        ArgumentNullException.ThrowIfNull(server);

        SchemaBuilder readSchema = new SchemaBuilder();
        _ = readSchema.Str("guid", "the atlas's guid (asset_list: type SpriteAtlasAsset)", true);
        _ = readSchema.Str("framePrefix", "only the frames whose names start with this");
        server.RegisterTool("sprite_atlas_read",
            "A sprite atlas (a sprite sheet, such as one imported from a property list .plist): its texture, its pixels per unit, the sheet's size (sheetWidth, sheetHeight; 0 when not known), its frames (name, rectangle on the sheet, untrimmed size, trim offset, rotated), and its clips (name, frames in order, secondsPerFrame, loop, duration, events at a frame). `framePrefix` lists only the frames starting with it.",
            readSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                if (!Open(session, arguments, out Instance? instance, out SpriteAtlasAsset? atlas,
                    out List<SpriteFrame> frames, out outError))
                {
                    return ToolOutcome.Failed;
                }

                AtlasJson(instance!, atlas!, frames, McpTools.ArgString(arguments, "framePrefix"),
                    outResult);
                return ToolOutcome.Answered;
            });

        SchemaBuilder editSchema = new SchemaBuilder();
        _ = editSchema.Str("guid", "the atlas's guid", true);
        _ = editSchema.Arr("clips", "object", "clips to add, or to replace by name");
        _ = editSchema.Arr("removeClips", "string", "names of clips to remove");
        _ = editSchema.Number("pixelsPerUnit", "how many sheet pixels make one world unit");
        server.RegisterTool("sprite_atlas_edit",
            "Edit a sprite atlas's clips and scale, written once; a refused clip refuses the call and nothing is written. `clips` is a list of {name, frames? (frame names in order) or framePrefix? (every frame starting with it, ordered by the number its name ends in), secondsPerFrame? (default 0.1), loop? (default true), events? ([{frame (the clip's frame from 0), name}])}; a clip of an existing name replaces it. `removeClips` names clips to remove. `pixelsPerUnit` sets the scale. A sprite draws a frame by its SpriteComponent's Atlas and Frame; a SpriteAnimator plays a clip by name (Clip, Play), raising spriteEvent at its events and spriteFinished when a clip played once ends. Returns the atlas as sprite_atlas_read gives it, without its frames. asset_cook before a game plays it.",
            editSchema.Build(), ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Edit(session, arguments, outResult, out outError)));
    }

    private static bool Edit(ProjectSession session, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        if (!Open(session, arguments, out Instance? instance, out SpriteAtlasAsset? atlas,
            out List<SpriteFrame> frames, out outError))
        {
            return false;
        }

        HashSet<string> known = new HashSet<string>(StringComparer.Ordinal);
        List<string> names = [];
        foreach (SpriteFrame frame in frames)
        {
            _ = known.Add(frame.Name);
            names.Add(frame.Name);
        }

        JsonValue? removals = arguments.Get("removeClips");
        for (int i = 0; (removals != null) && (i < removals.Count); i++)
        {
            string name = removals.At(i)!.AsString();
            if (atlas!.Clips.RemoveAll(clip => clip.Name == name) == 0)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"no clip '{name}' to remove. Nothing was written.");
                return false;
            }
        }

        JsonValue? clips = arguments.Get("clips");
        for (int i = 0; (clips != null) && (i < clips.Count); i++)
        {
            SpriteClip? clip = ReadClip(clips.At(i)!, known, names, out string reason);
            if (clip == null)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"clip {i} refused - {reason}. Nothing was written.");
                return false;
            }

            int at = atlas!.Clips.FindIndex(existing => existing.Name == clip.Name);
            if (at >= 0)
            {
                atlas.Clips[at] = clip;
            }
            else
            {
                atlas.Clips.Add(clip);
            }
        }

        JsonValue? scale = arguments.Get("pixelsPerUnit");
        if (scale != null)
        {
            if (!scale.IsNumber || (scale.AsNumber() <= 0.0))
            {
                outError = "`pixelsPerUnit` is a number above nought. Nothing was written.";
                return false;
            }

            atlas!.PixelsPerUnit = (float)scale.AsNumber();
        }

        if (instance!.WriteObject(atlas!).IsError)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"could not write '{instance.Name}'");
            return false;
        }

        session.OnAssetWritten?.Invoke(instance.Id);
        AtlasJson(instance, atlas!, null, string.Empty, outResult);
        return true;
    }

    /// A clip from its JSON, its frames checked against the sheet's; null and why when refused.
    private static SpriteClip? ReadClip(JsonValue json, HashSet<string> known, List<string> names,
        out string outReason)
    {
        outReason = string.Empty;
        string name = json.Get("name")?.AsString() ?? string.Empty;
        if (name.Length == 0)
        {
            outReason = "a clip needs a `name`";
            return null;
        }

        SpriteClip clip = new SpriteClip { Name = name };
        JsonValue? frames = json.Get("frames");
        string prefix = json.Get("framePrefix")?.AsString() ?? string.Empty;
        if ((frames != null) && frames.IsArray)
        {
            for (int i = 0; i < frames.Count; i++)
            {
                clip.Frames.Add(frames.At(i)!.AsString());
            }
        }
        else if (prefix.Length != 0)
        {
            SpriteClip.FramesWithPrefix(names, prefix, clip.Frames);
            if (clip.Frames.Count == 0)
            {
                outReason = string.Create(CultureInfo.InvariantCulture,
                    $"no frame of the sheet starts with '{prefix}'");
                return null;
            }
        }
        else
        {
            outReason = string.Create(CultureInfo.InvariantCulture,
                $"clip '{name}' needs `frames` or `framePrefix`");
            return null;
        }

        foreach (string frame in clip.Frames)
        {
            if (!known.Contains(frame))
            {
                outReason = string.Create(CultureInfo.InvariantCulture,
                    $"the sheet has no frame '{frame}' (sprite_atlas_read lists them)");
                return null;
            }
        }

        JsonValue? seconds = json.Get("secondsPerFrame");
        if (seconds != null)
        {
            if (!seconds.IsNumber || (seconds.AsNumber() <= 0.0))
            {
                outReason = "`secondsPerFrame` is a number above nought";
                return null;
            }

            clip.SecondsPerFrame = (float)seconds.AsNumber();
        }

        clip.Loop = json.Get("loop")?.AsBool(true) ?? true;
        JsonValue? events = json.Get("events");
        for (int i = 0; (events != null) && (i < events.Count); i++)
        {
            JsonValue entry = events.At(i)!;
            long frame = entry.Get("frame")?.AsInt(-1) ?? -1;
            string eventName = entry.Get("name")?.AsString() ?? string.Empty;
            if ((frame < 0) || (frame >= clip.Frames.Count) || (eventName.Length == 0))
            {
                outReason = string.Create(CultureInfo.InvariantCulture,
                    $"event {i} needs a `name` and a `frame` from 0 to {clip.Frames.Count - 1}");
                return null;
            }

            clip.Events.Add(new SpriteClipEvent((int)frame, eventName));
        }

        return clip;
    }

    /// The atlas `guid` names and its frames; false and why when it is not one, or it is an atlas
    /// saved before atlases held their frames whose file cannot be read.
    private static bool Open(ProjectSession session, JsonValue arguments, out Instance? outInstance,
        out SpriteAtlasAsset? outAtlas, out List<SpriteFrame> outFrames, out string outError)
    {
        outInstance = null;
        outAtlas = null;
        outFrames = [];
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        StringBuilder error = new StringBuilder();
        if (!McpTools.ParseGuid(McpTools.ArgString(arguments, "guid"), error, out Guid id))
        {
            outError = error.ToString();
            return false;
        }

        outInstance = session.Project!.SourceDb.GetInstance(id);
        if (outInstance == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no asset with guid {id} in the open project");
            return false;
        }

        outAtlas = outInstance.ReadObject() as SpriteAtlasAsset;
        if (outAtlas == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"'{outInstance.Name}' is not a sprite atlas (asset_list's type SpriteAtlasAsset)");
            return false;
        }

        if (outAtlas.HasOwnFrames)
        {
            outFrames = outAtlas.Frames.Items;
            return true;
        }

        // Saved before atlases held their frames: read from its file and taken into the atlas, so
        // an edit writes them with it.
        AssetBuildContext context = new AssetBuildContext
        {
            Sources = session.Project.SourcesMount,
        };
        Result<PropertyListSpriteSheet> sheet = SpriteAtlasAssetBuilder.ReadSheet(outAtlas, context);
        if (!sheet.IsOk)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"could not read '{outInstance.Name}''s sheet {outAtlas.FileName.Value} ({sheet.Error})");
            return false;
        }

        outAtlas.TakeSheet(sheet.Value);
        outFrames = outAtlas.Frames.Items;
        return true;
    }

    /// The atlas as the read gives it; `frames` null leaves the frames out.
    private static void AtlasJson(Instance instance, SpriteAtlasAsset atlas,
        List<SpriteFrame>? frames, string prefix, JsonValue outResult)
    {
        outResult.Set("guid", McpTools.GuidToJson(instance.Id));
        outResult.Set("name", JsonValue.MakeString(instance.Name));
        outResult.Set("sheet", JsonValue.MakeString(atlas.FileName.Value));
        outResult.Set("texture", McpTools.GuidToJson(atlas.Texture));
        outResult.Set("pixelsPerUnit", JsonValue.MakeNumber(atlas.PixelsPerUnit));
        outResult.Set("sheetWidth", JsonValue.MakeNumber(atlas.SheetWidth));
        outResult.Set("sheetHeight", JsonValue.MakeNumber(atlas.SheetHeight));
        if (frames != null)
        {
            JsonValue list = JsonValue.MakeArray();
            foreach (SpriteFrame frame in frames)
            {
                if (!frame.Name.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                JsonValue entry = JsonValue.MakeObject();
                entry.Set("name", JsonValue.MakeString(frame.Name));
                entry.Set("x", JsonValue.MakeNumber(frame.X));
                entry.Set("y", JsonValue.MakeNumber(frame.Y));
                entry.Set("width", JsonValue.MakeNumber(frame.Width));
                entry.Set("height", JsonValue.MakeNumber(frame.Height));
                entry.Set("sourceWidth", JsonValue.MakeNumber(frame.SourceWidth));
                entry.Set("sourceHeight", JsonValue.MakeNumber(frame.SourceHeight));
                JsonValue offset = JsonValue.MakeArray();
                offset.Add(JsonValue.MakeNumber(frame.Offset.X));
                offset.Add(JsonValue.MakeNumber(frame.Offset.Y));
                entry.Set("offset", offset);
                entry.Set("rotated", JsonValue.MakeBool(frame.Rotated));
                list.Add(entry);
            }

            outResult.Set("frames", list);
        }

        JsonValue clips = JsonValue.MakeArray();
        foreach (SpriteClip clip in atlas.Clips)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("name", JsonValue.MakeString(clip.Name));
            JsonValue names = JsonValue.MakeArray();
            foreach (string frame in clip.Frames)
            {
                names.Add(JsonValue.MakeString(frame));
            }

            entry.Set("frames", names);
            entry.Set("secondsPerFrame", JsonValue.MakeNumber(clip.SecondsPerFrame));
            entry.Set("loop", JsonValue.MakeBool(clip.Loop));
            entry.Set("duration", JsonValue.MakeNumber(clip.Duration));
            JsonValue events = JsonValue.MakeArray();
            foreach (SpriteClipEvent clipEvent in clip.Events)
            {
                JsonValue e = JsonValue.MakeObject();
                e.Set("frame", JsonValue.MakeNumber(clipEvent.Frame));
                e.Set("name", JsonValue.MakeString(clipEvent.Name));
                events.Add(e);
            }

            entry.Set("events", events);
            clips.Add(entry);
        }

        outResult.Set("clips", clips);
    }
}
