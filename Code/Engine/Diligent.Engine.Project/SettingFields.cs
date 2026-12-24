using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Runtime;
using Diligent.Settings;

namespace Diligent.Engine.Project;

/// What a setting field holds, which decides how it is shown, read and checked.
public enum SettingKind
{
    Text,

    /// A list of texts, set whole.
    TextList,

    /// An asset's guid; nil is unset.
    Asset,

    /// Assets' guids in order, set whole.
    AssetList,

    /// A uint within its Range.
    Count,

    Flag,

    /// An enum, by its cases' names.
    Choice,

    /// A float, within its Range when it has one.
    Number,

    /// A Float4 marked AsColor: red, green, blue and alpha, each 0 to 1.
    Color,
}

/// The setting fields of a type, read from its generated field accessors.
///
/// The Beef walked the type's reflection, with field OFFSETS and raw pointers. Here a type with a
/// [Setting] field has accessors generated for it ([Setting] is marked [NeedsAccessors]), each
/// carrying its field's attributes with their values, so the walk, the attributes and the reads
/// and writes need no reflection, and hold under NativeAOT.
public static class SettingFields
{
    /// The category of a setting that names none.
    public const string DefaultCategory = "General";

    /// The fields of `type` that carry a Setting and are of a kind a settings editor handles, in
    /// declaration order.
    public static void Of(Type type, List<FieldAccessor> outFields)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(outFields);

        foreach (FieldAccessor field in FieldAccessors.Of(type))
        {
            if ((Setting(field) != null) && KindOf(field, out _))
            {
                outFields.Add(field);
            }
        }
    }

    /// The field's Setting, or null.
    public static SettingAttribute? Setting(FieldAccessor field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Get<SettingAttribute>();
    }

    /// The short label the project's page sums the project up with this setting by; null when the
    /// page leaves it out.
    public static string? Summary(FieldAccessor field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Get<SettingSummaryAttribute>()?.Label;
    }

    /// The group a setting shows in: its Category, or General when it names none.
    public static string Category(FieldAccessor field) => Setting(field)?.Category ?? DefaultCategory;

    /// What the field holds; false for a type no settings editor handles.
    public static bool KindOf(FieldAccessor field, out SettingKind kind)
    {
        ArgumentNullException.ThrowIfNull(field);

        kind = SettingKind.Text;
        Type type = field.FieldType;
        SettingAttribute? setting = Setting(field);
        bool isAsset = setting?.AssetType != null;
        if (type == typeof(string))
        {
            kind = SettingKind.Text;
        }
        else if (type == typeof(List<string>))
        {
            kind = SettingKind.TextList;
        }
        else if ((type == typeof(Guid)) && isAsset)
        {
            kind = SettingKind.Asset;
        }
        else if ((type == typeof(List<Guid>)) && isAsset)
        {
            kind = SettingKind.AssetList;
        }
        else if (type == typeof(uint))
        {
            kind = SettingKind.Count;
        }
        else if (type == typeof(bool))
        {
            kind = SettingKind.Flag;
        }
        else if (type.IsEnum)
        {
            kind = SettingKind.Choice;
        }
        else if (type == typeof(float))
        {
            kind = SettingKind.Number;
        }
        else if ((type == typeof(Float4))
            && field.Has<AsColorAttribute>())
        {
            kind = SettingKind.Color;
        }
        else
        {
            return false;
        }

        return true;
    }

    /// The key a tool names the field by: its name with the first letter lowered ("DefaultSceneId"
    /// is "defaultSceneId").
    public static string Key(FieldAccessor field)
    {
        ArgumentNullException.ThrowIfNull(field);
        string name = field.Name;
        return (name.Length == 0)
            ? name
            : string.Concat(char.ToLowerInvariant(name[0]).ToString(), name.AsSpan(1));
    }

    /// A count's bounds: its Range, else every uint.
    public static void CountRange(FieldAccessor field, out uint least, out uint most)
    {
        ArgumentNullException.ThrowIfNull(field);

        least = 0;
        most = uint.MaxValue;
        RangeAttribute? range = field.Get<RangeAttribute>();
        if (range != null)
        {
            least = (uint)MathF.Max(range.Min, 0.0f);
            most = (uint)range.Max;
        }
    }

    /// A number's bounds: its Range; false when it has none.
    public static bool NumberRange(FieldAccessor field, out float least, out float most)
    {
        ArgumentNullException.ThrowIfNull(field);

        least = 0.0f;
        most = 0.0f;
        RangeAttribute? range = field.Get<RangeAttribute>();
        if (range == null)
        {
            return false;
        }

        least = range.Min;
        most = range.Max;
        return true;
    }

    /// A choice field's value.
    public static long ReadChoice(object record, FieldAccessor field)
    {
        ArgumentNullException.ThrowIfNull(field);
        object? value = field.GetBoxed(record);
        return (value == null)
            ? 0
            : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    public static void WriteChoice(object record, FieldAccessor field, long value)
    {
        ArgumentNullException.ThrowIfNull(field);
        _ = field.SetBoxed(record, Enum.ToObject(field.FieldType, value));
    }

    /// Every asset `record`'s settings name, with the setting's key: an asset setting's guid (nil
    /// when unset) and each of an asset list's.
    public static void ForEachAsset(object record, Action<string, Guid> visit)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(visit);

        List<FieldAccessor> fields = [];
        Of(record.GetType(), fields);
        foreach (FieldAccessor field in fields)
        {
            _ = KindOf(field, out SettingKind kind);
            string key = Key(field);
            if (kind == SettingKind.Asset)
            {
                visit(key, (Guid)(field.GetBoxed(record) ?? Guid.Empty));
            }
            else if (kind == SettingKind.AssetList)
            {
                if (field.GetBoxed(record) is List<Guid> ids)
                {
                    foreach (Guid id in ids)
                    {
                        visit(key, id);
                    }
                }
            }
        }
    }

    /// Every asset the settings of the plugins `host` loaded name, each with its plugin's id and
    /// the setting's key; unset (nil) ones are skipped. A plugin that is not loaded is skipped: its
    /// settings are bytes no type here reads. Export roots, asset_uses and project_health walk this
    /// beside the project's own, so an asset a plugin's setting names reaches all three.
    public static void ForEachPluginAsset(PluginHost? host, Action<string, string, Guid> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);
        if (host == null)
        {
            return;
        }

        foreach (string id in host.Loaded)
        {
            object? settings = host.Settings(id);
            if (settings == null)
            {
                continue;
            }

            ForEachAsset(settings, (key, named) =>
            {
                if (named != Guid.Empty)
                {
                    visit(id, key, named);
                }
            });
        }
    }

    /// A choice field's case names, comma separated: what a refusal lists.
    public static string ChoiceNames(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        StringBuilder names = new StringBuilder();
        foreach (string name in Enum.GetNames(type))
        {
            if (names.Length != 0)
            {
                _ = names.Append(", ");
            }

            _ = names.Append(name);
        }

        return names.ToString();
    }
}
