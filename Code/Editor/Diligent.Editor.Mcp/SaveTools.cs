using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Run;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Settings;

namespace Diligent.Editor.Mcp;

/// save_list, save_read, save_write and save_delete: play in editor's saves for the open project
/// (its Editor/&lt;project&gt;.saves folder: the global store and the slots), so a test save (a story
/// set just before a beat) is written by a tool, not by hand. A game with player profiles keeps each
/// player's slots apart (`player`, the key the game gives Saves.SetPlayer); the global store is every
/// player's. A store's values are typed, each
/// `{key, kind, value}` with kind bool, int, float, text or floats. The writes are refused on the
/// editor host while a Game tab plays, since its run would write over them as it stops; the headless
/// host has no Game tab. A player's saves (in the user data directory) are never touched.
public static class SaveTools
{
    /// How many tools Register registers (part of EngineTools.EngineToolCount).
    public const int ToolCount = 4;

    private static readonly string[] KindNames = ["bool", "int", "float", "text", "floats"];

    private const string PlayerDescription =
        "the player whose slots these are (the key the game gives Saves.SetPlayer); none: the folder's own slots";

    public static void Register(McpServer server, ProjectSession session)
    {
        ArgumentNullException.ThrowIfNull(server);
        SchemaBuilder listSchema = new SchemaBuilder();
        _ = listSchema.Str("player", PlayerDescription);
        server.RegisterTool("save_list",
            "Play in editor's saves for the open project (its Editor/<project>.saves folder; a player's are never touched): the global store (`global`: whether it exists, `savedAt` in Unix seconds), every player with slots of their own (`players`, the keys the game gave Saves.SetPlayer), and the slots of `player`, or the folder's own without it (`slots`: `name`, `savedAt`, 0 for never saved), the slot saved last first, as Saves.Slots orders them. save_read shows a store's values.",
            listSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(List(session, arguments, outResult, out outError)));

        SchemaBuilder readSchema = new SchemaBuilder();
        _ = readSchema.Str("slot", "a slot's name; none: the global store");
        _ = readSchema.Str("player", PlayerDescription);
        server.RegisterTool("save_read",
            "One of play in editor's save stores: `slot` (a slot's name) or none for the global store. Returns `exists`, `savedAt` (Unix seconds, 0 for never saved) and `values`, each `{key, kind, value}` (kind bool, int, float, text or floats) as save_write takes them. A dialogue plugin's flags are `flag.<name>` bools in the store the game gives it.",
            readSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Read(session, arguments, outResult, out outError)));

