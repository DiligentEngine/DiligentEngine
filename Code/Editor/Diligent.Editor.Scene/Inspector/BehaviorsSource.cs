using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Diligent.Resource;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Engine.Behavior;
using Diligent.GUI;
using Diligent.Scenes;
using static Diligent.GUI.Toolkit;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Scene;

// A behavior component's behaviours as a property source, under its header in the inspector:
// reflection does not show them (a behaviour's properties are its class's tunables, as the asset
// records them), so this source does. A list of behaviours, each its class (an asset slot taking
// behaviour classes), Enabled, its update interval and its class's properties by their kinds (a
// vector its three parts, an entity a slot over the scene, an asset a slot of its type); a property
// differs from its class's default while the behaviour overrides it, and a revert drops the
// override. Every edit is each entity's component mutated (ComponentTarget), grouped: one undo step
// for the selection. A behaviour whose asset is not cooked says so in its name; one with no class
// shows only its own rows.
public sealed class BehaviorsSource : IPropertySource
{
    private const string ListName = "behaviors";

    private readonly SceneEditContext m_edit;

    // Null in a host with no editor context: a behaviour's class is then only what it has bound.
    private readonly EditorContext? m_context;

    private readonly List<Guid> m_entities = [];

    /// The components' values at the last look.
    private readonly ShownState m_shown = new ShownState();

    private ulong m_signature;
    private ulong m_groups;

    /// The behaviours of `entities`' behavior components; `edit` and `context` are borrowed and
    /// outlive it.
    public BehaviorsSource(SceneEditContext edit, EditorContext? context,
        ReadOnlySpan<Guid> entities)
    {
        m_edit = edit;
        m_context = context;
        foreach (Guid id in entities)
        {
            m_entities.Add(id);
        }

        m_signature = Signature();
    }

    public override int ObjectCount => m_entities.Count;

    /// Tells the grid when the behaviours changed outside it (an undo, a pick elsewhere): their
    /// rows when the behaviours or their classes did, their values when only a value did.
    public void Refresh()
    {
        // Called every frame while the entities are selected: the grid hears of it only when the
        // components' values moved.
        bool moved = m_shown.Take(ar =>
        {
            for (int o = 0; o < m_entities.Count; o++)
            {
                if (Component(o) is BehaviorComponent component)
                {
                    component.Serialize(ar);
                }
            }
        });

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

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches BehaviorPropertyRows.Describe, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void GetProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(outInfos);

        if (parent.Length == 0)
        {
            outInfos.Add(new PropertyInfo
            {
                Name = ListName,
                DisplayName = "Behaviors",
                Kind = PropertyKind.List,
                ListOps = PropertyListAdd | PropertyListRemove | PropertyListMove,
            });

            return;
        }

        Where place = Parse(parent);
        List<AttachedBehavior>? first = BehaviorsOf(0);
        if (place.List)
        {
            int count = BehaviorCount();
            for (int i = 0; i < count; i++)
            {
                AttachedBehavior behavior = first![i];
                BehaviorClass? type = ClassOf(behavior);
                string shown;
                if (behavior.BehaviorClass.Length == 0)
                {
                    shown = $"Behavior {i + 1}";
                }
                else if (type != null)
                {
                    shown = $"Behavior {i + 1}: {type.ClassName}";
                }
                else
                {
                    shown = $"Behavior {i + 1}: {behavior.BehaviorClass} (not found)";
                }

                outInfos.Add(new PropertyInfo
                {
                    Name = i.ToString(CultureInfo.InvariantCulture),
                    Kind = PropertyKind.Group,
                    DisplayName = shown,
                });
            }

            return;
        }

        if ((place.Behavior < 0) || (first == null) || (place.Behavior >= first.Count))
        {
            return;
        }

        if (place.Row.Length > 0)
        {
            // A vector property's parts.
            BehaviorPropertyDescriptor? property = PropertyOf(place.Behavior, place.Row);
            if ((property != null) && (place.Part < 0))
            {
                BehaviorPropertyRows.Parts(property, outInfos);
            }

            return;
        }

        outInfos.Add(new PropertyInfo
        {
            Name = "class",
            DisplayName = "Class",
            Description = "The class it runs, of those the game's code declares",
            Kind = PropertyKind.String,
            Hint = BehaviorClassEditor.HintOf(BehaviorKind.Entity),
        });

        outInfos.Add(new PropertyInfo
        {
            Name = "enabled",
            DisplayName = "Enabled",
            Kind = PropertyKind.Bool,
        });

        outInfos.Add(new PropertyInfo
        {
            Name = "interval",
            DisplayName = "Update Interval",
            Description = "Seconds between OnUpdate calls (0: every frame)",
            Kind = PropertyKind.Float,
            HasRange = true,
            Min = 0.0,
            Max = 3600.0,
            Step = 0.05,
        });

        BehaviorClass? bound = ClassOf(first[place.Behavior]);
        if (bound != null)
        {
            BehaviorPropertyRows.Describe(bound, OverridesOf(place.Behavior), outInfos);
        }
    }

