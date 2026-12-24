using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;

namespace Diligent.Pipeline.Importer;

/// One setting of an import's options: its field, and the object holding it (the options
/// themselves, or settings something else added to them, ImportOptions.AddSettings). Default: none.
///
/// GetValue and SetValue where the Beef handed out the setting's address: a managed field is
/// addressed through its FieldInfo.
public readonly struct ImportSetting
{
    public ImportSetting(object owner, FieldInfo field)
    {
        Owner = owner;
        Field = field;
    }

    public object Owner { get; }

    public FieldInfo Field { get; }

    public bool IsValid => Owner != null;

    public string Name => Field.Name;

    /// The setting's value, read from its owner.
    public object? GetValue() => Field.GetValue(Owner);

    /// Writes `value` to the setting in its owner.
    public void SetValue(object? value) => Field.SetValue(Owner, value);
}

/// Importer specific options, shown by the import window before the import runs.
///
/// A subclass declares its settings as reflected fields, each labelled by its [DisplayName] and
/// explained by its [Description], as an asset's properties are: the import window draws them with
/// the inspector's property editors ([VisibleWhen] showing one only while another holds), and an
/// agent sets them by label (asset_import's `options`). The base declares none: no settings and no
/// plan means no window, and the import runs on the drop. Others may add settings of their own
/// beside the importer's (AddSettings: a plugin's part of a model import), each a reflected object
/// under an id; a setting's name is unique across them all.
///
/// THE SETTINGS ARE READ AND WRITTEN BY REFLECTION, which is what the feature is (open question
/// 6). The Beef walked raw member offsets; here it is FieldInfo's own GetValue and SetValue, and
/// the members that do it say so.
[Reflect]
public class ImportOptions : ISerializable
{
    /// Settings added beside the importer's, under the id of what added them.
    ///
    /// A PLAIN REFERENCE to the settings where the Beef held a RefCounted, as a part's settings
    /// are (ImportPlanEntry.Settings).
    public sealed class AddedSettings
    {
        public string Id = string.Empty;

        public object? Settings;
    }

    private readonly List<AddedSettings> m_added = [];

    /// Lines ReadSettingsText found no setting for, written back by SettingsText.
    private string m_unread = string.Empty;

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
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ImportOptions.GetSettings, which reflects; see open question 6.")]
    public bool HasSettings()
    {
        List<ImportSetting> settings = [];
        GetSettings(settings);
        return settings.Count != 0;
    }

    /// What a setting is called: its [DisplayName], else its name.
    public static string SettingLabel(FieldInfo setting)
    {
        ArgumentNullException.ThrowIfNull(setting);

        DisplayNameAttribute? named = setting.GetCustomAttribute<DisplayNameAttribute>();
        return (named != null) ? named.Name : setting.Name;
    }

    /// Adds `settings` (a reflected object, shared) under `id`, replacing any added under it
    /// before.
    public void AddSettings(string id, object? settings)
    {
        foreach (AddedSettings added in m_added)
        {
            if (added.Id == id)
            {
                added.Settings = settings;
                return;
            }
        }

        m_added.Add(new AddedSettings
        {
            Id = id,
            Settings = settings,
        });
    }

    /// The settings added under `id`, or null.
    public object? Added(string id)
    {
        foreach (AddedSettings added in m_added)
        {
            if (added.Id == id)
            {
                return added.Settings;
            }
        }

        return null;
    }

    /// Every set of added settings, in the order they were added.
    public IReadOnlyList<AddedSettings> AllAdded => m_added;

    /// The settings these options declare, then those added to them, appended: the shown fields
    /// (public, instance, not [Hidden]) of each object's type and its bases, a base's before its
    /// subclass's, each in declaration order.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ImportOptions.AppendSettings, which reflects; see open question 6.")]
    public void GetSettings(List<ImportSetting> outSettings)
    {
        ArgumentNullException.ThrowIfNull(outSettings);

        AppendSettings(this, outSettings);
        foreach (AddedSettings added in m_added)
        {
            if (added.Settings != null)
            {
                AppendSettings(added.Settings, outSettings);
            }
        }
    }