        SchemaBuilder writeSchema = new SchemaBuilder();
        _ = writeSchema.Str("slot", "a slot's name; none: the global store");
        _ = writeSchema.Str("player", PlayerDescription);
        _ = writeSchema.Boolean("clear", "empty the store's values first");
        _ = writeSchema.Arr("remove", "string", "keys to take out");
        _ = writeSchema.Arr("values", "object", "{key, kind, value} to set");
        server.RegisterTool("save_write",
            "Writes one of play in editor's save stores: `slot` (made when there is none) or none for the global store. `clear` (true) empties its values first; `remove` lists keys to take out; `values` sets each `{key, kind, value}` (kind bool, int, float, text or floats). Checked in full before anything is written, then saved with the current time, so the slot becomes the one saved last (Continue's). The player's bindings in the global store are kept. Refused while a Game tab plays: its run would write over it as it stops. The next play reads it.",
            writeSchema.Build(), ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Write(session, arguments, outResult, out outError)));

        SchemaBuilder deleteSchema = new SchemaBuilder();
        _ = deleteSchema.Str("slot", "the slot to delete");
        _ = deleteSchema.Str("player", "the player whose slot it is; without `slot`, every slot of that player");
        _ = deleteSchema.Boolean("all", "delete the whole saves folder");
        server.RegisterTool("save_delete",
            "Deletes one of play in editor's saves: `slot` (a slot's name, of `player` when given), `player` alone for every slot of that player, or `all` (true) for the whole saves folder (the global store, with the player's bindings, and every player's slots): a new game. Refused while a Game tab plays. Returns whether there was anything to delete.",
            deleteSchema.Build(), ToolAnnotations.Deletes,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Delete(session, arguments, outResult, out outError)));
    }

    private static bool List(ProjectSession session, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        string folder = session.Project!.PlaySavesFolder();
        if (!PlayerOf(arguments, out string player, out outError))
        {
            return false;
        }

        RunSaves saves = new RunSaves();

        // Reads only: nothing is written unless flushed.
        saves.Open(folder);
        if (!saves.SetPlayer(player))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"the player '{player}''s slots cannot be reached (see the log)");
            return false;
        }

        outResult.Set("folder", JsonValue.MakeString(folder));
        List<string> keys = [];
        saves.Players(keys);
        JsonValue players = JsonValue.MakeArray();
        foreach (string key in keys)
        {
            players.Add(JsonValue.MakeString(key));
        }

        outResult.Set("players", players);
        outResult.Set("player", JsonValue.MakeString(player));
        JsonValue global = JsonValue.MakeObject();
        global.Set("exists",
            JsonValue.MakeBool(FileSystem.FileExists(RunSaves.GlobalFile(folder))));
        global.Set("savedAt", JsonValue.MakeNumber(saves.Global.SavedAt));
        outResult.Set("global", global);
        List<string> names = [];
        saves.Slots(names);
        JsonValue slots = JsonValue.MakeArray();
        foreach (string name in names)
        {
            JsonValue slot = JsonValue.MakeObject();
            slot.Set("name", JsonValue.MakeString(name));
            slot.Set("savedAt", JsonValue.MakeNumber(saves.SlotTime(name)));
            slots.Add(slot);
        }

        outResult.Set("slots", slots);
        return true;
    }

    private static bool Read(ProjectSession session, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        if (!StoreFile(session.Project!.PlaySavesFolder(), arguments, out string file,
            out outError))
        {
            return false;
        }

        SaveFile store = new SaveFile();
        bool exists = FileSystem.FileExists(file);
        if (exists && !store.Read(file))
        {
            outError = string.Create(CultureInfo.InvariantCulture, $"could not read '{file}'");
            return false;
        }

        outResult.Set("exists", JsonValue.MakeBool(exists));
        outResult.Set("savedAt", JsonValue.MakeNumber(store.SavedAt));
        outResult.Set("values", ValuesJson(store.Values));
        return true;
    }

    private static bool Write(ProjectSession session, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        if (!CanWrite(session, out outError))
        {
            return false;
        }

        if (!StoreFile(session.Project!.PlaySavesFolder(), arguments, out string file,
            out outError))
        {
            return false;
        }

        SaveFile store = new SaveFile();
        if (!store.Open(file))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"could not read '{file}', nor move it aside");
            return false;
        }

        SaveValues values = store.Values;
        if (Flag(arguments, "clear"))
        {
            _ = values.Clear();
        }

        JsonValue? remove = arguments.Get("remove");
        if ((remove != null) && remove.IsArray)
        {
            for (int i = 0; i < remove.Count; i++)
            {
                _ = values.Remove(remove.At(i)?.AsString() ?? string.Empty);
            }
        }

        JsonValue? set = arguments.Get("values");
        if ((set != null) && set.IsArray)
        {
            for (int i = 0; i < set.Count; i++)
            {
                if (!SetValue(values, set.At(i), out string reason))
                {
                    outError = string.Create(CultureInfo.InvariantCulture,
                        $"{reason}. Nothing was written.");
                    return false;
                }
            }
        }

        // Saved now, so it is the store saved last.
        store.MarkChanged();
        if (!store.Flush(WallClock.UnixTime))
        {
            outError = string.Create(CultureInfo.InvariantCulture, $"could not write '{file}'");
            return false;
        }

        outResult.Set("file", JsonValue.MakeString(file));
        outResult.Set("savedAt", JsonValue.MakeNumber(store.SavedAt));
        outResult.Set("values", ValuesJson(store.Values));
        return true;
    }

    private static bool Delete(ProjectSession session, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        if (!CanWrite(session, out outError))
        {
            return false;
        }

        string folder = session.Project!.PlaySavesFolder();
        if (Flag(arguments, "all"))
        {
            bool had = FileSystem.DirectoryExists(folder);
            if (had && !FileSystem.RemoveDirectoryRecursive(folder))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"could not delete '{folder}'");
                return false;
            }

            outResult.Set("deleted", JsonValue.MakeBool(had));
            return true;
        }

        JsonValue? slot = arguments.Get("slot");
        if ((slot == null) || slot.IsNull)
        {
            if (!PlayerOf(arguments, out string player, out outError))
            {
                return false;
            }

            if (player.Length == 0)
            {
                outError = "give `slot` (a slot's name), `player` for every slot of a player, or `all` for the whole saves folder";
                return false;
            }

            string playerFolder = RunSaves.PlayerFolder(folder, player);
            bool hadPlayer = FileSystem.DirectoryExists(playerFolder);
            if (hadPlayer && !FileSystem.RemoveDirectoryRecursive(playerFolder))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"could not delete '{playerFolder}'");
                return false;
            }

            outResult.Set("deleted", JsonValue.MakeBool(hadPlayer));
            return true;
        }

        if (!StoreFile(folder, arguments, out string file, out outError))
        {
            return false;
        }

        // A missing file deletes "fine" in Core: there was nothing to delete.
        outResult.Set("deleted", JsonValue.MakeBool(FileSystem.FileExists(file)
            && FileSystem.DeleteFile(file)));
        return true;
    }

    private static bool Flag(JsonValue arguments, string name)
    {
        JsonValue? value = arguments.Get(name);
        return (value != null) && value.AsBool();
    }

    /// No project, or a Game tab playing: the reason a write is refused now.
    private static bool CanWrite(ProjectSession session, out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        if ((session.SavesInUse != null) && session.SavesInUse())
        {
            outError =
                "a Game tab is playing, and its run writes the saves as it stops: pie_stop first";
            return false;
        }

        return true;
    }

    /// The file of the store a call names: `slot` (a slot name) or none for the global store. The
    /// reason when the name is not a slot name.
    private static bool StoreFile(string folder, JsonValue arguments, out string outFile,
        out string outError)
    {
        outFile = string.Empty;
        outError = string.Empty;
        JsonValue? slot = arguments.Get("slot");
        if ((slot == null) || slot.IsNull || (slot.IsString && (slot.AsString().Length == 0)))
        {
            outFile = RunSaves.GlobalFile(folder);
            return true;
        }

        string name = slot.AsString();
        if (!RunSaves.IsSlotName(name))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"`slot` '{name}' is not a slot name (1 to 32 letters, digits, '-' and '_')");
            return false;
        }

        if (!PlayerOf(arguments, out string player, out outError))
        {
            return false;
        }

        outFile = RunSaves.SlotFile(
            (player.Length == 0) ? folder : RunSaves.PlayerFolder(folder, player), name);
        return true;
    }

    /// The `player` a call names (folded), empty for none; the reason when it breaks the key's rule.
    private static bool PlayerOf(JsonValue arguments, out string outPlayer, out string outError)
    {
        outPlayer = string.Empty;
        outError = string.Empty;
        JsonValue? player = arguments.Get("player");
        if ((player == null) || player.IsNull || (player.IsString && (player.AsString().Length == 0)))
        {
            return true;
        }

        string key = player.AsString();
        if (!RunSaves.IsSlotName(key))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"`player` '{key}' is not a player's key (1 to 32 letters, digits, '-' and '_')");
            return false;
        }

        outPlayer = RunSaves.FoldSlotName(key);
        return true;
    }

    private static JsonValue ValuesJson(SaveValues values)
    {
        JsonValue result = JsonValue.MakeArray();
        for (int i = 0; i < values.Count; i++)
        {
            SaveValues.Entry entry = values[i];
            JsonValue v = JsonValue.MakeObject();
            v.Set("key", JsonValue.MakeString(entry.Key));
            v.Set("kind", JsonValue.MakeString(KindNames[(int)entry.Kind]));
            switch (entry.Kind)
            {
                case SaveValueKind.Bool:
                    v.Set("value", JsonValue.MakeBool(entry.BoolValue));
                    break;
                case SaveValueKind.Int:
                    v.Set("value", JsonValue.MakeNumber(entry.IntValue));
                    break;
                case SaveValueKind.Float:
                    v.Set("value", JsonValue.MakeNumber(entry.FloatValue));
                    break;
                case SaveValueKind.Text:
                    v.Set("value", JsonValue.MakeString(entry.TextValue));
                    break;
                case SaveValueKind.Floats:
                {
                    JsonValue list = JsonValue.MakeArray();
                    foreach (float f in entry.FloatsValue)
                    {
                        list.Add(JsonValue.MakeNumber(f));
                    }

                    v.Set("value", list);
                    break;
                }

                default:
                    break;
            }

            result.Add(v);
        }

        return result;
    }

    /// Sets one `{key, kind, value}` in `values`; the reason when it is not one.
    private static bool SetValue(SaveValues values, JsonValue? entry, out string outReason)
    {
        outReason = string.Empty;
        string key = entry?.Get("key")?.AsString() ?? string.Empty;
        string kind = entry?.Get("kind")?.AsString() ?? string.Empty;
        JsonValue? value = entry?.Get("value");
        if (key.Length == 0)
        {
            outReason = "each of `values` needs a `key`";
            return false;
        }

        if (value != null)
        {
            if ((kind == "bool") && value.IsBool)
            {
                _ = values.SetBool(key, value.AsBool());
                return true;
            }

            if ((kind == "int") && value.IsNumber)
            {
                _ = values.SetInt(key, (int)value.AsNumber());
                return true;
            }

            if ((kind == "float") && value.IsNumber)
            {
                _ = values.SetFloat(key, (float)value.AsNumber());
                return true;
            }

            if ((kind == "text") && value.IsString)
            {
                _ = values.SetText(key, value.AsString());
                return true;
            }

            if ((kind == "floats") && value.IsArray)
            {
                List<float> list = [];
                for (int i = 0; i < value.Count; i++)
                {
                    list.Add((float)(value.At(i)?.AsNumber() ?? 0.0));
                }

                _ = values.SetFloats(key, System.Runtime.InteropServices.CollectionsMarshal
                    .AsSpan(list));
                return true;
            }
        }

        outReason = string.Create(CultureInfo.InvariantCulture,
            $"'{key}': `kind` is bool, int, float, text or floats, with a `value` of that kind");
        return false;
    }
}