    public override Variant GetValue(ReadOnlySpan<char> path, int objectIndex)
    {
        Where place = Parse(path);
        if (place.List)
        {
            return new Variant((long)BehaviorCount());
        }

        List<AttachedBehavior>? behaviors = BehaviorsOf(objectIndex);
        if ((behaviors == null) || (place.Behavior < 0) || (place.Behavior >= behaviors.Count)
            || (place.Row.Length == 0))
        {
            return new Variant();
        }

        AttachedBehavior behavior = behaviors[place.Behavior];
        switch (place.Row)
        {
            case "class":
                return new Variant(behavior.BehaviorClass);

            case "enabled":
                return new Variant(behavior.Enabled);

            case "interval":
                return new Variant((double)behavior.UpdateInterval);

            default:
                break;
        }

        BehaviorPropertyDescriptor? property = PropertyOf(place.Behavior, place.Row);
        if (property == null)
        {
            return new Variant();
        }

        BehaviorPropertyOverride? over = behavior.FindOverride(property.Hash);
        return BehaviorPropertyRows.ToGrid((over != null) ? over.Value : property.Default,
            property, place.Part);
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
        Where place = Parse(path);
        if ((place.Behavior < 0) || (place.Row.Length == 0))
        {
            return;
        }

        int index = place.Behavior;
        switch (place.Row)
        {
            case "class":
            {
                string name = write.Value.AsString.Trim();
                Mutate(behaviors =>
                {
                    if (index < behaviors.Count)
                    {
                        behaviors[index].BehaviorClass = name;

                        // Another class's properties.
                        behaviors[index].Overrides.Clear();
                    }
                });

                return;
            }

            case "enabled":
            {
                bool enabled = write.Value.AsBool;
                Mutate(behaviors =>
                {
                    if (index < behaviors.Count)
                    {
                        behaviors[index].Enabled = enabled;
                    }
                });

                return;
            }

            case "interval":
            {
                float interval = (float)System.Math.Max(0.0, write.Value.AsFloat);
                Mutate(behaviors =>
                {
                    if (index < behaviors.Count)
                    {
                        behaviors[index].UpdateInterval = interval;
                    }
                });

                return;
            }

            default:
                break;
        }

        BehaviorPropertyDescriptor? property = PropertyOf(index, place.Row);
        if (property == null)
        {
            return;
        }

        ulong hash = property.Hash;
        BehaviorValue fallback = property.Default;
        int part = place.Part;
        Variant value = write.Value;
        Mutate(behaviors =>
        {
            if (index >= behaviors.Count)
            {
                return;
            }

            AttachedBehavior behavior = behaviors[index];
            BehaviorPropertyOverride? over = behavior.FindOverride(hash);
            behavior.SetOverride(hash, BehaviorPropertyRows.FromGrid(
                (over != null) ? over.Value : fallback, property, part, value));
        });
    }

