using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Editor.Mcp;
using Diligent.GUI;
using Diligent.Json;
using Diligent.Resource;
using Diligent.Scenes;

using CoreMath = Diligent.Core.Math;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.App;

/// Object `index`'s live value: a class as itself, a value type as the box the owner keeps. A write
/// lands in that value, and for a value type the owner is what puts the box back where the value
/// lives (its pool, its field); null when the object is gone.
public delegate object? FieldValueResolver(int index);

/// Applies a change: `apply` is run over each object's value, the owner's one undo step.
public delegate void FieldValueCommitter(System.Action<int, object> apply);

/// A property source over values read through their RUN TIME field reflection: a component inside
/// its manager's pool, a copy of an entity's transform, a scene's settings block, or the asset an
/// asset page holds (AssetObjectPage). The toolkit's reflected source reflects the GUI's own
/// [GuiReflect] objects, and a component is a value type a pool holds and an asset an object that
/// only reflection describes ([Component], [SerializableComponent] and [Serializable] ask for their
/// fields), so the editor reads them through FieldJson, as the MCP tools do. Its rows are the shown
/// fields (public, instance, not [Hidden]; a private one marked [InspectorField] too, though
/// FieldJson and the MCP tools still see only the public) by path, as the toolkit's are:
///   - bool, every integer width, float, double and text are values; an enum is choices from its
///     cases; a Color is a colour; a Guid is a reference (to what its [References] names), and a
///     Ref&lt;T&gt; one to its T; an EntityRef is a reference by its id, hinted "EntityRef" (the
///     scene's entity slot, chosen before the asset one).
///   - Float2, Float3 and Float4 are groups hinted with their names, their parts x, y, z, w; a
///     Quaternion is a Float3 group of Euler degrees (pitch, yaw, roll). A Float4 field marked
///     [AsColor] is a colour as a Color is (four floats a runtime keeps its tints in), one value.
///   - A List&lt;T&gt; is a list, its elements by index; one of plain values (no text, no objects)
///     may have elements added (its type's default), removed and moved. A list of Guids marked
///     [References] names its elements' target, as a single Guid's does. A list of objects (which it
///     owns) adds any type deriving from its element type that can be made, chosen by [DisplayName]
///     (else its name), removes and moves; each element is named by its own type.
///   - A value type registered as a curve (its array of CurveKey and the count of those in use) is
///     one value of kind Curve, its keys whole; one registered as a gradient (its colour and alpha
///     stop arrays, their counts, its blend) one of kind Gradient: the toolkit's curve and gradient
///     editors take them. The registry is the process's (RegisterCurveType, RegisterGradientType):
///     an editor library registers its runtime's types once.
///   - A structure or an object with shown fields is a group of them; any other type (one with
///     none: an asset's SourcePath) a group hinted with its type's name, for an editor registered
///     by that name (an asset page's source file).
///   - A method marked [InspectorProperty] is a row of its own after the fields, by the attribute's
///     name: its getter's value, written through the named setter (read only without one), its own
///     [DisplayName], [Description] and [Range] said as a field's are.
///   - A row says its [DisplayName], else its field's name made readable; its [Description], its
///     [Range] (a ranged float a slider), [ReadOnly] and [VisibleWhen] ("Kind" or "Kind=1,2", a
///     sibling's; shown when it holds for every object).
///
/// Its values are re-resolved on every call (a pool moves). An edit previews on the live values; its
/// commit puts the originals back and hands the owner the write to apply as one change, the owner's
/// undo (a component's through its edit context, a transform's through its command). Defaults are
/// the type's, from an instance its default constructor makes.
///
/// WHERE THE BEEF WALKED ADDRESSES, THIS WALKS BOXED VALUES: a path's steps are read with
/// FieldInfo.GetValue and written back up the chain with SetValue, so a value type nested in a value
/// type lands where it came from. A registered curve or gradient part must be an array field
/// (CurveKey[], GradientColorStop[], GradientAlphaStop[]), whose Length is the most it holds, since
/// C# has no fixed-size array field.
public sealed class FieldPropertySource : IPropertySource
{
    /// An EntityRef's hint: the entity slot's.
    public const string EntityRefHint = "EntityRef";

    // The process's curve and gradient value types.
    private static readonly Dictionary<Type, CurveParts> CurveTypes = [];

    private static readonly Dictionary<Type, GradientParts> GradientTypes = [];

    // The process's hint attributes: a field carrying one is hinted with its name.
    /// Each the hint a field carrying its attribute takes; empty for none.
    private static readonly List<Func<FieldInfo, string>> HintAttributes = [];

    // THE TWO LAZY CACHES ARE CONCURRENT, where the three registries above are not. A registry
    // is filled once at startup by the thread that registers; these two are filled DURING a
    // property read, by whichever thread builds a grid, and a plain Dictionary written from two of
    // them at once corrupts its own state. Both hold a pure function of the key, so a racing pair
    // computing the same answer twice is waste and nothing worse.
    //
    // NEITHER HOLDS A PROJECT'S TYPE: a type of a project's own code, loaded into a collectible
    // context, is let go of with that context, and a cache holding it kept the context alive
    // after its unload. Creatable is weak in its keys; TypesByName keeps only types that never
    // unload, and no misses, since a project's type is missing until its code loads.
    private static readonly ConditionalWeakTable<Type, List<Type>> Creatable = new();

    private static readonly ConcurrentDictionary<string, Type> TypesByName = new();

    private readonly Type m_type;

    private readonly int m_count;

    private readonly FieldValueResolver m_resolve;

    private readonly FieldValueCommitter m_commit;

    // Not owned: what a reference written binds through; null binds it on its next resolve.
    private readonly ResourceManager? m_resources;

    // The type's defaults; null when it has no default constructor.
    private readonly object? m_default;

    // Each object's value at m_editPath when its edit began, for a cancel and the commit.
    private readonly List<Variant> m_originals = [];

    // Each object's shown values as text at the last look (TakeChanges).
    private readonly List<string> m_seen = [];

    /// SetOnDescribe's; null: none.
    private System.Action<string, PropertyInfo>? m_onDescribe;

    /// SetOnCommitted's; null: none.
    private System.Action<string>? m_onCommitted;

    private string m_editPath = string.Empty;

    /// `count` objects of `type`, each found by `resolve` and changed through `commit`; a reference
    /// written binds through `resources` (null: on its next resolve).
    [RequiresUnreferencedCode("Reaches FieldPropertySource.MakeDefault, which reflects; see open question 6.")]
    public FieldPropertySource(Type type, int count, FieldValueResolver resolve,
        FieldValueCommitter commit, ResourceManager? resources = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(resolve);
        ArgumentNullException.ThrowIfNull(commit);
        m_type = type;
        m_count = count;
        m_resolve = resolve;
        m_commit = commit;
        m_resources = resources;
        m_default = MakeDefault(type);
    }

    private enum Shape : byte
    {
        Bool,
        Integer,
        Float,
        String,
        Enum,
        Float2,
        Float3,
        Float4,
        Quaternion,
        Color,
        Guid,
        Reference,
        EntityRef,
        Curve,
        Gradient,
        List,
        Group,
        Other,
    }

    private enum StepKind : byte
    {
        Field,
        Element,
        Part,
        Angle,
        Accessor,
    }

    public override int ObjectCount => m_count;

    public Type ValueType => m_type;

    /// An edit is open (begun, not yet committed or cancelled).
    public bool Editing => m_editPath.Length != 0;

    /// The path of the edit open now, or being committed (the committer may ask); empty when none.
    public string EditPath => m_editPath;

    /// A value type shown as one curve value, its keys where `parts` says. Again replaces.
    public static void RegisterCurveType(Type type, CurveParts parts) => CurveTypes[type] = parts;

    /// A value type shown as one gradient value, its parts where `parts` says.
    public static void RegisterGradientType(Type type, GradientParts parts) =>
        GradientTypes[type] = parts;

    /// Hints a field carrying the attribute `T` with `hint`, for the application's editor of what
    /// that attribute says (a string naming a bone of a skeleton).
    public static void RegisterHintAttribute<T>(string hint)
        where T : Attribute =>
        HintAttributes.Add(field => (field.GetCustomAttribute<T>() != null) ? hint : string.Empty);

    /// Hints a field carrying the attribute `T` with what `hint` makes of it (an attribute that
    /// says which of several editors, a behaviour class's kind).
    public static void RegisterHintAttribute<T>(Func<T, string> hint)
        where T : Attribute
    {
        ArgumentNullException.ThrowIfNull(hint);
        HintAttributes.Add(field => (field.GetCustomAttribute<T>() is T found)
            ? hint(found)
            : string.Empty);
    }

    /// The values changed elsewhere (a gizmo's drag, an undo): what shows is read again.
    public void Refresh() => NotifyPropertiesChanged();

