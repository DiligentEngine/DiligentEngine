using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Settings;

namespace Diligent.Editor.Mcp;

/// A record's [Setting] fields over MCP, read from its generated field accessors rather than spelled
/// out per tool:
/// the project's settings (project_info, project_settings_set) and an export preset (export_presets,
/// export_preset_set). A field is named by its key ("defaultSceneId"). The answer, the arguments'
/// schema, the check of given values and their write are each one function here, so the tools differ
/// only in their own rules (MSAA's levels, a preset's platform and config).
///
/// THE RECORD IS READ AND WRITTEN THROUGH ITS `FieldAccessor`s, as `SettingFields` finds them
/// (`GetBoxed`/`SetBoxed` where the Beef took a field's address off the record). A list field is the
/// record's own list, so a change edits it in place; the other kinds are set with the box the value
/// is.
public static class ReflectedFields
{
    /// The fields' values: an asset as {guid, path} (null when unset), a list as an array, a text as
    /// text, a flag as a bool, a choice by its case's name, a count or a number as a number, a
    /// colour as [r, g, b, a].
    [RequiresUnreferencedCode("Reads a settings record's fields by reflection.")]
    public static JsonValue ToJson(object record, IReadOnlyList<FieldAccessor> fields,
        ContentDatabase? db)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(fields);
        JsonValue json = JsonValue.MakeObject();
        foreach (FieldAccessor field in fields)
        {
            string key = SettingFields.Key(field);
            _ = SettingFields.KindOf(field, out SettingKind kind);
            object? value = field.GetBoxed(record);
            switch (kind)
            {
                case SettingKind.Asset:
                {
                    Guid id = (value is Guid guid) ? guid : Guid.Empty;
                    json.Set(key, (id != Guid.Empty) ? AssetJson(db, id) : JsonValue.MakeNull());
                    break;
                }

                case SettingKind.AssetList:
                {
                    JsonValue list = JsonValue.MakeArray();
                    foreach (Guid id in (List<Guid>)value!)
                    {
                        list.Add(AssetJson(db, id));
                    }

                    json.Set(key, list);
                    break;
                }

                case SettingKind.TextList:
                {
                    JsonValue list = JsonValue.MakeArray();
                    foreach (string text in (List<string>)value!)
                    {
                        list.Add(JsonValue.MakeString(text));
                    }

                    json.Set(key, list);
                    break;
                }

                case SettingKind.Text:
                    json.Set(key, JsonValue.MakeString((string?)value ?? string.Empty));
                    break;
                case SettingKind.Flag:
                    json.Set(key, JsonValue.MakeBool((value is bool flag) && flag));
                    break;
                case SettingKind.Choice:
                    json.Set(key, JsonValue.MakeString(value?.ToString() ?? string.Empty));
                    break;
                case SettingKind.Count:
                    json.Set(key, JsonValue.MakeNumber((value is uint count) ? count : 0));
                    break;
                case SettingKind.Number:
                    json.Set(key, JsonValue.MakeNumber((value is float number) ? number : 0.0f));
                    break;
                case SettingKind.Color:
                {
                    Float4 color = (value is Float4 channels) ? channels : default;
                    JsonValue list = JsonValue.MakeArray();
                    list.Add(JsonValue.MakeNumber(color.X));
                    list.Add(JsonValue.MakeNumber(color.Y));
                    list.Add(JsonValue.MakeNumber(color.Z));
                    list.Add(JsonValue.MakeNumber(color.W));
                    json.Set(key, list);
                    break;
                }

                default:
                    break;
            }
        }