    public override bool EditList(ReadOnlySpan<char> path, ListEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        if (!Parse(path).List)
        {
            return false;
        }

        ListEdit.ListOp kind = edit.Kind;
        int at = edit.Index;
        int to = edit.To;
        Mutate(behaviors =>
        {
            switch (kind)
            {
                case ListEdit.ListOp.Insert:
                    behaviors.Insert(System.Math.Clamp(at, 0, behaviors.Count),
                        new AttachedBehavior());
                    break;

                case ListEdit.ListOp.Remove:
                    if ((at >= 0) && (at < behaviors.Count))
                    {
                        behaviors.RemoveAt(at);
                    }

                    break;

                case ListEdit.ListOp.Move:
                    if ((at >= 0) && (at < behaviors.Count) && (to >= 0) && (to < behaviors.Count)
                        && (at != to))
                    {
                        AttachedBehavior moved = behaviors[at];
                        behaviors.RemoveAt(at);
                        behaviors.Insert(to, moved);
                    }

                    break;

                default:
                    break;
            }
        });

        return true;
    }

    public override Variant GetDefault(ReadOnlySpan<char> path, int objectIndex)
    {
        Where place = Parse(path);
        if ((place.Behavior < 0) || (place.Row.Length == 0))
        {
            return new Variant();
        }

        switch (place.Row)
        {
            case "enabled":
                return new Variant(true);

            case "interval":
                return new Variant(0.0);

            case "class":
                return new Variant();

            default:
                break;
        }

        BehaviorPropertyDescriptor? property = PropertyOf(place.Behavior, place.Row);
        return (property != null)
            ? BehaviorPropertyRows.ToGrid(property.Default, property, place.Part)
            : new Variant();
    }

    public override bool Revert(ReadOnlySpan<char> path)
    {
        Where place = Parse(path);
        if ((place.Behavior < 0) || (place.Row.Length == 0))
        {
            return false;
        }

        int index = place.Behavior;
        BehaviorPropertyDescriptor? property = PropertyOf(index, place.Row);
        if (property == null)
        {
            // Its own rows: their defaults.
            if ((place.Row != "enabled") && (place.Row != "interval"))
            {
                return false;
            }

            bool enabled = place.Row == "enabled";
            Mutate(behaviors =>
            {
                if (index >= behaviors.Count)
                {
                    return;
                }

                if (enabled)
                {
                    behaviors[index].Enabled = true;
                }
                else
                {
                    behaviors[index].UpdateInterval = 0.0f;
                }
            });

            return true;
        }

        ulong hash = property.Hash;
        Mutate(behaviors =>
        {
            if (index < behaviors.Count)
            {
                behaviors[index].RemoveOverride(hash);
            }
        });

        return true;
    }

    public override string GetRevertText(ReadOnlySpan<char> path) =>
        "Revert to the class's default";

    public override string CopyValue(ReadOnlySpan<char> path) => string.Empty;

    public override bool PasteValue(ReadOnlySpan<char> path, ReadOnlySpan<char> text,
        out string reason)
    {
        reason = "A behaviour's value does not paste";
        return false;
    }

    // === Its behaviours ===

    /// Object `object`'s behaviour list, the LIVE one the component holds (a managed list, so the
    /// box the manager hands out points at the same list); null when there is no component.
    private List<AttachedBehavior>? BehaviorsOf(int objectIndex) =>
        (Component(objectIndex) is BehaviorComponent component) ? component.Behaviors : null;

    private object? Component(int objectIndex)
    {
        if ((objectIndex < 0) || (objectIndex >= m_entities.Count))
        {
            return null;
        }

        BehaviorComponentManager? manager = m_edit.Scene.GetSystem<BehaviorComponentManager>();
        return ComponentFieldAccess.Box(manager, m_edit.Resolve(m_entities[objectIndex]));
    }

    // The fewest any entity has: a list shows what every object holds.
    private int BehaviorCount()
    {
        int count = int.MaxValue;
        for (int o = 0; o < m_entities.Count; o++)
        {
            count = System.Math.Min(count, BehaviorsOf(o)?.Count ?? 0);
        }

        return (count == int.MaxValue) ? 0 : count;
    }