    /// For a host that looks at the objects every frame (they may change under it: a gizmo's drag, a
    /// simulation): tells the grid as Refresh does, but only when TakeChanges finds the values moved.
    /// The grid reads its rows again on each notice, so an unchanged frame then costs it nothing.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.TakeChanges, which reflects; see open question 6.")]
    public void RefreshIfChanged()
    {
        if (TakeChanges())
        {
            NotifyPropertiesChanged();
        }
    }

    /// Whether the objects' shown values (each top-level row's, as CopyValue writes it) differ from
    /// the last look, remembering them. The first look returns true.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.WriteState, which reflects; see open question 6.")]
    public bool TakeChanges()
    {
        List<string> now = [];
        bool same = m_seen.Count == m_count;
        for (int index = 0; index < m_count; index++)
        {
            string text = WriteState(index);
            now.Add(text);
            same = same && (text == m_seen[index]);
        }

        if (same)
        {
            return false;
        }

        m_seen.Clear();
        m_seen.AddRange(now);
        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches FieldPropertySource.ListProperties, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void GetProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(outInfos);
        string path = new string(parent);
        int first = outInfos.Count;
        ListProperties(path, outInfos);

        // What the application says of each (a list element named by a field of its own, a group's
        // line, a row shown only by its source): its describe hook, last, as the toolkit's reflected
        // source has it.
        if (m_onDescribe != null)
        {
            for (int i = first; i < outInfos.Count; i++)
            {
                m_onDescribe(Toolkit.JoinPropertyPath(path, outInfos[i].Name), outInfos[i]);
            }
        }
    }

    /// Told after each change committed through it (an edit, a revert, a paste, a list's change),
    /// with the path it changed.
    public void SetOnCommitted(System.Action<string>? onCommitted) => m_onCommitted = onCommitted;

    /// Told of each row as it is described, its info to change: what the fields cannot say of it (an
    /// element's name from a field of its own, a closed group's line, a row shown or not by another's
    /// value).
    public void SetOnDescribe(System.Action<string, PropertyInfo>? onDescribe) =>
        m_onDescribe = onDescribe;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches FieldPropertySource.Resolve and FieldPropertySource.Read, which reflect; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override Variant GetValue(ReadOnlySpan<char> path, int objectIndex) =>
        Read(Resolve(new string(path), Address(objectIndex)));

    public override void BeginEdit(ReadOnlySpan<char> path)
    {
        m_editPath = new string(path);
        m_originals.Clear();
        for (int i = 0; i < m_count; i++)
        {
            m_originals.Add(GetValue(m_editPath, i));
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches FieldPropertySource.WriteAt, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void PreviewEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        string held = new string(path);
        if (!IsEditing(held))
        {
            BeginEdit(held);
        }

        for (int i = 0; i < m_count; i++)
        {
            object? value = Address(i);
            if (value != null)
            {
                WriteAt(held, value, i, write);
            }
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches FieldPropertySource.PutOriginalsBack and FieldPropertySource.WriteAt, which reflect; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void CommitEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        string held = new string(path);
        if (!IsEditing(held))
        {
            BeginEdit(held);
        }

        PutOriginalsBack();
        m_commit((index, value) => WriteAt(held, value, index, write));
        m_editPath = string.Empty;
        m_originals.Clear();
        Committed(held);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches FieldPropertySource.PutOriginalsBack, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void CancelEdit(ReadOnlySpan<char> path)
    {
        if (!IsEditing(new string(path)))
        {
            return;
        }

        PutOriginalsBack();
        m_editPath = string.Empty;
        m_originals.Clear();
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches FieldPropertySource.Resolve, FieldPropertySource.ShapeOf and FieldPropertySource.MayChangeList among others, which reflect; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override bool EditList(ReadOnlySpan<char> path, ListEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        string held = new string(path);
        Place target = Resolve(held, Address(0));
        if (!target.Found || target.ReadOnly || (ShapeOf(target.Type) != Shape.List))
        {
            return false;
        }

        Type? element = ElementOf(target.Type);
        bool objects = HoldsObjectElements(element);
        if (!objects && !MayChangeList(element))
        {
            return false;
        }

        bool changed = false;
        m_commit((index, value) =>
        {
            IList? list = ListAt(Resolve(held, value));
            if ((list != null) && (objects
                ? ChangeObjectList(list, element!, edit)
                : ChangeList(list, element!, edit)))
            {
                changed = true;
            }
        });
        if (changed)
        {
            Committed(held);
        }

        return changed;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches FieldPropertySource.Resolve, FieldPropertySource.ShapeOf and FieldPropertySource.Read, which reflect; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override Variant GetDefault(ReadOnlySpan<char> path, int objectIndex)
    {
        if (m_default == null)
        {
            return default;
        }

        Place target = Resolve(new string(path), m_default);
        return (ShapeOf(target.Type) == Shape.List) ? default : Read(target);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches FieldPropertySource.Resolve, FieldPropertySource.Read and FieldPropertySource.Write, which reflect; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override bool Revert(ReadOnlySpan<char> path)
    {
        if (m_default == null)
        {
            return false;
        }

        // The values under `path` (itself, when it is one) that differ from the type's.
        List<string> leaves = [];
        CollectValues(new string(path), leaves);
        bool differs = false;
        foreach (string leaf in leaves)
        {
            Variant wanted = GetDefault(leaf, 0);
            for (int i = 0; i < m_count; i++)
            {
                Variant now = GetValue(leaf, i);
                if ((now.Kind != wanted.Kind) || (now.Compare(wanted) != 0))
                {
                    differs = true;
                }
            }
        }

        if (!differs)
        {
            return false;
        }

        m_commit((index, value) =>
        {
            foreach (string leaf in leaves)
            {
                _ = Write(Resolve(leaf, value), Read(Resolve(leaf, m_default)));
            }
        });
        foreach (string leaf in leaves)
        {
            Committed(leaf);
        }

        return true;
    }

    public override string GetRevertText(ReadOnlySpan<char> path) =>
        (m_default != null) ? "Revert to default" : string.Empty;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches FieldPropertySource.ValueText, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override string CopyValue(ReadOnlySpan<char> path) =>
        ValueText(Resolve(new string(path), Address(0)));

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches FieldPropertySource.Resolve and FieldPropertySource.Write, which reflect; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override bool PasteValue(ReadOnlySpan<char> path, ReadOnlySpan<char> text,
        out string reason)
    {
        reason = string.Empty;
        string held = new string(path);
        Place target = Resolve(held, Address(0));
        if (!target.Found || target.ReadOnly)
        {
            reason = "Read only";
            return false;
        }

        Variant value = ValueOf(target, JsonValue.Parse(text));
        if (value.IsEmpty)
        {
            reason = "The clipboard holds no value of this kind";
            return false;
        }

        m_commit((index, at) => Write(Resolve(held, at), value));
        Committed(held);
        return true;
    }

    /// Object `object`'s values: each value row's path (none read only, no list's) and its value,
    /// appended. What an undo puts back.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.CollectValues, which reflects; see open question 6.")]
    public void ReadValues(int objectIndex, List<string> outPaths, List<Variant> outValues)
    {
        ArgumentNullException.ThrowIfNull(outPaths);
        ArgumentNullException.ThrowIfNull(outValues);
        int start = outPaths.Count;
        CollectValues(string.Empty, outPaths);
        for (int i = start; i < outPaths.Count; i++)
        {
            outValues.Add(GetValue(outPaths[i], objectIndex));
        }
    }

    /// Writes `values` at `paths` (ReadValues') into object `object`'s value, as they are.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.Resolve and FieldPropertySource.Write, which reflect; see open question 6.")]
    public void WriteValues(int objectIndex, IReadOnlyList<string> paths,
        IReadOnlyList<Variant> values)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(values);
        object? root = Address(objectIndex);
        if (root == null)
        {
            return;
        }

        for (int i = 0; i < System.Math.Min(paths.Count, values.Count); i++)
        {
            _ = Write(Resolve(paths[i], root), values[i]);
        }
    }

    // === Shapes ===

    [RequiresUnreferencedCode("Reaches FieldPropertySource.HasShownFields, which reflects; see open question 6.")]
    private static Shape ShapeOf(Type? type)
    {
        if (type == null)
        {
            return Shape.Other;
        }

        if (ReferenceShape.Is(type))
        {
            return Shape.Reference;
        }

        if (type == typeof(EntityRef))
        {
            return Shape.EntityRef;
        }

        if (type.IsEnum)
        {
            return Shape.Enum;
        }

        if (type == typeof(bool))
        {
            return Shape.Bool;
        }

        if ((type == typeof(float)) || (type == typeof(double)))
        {
            return Shape.Float;
        }

        if ((type == typeof(sbyte)) || (type == typeof(byte)) || (type == typeof(short))
            || (type == typeof(ushort)) || (type == typeof(int)) || (type == typeof(uint))
            || (type == typeof(long)) || (type == typeof(ulong)) || (type == typeof(nint))
            || (type == typeof(nuint)))
        {
            return Shape.Integer;
        }

        if (type == typeof(string))
        {
            return Shape.String;
        }

        if (type == typeof(Guid))
        {
            return Shape.Guid;
        }

        if (type == typeof(Float2))
        {
            return Shape.Float2;
        }

        if (type == typeof(Float3))
        {
            return Shape.Float3;
        }

        if (type == typeof(Float4))
        {
            return Shape.Float4;
        }

        if (type == typeof(Quaternion))
        {
            return Shape.Quaternion;
        }

        if (type == typeof(Color))
        {
            return Shape.Color;
        }

        if (CurveTypes.ContainsKey(type))
        {
            return Shape.Curve;
        }

        if (GradientTypes.ContainsKey(type))
        {
            return Shape.Gradient;
        }

        if (ElementOf(type) != null)
        {
            return Shape.List;
        }

        if (type.IsClass || (type.IsValueType && !type.IsPrimitive))
        {
            return HasShownFields(type) ? Shape.Group : Shape.Other;
        }

        return Shape.Other;
    }

    private static Type? ElementOf(Type? type) =>
        (type == null) ? null : FieldJson.ListElement(type);

    // A field this source shows: FieldJson's (public, instance, not [Hidden]), or a private one an
    // inspector is given ([InspectorField]).
    private static bool IsShown(FieldInfo field) =>
        FieldJson.IsShown(field)
        || (!field.IsStatic && (field.GetCustomAttribute<InspectorFieldAttribute>() != null)
            && (field.GetCustomAttribute<HiddenAttribute>() == null));

    [RequiresUnreferencedCode("Reaches Type.GetFields, which reflects; see open question 6.")]
    private static bool HasShownFields(Type type)
    {
        foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance))
        {
            if (IsShown(field))
            {
                return true;
            }
        }

        return false;
    }

    [RequiresUnreferencedCode("Reaches Type.GetFields, which reflects; see open question 6.")]
    private static List<FieldInfo> ShownFields(Type type)
    {
        List<FieldInfo> shown = [];
        foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance))
        {
            if (IsShown(field))
            {
                shown.Add(field);
            }
        }

        return shown;
    }

    [RequiresUnreferencedCode("Reaches FieldPropertySource.ShownFields, which reflects; see open question 6.")]
    private static FieldInfo? ShownField(Type type, string name)
    {
        foreach (FieldInfo field in ShownFields(type))
        {
            if (field.Name == name)
            {
                return field;
            }
        }

        return null;
    }

    // What a field's [References] names: its type, or the type its full name names (a library that
    // cannot see the type it points at names it); null when none.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.TypeNamed, which reflects; see open question 6.")]
    private static Type? ReferenceOf(FieldInfo field)
    {
        ReferencesAttribute? references = field.GetCustomAttribute<ReferencesAttribute>();
        if (references == null)
        {
            return null;
        }

        return references.Target ?? TypeNamed(references.TargetName);
    }

    /// The type of a full name, or null; scanned once a name and remembered.
    [RequiresUnreferencedCode("Reaches Assembly.GetType, which reflects; see open question 6.")]
    public static Type? TypeNamed(string? fullName)
    {
        if (string.IsNullOrEmpty(fullName))
        {
            return null;
        }

        if (TypesByName.TryGetValue(fullName, out Type? known))
        {
            return known;
        }

        Type? found = null;
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            found = assembly.GetType(fullName, false);
            if (found != null)
            {
                break;
            }
        }

        if ((found != null) && !found.Assembly.IsCollectible)
        {
            TypesByName[fullName] = found;
        }

        return found;
    }