        return json;
    }

    /// The asset types a setting's AssetType takes: when it names what assets cook to (the run
    /// behavior's BehaviorClass), every type `builders` make it from (a script's, a native
    /// behavior's), as the editor's reference picker reads it; otherwise, or with no builders, the
    /// type it names.
    [RequiresUnreferencedCode("Reads the builders' source asset types by reflection.")]
    public static void AcceptedAssetTypes(BuilderRegistry? builders, string named,
        List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        if (builders != null)
        {
            List<Type> assets = [];
            SceneReference.SourceAssetTypesForNamed(builders, named, assets);
            foreach (Type asset in assets)
            {
                outNames.Add(asset.Name);
            }
        }

        if (outNames.Count == 0)
        {
            outNames.Add(named);
        }
    }

    /// `names` for a sentence: "A", "A or B", "A, B or C".
    public static string AssetTypesText(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < names.Count; i++)
        {
            if (i > 0)
            {
                _ = text.Append((i + 1 == names.Count) ? " or " : ", ");
            }

            _ = text.Append(names[i]);
        }

        return text.ToString();
    }

    /// One argument per field, as reflection describes it; an asset setting's types as `builders`
    /// make what it names (AcceptedAssetTypes).
    [RequiresUnreferencedCode("Reads a settings record's fields by reflection.")]
    public static void AddToSchema(SchemaBuilder schema, IReadOnlyList<FieldAccessor> fields,
        BuilderRegistry? builders = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(fields);
        foreach (FieldAccessor field in fields)
        {
            string key = SettingFields.Key(field);
            _ = SettingFields.KindOf(field, out SettingKind kind);
            SettingAttribute setting = SettingFields.Setting(field)!;
            List<string> accepted = [];
            string acceptedText = string.Empty;
            if (setting.AssetType != null)
            {
                AcceptedAssetTypes(builders, setting.AssetType, accepted);
                acceptedText = AssetTypesText(accepted);
            }

            switch (kind)
            {
                case SettingKind.AssetList:
                    _ = schema.Arr(key, "string", string.Create(CultureInfo.InvariantCulture,
                        $"{setting.Label}: the guids of assets of type {acceptedText}, in order; the whole list, [] for none"));
                    break;
                case SettingKind.Asset:
                    _ = schema.Str(key, string.Create(CultureInfo.InvariantCulture,
                        $"{setting.Label}: the guid of an asset of type {acceptedText}; \"\" clears it ({setting.EmptyText})"));
                    break;
                case SettingKind.TextList:
                    _ = schema.Arr(key, "string", string.Create(CultureInfo.InvariantCulture,
                        $"{setting.Label}: the whole list, [] for none"));
                    break;
                case SettingKind.Text:
                    _ = schema.Str(key, setting.Label);
                    break;
                case SettingKind.Flag:
                    _ = schema.Boolean(key, setting.Label);
                    break;
                case SettingKind.Choice:
                    _ = schema.Enum(key, field.FieldType.GetEnumNames(), setting.Label);
                    break;
                case SettingKind.Count:
                {
                    SettingFields.CountRange(field, out uint least, out uint most);
                    _ = schema.Integer(key, (most == uint.MaxValue)
                        ? setting.Label
                        : string.Create(CultureInfo.InvariantCulture,
                            $"{setting.Label}: {least} to {most}"));
                    break;
                }

                case SettingKind.Number:
                {
                    _ = schema.Number(key,
                        SettingFields.NumberRange(field, out float least, out float most)
                            ? string.Create(CultureInfo.InvariantCulture,
                                $"{setting.Label}: {least} to {most}")
                            : setting.Label);
                    break;
                }

                case SettingKind.Color:
                    _ = schema.Arr(key, "number", string.Create(CultureInfo.InvariantCulture,
                        $"{setting.Label}: [r, g, b] or [r, g, b, a], each 0 to 1"));
                    break;
                default:
                    break;
            }
        }
    }

    /// The stored type name against the setting's short name ("SceneDocument").
    public static bool IsType(Instance instance, string shortName)
    {
        ArgumentNullException.ThrowIfNull(instance);
        string typeName = instance.TypeName;
        return (typeName == shortName)
            || (typeName.EndsWith(shortName, StringComparison.Ordinal)
                && (typeName.Length > shortName.Length)
                && (typeName[typeName.Length - shortName.Length - 1] == '.'));
    }

    /// Checks every argument that names one of `fields` against its kind: an asset must exist in
    /// `db` and be of the setting's type (an asset list's entries once each), a count within its
    /// range, a number within its range when it has one, a colour three or four channels of 0 to 1, a
    /// choice one of its cases, a flag a bool. The changes, or false with the refusal.
    [RequiresUnreferencedCode("Reads a settings record's fields by reflection.")]
    public static bool Check(JsonValue arguments, IReadOnlyList<FieldAccessor> fields,
        ContentDatabase? db, List<Change> outChanges, StringBuilder outError,
        BuilderRegistry? builders = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(outChanges);
        ArgumentNullException.ThrowIfNull(outError);
        foreach (FieldAccessor field in fields)
        {
            string key = SettingFields.Key(field);
            JsonValue? value = arguments.Get(key);
            if (value == null)
            {
                continue;
            }

            Change change = new Change(field);
            outChanges.Add(change);
            _ = SettingFields.KindOf(field, out SettingKind kind);
            change.Kind = kind;
            SettingAttribute setting = SettingFields.Setting(field)!;
            List<string> accepted = [];
            if (setting.AssetType != null)
            {
                AcceptedAssetTypes(builders, setting.AssetType, accepted);
            }

            switch (change.Kind)
            {
                case SettingKind.AssetList:
                    if (!value.IsArray)
                    {
                        _ = outError.Append(CultureInfo.InvariantCulture,
                            $"`{key}` takes an array of {AssetTypesText(accepted)} guids");
                        return false;
                    }

                    for (int i = 0; i < value.Count; i++)
                    {
                        if (!CheckAsset(db, $"{key}[{i}]", accepted,
                            value.At(i)?.AsString() ?? string.Empty, out Guid id, outError))
                        {
                            return false;
                        }

                        if (!change.Ids.Contains(id))
                        {
                            // Once each.
                            change.Ids.Add(id);
                        }
                    }

                    break;
                case SettingKind.Asset:
                {
                    string text = value.AsString();
                    if ((text.Length > 0)
                        && !CheckAsset(db, key, accepted, text, out Guid id, outError))
                    {
                        return false;
                    }

                    change.Id = (text.Length > 0) ? Guid.Parse(text) : Guid.Empty;
                    break;
                }

                case SettingKind.TextList:
                    if (!value.IsArray)
                    {
                        _ = outError.Append(CultureInfo.InvariantCulture,
                            $"`{key}` takes an array of texts");
                        return false;
                    }

                    for (int i = 0; i < value.Count; i++)
                    {
                        change.Texts.Add(value.At(i)?.AsString() ?? string.Empty);
                    }

                    break;
                case SettingKind.Text:
                    change.Text = value.AsString();
                    break;
                case SettingKind.Flag:
                    if (!value.IsBool)
                    {
                        _ = outError.Append(CultureInfo.InvariantCulture,
                            $"`{key}` takes true or false");
                        return false;
                    }

                    change.Flag = value.AsBool();
                    break;
                case SettingKind.Choice:
                {
                    // By a case's name only (an Enum.Parse would take a number too).
                    bool named = false;
                    string[] names = field.FieldType.GetEnumNames();
                    Array values = field.FieldType.GetEnumValuesAsUnderlyingType();
                    for (int i = 0; i < names.Length; i++)
                    {
                        if (value.IsString && (names[i] == value.AsString()))
                        {
                            named = true;
                            change.Choice = Convert.ToInt64(values.GetValue(i),
                                CultureInfo.InvariantCulture);
                        }
                    }

                    if (!named)
                    {
                        _ = outError.Append(CultureInfo.InvariantCulture,
                            $"`{key}` takes {SettingFields.ChoiceNames(field.FieldType)}");
                        return false;
                    }

                    break;
                }

                case SettingKind.Count:
                {
                    SettingFields.CountRange(field, out uint least, out uint most);
                    double number = value.AsNumber(-1.0);
                    if (!value.IsNumber || (number < least) || (number > most)
                        || (number != System.Math.Floor(number)))
                    {
                        _ = outError.Append((most == uint.MaxValue)
                            ? string.Create(CultureInfo.InvariantCulture,
                                $"`{key}` takes a count from {least}")
                            : string.Create(CultureInfo.InvariantCulture,
                                $"`{key}` takes {least} to {most}"));
                        return false;
                    }

                    change.Number = (uint)number;
                    break;
                }

                case SettingKind.Number:
                {
                    bool bounded = SettingFields.NumberRange(field, out float least, out float most);
                    double number = value.AsNumber(0.0);
                    if (!value.IsNumber || (bounded && ((number < least) || (number > most))))
                    {
                        _ = outError.Append(bounded
                            ? string.Create(CultureInfo.InvariantCulture,
                                $"`{key}` takes a number from {least} to {most}")
                            : string.Create(CultureInfo.InvariantCulture,
                                $"`{key}` takes a number"));
                        return false;
                    }

                    change.Real = (float)number;
                    break;
                }

                case SettingKind.Color:
                {
                    // Three channels: opaque.
                    float[] channels = [0.0f, 0.0f, 0.0f, 1.0f];
                    bool valid = value.IsArray && ((value.Count == 3) || (value.Count == 4));
                    for (int i = 0; valid && (i < value.Count); i++)
                    {
                        JsonValue? channel = value.At(i);
                        valid = (channel != null) && channel.IsNumber
                            && (channel.AsNumber(-1.0) >= 0.0) && (channel.AsNumber(-1.0) <= 1.0);
                        channels[i] = (float)(channel?.AsNumber(0.0) ?? 0.0);
                    }

                    if (!valid)
                    {
                        _ = outError.Append(CultureInfo.InvariantCulture,
                            $"`{key}` takes a colour as [r, g, b] or [r, g, b, a], each 0 to 1");
                        return false;
                    }

                    change.Color = new Float4(channels[0], channels[1], channels[2], channels[3]);
                    break;
                }

                default:
                    break;
            }
        }

        return true;
    }

    /// Writes checked changes into `record`.
    [RequiresUnreferencedCode("Writes a settings record's fields by reflection.")]
    public static void Apply(object record, IReadOnlyList<Change> changes)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(changes);
        foreach (Change change in changes)
        {
            FieldAccessor field = change.Field;
            switch (change.Kind)
            {
                case SettingKind.AssetList:
                {
                    List<Guid> ids = (List<Guid>)field.GetBoxed(record)!;
                    ids.Clear();
                    ids.AddRange(change.Ids);
                    break;
                }

                case SettingKind.Asset:
                    _ = field.SetBoxed(record, change.Id);
                    break;
                case SettingKind.TextList:
                {
                    List<string> texts = (List<string>)field.GetBoxed(record)!;
                    texts.Clear();
                    texts.AddRange(change.Texts);
                    break;
                }

                case SettingKind.Text:
                    _ = field.SetBoxed(record, change.Text);
                    break;
                case SettingKind.Flag:
                    _ = field.SetBoxed(record, change.Flag);
                    break;
                case SettingKind.Choice:
                    SettingFields.WriteChoice(record, field, change.Choice);
                    break;
                case SettingKind.Count:
                    _ = field.SetBoxed(record, change.Number);
                    break;
                case SettingKind.Number:
                    _ = field.SetBoxed(record, change.Real);
                    break;
                case SettingKind.Color:
                    _ = field.SetBoxed(record, change.Color);
                    break;
                default:
                    break;
            }
        }
    }

    /// An asset a field names, as {guid, path}; the path is null when the guid names nothing (or
    /// there is no database to look in).
    private static JsonValue AssetJson(ContentDatabase? db, Guid id)
    {
        Instance? instance = db?.GetInstance(id);
        JsonValue entry = JsonValue.MakeObject();
        entry.Set("guid", McpTools.GuidToJson(id));
        entry.Set("path", (instance != null)
            ? JsonValue.MakeString(instance.GetPath())
            : JsonValue.MakeNull());
        return entry;
    }

    /// One guid naming an asset of the setting's type in `db`; the refusal, naming `place`, appended
    /// to outError when it does not.
    private static bool CheckAsset(ContentDatabase? db, string place, List<string> accepted,
        string text, out Guid id, StringBuilder outError)
    {
        id = Guid.Empty;
        if (!Guid.TryParse(text, out id))
        {
            _ = outError.Append(CultureInfo.InvariantCulture,
                $"`{place}`: '{text}' is not a valid guid");
            return false;
        }

        Instance? instance = db?.GetInstance(id);
        if (instance == null)
        {
            _ = outError.Append(CultureInfo.InvariantCulture,
                $"`{place}`: no asset with guid {text} in the project");
            return false;
        }

        foreach (string type in accepted)
        {
            if (IsType(instance, type))
            {
                return true;
            }
        }

        _ = outError.Append(CultureInfo.InvariantCulture,
            $"`{place}` takes an asset of type {AssetTypesText(accepted)}; '{instance.Name}' is of type {instance.TypeName}");
        return false;
    }

    /// One given value, checked and held until every one is: a refusal leaves the record as it was.
    public sealed class Change
    {
        public Change(FieldAccessor field) => Field = field;

        public FieldAccessor Field { get; }

        public SettingKind Kind { get; set; }

        public Guid Id { get; set; }

        /// An asset list's whole list.
        public List<Guid> Ids { get; } = [];

        /// A text list's whole list.
        public List<string> Texts { get; } = [];

        public string Text { get; set; } = string.Empty;

        public bool Flag { get; set; }

        public long Choice { get; set; }

        public uint Number { get; set; }

        public float Real { get; set; }

        public Float4 Color { get; set; }
    }
}
