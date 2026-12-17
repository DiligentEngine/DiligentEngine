using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Engine.Behavior;
using Diligent.GUI;
using static Diligent.GUI.Toolkit;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Scene;

// Rows of a scene settings block that reflection does not show, a source under its block's
// section while the scene is selected, registered by the block's type as inspector extras: the
// scene behavior block's level properties, its Level class's properties by their kinds, as a
// behaviour's are (BehaviorPropertyRows), each an override on the block while it differs. Every
// edit is the edit context's MutateSceneSettings: one undo step.

/// The scene behavior block's Level class properties: the class's tunables as rows, each an override
/// on the block while it differs from the class's default.
public sealed class LevelScriptSource : IPropertySource
{
    private readonly SceneEditContext m_edit;

    // Null in a host with no editor context: the Level class is then only what is bound.
    private readonly EditorContext? m_context;

    /// The scene script block's values at the last look.
    private readonly ShownState m_shown = new ShownState();

    private ulong m_signature;

    /// `edit` and `context` are borrowed and outlive it.
    public LevelScriptSource(SceneEditContext edit, EditorContext? context)
    {
        m_edit = edit;
        m_context = context;
        m_signature = Signature();
    }

    public override int ObjectCount => 1;

    /// Tells the grid when the level's class or values changed outside it (an undo, a cook): its
    /// rows when the class did, its values when only a value did.
    public void Refresh()
    {
        // Called every frame while the scene is selected: the grid hears of it only when a value
        // moved.
        bool moved = m_shown.Take(ar =>
            m_edit.FindSystemBySettingsType(typeof(SceneBehaviorSettings))?.SerializeSettings(ar));

        ulong signature = Signature();
        if (signature != m_signature)
        {
            m_signature = signature;
            NotifyPropertiesChanged();
        }
        else if (moved)
        {
            NotifyValuesChanged();
        }
    }

    public override void GetProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos)
    {
        BehaviorClass? type = Class();
        if (type == null)
        {
            return;
        }

        if (parent.Length == 0)
        {
            SceneBehaviorSettings? settings = Settings();
            BehaviorPropertyRows.Describe(type, (settings != null) ? [settings.Overrides] : [],
                outInfos);
            return;
        }

        BehaviorPropertyRows.ParseRow(parent, out string row, out int part);
        BehaviorPropertyDescriptor? property = BehaviorPropertyRows.Find(type, row);
        if ((property != null) && (part < 0))
        {
            BehaviorPropertyRows.Parts(property, outInfos);
        }
    }

    public override Variant GetValue(ReadOnlySpan<char> path, int objectIndex)
    {
        BehaviorClass? type = Class();
        SceneBehaviorSettings? settings = Settings();
        if ((type == null) || (settings == null))
        {
            return new Variant();
        }

        BehaviorPropertyRows.ParseRow(path, out string row, out int part);
        BehaviorPropertyDescriptor? property = BehaviorPropertyRows.Find(type, row);
        if (property == null)
        {
            return new Variant();
        }

        BehaviorPropertyOverride? over = settings.FindOverride(property.Hash);
        return BehaviorPropertyRows.ToGrid((over != null) ? over.Value : property.Default,
            property, part);
    }

    public override void BeginEdit(ReadOnlySpan<char> path)
    {
    }

    public override void PreviewEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
    }

    public override void CancelEdit(ReadOnlySpan<char> path)
    {
    }

    public override void CommitEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        BehaviorClass? type = Class();
        if (type == null)
        {
            return;
        }

        BehaviorPropertyRows.ParseRow(path, out string row, out int part);
        BehaviorPropertyDescriptor? property = BehaviorPropertyRows.Find(type, row);
        if (property == null)
        {
            return;
        }

        ulong hash = property.Hash;
        BehaviorValue fallback = property.Default;
        Variant value = write.Value;
        Mutate(settings =>
        {
            BehaviorPropertyOverride? over = settings.FindOverride(hash);
            settings.SetOverride(hash, BehaviorPropertyRows.FromGrid(
                (over != null) ? over.Value : fallback, property, part, value));
        });
    }

    public override bool EditList(ReadOnlySpan<char> path, ListEdit edit) => false;

    public override Variant GetDefault(ReadOnlySpan<char> path, int objectIndex)
    {
        BehaviorClass? type = Class();
        if (type == null)
        {
            return new Variant();
        }

        BehaviorPropertyRows.ParseRow(path, out string row, out int part);
        BehaviorPropertyDescriptor? property = BehaviorPropertyRows.Find(type, row);
        return (property != null)
            ? BehaviorPropertyRows.ToGrid(property.Default, property, part)
            : new Variant();
    }

    public override bool Revert(ReadOnlySpan<char> path)
    {
        BehaviorClass? type = Class();
        if (type == null)
        {
            return false;
        }

        BehaviorPropertyRows.ParseRow(path, out string row, out _);
        BehaviorPropertyDescriptor? property = BehaviorPropertyRows.Find(type, row);
        if (property == null)
        {
            return false;
        }

        ulong hash = property.Hash;
        Mutate(settings => settings.RemoveOverride(hash));
        return true;
    }

    public override string GetRevertText(ReadOnlySpan<char> path) =>
        "Revert to the class's default";

    public override string CopyValue(ReadOnlySpan<char> path) => string.Empty;

    public override bool PasteValue(ReadOnlySpan<char> path, ReadOnlySpan<char> text,
        out string reason)
    {
        reason = "A level property does not paste";
        return false;
    }

    // === The level ===

    private SceneBehaviorSettings? Settings() =>
        m_edit.FindSystemBySettingsType(typeof(SceneBehaviorSettings))?.Settings
            as SceneBehaviorSettings;

    // The Level class bound, through the editor's resources while the reference has not resolved.
    private BehaviorClass? Class()
    {
        SceneBehaviorSettings? settings = Settings();
        if (settings == null)
        {
            return null;
        }

        if (settings.BehaviorClass.Get != null)
        {
            return settings.BehaviorClass.Get;
        }

        if ((settings.BehaviorClass.Id == Guid.Empty) || (m_context?.Resources == null))
        {
            return null;
        }

        return m_context.Resources.Bind<BehaviorClass>(settings.BehaviorClass.Id).Get;
    }

    private ulong Signature()
    {
        SceneBehaviorSettings? settings = Settings();
        ulong hash = Mix(14695981039346656037UL,
            (settings != null) ? (ulong)settings.BehaviorClass.Id.GetHashCode() : 0);
        BehaviorClass? type = Class();
        hash = Mix(hash, (type != null) ? 1UL : 0UL);
        return ((type != null) && (settings != null))
            ? BehaviorPropertyRows.MixVisible(hash, type, settings.Overrides)
            : hash;
    }

    private static ulong Mix(ulong hash, ulong value) => (hash ^ value) * 1099511628211UL;

    private void Mutate(System.Action<SceneBehaviorSettings> mutate)
    {
        _ = m_edit.MutateSceneSettings(typeof(SceneBehaviorSettings), system =>
        {
            if (system.Settings is SceneBehaviorSettings settings)
            {
                mutate(settings);
            }
        });

        Refresh();
    }
}