    private static int PartCount(Type? type) =>
        (type == typeof(Float2)) ? 2 : ((type == typeof(Float3)) ? 3 : 4);

    private static int PartIndex(string name, int count)
    {
        string[] names = ["x", "y", "z", "w"];
        for (int i = 0; i < count; i++)
        {
            if (names[i] == name)
            {
                return i;
            }
        }

        return -1;
    }

    private static int AngleIndex(string name) => name switch
    {
        "pitch" => 0,
        "yaw" => 1,
        "roll" => 2,
        _ => -1,
    };

    // A list's element that is an object (not text): the list holds references, and owns what they
    // point at.
    private static bool HoldsObjectElements(Type? element) =>
        (element != null) && element.IsClass && (element != typeof(string));

    // A list of plain values may change its elements' count and order: moving them moves nothing
    // anything else owns.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.HoldsObjects, which reflects; see open question 6.")]
    private static bool MayChangeList(Type? element) =>
        (element != null) && !element.IsClass && (ShapeOf(element) != Shape.List)
        && !HoldsObjects(element);

    [RequiresUnreferencedCode("Reaches Type.GetFields, which reflects; see open question 6.")]
    private static bool HoldsObjects(Type type)
    {
        if (type.IsClass)
        {
            return true;
        }

        if (!type.IsValueType || type.IsPrimitive)
        {
            return false;
        }

        foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance))
        {
            if (!field.IsStatic && HoldsObjects(field.FieldType))
            {
                return true;
            }
        }

        return false;
    }

    // What a type is called to a user: its [DisplayName], else its name.
    private static string TypeShownName(Type type) =>
        type.GetCustomAttribute<DisplayNameAttribute>()?.Name ?? type.Name;

    // The types an add to a list of `element` can make: it, or any class deriving from it, that is
    // not abstract and that reflection constructs; by their shown names. Scanned once a type.
    [RequiresUnreferencedCode("Reaches Assembly.GetTypes, which reflects; see open question 6.")]
    private static List<Type> CreatableTypes(Type element)
    {
        if (Creatable.TryGetValue(element, out List<Type>? known))
        {
            return known;
        }

        List<Type> found = [];
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            foreach (Type type in assembly.GetTypes())
            {
                if (!type.IsClass || type.IsInterface || type.IsAbstract
                    || type.IsGenericTypeDefinition || type.ContainsGenericParameters
                    || type.IsArray || ((type != element) && !element.IsAssignableFrom(type)))
                {
                    continue;
                }

                if (Make(type) != null)
                {
                    found.Add(type);
                }
            }
        }

        found.Sort((a, b) => string.CompareOrdinal(TypeShownName(a), TypeShownName(b)));
        Creatable.AddOrUpdate(element, found);
        return found;
    }

    // A new `type`, by its default constructor; null when it has none.
    [RequiresUnreferencedCode("Reaches Activator.CreateInstance, which reflects; see open question 6.")]
    private static object? Make(Type type)
    {
        try
        {
            return Activator.CreateInstance(type);
        }
        catch (MissingMethodException)
        {
            return null;
        }
        catch (MemberAccessException)
        {
            return null;
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }

    [RequiresUnreferencedCode("Reaches Activator.CreateInstance, which reflects; see open question 6.")]
    private static object? MakeDefault(Type type) =>
        type.IsValueType ? Activator.CreateInstance(type) : Make(type);

    [RequiresUnreferencedCode("Reaches FieldPropertySource.ShapeOf, which reflects; see open question 6.")]
    private static IList? ListAt(Place target) =>
        (target.Found && (ShapeOf(target.Type) == Shape.List))
            ? target.Read() as IList
            : null;

    // An element inserted (its type's default), removed or moved.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.MakeDefault, which reflects; see open question 6.")]
    private static bool ChangeList(IList list, Type element, ListEdit edit)
    {
        int count = list.Count;
        switch (edit.Kind)
        {
            case ListEdit.ListOp.Insert:
                if ((edit.Index < 0) || (edit.Index > count))
                {
                    return false;
                }

                list.Insert(edit.Index, MakeDefault(element));
                return true;

            case ListEdit.ListOp.Remove:
                if ((edit.Index < 0) || (edit.Index >= count))
                {
                    return false;
                }

                list.RemoveAt(edit.Index);
                return true;

            case ListEdit.ListOp.Move:
                if ((edit.Index < 0) || (edit.Index >= count) || (edit.To < 0) || (edit.To >= count)
                    || (edit.Index == edit.To))
                {
                    return false;
                }

                object? moved = list[edit.Index];
                list.RemoveAt(edit.Index);
                list.Insert(edit.To, moved);
                return true;

            default:
                return false;
        }
    }

    // A list of objects changed: one made (of the type shown as `edit.ElementType`; empty: the first
    // that can be) and inserted, one removed, or one moved.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.CreatableTypes and FieldPropertySource.Make, which reflect; see open question 6.")]
    private static bool ChangeObjectList(IList list, Type element, ListEdit edit)
    {
        switch (edit.Kind)
        {
            case ListEdit.ListOp.Insert:
            {
                if ((edit.Index < 0) || (edit.Index > list.Count))
                {
                    return false;
                }

                object? made = null;
                foreach (Type type in CreatableTypes(element))
                {
                    if ((edit.ElementType.Length != 0) && (TypeShownName(type) != edit.ElementType))
                    {
                        continue;
                    }

                    made = Make(type);
                    break;
                }

                if (made == null)
                {
                    return false;
                }

                list.Insert(edit.Index, made);
                return true;
            }

            case ListEdit.ListOp.Remove:
            case ListEdit.ListOp.Move:
                return ChangeList(list, element, edit);

            default:
                return false;
        }
    }

    // The [InspectorProperty] getter named `name` on `type` (an instance method taking nothing).
    [RequiresUnreferencedCode("Reaches Type.GetMethods, which reflects; see open question 6.")]
    private static MethodInfo? FindAccessor(Type type, string name,
        out InspectorPropertyAttribute? outProperty)
    {
        outProperty = null;
        foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance))
        {
            if (method.GetParameters().Length != 0)
            {
                continue;
            }

            InspectorPropertyAttribute? property =
                method.GetCustomAttribute<InspectorPropertyAttribute>();
            if ((property != null) && (property.Name == name))
            {
                outProperty = property;
                return method;
            }
        }

        return null;
    }

    [RequiresUnreferencedCode("Reaches Type.GetMethods, which reflects; see open question 6.")]
    private static List<(MethodInfo Getter, InspectorPropertyAttribute Property)> Accessors(
        Type type)
    {
        List<(MethodInfo, InspectorPropertyAttribute)> found = [];
        foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance))
        {
            if (method.GetParameters().Length != 0)
            {
                continue;
            }

            InspectorPropertyAttribute? property =
                method.GetCustomAttribute<InspectorPropertyAttribute>();
            if (property != null)
            {
                found.Add((method, property));
            }
        }

        return found;
    }

    private static Variant GuidText(Guid id) =>
        (id == Guid.Empty)
            ? new Variant(string.Empty)
            : new Variant(id.ToString("D", CultureInfo.InvariantCulture));

    private static Guid GuidOf(string text) =>
        Guid.TryParse(text, out Guid id) ? id : Guid.Empty;

    private static long ReadInteger(Type type, object value) =>
        (type == typeof(ulong))
            ? unchecked((long)(ulong)value)
            : ((type == typeof(nuint))
                ? unchecked((long)(ulong)(nuint)value)
                : Convert.ToInt64(value, CultureInfo.InvariantCulture));

    [SuppressMessage(
        "Performance",
        "CA1859:Use concrete types when possible for improved performance",
        Justification = "The boxed value must keep the field's own integer type: a byte field " +
            "takes a boxed byte, and handing back a long would refuse to set it.")]
    private static object WriteInteger(Type type, long value)
    {
        if (type == typeof(sbyte))
        {
            return unchecked((sbyte)value);
        }

        if (type == typeof(byte))
        {
            return unchecked((byte)value);
        }

        if (type == typeof(short))
        {
            return unchecked((short)value);
        }

        if (type == typeof(ushort))
        {
            return unchecked((ushort)value);
        }

        if (type == typeof(int))
        {
            return unchecked((int)value);
        }

        if (type == typeof(uint))
        {
            return unchecked((uint)value);
        }

        if (type == typeof(ulong))
        {
            return unchecked((ulong)value);
        }

        if (type == typeof(nint))
        {
            return unchecked((nint)value);
        }

        if (type == typeof(nuint))
        {
            return unchecked((nuint)(ulong)value);
        }

        return value;
    }

    // A part of a registered value type: the array it is, and the field counting those in use.
    /// A curve's or a gradient's fixed-size part, copied out: a `T[]` field as it stands, or an
    /// inline buffer (Buffer8 and its siblings) through IInlineBuffer, which is the form a value
    /// type keeps its elements in when it must copy with them. Null when there is no such part.
    ///
    /// COPIED OUT, so a write goes back through WriteElementsPart rather than through the array
    /// this hands back: only the array form shares storage with the value.
    [RequiresUnreferencedCode("Reaches Type.GetField, which reflects; see open question 6.")]
    private static T[]? ElementsPart<T>(Type type, object value, string name)
    {
        FieldInfo? field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance);
        return field?.GetValue(value) switch
        {
            T[] array => array,
            IInlineBuffer<T> buffer => buffer.ToArray(),
            _ => null,
        };
    }

    /// `values` into that part, as many as fit; how many landed, or -1 when there is no such part.
    /// An inline buffer is filled and put back, a boxed value being a copy of the field.
    [RequiresUnreferencedCode("Reaches Type.GetField, which reflects; see open question 6.")]
    private static int WriteElementsPart<T>(Type type, object value, string name,
        ReadOnlySpan<T> values)
    {
        FieldInfo? field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance);
        object? raw = field?.GetValue(value);
        if (raw is T[] array)
        {
            int kept = System.Math.Min(values.Length, array.Length);
            values[..kept].CopyTo(array);
            return kept;
        }

        if (raw is IInlineBuffer<T> buffer)
        {
            int kept = buffer.Fill(values);
            field!.SetValue(value, buffer);
            return kept;
        }

        return -1;
    }

    [RequiresUnreferencedCode("Reaches Type.GetField, which reflects; see open question 6.")]
    private static int CountPart(Type type, object value, string name)
    {
        FieldInfo? field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance);
        object? count = field?.GetValue(value);
        return (count == null) ? 0 : Convert.ToInt32(count, CultureInfo.InvariantCulture);
    }

    [RequiresUnreferencedCode("Reaches Type.GetField, which reflects; see open question 6.")]
    private static void SetCountPart(Type type, object value, string name, int count)
    {
        FieldInfo? field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance);
        if (field != null)
        {
            field.SetValue(value, Convert.ChangeType(count, field.FieldType,
                CultureInfo.InvariantCulture));
        }
    }

    [RequiresUnreferencedCode("Reaches FieldPropertySource.MakeDefault and FieldPropertySource.ElementsPart<T>, which reflect; see open question 6.")]
    private static int CurveMost(Type type)
    {
        if (!CurveTypes.TryGetValue(type, out CurveParts parts))
        {
            return 0;
        }

        object? value = MakeDefault(type);
        return (value != null) ? (ElementsPart<CurveKey>(type, value, parts.Keys)?.Length ?? 0) : 0;
    }

    [RequiresUnreferencedCode("Reaches FieldPropertySource.MakeDefault and FieldPropertySource.ElementsPart<T>, which reflect; see open question 6.")]
    private static int GradientMost(Type type)
    {
        if (!GradientTypes.TryGetValue(type, out GradientParts parts))
        {
            return 0;
        }

        object? value = MakeDefault(type);
        if (value == null)
        {
            return 0;
        }

        int colors = ElementsPart<GradientColorStop>(type, value, parts.Colors)?.Length ?? 0;
        int alphas = ElementsPart<GradientAlphaStop>(type, value, parts.Alphas)?.Length ?? 0;
        return System.Math.Min(colors, alphas);
    }

    [RequiresUnreferencedCode("Reaches FieldPropertySource.ElementsPart<T> and FieldPropertySource.CountPart, which reflect; see open question 6.")]
    private static Variant ReadCurve(Type type, object value)
    {
        if (!CurveTypes.TryGetValue(type, out CurveParts parts))
        {
            return default;
        }

        CurveKey[]? keys = ElementsPart<CurveKey>(type, value, parts.Keys);
        if (keys == null)
        {
            return default;
        }

        int count = System.Math.Clamp(CountPart(type, value, parts.Count), 0, keys.Length);
        return Variant.FromCurve(keys[..count]);
    }

    [RequiresUnreferencedCode("Reaches FieldPropertySource.WriteElementsPart<T> and FieldPropertySource.SetCountPart, which reflect; see open question 6.")]
    private static bool WriteCurve(Type type, object value, ReadOnlySpan<CurveKey> keys)
    {
        if (!CurveTypes.TryGetValue(type, out CurveParts parts))
        {
            return false;
        }

        int kept = WriteElementsPart(type, value, parts.Keys, keys);
        if (kept < 0)
        {
            return false;
        }

        SetCountPart(type, value, parts.Count, kept);
        return true;
    }

    [RequiresUnreferencedCode("Reaches Type.GetField, which reflects; see open question 6.")]
    private static Variant ReadGradient(Type type, object value)
    {
        if (!GradientTypes.TryGetValue(type, out GradientParts parts))
        {
            return default;
        }

        ColorGradient gradient = new ColorGradient();
        if (ElementsPart<GradientColorStop>(type, value, parts.Colors) is
            GradientColorStop[] colors)
        {
            int count = System.Math.Clamp(CountPart(type, value, parts.ColorCount), 0,
                colors.Length);
            for (int i = 0; i < count; i++)
            {
                gradient.Colors.Add(colors[i]);
            }
        }

        if (ElementsPart<GradientAlphaStop>(type, value, parts.Alphas) is
            GradientAlphaStop[] alphas)
        {
            int count = System.Math.Clamp(CountPart(type, value, parts.AlphaCount), 0,
                alphas.Length);
            for (int i = 0; i < count; i++)
            {
                gradient.Alphas.Add(alphas[i]);
            }
        }

        FieldInfo? blend = type.GetField(parts.Interpolation, BindingFlags.Public
            | BindingFlags.NonPublic | BindingFlags.Instance);
        if (blend?.GetValue(value) is GradientInterpolation interpolation)
        {
            gradient.Interpolation = interpolation;
        }

        return new Variant(gradient);
    }

    [RequiresUnreferencedCode("Reaches Type.GetField, which reflects; see open question 6.")]
    private static bool WriteGradient(Type type, object value, ColorGradient gradient)
    {
        if (!GradientTypes.TryGetValue(type, out GradientParts parts))
        {
            return false;
        }

        int keptColors = WriteElementsPart<GradientColorStop>(type, value, parts.Colors,
            CollectionsMarshal.AsSpan(gradient.Colors));
        int keptAlphas = WriteElementsPart<GradientAlphaStop>(type, value, parts.Alphas,
            CollectionsMarshal.AsSpan(gradient.Alphas));
        if ((keptColors < 0) || (keptAlphas < 0))
        {
            return false;
        }

        SetCountPart(type, value, parts.ColorCount, keptColors);
        SetCountPart(type, value, parts.AlphaCount, keptAlphas);
        FieldInfo? blend = type.GetField(parts.Interpolation, BindingFlags.Public
            | BindingFlags.NonPublic | BindingFlags.Instance);
        blend?.SetValue(value, gradient.Interpolation);
        return true;
    }

    private static void ListParts(int count, bool euler, List<PropertyInfo> outInfos)
    {
        string[] floats = ["x", "y", "z", "w"];
        string[] shownFloats = ["X", "Y", "Z", "W"];
        string[] angles = ["pitch", "yaw", "roll"];

        // Shown as the axes they turn about (pitch about X, yaw about Y, roll about Z), so a
        // rotation reads like the position and scale beside it.
        string[] shownAngles = ["X", "Y", "Z"];
        for (int i = 0; i < count; i++)
        {
            outInfos.Add(new PropertyInfo
            {
                Name = euler ? angles[i] : floats[i],
                DisplayName = euler ? shownAngles[i] : shownFloats[i],
                Kind = PropertyKind.Float,
                Step = euler ? 1.0 : 0.01,
            });
        }
    }

    private static float AngleOf(Quaternion rotation, int euler)
    {
        CoreMath.ToYawPitchRoll(rotation, out float yaw, out float pitch, out float roll);
        return (euler == 0) ? pitch : ((euler == 1) ? yaw : roll);
    }

    private static Quaternion WithAngle(Quaternion rotation, int euler, float radians)
    {
        CoreMath.ToYawPitchRoll(rotation, out float yaw, out float pitch, out float roll);
        if (euler == 0)
        {
            pitch = radians;
        }
        else if (euler == 1)
        {
            yaw = radians;
        }
        else
        {
            roll = radians;
        }

        return CoreMath.FromYawPitchRoll(yaw, pitch, roll);
    }

    private static float PartOf(object value, int part)
    {
        if (value is Float2 two)
        {
            return (part == 0) ? two.X : two.Y;
        }

        if (value is Float3 three)
        {
            return (part == 0) ? three.X : ((part == 1) ? three.Y : three.Z);
        }

        Float4 four = (Float4)value;
        return (part == 0) ? four.X : ((part == 1) ? four.Y : ((part == 2) ? four.Z : four.W));
    }

    private static object WithPart(object value, int part, float number)
    {
        if (value is Float2 two)
        {
            return (part == 0) ? new Float2(number, two.Y) : new Float2(two.X, number);
        }

        if (value is Float3 three)
        {
            return part switch
            {
                0 => new Float3(number, three.Y, three.Z),
                1 => new Float3(three.X, number, three.Z),
                _ => new Float3(three.X, three.Y, number),
            };
        }

        Float4 four = (Float4)value;
        return part switch
        {
            0 => new Float4(number, four.Y, four.Z, four.W),
            1 => new Float4(four.X, number, four.Z, four.W),
            2 => new Float4(four.X, four.Y, number, four.W),
            _ => new Float4(four.X, four.Y, four.Z, number),
        };
    }

    private static Color ColorOfFloat4(Float4 value) =>
        new Color(value.X, value.Y, value.Z, value.W);

    private static Float4 Float4OfColor(Color value) =>
        new Float4(value.R, value.G, value.B, value.A);

    private object? Address(int index) =>
        ((index >= 0) && (index < m_count)) ? m_resolve(index) : null;

    private bool IsEditing(string path) =>
        (m_editPath.Length != 0) && (m_editPath == path) && (m_originals.Count == m_count);

    private void Committed(string path) => m_onCommitted?.Invoke(path);

    [RequiresUnreferencedCode("Reaches FieldPropertySource.Resolve and FieldPropertySource.Write, which reflect; see open question 6.")]
    private void PutOriginalsBack()
    {
        for (int i = 0; i < System.Math.Min(m_count, m_originals.Count); i++)
        {
            object? value = Address(i);
            if (value != null)
            {
                _ = Write(Resolve(m_editPath, value), m_originals[i]);
            }
        }
    }

    // `write` applied to object `index`'s value at `path` under `root` (flags keep the bits outside
    // its mask, over what the edit began with).
    [RequiresUnreferencedCode("Reaches FieldPropertySource.Resolve, FieldPropertySource.Write and FieldPropertySource.Read, which reflect; see open question 6.")]
    private void WriteAt(string path, object root, int index, PropertyWrite write)
    {
        Place target = Resolve(path, root);
        if (write.Mask == ~0UL)
        {
            _ = Write(target, write.Value);
            return;
        }

        Variant old = (index < m_originals.Count) ? m_originals[index] : Read(target);
        _ = Write(target, Toolkit.ApplyPropertyWrite(old, write));
    }

    // Object `index`'s top-level rows, each its name and its value as CopyValue writes it.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.ValueText, which reflects; see open question 6.")]
    private string WriteState(int index)
    {
        object? root = Address(index);
        if (root == null)
        {
            return string.Empty;
        }

        StringBuilder text = new StringBuilder();
        List<PropertyInfo> infos = [];
        ListProperties(string.Empty, infos);
        foreach (PropertyInfo info in infos)
        {
            _ = text.Append(info.Name);
            _ = text.Append('=');
            _ = text.Append(ValueText(Resolve(info.Name, root)));
            _ = text.Append('\n');
        }

        return text.ToString();
    }

    // What `target` holds as text: an angle as its number, else its JSON; nothing when it is not
    // there.
    [RequiresUnreferencedCode("Reaches FieldJson.ValueJson, which reflects; see open question 6.")]
    private static string ValueText(Place target)
    {
        if (!target.Found)
        {
            return string.Empty;
        }

        if (target.Euler >= 0)
        {
            return Read(target).AsFloat.ToString("R", CultureInfo.InvariantCulture);
        }

        object? value = target.Read();
        if (value == null)
        {
            return FieldJson.ValueJson(target.Type!, null).ToJson();
        }

        if (target.AsColor && (value is Float4 four))
        {
            return FieldJson.ValueJson(typeof(Color), ColorOfFloat4(four)).ToJson();
        }

        return FieldJson.ValueJson(target.Type!, value).ToJson();
    }

    [RequiresUnreferencedCode("Reaches FieldPropertySource.Resolve, FieldPropertySource.ShapeOf and FieldPropertySource.ListFields, which reflect; see open question 6.")]
    private void ListProperties(string parent, List<PropertyInfo> outInfos)
    {
        Place target = Resolve(parent, Address(0));
        if (!target.Found || (target.Euler >= 0))
        {
            return;
        }

        // An object held by reference (a list's module under an abstract base) is shaped by its own
        // type.
        Type? shaped = target.Type;
        if ((shaped != null) && shaped.IsClass && (shaped != typeof(string))
            && (ElementOf(shaped) == null))
        {
            object? held = target.Read();
            if (held != null)
            {
                shaped = held.GetType();
            }
        }

        Shape shape = target.AsColor ? Shape.Color : ShapeOf(shaped);
        switch (shape)
        {
            case Shape.Float2:
                ListParts(2, false, outInfos);
                break;

            case Shape.Float3:
                ListParts(3, false, outInfos);
                break;

            case Shape.Float4:
                ListParts(4, false, outInfos);
                break;

            case Shape.Quaternion:
                ListParts(3, true, outInfos);
                break;

            case Shape.List:
                ListElements(parent, target, outInfos);
                break;

            case Shape.Group:
                ListFields(parent, target, shaped!, outInfos);
                break;

            default:
                break;
        }
    }

    [RequiresUnreferencedCode("Reaches FieldPropertySource.ShownFields and FieldPropertySource.Accessors, which reflect; see open question 6.")]
    private void ListFields(string parent, Place group, Type type, List<PropertyInfo> outInfos)
    {
        foreach (FieldInfo field in ShownFields(type))
        {
            PropertyInfo info = new PropertyInfo
            {
                Name = field.Name,
                DisplayName = field.GetCustomAttribute<DisplayNameAttribute>()?.Name
                    ?? Toolkit.ReadablePropertyName(field.Name),
                Description = field.GetCustomAttribute<DescriptionAttribute>()?.Text
                    ?? string.Empty,
                ReadOnly = group.ReadOnly
                    || (field.GetCustomAttribute<ReadOnlyAttribute>() != null),
            };
            DescribeType(field.FieldType, info);

            // Four floats kept as a colour (a particle's tint): one colour, as a Color is.
            AsColorAttribute? asColor = field.GetCustomAttribute<AsColorAttribute>();
            if ((field.FieldType == typeof(Float4)) && (asColor != null))
            {
                info.Kind = PropertyKind.Color;
                info.Hint = string.Empty;
                info.ShowsAlpha = asColor.ShowsAlpha;
            }

            // A guid that says what it is the id of: a slot for that.
            if ((info.Kind == PropertyKind.Reference) && (info.ReferenceType == null))
            {
                info.ReferenceType = ReferenceOf(field);
            }

            RangeAttribute? range = field.GetCustomAttribute<RangeAttribute>();
            if (range != null)
            {
                info.HasRange = true;
                info.Min = range.Min;
                info.Max = range.Max;
                info.Step = range.Step;

                // A ranged float slides over its range (an integer's range only bounds its field).
                if ((info.Kind == PropertyKind.Float) && (info.Hint.Length == 0))
                {
                    info.Hint = "slider";
                }
            }

            foreach (Func<FieldInfo, string> hintOf in HintAttributes)
            {
                if (info.Hint.Length == 0)
                {
                    info.Hint = hintOf(field);
                }
            }

            VisibleWhenAttribute? visible = field.GetCustomAttribute<VisibleWhenAttribute>();
            if (visible != null)
            {
                info.Visible = Holds(parent, visible.Condition);
            }

            outInfos.Add(info);
        }

        // The computed rows, after the fields.
        foreach ((MethodInfo getter, InspectorPropertyAttribute property) in Accessors(type))
        {
            PropertyInfo info = new PropertyInfo
            {
                Name = property.Name,
                DisplayName = getter.GetCustomAttribute<DisplayNameAttribute>()?.Name
                    ?? Toolkit.ReadablePropertyName(property.Name),
                Description = getter.GetCustomAttribute<DescriptionAttribute>()?.Text
                    ?? string.Empty,
                ReadOnly = group.ReadOnly || (property.Setter.Length == 0),
            };
            DescribeType(getter.ReturnType, info);
            RangeAttribute? range = getter.GetCustomAttribute<RangeAttribute>();
            if (range != null)
            {
                info.HasRange = true;
                info.Min = range.Min;
                info.Max = range.Max;
                info.Step = range.Step;
                if ((info.Kind == PropertyKind.Float) && (info.Hint.Length == 0))
                {
                    info.Hint = "slider";
                }
            }

            outInfos.Add(info);
        }
    }

    [RequiresUnreferencedCode("Reaches FieldPropertySource.Resolve, FieldPropertySource.DescribeType and FieldPropertySource.ShapeOf, which reflect; see open question 6.")]
    private void ListElements(string parent, Place target, List<PropertyInfo> outInfos)
    {
        // The elements every object has.
        int count = int.MaxValue;
        for (int i = 0; i < m_count; i++)
        {
            object? value = Address(i);
            IList? list = (value != null) ? ListAt(Resolve(parent, value)) : null;
            count = System.Math.Min(count, (list != null) ? list.Count : 0);
        }

        Type? element = ElementOf(target.Type);
        if ((count == int.MaxValue) || (element == null))
        {
            return;
        }

        // The first object's, for its elements' own types.
        IList? first = ListAt(target);
        for (int i = 0; i < count; i++)
        {
            PropertyInfo info = new PropertyInfo
            {
                Name = i.ToString(CultureInfo.InvariantCulture),
                ReadOnly = target.ReadOnly,
            };
            DescribeType(element, info);

            // A list of ids names what its elements point at, by its own field's [References].
            if ((info.Kind == PropertyKind.Reference) && (info.ReferenceType == null))
            {
                info.ReferenceType = target.ElementReference;
            }

            object? held = (HoldsObjectElements(element) && (first != null) && (i < first.Count))
                ? first[i]
                : null;
            if (held != null)
            {
                // A module by its own type: a group of its own fields.
                info.Kind = PropertyKind.Group;
                info.Hint = string.Empty;
                info.DisplayName = string.Create(CultureInfo.InvariantCulture,
                    $"{TypeShownName(held.GetType())} {i + 1}");
            }
            else if (ShapeOf(element) == Shape.Group)
            {
                info.DisplayName = string.Create(CultureInfo.InvariantCulture,
                    $"{element.Name} {i + 1}");
            }
            else
            {
                info.DisplayName = string.Create(CultureInfo.InvariantCulture,
                    $"Element {i + 1}");
            }

            outInfos.Add(info);
        }
    }

    // A type's kind as a row: what a field or an element is.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.CreatableTypes, which reflects; see open question 6.")]
    private static void DescribeType(Type type, PropertyInfo info)
    {
        switch (ShapeOf(type))
        {
            case Shape.Bool:
                info.Kind = PropertyKind.Bool;
                break;

            case Shape.Integer:
                info.Kind = PropertyKind.Integer;
                break;

            case Shape.Float:
                info.Kind = PropertyKind.Float;
                break;

            case Shape.String:
                info.Kind = PropertyKind.String;
                break;

            case Shape.Enum:
            {
                info.Kind = PropertyKind.Enum;
                string[] names = Enum.GetNames(type);
                Array values = Enum.GetValuesAsUnderlyingType(type);
                for (int i = 0; i < names.Length; i++)
                {
                    info.AddChoice(Toolkit.ReadablePropertyName(names[i]),
                        Convert.ToInt64(values.GetValue(i), CultureInfo.InvariantCulture));
                }

                break;
            }

            case Shape.Float2:
                info.Kind = PropertyKind.Group;
                info.Hint = "Float2";
                break;

            case Shape.Float3:
                info.Kind = PropertyKind.Group;
                info.Hint = "Float3";
                break;

            case Shape.Float4:
                info.Kind = PropertyKind.Group;
                info.Hint = "Float4";
                break;

            case Shape.Quaternion:
                info.Kind = PropertyKind.Group;

                // Euler degrees.
                info.Hint = "Float3";
                break;

            case Shape.Color:
                info.Kind = PropertyKind.Color;
                break;

            case Shape.Curve:
                info.Kind = PropertyKind.Curve;
                info.MaxCount = (uint)CurveMost(type);
                break;

            case Shape.Gradient:
                info.Kind = PropertyKind.Gradient;
                info.MaxCount = (uint)GradientMost(type);
                break;

            case Shape.Guid:
                info.Kind = PropertyKind.Reference;
                break;

            case Shape.Reference:
                info.Kind = PropertyKind.Reference;
                info.ReferenceType = ReferenceShape.Target(type);
                break;

            case Shape.List:
            {
                info.Kind = PropertyKind.List;
                Type? element = ElementOf(type);
                if (!info.ReadOnly && MayChangeList(element))
                {
                    info.ListOps = Toolkit.PropertyListAdd | Toolkit.PropertyListRemove
                        | Toolkit.PropertyListMove;
                }
                else if (!info.ReadOnly && HoldsObjectElements(element))
                {
                    // Objects: an add chooses among the types that can be made.
                    List<Type> creatable = CreatableTypes(element!);
                    foreach (Type made in creatable)
                    {
                        info.ElementTypes.Add(TypeShownName(made));
                    }

                    info.ListOps = Toolkit.PropertyListRemove | Toolkit.PropertyListMove;
                    if (creatable.Count > 0)
                    {
                        info.ListOps |= Toolkit.PropertyListAdd;
                    }
                }

                break;
            }

            case Shape.Group:
                info.Kind = PropertyKind.Group;
                break;

            case Shape.EntityRef:
                info.Kind = PropertyKind.Reference;
                info.Hint = EntityRefHint;
                break;

            default:
                // For an application's editor by its type's name; none yet says no editor fits.
                info.Kind = PropertyKind.Group;
                info.Hint = type.Name;
                break;
        }
    }

    // Whether the sibling a [VisibleWhen] condition names meets it, in every object.
    private bool Holds(string group, string condition)
    {
        string name = VisibleCondition.PropertyOf(condition);
        if (name.Length == 0)
        {
            return true;
        }

        string sibling = Toolkit.JoinPropertyPath(group, name);
        for (int i = 0; i < m_count; i++)
        {
            Variant value = GetValue(sibling, i);
            long held = (value.Kind == VariantType.Bool) ? (value.AsBool ? 1 : 0) : value.AsInt;
            if (!VisibleCondition.Met(condition, held))
            {
                return false;
            }
        }

        return true;
    }

    // The value paths under `path` (itself when it is one), for a revert.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.Resolve and FieldPropertySource.ShapeOf, which reflect; see open question 6.")]
    private void CollectValues(string path, List<string> outPaths)
    {
        Place target = Resolve(path, Address(0));
        if (!target.Found)
        {
            return;
        }

        Shape shape = (target.Euler >= 0)
            ? Shape.Float
            : (target.AsColor ? Shape.Color : ShapeOf(target.Type));
        if (shape == Shape.List)
        {
            // A list keeps its elements.
            return;
        }

        if ((shape != Shape.Group) && (shape != Shape.Float2) && (shape != Shape.Float3)
            && (shape != Shape.Float4) && (shape != Shape.Quaternion))
        {
            if ((shape != Shape.Other) && !target.ReadOnly)
            {
                outPaths.Add(path);
            }

            return;
        }

        if (shape == Shape.Quaternion)
        {
            // Whole, not by its angles.
            outPaths.Add(path);
            return;
        }

        List<PropertyInfo> infos = [];
        GetProperties(path, infos);
        foreach (PropertyInfo info in infos)
        {
            if (info.ReadOnly)
            {
                continue;
            }

            CollectValues(Toolkit.JoinPropertyPath(path, info.Name), outPaths);
        }
    }

    // What `path` names under `root`: each segment a field, a part of a Float, an angle of a
    // Quaternion, or an element of a list by its index.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.FindAccessor, which reflects; see open question 6.")]
    private Place Resolve(string path, object? root)
    {
        Place place = new Place(root, m_type);
        if ((root == null) || (path.Length == 0))
        {
            return place;
        }

        foreach (string segment in path.Split('.'))
        {
            if (!place.Found || (place.Euler >= 0) || place.Accessor)
            {
                // An accessor's row is a value, no parts.
                return Place.None;
            }

            Shape shape = place.AsColor ? Shape.Color : ShapeOf(place.Type);

            // An object held by reference (a list's module): its own type's fields, not its slot's
            // type's (an abstract base may have none).
            if ((place.Type != null) && place.Type.IsClass && (place.Type != typeof(string))
                && (ElementOf(place.Type) == null))
            {
                object? held = place.Read();
                if (held == null)
                {
                    return Place.None;
                }

                shape = ShapeOf(held.GetType());
                place = place.AsHeld(held.GetType());
            }

            switch (shape)
            {
                case Shape.Quaternion:
                {
                    int angle = AngleIndex(segment);
                    if (angle < 0)
                    {
                        return Place.None;
                    }

                    place = place.WithEuler(angle);
                    break;
                }

                case Shape.Float2:
                case Shape.Float3:
                case Shape.Float4:
                {
                    int part = PartIndex(segment, PartCount(place.Type));
                    if (part < 0)
                    {
                        return Place.None;
                    }

                    place = place.Step(new Hop(StepKind.Part, null, part, null, null),
                        typeof(float));
                    break;
                }

                case Shape.List:
                {
                    IList? list = ListAt(place);
                    if (!int.TryParse(segment, CultureInfo.InvariantCulture, out int index)
                        || (list == null) || (index < 0) || (index >= list.Count))
                    {
                        return Place.None;
                    }

                    place = place.Step(new Hop(StepKind.Element, null, index, null, null),
                        ElementOf(place.Type)!);
                    place.ElementReference = null;
                    break;
                }

                case Shape.Group:
                {
                    Type type = place.Type!;
                    FieldInfo? field = ShownField(type, segment);
                    if (field == null)
                    {
                        // An [InspectorProperty] row by its name.
                        MethodInfo? getter = FindAccessor(type, segment,
                            out InspectorPropertyAttribute? property);
                        if ((getter == null) || (property == null))
                        {
                            return Place.None;
                        }

                        bool readOnly = place.ReadOnly || (property.Setter.Length == 0);
                        place = place.Step(new Hop(StepKind.Accessor, null, 0, getter, property),
                            getter.ReturnType);
                        place.Accessor = true;
                        place.ReadOnly = readOnly;
                        place.AsColor = false;
                        place.ElementReference = null;
                        continue;
                    }

                    bool fieldReadOnly = place.ReadOnly
                        || (field.GetCustomAttribute<ReadOnlyAttribute>() != null);
                    Type? elementReference = (ElementOf(field.FieldType) != null)
                        ? ReferenceOf(field)
                        : null;
                    bool asColor = (field.FieldType == typeof(Float4))
                        && (field.GetCustomAttribute<AsColorAttribute>() != null);
                    place = place.Step(new Hop(StepKind.Field, field, 0, null, null),
                        field.FieldType);
                    place.ReadOnly = fieldReadOnly;
                    place.AsColor = asColor;
                    place.ElementReference = elementReference;
                    break;
                }

                default:
                    return Place.None;
            }
        }

        return place;
    }

    // The value at `target` as the grid reads it.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.ReadGradient, which reflects; see open question 6.")]
    private static Variant Read(Place target)
    {
        if (!target.Found)
        {
            return default;
        }

        if (target.Euler >= 0)
        {
            object? rotation = target.Read();
            return (rotation is Quaternion quaternion)
                ? new Variant((double)CoreMath.RadiansToDegrees(
                    AngleOf(quaternion, target.Euler)))
                : default;
        }

        object? value = target.Read();
        Shape shape = target.AsColor ? Shape.Color : ShapeOf(target.Type);
        if (shape == Shape.List)
        {
            return new Variant((long)((value is IList list) ? list.Count : 0));
        }

        if (value == null)
        {
            return (shape == Shape.String) ? new Variant(string.Empty) : default;
        }

        switch (shape)
        {
            case Shape.Bool:
                return new Variant((bool)value);

            case Shape.Integer:
                return new Variant(ReadInteger(target.Type!, value));

            case Shape.Float:
                return new Variant((target.Type == typeof(float))
                    ? (double)(float)value
                    : (double)value);

            case Shape.String:
                return new Variant((string)value);

            case Shape.Enum:
                return new Variant(Convert.ToInt64(value, CultureInfo.InvariantCulture));

            case Shape.Color:
                return new Variant((value is Float4 four)
                    ? ColorOfFloat4(four)
                    : (Color)value);

            case Shape.Curve:
                return ReadCurve(target.Type!, value);

            case Shape.Gradient:
                return ReadGradient(target.Type!, value);

            case Shape.Guid:
                return GuidText((Guid)value);

            case Shape.Reference:
                return ReferenceShape.Id(value).TryGetValue(out Guid id)
                    ? GuidText(id)
                    : new Variant(string.Empty);

            case Shape.EntityRef:
                return GuidText(((EntityRef)value).Id);

            default:
                return default;
        }
    }

    // Writes `value` at `target`; false when it is not writable there.
    [RequiresUnreferencedCode("Reaches Place.Write and FieldPropertySource.WriteGradient, which reflect; see open question 6.")]
    private bool Write(Place target, Variant value)
    {
        if (!target.Found || target.ReadOnly || value.IsEmpty)
        {
            return false;
        }

        if (target.Euler >= 0)
        {
            object? rotation = target.Read();
            if (rotation is not Quaternion quaternion)
            {
                return false;
            }

            return target.Write(WithAngle(quaternion, target.Euler,
                CoreMath.DegreesToRadians((float)value.AsFloat)));
        }

        Shape shape = target.AsColor ? Shape.Color : ShapeOf(target.Type);
        switch (shape)
        {
            case Shape.Bool:
                return target.Write(value.AsBool);

            case Shape.Integer:
                return target.Write(WriteInteger(target.Type!, value.AsInt));

            case Shape.Float:
                // Boxed as the FIELD's own type: a float field refuses a boxed double, and a
                // conditional over the two unifies to double, which is how this read as correct
                // and was not (Editor.App.Tests found it).
                if (target.Type == typeof(float))
                {
                    return target.Write((float)value.AsFloat);
                }

                return target.Write(value.AsFloat);

            case Shape.String:
                return target.Write(value.AsString);

            case Shape.Enum:
                return target.Write(Enum.ToObject(target.Type!, value.AsInt));

            case Shape.Color:
                return target.Write(target.AsColor
                    ? Float4OfColor(value.AsColor)
                    : value.AsColor);

            case Shape.Curve:
            {
                object? held = target.Read();
                if ((value.Kind != VariantType.Curve) || (held == null)
                    || !WriteCurve(target.Type!, held, value.AsCurve))
                {
                    return false;
                }

                return target.Write(held);
            }

            case Shape.Gradient:
            {
                object? held = target.Read();
                if ((value.Kind != VariantType.Gradient) || (held == null)
                    || !WriteGradient(target.Type!, held, value.AsGradient))
                {
                    return false;
                }

                return target.Write(held);
            }

            case Shape.Guid:
                return target.Write(GuidOf(value.AsString));

            case Shape.Reference:
            {
                object? held = target.Read();
                if ((held == null)
                    || ReferenceShape.Assign(held, GuidOf(value.AsString), m_resources).IsError)
                {
                    return false;
                }

                return target.Write(held);
            }

            case Shape.EntityRef:
            {
                object? held = target.Read();
                if (held is not EntityRef entity)
                {
                    return false;
                }

                entity.Id = GuidOf(value.AsString);
                return target.Write(entity);
            }

            default:
                return false;
        }
    }

    // A pasted JSON value as what `target` holds; empty when it is no value of its kind.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.ShapeOf, which reflects; see open question 6.")]
    private static Variant ValueOf(Place target, JsonValue? json)
    {
        if (json == null)
        {
            return default;
        }

        Shape shape = (target.Euler >= 0)
            ? Shape.Float
            : (target.AsColor ? Shape.Color : ShapeOf(target.Type));
        switch (shape)
        {
            case Shape.Bool:
                return json.IsBool ? new Variant(json.AsBool()) : default;

            case Shape.Integer:
                return json.IsNumber ? new Variant((long)json.AsNumber()) : default;

            case Shape.Float:
                return json.IsNumber ? new Variant(json.AsNumber()) : default;

            case Shape.String:
                return json.IsString ? new Variant(json.AsString()) : default;

            case Shape.Enum:
                return FieldJson.EnumValueOf(target.Type!, json, out long number)
                    ? new Variant(number)
                    : default;

            case Shape.Color:
                return (FieldJson.TryLeafValue(typeof(Color), json, out object? leaf)
                    && (leaf is Color color))
                    ? new Variant(color)
                    : default;

            case Shape.Guid:
            case Shape.Reference:
            case Shape.EntityRef:
                if (json.IsNull)
                {
                    return new Variant(string.Empty);
                }

                return (json.IsString && Guid.TryParse(json.AsString(), out _))
                    ? new Variant(json.AsString())
                    : default;

            default:
                return default;
        }
    }

    /// Where a value type registered as a curve keeps its keys, by field name: an array of CurveKey
    /// (its Length the most keys) and the integer counting those in use.
    public readonly struct CurveParts
    {
        public CurveParts(string keys, string count)
        {
            Keys = keys;
            Count = count;
        }

        public string Keys { get; }

        public string Count { get; }
    }

    /// Where a value type registered as a gradient keeps its parts, by field name: arrays of
    /// GradientColorStop and GradientAlphaStop, the integers counting those in use, and its
    /// GradientInterpolation.
    public readonly struct GradientParts
    {
        public GradientParts(string colors, string colorCount, string alphas, string alphaCount,
            string interpolation)
        {
            Colors = colors;
            ColorCount = colorCount;
            Alphas = alphas;
            AlphaCount = alphaCount;
            Interpolation = interpolation;
        }

        public string Colors { get; }

        public string ColorCount { get; }

        public string Alphas { get; }

        public string AlphaCount { get; }

        public string Interpolation { get; }
    }

    // One step of a path: a field, a list's element, a float's part, or an [InspectorProperty].
    private readonly struct Hop
    {
        public Hop(StepKind kind, FieldInfo? field, int index, MethodInfo? getter,
            InspectorPropertyAttribute? property)
        {
            Kind = kind;
            Field = field;
            Index = index;
            Getter = getter;
            Property = property;
        }

        public StepKind Kind { get; }

        public FieldInfo? Field { get; }

        public int Index { get; }

        public MethodInfo? Getter { get; }

        public InspectorPropertyAttribute? Property { get; }
    }

    // A place a path names in one object: the root value, the steps down to it, and what it is.
    // Where the Beef held an address, this walks boxed values: a read gets each step's value, a
    // write sets the leaf and then puts each container back up the chain, so a value type nested in
    // a value type lands where it came from.
    private sealed class Place
    {
        public static readonly Place None = new Place(null, null);

        private readonly List<Hop> m_hops = [];

        public Place(object? root, Type? type)
        {
            Root = root;
            Type = type;
        }

        public object? Root { get; }

        public Type? Type { get; private set; }

        public int Euler { get; private set; } = -1;

        public bool ReadOnly { get; set; }

        /// A Float4 field marked [AsColor]: one colour, not its parts.
        public bool AsColor { get; set; }

        /// What a list field's Guid elements point at (its [References]); null: nothing named.
        public Type? ElementReference { get; set; }

        /// An [InspectorProperty] row: a value, with no parts.
        public bool Accessor { get; set; }

        public bool Found => (Root != null) && (Type != null);

        /// This place with one more step down to `type`.
        public Place Step(Hop hop, Type type)
        {
            Place next = new Place(Root, type)
            {
                ReadOnly = ReadOnly,
                Euler = Euler,
            };
            next.m_hops.AddRange(m_hops);
            next.m_hops.Add(hop);
            return next;
        }

        /// This place read as the type the object it holds actually is.
        public Place AsHeld(Type held)
        {
            Type = held;
            return this;
        }

        /// This place as one of a Quaternion's Euler angles.
        public Place WithEuler(int angle)
        {
            Place next = new Place(Root, Type)
            {
                ReadOnly = ReadOnly,
                AsColor = AsColor,
                Euler = angle,
            };
            next.m_hops.AddRange(m_hops);
            return next;
        }

        /// The value here, or null when a step on the way holds none.
        public object? Read()
        {
            object? current = Root;
            foreach (Hop hop in m_hops)
            {
                if (current == null)
                {
                    return null;
                }

                current = ValueOfHop(hop, current);
            }

            return current;
        }

        /// `value` here, put back up the chain; false when a step on the way holds nothing or a
        /// setter refused it.
        [RequiresUnreferencedCode("Reaches Type.GetMethod, which reflects; see open question 6.")]
        public bool Write(object value)
        {
            if (Root == null)
            {
                return false;
            }

            // The containers on the way down, so each is put back after the one under it.
            object?[] containers = new object?[m_hops.Count + 1];
            containers[0] = Root;
            for (int i = 0; i < m_hops.Count; i++)
            {
                if (containers[i] == null)
                {
                    return false;
                }

                containers[i + 1] = ValueOfHop(m_hops[i], containers[i]!);
            }

            object? carried = value;
            for (int i = m_hops.Count - 1; i >= 0; i--)
            {
                object container = containers[i]!;
                Hop hop = m_hops[i];
                switch (hop.Kind)
                {
                    case StepKind.Field:
                        hop.Field!.SetValue(container, carried);
                        carried = container;
                        break;

                    case StepKind.Element:
                        ((IList)container)[hop.Index] = carried;
                        carried = container;
                        break;

                    case StepKind.Part:
                        // A float's part: the whole value again with that part replaced, which the
                        // step above puts back where it came from.
                        carried = WithPart(container, hop.Index,
                            Convert.ToSingle(carried, CultureInfo.InvariantCulture));
                        break;

                    case StepKind.Accessor:
                    {
                        if ((hop.Property == null) || (hop.Property.Setter.Length == 0))
                        {
                            return false;
                        }

                        MethodInfo? setter = container.GetType().GetMethod(hop.Property.Setter,
                            BindingFlags.Public | BindingFlags.NonPublic
                            | BindingFlags.Instance);
                        if (setter == null)
                        {
                            return false;
                        }

                        _ = setter.Invoke(container, [carried]);
                        carried = container;
                        break;
                    }

                    default:
                        return false;
                }
            }

            return true;
        }

        private static object? ValueOfHop(Hop hop, object container) => hop.Kind switch
        {
            StepKind.Field => hop.Field!.GetValue(container),
            StepKind.Element => ((IList)container)[hop.Index],
            StepKind.Part => PartOf(container, hop.Index),
            StepKind.Accessor => hop.Getter!.Invoke(container, null),
            _ => null,
        };

    }
}