    // What each entity's behaviour at `index` overrides.
    private List<List<BehaviorPropertyOverride>> OverridesOf(int index)
    {
        List<List<BehaviorPropertyOverride>> overrides = [];
        for (int o = 0; o < m_entities.Count; o++)
        {
            List<AttachedBehavior>? behaviors = BehaviorsOf(o);
            if ((behaviors != null) && (index < behaviors.Count))
            {
                overrides.Add(behaviors[index].Overrides);
            }
        }

        return overrides;
    }

    private BehaviorClassCatalog Catalog() => m_context?.Behaviors ?? BehaviorClassCatalog.Shared;

    private BehaviorClass? ClassOf(AttachedBehavior behavior) =>
        Catalog().Find(behavior.BehaviorClass);


    private BehaviorPropertyDescriptor? PropertyOf(int behavior, string row)
    {
        List<AttachedBehavior>? behaviors = BehaviorsOf(0);
        if ((behaviors == null) || (behavior >= behaviors.Count))
        {
            return null;
        }

        BehaviorClass? type = ClassOf(behaviors[behavior]);
        return (type != null) ? BehaviorPropertyRows.Find(type, row) : null;
    }

    private ulong Signature()
    {
        ulong hash = 14695981039346656037UL;
        for (int o = 0; o < m_entities.Count; o++)
        {
            List<AttachedBehavior>? behaviors = BehaviorsOf(o);
            if (behaviors == null)
            {
                continue;
            }

            hash = (hash ^ (ulong)behaviors.Count) * 1099511628211UL;

            // A rebuilt game offers other classes.
            hash = (hash ^ Catalog().Registry.Generation) * 1099511628211UL;
            foreach (AttachedBehavior behavior in behaviors)
            {
                hash = (hash ^ (ulong)StringComparer.Ordinal.GetHashCode(behavior.BehaviorClass))
                    * 1099511628211UL;
                BehaviorClass? type = ClassOf(behavior);
                hash = (hash ^ ((type != null) ? 1UL : 0UL)) * 1099511628211UL;
                if (type != null)
                {
                    hash = BehaviorPropertyRows.MixVisible(hash, type, behavior.Overrides);
                }
            }
        }

        return hash;
    }

    // Every selected entity's component mutated as one undo step.
    private void Mutate(Action<List<AttachedBehavior>> mutate)
    {
        // Never coalesced with the last.
        m_edit.Commands.BeginGroup($"inspector.behaviors.{++m_groups}");
        foreach (Guid entity in m_entities)
        {
            ComponentTarget target = new ComponentTarget(m_edit, entity,
                typeof(BehaviorComponent));
            target.Mutate(instance =>
            {
                if (((BehaviorComponent)instance).Behaviors is List<AttachedBehavior> behaviors)
                {
                    mutate(behaviors);
                }
            });
        }

        m_edit.Commands.EndGroup();
        Refresh();
    }

    // === Paths and values ===

    // `path` read: "behaviors", "behaviors.<i>", "behaviors.<i>.<row>", "behaviors.<i>.<row>.<part>".
    private static Where Parse(ReadOnlySpan<char> path)
    {
        Where place = new Where();
        if (!path.StartsWith(ListName, StringComparison.Ordinal))
        {
            return place;
        }

        ReadOnlySpan<char> rest = path[ListName.Length..];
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

        place.Behavior = index;
        if (at == rest.Length)
        {
            return place;
        }

        BehaviorPropertyRows.ParseRow(rest[(at + 1)..], out place.Row, out place.Part);
        return place;
    }

    // What a path names: the list, a behaviour, one of its rows, a property's part.
    private struct Where
    {
        public bool List;
        public int Behavior = -1;

        /// "class", "enabled", "interval", "p&lt;hash&gt;"; empty: none.
        public string Row = string.Empty;

        /// A vector property's x, y or z.
        public int Part = -1;

        public Where()
        {
        }
    }
}