    // The settings of `owner`'s type and its bases, base first, appended.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches Type.GetFields, which reflects; see open question 6.")]
    private static void AppendSettings(object owner, List<ImportSetting> outSettings)
    {
        List<Type> chain = [];
        for (Type? t = owner.GetType(); (t != null) && (t != typeof(object)); t = t.BaseType)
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
                    outSettings.Add(new ImportSetting(owner, field));
                }
            }
        }
    }

    /// The setting labelled `label`, case and spaces ignored ("generate collision" finds "Generate
    /// collision"); false when there is none.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ImportOptions.GetSettings, which reflects; see open question 6.")]
    public bool FindSetting(string label, out ImportSetting outSetting)
    {
        List<ImportSetting> settings = [];
        GetSettings(settings);
        return FindLabelled(settings, label, out outSetting);
    }

    /// The settings of a part's own settings object (IFileImporter.PartSettings), as the import
    /// window draws them.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ImportOptions.AppendSettings, which reflects; see open question 6.")]
    public static void SettingsOf(object owner, List<ImportSetting> outSettings)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(outSettings);

        AppendSettings(owner, outSettings);
    }

    /// The one of `settings` labelled `label`, case and spaces ignored; false when there is none.
    public static bool FindLabelled(List<ImportSetting> settings, string label,
        out ImportSetting outSetting)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(label);

        outSetting = default;
        string wanted = Squeeze(label);
        foreach (ImportSetting setting in settings)
        {
            if (Squeeze(SettingLabel(setting.Field)) == wanted)
            {
                outSetting = setting;
                return true;
            }
        }

        return false;
    }

    /// The setting named `name` (its field's name, as SettingsText writes it); false when there is
    /// none.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ImportOptions.GetSettings, which reflects; see open question 6.")]
    public bool FindSettingNamed(string name, out ImportSetting outSetting)
    {
        outSetting = default;
        List<ImportSetting> settings = [];
        GetSettings(settings);
        foreach (ImportSetting setting in settings)
        {
            if (setting.Name == name)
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
    /// The SETTING where the Beef handed back a `bool*` into the object that holds it: the caller
    /// reads and writes it with GetValue and SetValue, which is the only way a managed field is
    /// addressed.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ImportOptions.FindSettingNamed, which reflects; see open question 6.")]
    public ImportSetting? FindBoolSetting(string name)
    {
        if (!FindSettingNamed(name, out ImportSetting setting)
            || (setting.Field.FieldType != typeof(bool)))
        {
            return null;
        }

        return setting;
    }

    /// The settings as text, a line each, "Name=value": a flag true or false, a number, a choice by
    /// its case's name. An import records them beside what it made
    /// (ImportPaths.RecordImportSettings), so a reimport starts from them. Lines read that named no
    /// setting here (one added by a plugin the project has turned off) are written back as they
    /// were, so they apply again when it is on.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ImportOptions.GetSettings, which reflects; see open question 6.")]
    public string SettingsText()
    {
        StringBuilder text = new StringBuilder();
        List<ImportSetting> settings = [];
        GetSettings(settings);
        foreach (ImportSetting setting in settings)
        {
            Type type = setting.Field.FieldType;
            string value;
            if (type == typeof(bool))
            {
                value = ((bool)setting.GetValue()!) ? "true" : "false";
            }
            else if (type == typeof(float))
            {
                value = ((float)setting.GetValue()!).ToString(CultureInfo.InvariantCulture);
            }
            else if (type.IsEnum)
            {
                string? name = Enum.GetName(type, setting.GetValue()!);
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

        _ = text.Append(m_unread);
        return text.ToString();
    }

    /// Takes settings from SettingsText's text. A value that does not read is skipped: what an
    /// older import recorded still applies as far as it goes. A line naming no setting is kept for
    /// SettingsText to write back.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ImportOptions.GetSettings, which reflects; see open question 6.")]
    public void ReadSettingsText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        StringBuilder unread = new StringBuilder();
        List<ImportSetting> settings = [];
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
            ImportSetting setting = default;
            foreach (ImportSetting candidate in settings)
            {
                if (candidate.Name == name)
                {
                    setting = candidate;
                    break;
                }
            }

            if (!setting.IsValid)
            {
                _ = unread.Append(line).Append('\n');
                continue;
            }

            Type type = setting.Field.FieldType;
            if (type == typeof(bool))
            {
                if ((value == "true") || (value == "false"))
                {
                    setting.SetValue(value == "true");
                }
            }
            else if (type == typeof(float))
            {
                if (float.TryParse(value, CultureInfo.InvariantCulture, out float number))
                {
                    setting.SetValue(number);
                }
            }
            else if (type.IsEnum)
            {
                foreach (string caseName in Enum.GetNames(type))
                {
                    if (caseName == value)
                    {
                        setting.SetValue(Enum.Parse(type, caseName));
                        break;
                    }
                }
            }
        }

        m_unread = unread.ToString();
    }

    /// Takes `other`'s settings when it is the same type of options (the import window's "Use these
    /// for every ..."), with those added to both under one id; false, changing nothing, when it is
    /// not. The plan's choices stay. A setting is a value (a bool, a number, a choice) copied as it
    /// is; one held by reference is left alone.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ImportOptions.CopyValues, which reflects; see open question 6.")]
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

        CopyValues(other, this);
        foreach (AddedSettings added in m_added)
        {
            object? from = other.Added(added.Id);
            if ((from != null) && (added.Settings != null)
                && (from.GetType() == added.Settings.GetType()))
            {
                CopyValues(from, added.Settings);
            }
        }

        m_unread = other.m_unread;
        return true;
    }

    // Every setting of `from` that is a value into `to`, an object of the same type.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ImportOptions.AppendSettings, which reflects; see open question 6.")]
    private static void CopyValues(object from, object to)
    {
        List<ImportSetting> settings = [];
        AppendSettings(to, settings);
        foreach (ImportSetting setting in settings)
        {
            if (setting.Field.FieldType.IsValueType)
            {
                setting.SetValue(setting.Field.GetValue(from));
            }
        }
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
