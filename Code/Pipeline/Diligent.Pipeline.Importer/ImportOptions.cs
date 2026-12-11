using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;

namespace Diligent.Pipeline.Importer;

/// Importer specific options, shown by the import window before the import runs.
///
/// A subclass declares its settings as reflected fields, each labelled by its [DisplayName] and
/// explained by its [Description], as an asset's properties are: the import window draws them with
/// the inspector's property editors ([VisibleWhen] showing one only while another holds), and an
/// agent sets them by label (asset_import's `options`). The base declares none: no settings and no
/// plan means no window, and the import runs on the drop.
///
/// THE SETTINGS ARE READ AND WRITTEN BY REFLECTION, which is what the feature is (open question
/// 6). The Beef walked raw member offsets; here it is FieldInfo's own GetValue and SetValue, and
/// the members that do it say so.
[Reflect]
public class ImportOptions : ISerializable
{
    /// The review dialog's per resource decisions, being an edited copy of what DescribeImport
    /// returned.
    ///
    /// Empty means import everything under its default name. An importer that supports review
    /// consults this at each creation site through the two accessors below; one that does not
    /// ignores it entirely.
    [Hidden]
    public ImportPlan Selection { get; } = new ImportPlan();

    /// Whether these options declare any setting (a window shows them).
    ///
    /// A METHOD where the Beef had a property, since the attribute that says this reflects goes on
    /// a method and not on a property.
    [RequiresUnreferencedCode("Walks the options' fields by reflection; see open question 6.")]
    public bool HasSettings()
    {
        List<FieldInfo> settings = [];
        GetSettings(settings);
        return settings.Count != 0;
    }

    /// What a setting is called: its [DisplayName], else its name.
    [RequiresUnreferencedCode("Reads [DisplayName] off a field; see open question 6.")]
    public static string SettingLabel(FieldInfo setting)
    {
        ArgumentNullException.ThrowIfNull(setting);

        DisplayNameAttribute? named = setting.GetCustomAttribute<DisplayNameAttribute>();
        return (named != null) ? named.Name : setting.Name;
    }

    /// The settings these options declare, appended: the shown fields (public, instance, not
    /// [Hidden]) of their type and its bases, a base's before its subclass's, each in declaration
    /// order.
    [RequiresUnreferencedCode("Walks the options' fields by reflection; see open question 6.")]
    public void GetSettings(List<FieldInfo> outSettings)
    {
        ArgumentNullException.ThrowIfNull(outSettings);

        List<Type> chain = [];
        for (Type? t = GetType(); (t != null) && (t != typeof(object)); t = t.BaseType)
        {
            chain.Insert(0, t);
        }

        foreach (Type t in chain)
        {
            foreach (FieldInfo field in t.GetFields(BindingFlags.Public | BindingFlags.Instance
                | BindingFlags.DeclaredOnly))
            {
                if (field.GetCustomAttribute<HiddenAttribute>() == null)
                {
                    outSettings.Add(field);
                }
            }
        }
    }

    /// The setting labelled `label`, case and spaces ignored ("generate collision" finds "Generate
    /// collision"); false when there is none.
    [RequiresUnreferencedCode("Walks the options' fields by reflection; see open question 6.")]
    public bool FindSetting(string label, out FieldInfo? outSetting)
    {
        outSetting = null;
        string wanted = Squeeze(label);
        List<FieldInfo> settings = [];
        GetSettings(settings);
        foreach (FieldInfo setting in settings)
        {
            if (Squeeze(SettingLabel(setting)) == wanted)
            {
                outSetting = setting;
                return true;
            }
        }

        return false;
    }

    /// The bool setting named `name` (its field's name), for a caller that reads or flips it (the
    /// import window's kind rows); null when the options have no bool setting of that name.
    ///
    /// The FIELD where the Beef handed back a `bool*` into the object: the caller reads and writes
    /// it with GetValue and SetValue, which is the only way a managed field is addressed.
    [RequiresUnreferencedCode("Walks the options' fields by reflection; see open question 6.")]
    public FieldInfo? FindBoolSetting(string name)
    {
        List<FieldInfo> settings = [];
        GetSettings(settings);
        foreach (FieldInfo setting in settings)
        {
            if ((setting.Name == name) && (setting.FieldType == typeof(bool)))
            {
                return setting;
            }
        }

        return null;
    }