/// A behaviour class's properties as a grid's rows (a behaviour's, a level's): each row named
/// `p&lt;hash&gt;`, its kind from the property's, a vector its parts, shown as its field's
/// attributes say (BehaviorPropertyDisplay); values to and from the grid's.
///
/// THE BEEF'S KINDS WERE THE SCRIPT RUNTIME'S (`BehaviorPropertyType`, with Vec3 and Color). Here a
/// tunable carries a `BehaviorValueKind`: Float3 is the Beef's Vec3 (a group of three), and Float4
/// is the Beef's Color (one colour row), unless its field is a Float4 that is no colour.
public static class BehaviorPropertyRows
{
    private static readonly string[] PartNames = ["x", "y", "z", "w"];

    /// The rows of `type`'s properties; `objects` is what each selected object overrides, which a
    /// [VisibleWhen] property's row shows by.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.TypeNamed, which reflects; see open question 6.")]
    public static void Describe(BehaviorClass type,
        IReadOnlyList<List<BehaviorPropertyOverride>> objects, List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(outInfos);

        foreach (BehaviorPropertyDescriptor property in type.Properties)
        {
            BehaviorPropertyDisplay display = property.Display;
            if (display.Hidden)
            {
                continue;
            }

            PropertyInfo info = new PropertyInfo();
            switch (property.Kind)
            {
                case BehaviorValueKind.Float:
                    info.Kind = PropertyKind.Float;

                    // A ranged float slides over its range, as a component's does.
                    info.Hint = display.HasRange ? "slider" : string.Empty;
                    break;

                case BehaviorValueKind.Int:
                    info.Kind = PropertyKind.Integer;
                    if (display.ChoiceNames.Count != 0)
                    {
                        info.Kind = display.ChoicesAreFlags
                            ? PropertyKind.Flags
                            : PropertyKind.Enum;
                        for (int i = 0; i < display.ChoiceNames.Count; i++)
                        {
                            info.AddChoice(ReadablePropertyName(display.ChoiceNames[i]),
                                display.ChoiceValues[i]);
                        }
                    }

                    break;

                case BehaviorValueKind.Bool:
                    info.Kind = PropertyKind.Bool;
                    break;

                case BehaviorValueKind.Text:
                    info.Kind = PropertyKind.String;
                    break;

                case BehaviorValueKind.Float4:
                    if (display.IsColor)
                    {
                        info.Kind = PropertyKind.Color;
                        info.ShowsAlpha = display.ShowsAlpha;
                    }
                    else
                    {
                        info.Kind = PropertyKind.Group;
                        info.Hint = "Float4";
                    }

                    break;

                case BehaviorValueKind.Float3:
                    info.Kind = PropertyKind.Group;
                    info.Hint = "Float3";
                    break;

                case BehaviorValueKind.Entity:
                    info.Kind = PropertyKind.Reference;
                    info.Hint = FieldPropertySource.EntityRefHint;
                    info.ReferenceType = typeof(EntityRef);
                    break;

                case BehaviorValueKind.Asset:
                    info.Kind = PropertyKind.Reference;
                    info.ReferenceType = FieldPropertySource.TypeNamed(property.AssetType);
                    break;

                default:
                    continue;
            }

            info.Name = RowOf(property);
            info.DisplayName = (display.DisplayName.Length != 0)
                ? display.DisplayName
                : ReadablePropertyName(property.Name);
            info.Description = property.Description;
            info.ReadOnly = display.ReadOnly;
            info.HasRange = display.HasRange;
            info.Min = display.Min;
            info.Max = display.Max;
            info.Step = display.Step;
            foreach (List<BehaviorPropertyOverride> overrides in objects)
            {
                info.Visible = info.Visible && IsVisible(type, property, overrides);
            }

            outInfos.Add(info);
        }
    }

    /// Whether `property` shows on an object that overrides `overrides`: the value its condition
    /// names meets it. One whose condition names no property of the class always shows.
    public static bool IsVisible(BehaviorClass type, BehaviorPropertyDescriptor property,
        List<BehaviorPropertyOverride> overrides)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(overrides);

