using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Engine.Behavior;
using Diligent.Engine.Physics;
using Diligent.Physics;
using Diligent.GUI;
using static Diligent.GUI.Toolkit;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Scene;

// Rows of a scene settings block that reflection does not show, each a source under its block's
// section while the scene is selected, registered by the block's type as inspector extras:
//   - the physics block's collision groups: a list of groups, each its name, and beside it a grid
//     of which pairs collide (`matrix`, the CollisionMatrixEditor's, read and written through each
//     group's hidden `collides`). A pair collides both ways or neither, so a toggle writes both; a
//     new group collides with every group; only the last group is removed, as a body keeps its
//     group by index (removing another renumbers the ones after it, a remap of every body this does
//     not make). A scene without groups shows one, Default.
//   - the scene behavior block's level properties: its Level class's properties by their kinds, as
//     a behaviour's are (BehaviorPropertyRows), each an override on the block while it differs.
// Every edit is the edit context's MutateSceneSettings: one undo step.
public sealed class CollisionGroupsSource : IPropertySource
{
    private const string GroupsName = "groups";
    private const uint EveryGroup = 0xFFFFFFFF;

    private readonly SceneEditContext m_edit;

    /// The physics block's values at the last look.
    private readonly ShownState m_shown = new ShownState();

    private ulong m_signature;

    /// `edit` is borrowed and outlives it.
    public CollisionGroupsSource(SceneEditContext edit)
    {
        m_edit = edit;
        m_signature = Signature();
    }

    public override int ObjectCount => 1;

    /// Tells the grid when the groups changed outside it (an undo): their rows when a group came,
    /// went or was renamed, their values when only a mask did.
    public void Refresh()
    {
        // Called every frame while the scene is selected: the grid hears of it only when a value
        // moved.
        bool moved = m_shown.Take(ar => WriteBlock(m_edit, typeof(PhysicsSceneSettings), ar));
        ulong signature = Signature();
        if (signature != m_signature)
        {
            m_signature = signature;

            // The group rows and the matrix's names are the groups'.
            NotifyPropertiesChanged();
        }
        else if (moved)
        {
            NotifyValuesChanged();
        }
    }

    public override void GetProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(outInfos);

        int count = Count();
        if (count == 0)
        {
            return;
        }

        if (parent.Length == 0)
        {
            outInfos.Add(new PropertyInfo
            {
                Name = GroupsName,
                DisplayName = "Collision Groups",
                Description = "A body's group is its index here; a pair of groups collides both "
                    + "ways or neither.",
                Kind = PropertyKind.List,
                ListOps = PropertyListAdd | PropertyListRemove,
                MaxCount = PhysicsWorldSettings.CollisionGroupCount,
            });

            // Which pairs collide, a grid of the groups (the old editor's matrix).
            outInfos.Add(new PropertyInfo
            {
                Name = "matrix",
                DisplayName = "Collides",
                Description = "Where a group's row and another's column meet: whether the two "
                    + "collide (both ways).",
                Kind = PropertyKind.Group,
                Hint = CollisionMatrixEditor.Hint,
            });

            return;
        }

        Place place = Parse(parent);
        if (place.List)
        {
            for (int i = 0; i < count; i++)
            {
                outInfos.Add(new PropertyInfo
                {
                    Name = i.ToString(CultureInfo.InvariantCulture),
                    DisplayName = $"{i}: {NameOf(i)}",
                    Kind = PropertyKind.Group,
                });
            }

            return;
        }

        if ((place.Group < 0) || (place.Group >= count) || (place.Row.Length > 0))
        {
            return;
        }