    /// The settings as text, a line each, "Name=value": a flag true or false, a number, a choice by
    /// its case's name. An import records them beside what it made
    /// (ImportPaths.RecordImportSettings), so a reimport starts from them.
    [RequiresUnreferencedCode("Reads the options' fields by reflection; see open question 6.")]
    public string SettingsText()
    {
        StringBuilder text = new StringBuilder();
        List<FieldInfo> settings = [];
        GetSettings(settings);
        foreach (FieldInfo setting in settings)
        {
            Type type = setting.FieldType;
            string value;
            if (type == typeof(bool))
            {
                value = ((bool)setting.GetValue(this)!) ? "true" : "false";
            }
            else if (type == typeof(float))
            {
                value = ((float)setting.GetValue(this)!).ToString(CultureInfo.InvariantCulture);
            }
            else if (type.IsEnum)
            {
                string? name = Enum.GetName(type, setting.GetValue(this)!);
                if (name == null)
                {
                    // A value no case names.
                    continue;
                }

                value = name;
            }
            else
            {
                // Not a kind a setting is yet.
                continue;
            }

            _ = text.Append(setting.Name).Append('=').Append(value).Append('\n');
        }

        return text.ToString();
    }

    /// Takes settings from SettingsText's text. A line naming no setting, or a value that does not
    /// read, is skipped: what an older import recorded still applies as far as it goes.
    [RequiresUnreferencedCode("Writes the options' fields by reflection; see open question 6.")]
    public void ReadSettingsText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        List<FieldInfo> settings = [];
        GetSettings(settings);
        foreach (string line in text.Split('\n'))
        {
            int eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                continue;
            }

            string name = line[..eq];
            string value = line[(eq + 1)..];
            FieldInfo? setting = null;
            foreach (FieldInfo candidate in settings)
            {
                if (candidate.Name == name)
                {
                    setting = candidate;
                    break;
                }
            }

            if (setting == null)
            {
                continue;
            }

            Type type = setting.FieldType;
            if (type == typeof(bool))
            {
                if ((value == "true") || (value == "false"))
                {
                    setting.SetValue(this, value == "true");
                }
            }
            else if (type == typeof(float))
            {
                if (float.TryParse(value, CultureInfo.InvariantCulture, out float number))
                {
                    setting.SetValue(this, number);
                }
            }
            else if (type.IsEnum)
            {
                foreach (string caseName in Enum.GetNames(type))
                {
                    if (caseName == value)
                    {
                        setting.SetValue(this, Enum.Parse(type, caseName));
                        break;
                    }
                }
            }
        }
    }

    /// Takes `other`'s settings when it is the same type of options (the import window's "Use these
    /// for every ..."); false, changing nothing, when it is not. The plan's choices stay. A setting
    /// is a value (a bool, a number, a choice) copied as it is; one held by reference is left
    /// alone.
    [RequiresUnreferencedCode("Copies the options' fields by reflection; see open question 6.")]
    public bool CopySettingsFrom(ImportOptions? other)
    {
        if (ReferenceEquals(other, this))
        {
            return true;
        }

        if ((other == null) || (other.GetType() != GetType()))
        {
            return false;
        }

        List<FieldInfo> settings = [];
        GetSettings(settings);
        foreach (FieldInfo setting in settings)
        {
            if (setting.FieldType.IsValueType)
            {
                setting.SetValue(this, setting.GetValue(other));
            }
        }

        return true;
    }

    /// Whether the resource is checked. An UNMENTIONED resource is enabled: a selection that does
    /// not name something has no opinion about it, which is not the same as excluding it.
    public bool SelectionEnabled(ImportResourceKind kind, string sourceName)
    {
        ImportPlanEntry? entry = Selection.Find(kind, sourceName);
        return (entry == null) || entry.Enabled;
    }

    /// The part's own settings when the review set them (ImportPlanEntry.Settings), else null.
    public object? SelectionSettings(ImportResourceKind kind, string sourceName) =>
        Selection.Find(kind, sourceName)?.Settings;

    /// The user's target name for the resource, falling back to the importer's base name.
    public string SelectionName(ImportResourceKind kind, string sourceName)
    {
        ImportPlanEntry? entry = Selection.Find(kind, sourceName);
        return ((entry != null) && (entry.TargetName.Length != 0)) ? entry.TargetName : sourceName;
    }

    public virtual void Serialize(ISerializer ar)
    {
    }

    /// `text` lower cased without its spaces.
    private static string Squeeze(string text)
    {
        StringBuilder squeezed = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c != ' ')
            {
                _ = squeezed.Append(char.ToLowerInvariant(c));
            }
        }

        return squeezed.ToString();
    }
}