        string condition = property.Display.VisibleWhen;
        if (condition.Length == 0)
        {
            return true;
        }

        BehaviorPropertyDescriptor? other =
            type.FindProperty(VisibleCondition.PropertyOf(condition));
        if (other == null)
        {
            return true;
        }

        BehaviorPropertyOverride? over = overrides.Find(o => o.Hash == other.Hash);
        BehaviorValue value = (over != null) ? over.Value : other.Default;
        long held = (other.Kind == BehaviorValueKind.Bool)
            ? (value.AsBool() ? 1 : 0)
            : value.AsInt();
        return VisibleCondition.Met(condition, held);
    }

    /// `hash` with which of the conditional properties show: a source whose signature has it tells
    /// the grid of a row that comes or goes with another's value.
    public static ulong MixVisible(ulong hash, BehaviorClass type,
        List<BehaviorPropertyOverride> overrides)
    {
        ArgumentNullException.ThrowIfNull(type);

        foreach (BehaviorPropertyDescriptor property in type.Properties)
        {
            if (property.Display.VisibleWhen.Length != 0)
            {
                hash = (hash ^ (IsVisible(type, property, overrides) ? 2UL : 1UL))
                    * 1099511628211UL;
            }
        }

        return hash;
    }

    /// How many parts a property's row has under it: a vector's, nought for any other.
    private static int PartCount(BehaviorPropertyDescriptor property) => property.Kind switch
    {
        BehaviorValueKind.Float3 => 3,
        BehaviorValueKind.Float4 => property.Display.IsColor ? 0 : 4,
        _ => 0,
    };

    /// A vector property's parts (`x`, `y`, `z` and a Float4's `w`), under its row; none for any
    /// other.
    public static void Parts(BehaviorPropertyDescriptor property, List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(outInfos);

        int count = PartCount(property);
        for (int i = 0; i < count; i++)
        {
            outInfos.Add(new PropertyInfo
            {
                Name = PartNames[i],
                Kind = PropertyKind.Float,
                ReadOnly = property.Display.ReadOnly,
                HasRange = property.Display.HasRange,
                Min = property.Display.Min,
                Max = property.Display.Max,
                Step = property.Display.Step,
            });
        }
    }

    /// The property a row names (`p&lt;hash&gt;`); null when none.
    public static BehaviorPropertyDescriptor? Find(BehaviorClass type, string row)
    {
        ArgumentNullException.ThrowIfNull(type);

        foreach (BehaviorPropertyDescriptor property in type.Properties)
        {
            if (RowOf(property) == row)
            {
                return property;
            }
        }

        return null;
    }

    /// A row's name (`p&lt;hash&gt;`) and a part's index (`x`: 0; else -1) parsed from what follows
    /// a source's own path.
    public static void ParseRow(ReadOnlySpan<char> rest, out string outRow, out int outPart)
    {
        int dot = rest.IndexOf('.');
        if (dot < 0)
        {
            dot = rest.Length;
        }

        outRow = new string(rest[..dot]);
        outPart = -1;
        if (dot < rest.Length)
        {
            ReadOnlySpan<char> part = rest[(dot + 1)..];
            for (int i = 0; i < PartNames.Length; i++)
            {
                if (part.SequenceEqual(PartNames[i]))
                {
                    outPart = i;
                }
            }
        }
    }

    /// A property's row name (`p&lt;hash&gt;`).
    public static string RowOf(BehaviorPropertyDescriptor property)
    {
        ArgumentNullException.ThrowIfNull(property);

        return string.Create(CultureInfo.InvariantCulture, $"p{property.Hash}");
    }

    /// A four-vector tunable as the colour row shows it, and back: a Float4 carries a tint's
    /// channels in order.
    private static Color ColorOf(Float4 v) => new Color(v.X, v.Y, v.Z, v.W);

    private static Float4 Float4Of(Color c) => new Float4(c.R, c.G, c.B, c.A);

    /// An id as a reference row shows it: empty for nil.
    public static Variant GuidText(Guid id) =>
        new Variant((id == Guid.Empty) ? string.Empty : id.ToString("D"));

    /// A row's value: `value` as the property's kind (`part` a vector's, else -1).
    public static Variant ToGrid(BehaviorValue value, BehaviorPropertyDescriptor property,
        int part)
    {
        ArgumentNullException.ThrowIfNull(property);

        switch (property.Kind)
        {
            case BehaviorValueKind.Float:
                return new Variant((double)value.AsFloat());

            case BehaviorValueKind.Int:
                return new Variant(value.AsInt());

            case BehaviorValueKind.Bool:
                return new Variant(value.AsBool());

            case BehaviorValueKind.Text:
                return new Variant(value.AsText());

            case BehaviorValueKind.Float4:
            {
                Float4 four = value.AsFloat4();
                return part switch
                {
                    0 => new Variant((double)four.X),
                    1 => new Variant((double)four.Y),
                    2 => new Variant((double)four.Z),
                    3 => new Variant((double)four.W),
                    _ => property.Display.IsColor
                        ? new Variant(ColorOf(four))
                        : new Variant(),
                };
            }

            case BehaviorValueKind.Float3:
            {
                Float3 vector = value.AsFloat3();
                return part switch
                {
                    0 => new Variant((double)vector.X),
                    1 => new Variant((double)vector.Y),
                    2 => new Variant((double)vector.Z),
                    _ => new Variant(),
                };
            }

            case BehaviorValueKind.Entity:
                return GuidText(value.AsAsset());

            case BehaviorValueKind.Asset:
                return GuidText(value.AsAsset());

            default:
                return new Variant();
        }
    }

    /// `write` over `old` as the property's kind.
    public static BehaviorValue FromGrid(BehaviorValue old, BehaviorPropertyDescriptor property,
        int part, Variant write)
    {
        ArgumentNullException.ThrowIfNull(property);

        BehaviorValueKind kind = property.Kind;
        switch (kind)
        {
            case BehaviorValueKind.Float:
                return BehaviorValue.FromFloat((float)write.AsFloat);

            case BehaviorValueKind.Int:
                return BehaviorValue.FromInt(write.AsInt);

            case BehaviorValueKind.Bool:
                return BehaviorValue.FromBool(write.AsBool);

            case BehaviorValueKind.Text:
                return BehaviorValue.FromText(write.AsString);

            case BehaviorValueKind.Float4:
            {
                Float4 four = (part < 0) ? Float4Of(write.AsColor) : old.AsFloat4();
                switch (part)
                {
                    case 0:
                        four.X = (float)write.AsFloat;
                        break;

                    case 1:
                        four.Y = (float)write.AsFloat;
                        break;

                    case 2:
                        four.Z = (float)write.AsFloat;
                        break;

                    case 3:
                        four.W = (float)write.AsFloat;
                        break;

                    default:
                        break;
                }

                return BehaviorValue.FromFloat4(four);
            }

            case BehaviorValueKind.Float3:
            {
                Float3 vector = old.AsFloat3();
                switch (part)
                {
                    case 0:
                        vector.X = (float)write.AsFloat;
                        break;

                    case 1:
                        vector.Y = (float)write.AsFloat;
                        break;

                    case 2:
                        vector.Z = (float)write.AsFloat;
                        break;

                    default:
                        break;
                }

                return BehaviorValue.FromFloat3(vector);
            }

            case BehaviorValueKind.Entity:
            case BehaviorValueKind.Asset:
            {
                Guid id = Guid.Empty;
                if (Guid.TryParse(write.AsString.Trim(), out Guid parsed))
                {
                    id = parsed;
                }

                // Both live in the id slot; the KIND is the property's, and keeping it is what
                // tells an entity reference from an asset one once it is on disk.
                return (kind == BehaviorValueKind.Entity)
                    ? BehaviorValue.FromEntityId(id)
                    : BehaviorValue.FromAsset(id);
            }

            default:
                return old;
        }
    }
}