        // A group's row: its name (which pairs collide is the matrix's grid, read and written
        // through each group's `collides`, a hidden row).
        outInfos.Add(new PropertyInfo
        {
            Name = "name",
            DisplayName = "Name",
            Kind = PropertyKind.String,
        });
    }

    public override Variant GetValue(ReadOnlySpan<char> path, int objectIndex)
    {
        Place place = Parse(path);
        if (place.List || path.SequenceEqual("matrix"))
        {
            return new Variant((long)Count());
        }

        if ((place.Group < 0) || (place.Group >= Count()))
        {
            return new Variant();
        }

        switch (place.Row)
        {
            case "name":
                return new Variant(NameOf(place.Group));

            case "collides":
            {
                ulong shown = (Count() >= 32) ? EveryGroup : ((1UL << Count()) - 1);
                return new Variant((long)(MaskOf(place.Group) & shown));
            }

            default:
                return new Variant();
        }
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
        Place place = Parse(path);
        if ((place.Group < 0) || (place.Group >= Count()))
        {
            return;
        }

        int group = place.Group;
        switch (place.Row)
        {
            case "name":
            {
                string name = write.Value.AsString.Trim();
                Mutate(settings =>
                {
                    if (group < settings.GroupNames.Count)
                    {
                        settings.GroupNames[group] = name;
                    }
                });

                break;
            }

            case "collides":
            {
                ulong value = (ulong)write.Value.AsInt;
                ulong mask = write.Mask;
                Mutate(settings =>
                {
                    for (int other = 0; other < settings.GroupCollides.Count; other++)
                    {
                        if ((mask & (1UL << other)) == 0)
                        {
                            continue;
                        }

                        // Both ways: the pair's two rows.
                        if ((value & (1UL << other)) != 0)
                        {
                            settings.GroupCollides[group] |= 1u << other;
                            settings.GroupCollides[other] |= 1u << group;
                        }
                        else
                        {
                            settings.GroupCollides[group] &= ~(1u << other);
                            settings.GroupCollides[other] &= ~(1u << group);
                        }
                    }
                });

                break;
            }

            default:
                break;
        }
    }

    public override bool EditList(ReadOnlySpan<char> path, ListEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        if (!Parse(path).List)
        {
            return false;
        }

        int count = Count();
        switch (edit.Kind)
        {
            case ListEdit.ListOp.Insert:
                // At the end whatever the place asked: a body's group is its index.
                if (count >= PhysicsWorldSettings.CollisionGroupCount)
                {
                    return false;
                }

                Mutate(settings =>
                {
                    settings.GroupNames.Add($"Group {count}");
                    settings.GroupCollides.Add(EveryGroup);
                    for (int i = 0; i < settings.GroupCollides.Count; i++)
                    {
                        // Every group collides with the new one.
                        settings.GroupCollides[i] |= 1u << count;
                    }
                });

                return true;

            case ListEdit.ListOp.Remove:
                if ((count <= 1) || ((edit.Index + 1) != count))
                {
                    // Only the last: the others keep their bodies' indices.
                    return false;
                }

                Mutate(settings =>
                {
                    int last = count - 1;
                    settings.GroupNames.RemoveAt(last);
                    settings.GroupCollides.RemoveAt(last);
                    for (int i = 0; i < settings.GroupCollides.Count; i++)
                    {
                        // A group added there later collides with everything.
                        settings.GroupCollides[i] |= 1u << last;
                    }
                });

                return true;

            default:
                return false;
        }
    }

    public override Variant GetDefault(ReadOnlySpan<char> path, int objectIndex) => new Variant();

    public override bool Revert(ReadOnlySpan<char> path) => false;

    public override string GetRevertText(ReadOnlySpan<char> path) => string.Empty;

    public override string CopyValue(ReadOnlySpan<char> path) => string.Empty;

    public override bool PasteValue(ReadOnlySpan<char> path, ReadOnlySpan<char> text,
        out string reason)
    {
        reason = "A collision group does not paste";
        return false;
    }

    // The settings block of `type`, as the scene serializes it (nothing when the scene has none).
    private static void WriteBlock(SceneEditContext edit, Type type, ISerializer ar) =>
        edit.FindSystemBySettingsType(type)?.SerializeSettings(ar);

    private static Place Parse(ReadOnlySpan<char> path)
    {
        Place place = new Place();
        if (!path.StartsWith(GroupsName, StringComparison.Ordinal))
        {
            return place;
        }

        ReadOnlySpan<char> rest = path[GroupsName.Length..];
        if (rest.Length == 0)
        {
            place.List = true;
            return place;
        }

        if (rest[0] != '.')
        {
            return place;
        }

        rest = rest[1..];

        int at = 0;
        int index = 0;
        while ((at < rest.Length) && char.IsAsciiDigit(rest[at]))
        {
            index = (index * 10) + (rest[at++] - '0');
        }

        if (at == 0)
        {
            return place;
        }

        place.Group = index;
        if ((at + 1) < rest.Length)
        {
            place.Row = new string(rest[(at + 1)..]);
        }

        return place;
    }

    // === The groups ===

    private PhysicsSceneSettings? Settings() =>
        m_edit.FindSystemBySettingsType(typeof(PhysicsSceneSettings))?.Settings
            as PhysicsSceneSettings;

    // At least one: a scene without groups has Default, colliding with everything.
    private int Count()
    {
        PhysicsSceneSettings? settings = Settings();
        return (settings != null) ? System.Math.Max(1, settings.GroupNames.Count) : 0;
    }

    private string NameOf(int group)
    {
        PhysicsSceneSettings? settings = Settings();
        if ((settings != null) && (group < settings.GroupNames.Count)
            && (settings.GroupNames[group].Length > 0))
        {
            return settings.GroupNames[group];
        }

        return (group == 0) ? "Default" : $"Group {group}";
    }

    // A group without a mask of its own collides with everything.
    private uint MaskOf(int group)
    {
        PhysicsSceneSettings? settings = Settings();
        return ((settings != null) && (group < settings.GroupCollides.Count))
            ? settings.GroupCollides[group]
            : EveryGroup;
    }

    private ulong Signature()
    {
        int count = Count();
        ulong hash = Mix(14695981039346656037UL, (ulong)count);
        for (int i = 0; i < count; i++)
        {
            hash = Mix(hash, (ulong)NameOf(i).GetHashCode(StringComparison.Ordinal));
        }

        return hash;
    }

    private static ulong Mix(ulong hash, ulong value) => (hash ^ value) * 1099511628211UL;

    // One undo step: every group named and masked first, so an edit never leaves a row without its
    // own.
    private void Mutate(System.Action<PhysicsSceneSettings> mutate)
    {
        int count = Count();
        List<string> names = [];
        List<uint> masks = [];
        for (int i = 0; i < count; i++)
        {
            names.Add(NameOf(i));
            masks.Add(MaskOf(i));
        }

        _ = m_edit.MutateSceneSettings(typeof(PhysicsSceneSettings), system =>
        {
            if (system.Settings is not PhysicsSceneSettings settings)
            {
                return;
            }

            settings.GroupNames.Clear();
            settings.GroupNames.AddRange(names);
            settings.GroupCollides.Clear();
            settings.GroupCollides.AddRange(masks);
            mutate(settings);
        });

        Refresh();
    }

    // A path's group (-1: none) and row ("name", "collides"; empty: the group itself).
    private struct Place
    {
        public bool List;
        public int Group = -1;
        public string Row = string.Empty;

        public Place()
        {
        }
    }
}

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
            BehaviorPropertyRows.Describe(type, outInfos);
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
            property.Kind, part);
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
        BehaviorValueKind kind = property.Kind;
        BehaviorValue fallback = property.Default;
        Variant value = write.Value;
        Mutate(settings =>
        {
            BehaviorPropertyOverride? over = settings.FindOverride(hash);
            settings.SetOverride(hash, BehaviorPropertyRows.FromGrid(
                (over != null) ? over.Value : fallback, kind, part, value));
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
            ? BehaviorPropertyRows.ToGrid(property.Default, property.Kind, part)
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
        return Mix(hash, (Class() != null) ? 1UL : 0UL);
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
