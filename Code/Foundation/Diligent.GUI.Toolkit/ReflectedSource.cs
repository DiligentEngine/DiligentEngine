using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Diligent.Core.Serialization;

namespace Diligent.GUI;

// The property source over the GUI's reflection: one reflected object or several of one type, their
// properties as the grid's paths. A type is reflected by its [GuiReflect] table (GuiTypeInfo): its
// [GuiProperty] properties, its base's after its own, each read and written through its table's
// get and set, with what an inspector reads of each beside it.
//   - bool, every integer width, float, double and text are values; an enum is choices from its
//     cases, or flags with GuiPropertyFlags.BitFlags (read and written as an integer); a property
//     without a setter is read only (but a list, changed in place, needs none).
//   - A Color is a colour, its alpha hidden with NoAlpha; a Float4 with HdrColor (sRGB rgb, a
//     linear intensity in w) is an HDR colour, hinted "ColorHdr", its parts `color` and
//     `intensity` (shown in stops); a Float4 with Color is a colour as a Color is (four floats a
//     runtime keeps its tints in), NoAlpha hiding its alpha.
//   - Float2, Float3 and Float4 are groups hinted with their names, their parts x, y, z, w; a
//     Quaternion is a Float3 group of Euler degrees (pitch, yaw, roll) the source converts, as the
//     editor's Transform row does; a node held by a property is a group of its own table's
//     properties, and a value struct (its [GuiProperty] fields) a group of its fields, read from a
//     copy and written back whole through what holds it.
//   - A List<T> is a list (its [GuiList] most, a bounded array's), its elements by index; a list of
//     objects adds by type, the [GuiReflect] types its [GuiList] names, by their [DisplayName].
//   - Core's Curve is one value of kind Curve, its keys whole; the GUI's ColorGradient is one value
//     of kind Gradient. A value struct the application registers as a curve (its List<CurveKey>)
//     or a gradient (its lists of stops and its blend) is one value of that kind too: the toolkit
//     names no runtime type, the application says which of its types these are and where their
//     parts are.
//   - A reference is one value of kind Reference, its Guid as text (empty: none), naming the type
//     it points at: a type the application's reference shape takes (an engine's Ref<T>), a write
//     dropping its binding so the next resolve binds the new id; a value struct the application
//     registers as a reference (its Guid field, by name), naming itself and hinted with its name,
//     so the application's editor for it is chosen before the one for asset references; and a bare
//     Guid, naming the type its member's [GuiReference] names, else nothing in particular; a list
//     of bare Guids names its elements' by its own member's. The toolkit has no slot: by default a
//     reference shows as its Guid's text, and the application registers its editor for the kind.
//   - Any other type is a group hinted with its type's name, for an application's editor; with no
//     editor, the grid's row saying no editor fits.
//   - A row says its [DisplayName], else its property's name made readable; its [Description], its
//     [Range] (min, max, step; a ranged float hinted "slider") and its [VisibleWhen] ("Kind", or
//     "Kind=1,2" of its raw integer, a sibling's; shown when it holds for every object).
// Defaults: the type's, read from an instance its creator makes, under any an application stacks
// over it (a prefab's, by path and object); a revert puts each object's own back, a list whole from
// the type's instance.
// Writes go through the property's setter (a value struct's field into a copy written back whole, a
// list's element into the list). Each commit is told to the application as one change: what, where,
// and each object's value there before and after as text, written with the text format the
// application gives (its serializer), which Restore reads back for an undo; the undo is the
// application's.
//
// WHAT THE PORT CHANGED. The Beef carried a reflected value in a `System.Variant` and reached a
// struct's field through its `DataPtr`; here a value is a boxed `object?`, and a field is read and
// written through the box (GuiFieldInfo.TrySet replaces it), so the pointers are gone and nothing
// is disposed. The reference shape takes the box in place of a `void*`, and the text format returns
// its text rather than appending to a caller's string. One case went with the language: the Beef
// wrote text into the string object a property held, because a setter would have taken the variant's own
// instance; a C# string is immutable and goes through the setter like any other value.

/// What the application gives a reflected source to write text with: its serializer (the engine's
/// XmlSerializer, say), so the toolkit takes on no format.
public interface IPropertyTextFormat
{
    /// The text `write` wrote; empty when it failed.
    string Write(System.Action<ISerializer> write);

    /// Reads `text` with `read`; false when it is not the format's or the read failed.
    bool Read(ReadOnlySpan<char> text, System.Action<ISerializer> read);
}

/// What the application gives a reflected source to know its references by (an engine's Ref&lt;T&gt;),
/// so the toolkit names no runtime type and depends on no engine module. Each call takes the
/// value's type and a box of it the source writes back whole through what holds it.
public interface IPropertyReferenceShape
{
    /// Whether a value of `type` is a reference. (The Beef called this `Is`, which C# keeps for
    /// the language.)
    bool IsReference(Type type);

    /// The type a reference of `type` points at (what may fill it); null when it says not.
    Type? TargetOf(Type type);

    /// The Guid inside the reference of `type` boxed in `value`.
    bool Id(Type type, object value, out Guid id);

    /// Points the reference of `type` boxed in `value` at `id` and drops its binding, so the next
    /// resolve binds the new id; false when it cannot. The box is replaced with the changed value.
    bool Assign(Type type, ref object value, Guid id);
}

/// A change a reflected source made: what (in words), where, and each object's value there before
/// and after as the text format's text (empty without one).
public sealed class ReflectedChange
{
    public string Words { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public List<string> Before { get; } = [];

    public List<string> After { get; } = [];

    public void Set(ReflectedChange other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Words = other.Words;
        Path = other.Path;
        Before.Clear();
        Before.AddRange(other.Before);
        After.Clear();
        After.AddRange(other.After);
    }
}

/// Where a value struct registered as a reference keeps what it is known by: its Guid field, by
/// name.
public readonly struct ReflectedReferenceParts
{
    public ReflectedReferenceParts(string id) => Id = id;

    public string Id { get; }
}

/// Where a value struct registered as a curve keeps its keys: its List&lt;CurveKey&gt; field, by
/// name (the most it holds is the list's [GuiList] most).
public readonly struct ReflectedCurveParts
{
    public ReflectedCurveParts(string keys) => Keys = keys;

    public string Keys { get; }
}

/// Where a value struct registered as a gradient keeps its parts: its stop lists and its
/// GradientInterpolation field, by name (the most stops of a kind is the smaller list's most).
public readonly struct ReflectedGradientParts
{
    public ReflectedGradientParts(string colors, string alphas, string interpolation)
    {
        Colors = colors;
        Alphas = alphas;
        Interpolation = interpolation;
    }

    public string Colors { get; }

    public string Alphas { get; }

    public string Interpolation { get; }
}

/// A default for a path and an object (empty: it has none there), over the type's own.
public delegate Variant ReflectedDefaultProvider(ReadOnlySpan<char> path, int objectIndex);

public partial class ReflectedPropertySource : IPropertySource
{
    // How far below a property a path reaches (a struct's field of a list's element of...).
    protected const int MostLinks = 8;

    // An HDR colour's colour part (its rgb); its intensity is part 3 (w).
    protected const int HdrColorPart = 10;

    // Not owned: the application's.
    private readonly List<object> m_objects = [];
    private readonly List<Original> m_originals = [];
    private readonly List<Provider> m_providers = [];
    private readonly List<CurveTypeEntry> m_curveTypes = [];
    private readonly List<ReferenceTypeEntry> m_referenceTypes = [];
    private readonly List<GradientTypeEntry> m_gradientTypes = [];

    private GuiTypeInfo? m_type;

    // Not owned.
    private IPropertyTextFormat? m_format;

    // The type's defaults, made by its creator.
    private object? m_typeDefault;

    // Not owned.
    private IPropertyReferenceShape? m_referenceShape;
    private System.Action<ReflectedChange>? m_onChange;
    private System.Action<string, PropertyInfo>? m_onDescribe;

    public IReadOnlyList<object> Objects => m_objects;

    public GuiTypeInfo? ObjectType => m_type;

    /// The text format changes and copies are written in (not owned; null: none).
    public IPropertyTextFormat? TextFormat
    {
        get => m_format;
        set => m_format = value;
    }

    /// What tells the application's references (not owned; null: none, only a value struct
    /// registered as one and a bare Guid are references).
    public IPropertyReferenceShape? ReferenceShape
    {
        get => m_referenceShape;
        set
        {
            m_referenceShape = value;
            NotifyPropertiesChanged();
        }
    }

    public override int ObjectCount => m_objects.Count;

    /// The objects it stands for, all of the type `type` (several components: several objects).
    /// Borrowed: they outlive the source, or are replaced first.
    public void SetObjects(ReadOnlySpan<object?> objects, GuiTypeInfo? type)
    {
        m_objects.Clear();
        foreach (object? at in objects)
        {
            if (at != null)
            {
                m_objects.Add(at);
            }
        }

        m_type = type;
        m_originals.Clear();

        // The type's defaults: an instance its creator makes (none for a type without one).
        m_typeDefault = ((m_objects.Count != 0) && (m_type != null)) ? m_type.Create() : null;
        NotifyPropertiesChanged();
    }

    /// Told each change made, to keep for undo.
    public void SetOnChange(System.Action<ReflectedChange>? onChange) => m_onChange = onChange;

    /// Puts `change`'s values back, those before it (an undo) or after it (a redo); false without
    /// a text format or when the objects no longer take it.
    public bool Restore(ReflectedChange change, bool before)
    {
        ArgumentNullException.ThrowIfNull(change);

        List<string> states = before ? change.Before : change.After;
        if ((m_format == null) || (states.Count != m_objects.Count))
        {
            return false;
        }

        bool ok = true;
        for (int i = 0; i < m_objects.Count; i++)
        {
            ok = ReadState(change.Path, i, states[i]) && ok;
        }

        // A list's count may have changed back.
        NotifyPropertiesChanged();
        return ok;
    }

    /// Stacks `provider` over the defaults (the last stacked asks first); a revert is then called
    /// `revertText` ("Revert to prefab").
    public void PushDefaults(ReflectedDefaultProvider provider, string revertText)
    {
        m_providers.Add(new Provider
        {
            Default = provider,
            RevertText = revertText,
        });

        NotifyValuesChanged();
    }

    public void ClearDefaults()
    {
        m_providers.Clear();
        NotifyValuesChanged();
    }

    /// Tells the grid the objects changed from outside it (an undo the application made).
    public void Refresh() => NotifyPropertiesChanged();

    /// Takes the value struct named `typeName` as a reference: one value, its Guid at `parts.Id`,
    /// the struct itself what it points at.
    public void RegisterReferenceType(string typeName, ReflectedReferenceParts parts)
    {
        m_referenceTypes.Add(new ReferenceTypeEntry
        {
            Name = typeName,
            Id = parts.Id,
        });

        NotifyPropertiesChanged();
    }

    /// Takes the value struct named `typeName` as a curve: one value, its keys at `parts.Keys`.
    public void RegisterCurveType(string typeName, ReflectedCurveParts parts)
    {
        m_curveTypes.Add(new CurveTypeEntry
        {
            Name = typeName,
            Keys = parts.Keys,
        });

        NotifyPropertiesChanged();
    }

    /// Takes the value struct named `typeName` as a gradient: one value of its stops and blend.
    public void RegisterGradientType(string typeName, ReflectedGradientParts parts)
    {
        m_gradientTypes.Add(new GradientTypeEntry
        {
            Name = typeName,
            Colors = parts.Colors,
            Alphas = parts.Alphas,
            Interpolation = parts.Interpolation,
        });

        NotifyPropertiesChanged();
    }

    /// Told of each row as it is described, its info to change: what reflection cannot say of it
    /// (an element's name from a field of its own, a closed group's line, a row shown or not by
    /// another's value). The hook reads the objects through GetValue.
    public void SetOnDescribe(System.Action<string, PropertyInfo>? onDescribe) =>
        m_onDescribe = onDescribe;

    public override void GetProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(outInfos);

        int first = outInfos.Count;
        ListProperties(parent, outInfos);

        // What the application says of each (a list element named by a field of its own, a group's
        // line, a row shown only when another holds): its describe hook, last.
        if (m_onDescribe != null)
        {
            for (int i = first; i < outInfos.Count; i++)
            {
                m_onDescribe(
                    Toolkit.JoinPropertyPath(parent, outInfos[i].Name), outInfos[i]);
            }
        }
    }

    public override Variant GetValue(ReadOnlySpan<char> path, int objectIndex) =>
        Resolve(objectIndex, path, out Target target) ? Read(target) : default;

    public override void BeginEdit(ReadOnlySpan<char> path)
    {
        Original original = new Original
        {
            Path = new string(path),
        };

        for (int i = 0; i < m_objects.Count; i++)
        {
            original.Values.Add(GetValue(path, i));
            original.States.Add(WriteState(path, i));
        }

        m_originals.Add(original);
    }

    public override void PreviewEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        for (int i = 0; i < m_objects.Count; i++)
        {
            WriteValue(path, i, write);
        }

        NotifyValuesChanged();
    }

    public override void CommitEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        ReflectedChange change = new ReflectedChange
        {
            Words = string.Create(CultureInfo.InvariantCulture, $"Set {path}"),
            Path = new string(path),
        };

        Original? original = FindOriginal(path);
        for (int i = 0; i < m_objects.Count; i++)
        {
            if ((original != null) && (i < original.Values.Count))
            {
                if (Resolve(i, path, out Target target))
                {
                    // The original back, then the one change.
                    _ = WriteTarget(target, original.Values[i]);
                }

                change.Before.Add(original.States[i]);
            }
            else
            {
                change.Before.Add(WriteState(path, i));
            }

            WriteValue(path, i, write);
            change.After.Add(WriteState(path, i));
        }

        DropOriginal(path);
        Changed(path);
        m_onChange?.Invoke(change);
    }

    public override void CancelEdit(ReadOnlySpan<char> path)
    {
        Original? original = FindOriginal(path);
        if (original != null)
        {
            for (int i = 0; (i < m_objects.Count) && (i < original.Values.Count); i++)
            {
                if (Resolve(i, path, out Target target))
                {
                    _ = WriteTarget(target, original.Values[i]);
                }
            }
        }

        DropOriginal(path);
        NotifyValuesChanged();
    }

    public override bool EditList(ReadOnlySpan<char> path, ListEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        ReflectedChange change = new ReflectedChange
        {
            Words = ListWords(path, edit),
            Path = new string(path),
        };

        bool changed = false;
        for (int o = 0; o < m_objects.Count; o++)
        {
            change.Before.Add(WriteState(path, o));
            if (Resolve(o, path, out Target target) && (target.Part < 0)
                && (ShapeOf(target) == Shape.List) && !target.ReadOnly)
            {
                changed = ChangeList(target, edit) || changed;
            }

            change.After.Add(WriteState(path, o));
        }

        if (!changed)
        {
            return false;
        }

        NotifyPropertiesChanged();
        m_onChange?.Invoke(change);
        return true;
    }

    public override Variant GetDefault(ReadOnlySpan<char> path, int objectIndex)
    {
        if (!Resolve(objectIndex, path, out Target target) || target.ReadOnly)
        {
            // Nothing to put back where nothing is written.
            return default;
        }

        for (int i = m_providers.Count; i > 0; i--)
        {
            Variant value = m_providers[i - 1].Default!(path, objectIndex);
            if (!value.IsEmpty)
            {
                return value;
            }
        }

        return ((m_typeDefault != null)
                && ResolveIn(m_typeDefault, m_type, path, out Target byDefault))
            ? Read(byDefault)
            : default;
    }

    public override bool Revert(ReadOnlySpan<char> path)
    {
        ReflectedChange change = new ReflectedChange
        {
            Words = string.Create(CultureInfo.InvariantCulture, $"Reverted {path}"),
            Path = new string(path),
        };

        bool changed = false;
        for (int o = 0; o < m_objects.Count; o++)
        {
            change.Before.Add(WriteState(path, o));
            changed = RevertUnder(path, o) || changed;
            change.After.Add(WriteState(path, o));
        }

        if (!changed)
        {
            return false;
        }

        NotifyPropertiesChanged();
        m_onChange?.Invoke(change);
        return true;
    }

    public override string GetRevertText(ReadOnlySpan<char> path) =>
        (m_providers.Count == 0) ? "Revert to default" : m_providers[^1].RevertText;

    // The first object's value at `path` in the text format: its shape, then the value.
    public override string CopyValue(ReadOnlySpan<char> path)
    {
        if ((m_format == null) || !Resolve(0, path, out Target target)
            || ((target.Property == null) && (target.Table == null)))
        {
            return string.Empty;
        }

        string shape = ShapeTag(target);
        if (shape.Length == 0)
        {
            return string.Empty;
        }

        return m_format.Write(ar =>
        {
            string tag = shape;
            Serializing.Serialize(ar, "shape", ref tag);
            SerializeTarget(ar, "value", target);
        });
    }

    // Into each object, one change; refused when the shape differs or nothing can be written.
    public override bool PasteValue(ReadOnlySpan<char> path, ReadOnlySpan<char> text,
        out string reason)
    {
        reason = string.Empty;
        if ((m_format == null) || !Resolve(0, path, out Target target)
            || ((target.Property == null) && (target.Table == null)))
        {
            reason = "Nothing to paste into";
            return false;
        }

        if (target.ReadOnly)
        {
            reason = string.Create(CultureInfo.InvariantCulture, $"{path} is read only");
            return false;
        }

        string copied = string.Empty;
        bool read = m_format.Read(text, ar => Serializing.Serialize(ar, "shape", ref copied));
        if (!read || (copied.Length == 0))
        {
            reason = "The clipboard holds no copied property";
            return false;
        }

        string expected = ShapeTag(target);
        if (!string.Equals(copied, expected, StringComparison.Ordinal))
        {
            reason = string.Create(
                CultureInfo.InvariantCulture,
                $"A {copied} does not paste onto a {expected}");
            return false;
        }

        ReflectedChange change = new ReflectedChange
        {
            Words = string.Create(CultureInfo.InvariantCulture, $"Pasted {path}"),
            Path = new string(path),
        };

        string at = change.Path;
        for (int o = 0; o < m_objects.Count; o++)
        {
            change.Before.Add(WriteState(at, o));
            if (Resolve(o, at, out Target into))
            {
                _ = m_format.Read(text, ar =>
                {
                    string shape = string.Empty;
                    Serializing.Serialize(ar, "shape", ref shape);
                    SerializeTarget(ar, "value", into);
                });
            }

            change.After.Add(WriteState(at, o));
        }

        NotifyPropertiesChanged();
        m_onChange?.Invoke(change);
        return true;
    }

    // A property's change may show or hide others (visibleWhen): the properties changed.
    protected void Changed(ReadOnlySpan<char> path) => NotifyPropertiesChanged();

    private Original? FindOriginal(ReadOnlySpan<char> path)
    {
        foreach (Original original in m_originals)
        {
            if (path.Equals(original.Path, StringComparison.Ordinal))
            {
                return original;
            }
        }

        return null;
    }

    private void DropOriginal(ReadOnlySpan<char> path)
    {
        for (int i = 0; i < m_originals.Count; i++)
        {
            if (path.Equals(m_originals[i].Path, StringComparison.Ordinal))
            {
                m_originals.RemoveAt(i);
                return;
            }
        }
    }

    // What reflection holds, as the grid sees it.
    protected enum Shape : byte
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

        /// Core's Curve, or a value struct registered as a curve.
        Curve,

        /// The GUI's ColorGradient, or a value struct registered as a gradient.
        Gradient,

        /// A type the reference shape takes, a value struct registered as a reference, or a bare
        /// Guid: its Guid.
        Reference,

        /// An object with a table of its own (the root, a node a property holds, an object in a
        /// list), or a value struct.
        Group,

        /// A List&lt;T&gt;.
        List,

        Other,
    }

    // One step below a property's value: a field of the value struct above, or an element of the
    // list above.
    protected struct Link
    {
        public Link(GuiFieldInfo field)
        {
            Field = field;
            Elements = null;
            Index = 0;
        }

        public Link(GuiListInfo elements, int index)
        {
            Field = null;
            Elements = elements;
            Index = index;
        }

        public GuiFieldInfo? Field { get; set; }

        public GuiListInfo? Elements { get; set; }

        public int Index { get; set; }
    }

    // The Beef's `Link[cMostLinks]` fixed-size array, which C# spells as an inline array.
    [InlineArray(MostLinks)]
    protected struct LinkArray
    {
        private Link m_first;
    }

    // A place a path names in one object: a property of an owner and the links below its value (a
    // field, an element), a part of a Float or a Quaternion, or an object with a table (the root, a
    // node a property holds, an object in a list).
    protected struct Target
    {
        // A group's: its table and its object.
        public GuiTypeInfo? Table { get; set; }

        public object? Instance { get; set; }

        // A value's: its owner, its property, and the links from the property's value to it.
        public object? Owner { get; set; }

        public GuiPropertyInfo? Property { get; set; }

        public LinkArray Links;

        public int Depth { get; set; }

        // A part of the Float or Quaternion above (or an HDR colour's).
        public int Part { get; set; }

        // A Float4 that is an HDR colour: its parts `color` and `intensity`.
        public bool Hdr { get; set; }

        // A Float4 that is a colour (Color): one value, not its parts.
        public bool AsColor { get; set; }

        public bool ReadOnly { get; set; }

        /// A place that names nothing: the Beef's default Target, whose Part was -1.
        public static Target None => new Target { Part = -1 };
    }

    private sealed class Original
    {
        public string Path { get; set; } = string.Empty;

        // Each object's, for a cancel.
        public List<Variant> Values { get; } = [];

        // Each object's text, for the change.
        public List<string> States { get; } = [];
    }

    private sealed class Provider
    {
        public ReflectedDefaultProvider? Default { get; set; }

        public string RevertText { get; set; } = string.Empty;
    }

    private sealed class CurveTypeEntry
    {
        public string Name { get; set; } = string.Empty;

        public string Keys { get; set; } = string.Empty;
    }

    private sealed class ReferenceTypeEntry
    {
        public string Name { get; set; } = string.Empty;

        public string Id { get; set; } = string.Empty;
    }

    private sealed class GradientTypeEntry
    {
        public string Name { get; set; } = string.Empty;

        public string Colors { get; set; } = string.Empty;

        public string Alphas { get; set; } = string.Empty;

        public string Interpolation { get; set; } = string.Empty;
    }
}

public static partial class Toolkit
{
    /// "castsShadows" -> "Casts Shadows", "fovYRadians" -> "Fov Y Radians", "IBL" -> "IBL": a
    /// reflected name as a row says it.
    public static string ReadablePropertyName(ReadOnlySpan<char> name)
    {
        StringBuilder outText = new StringBuilder();
        bool prevLower = false;
        bool prevUpper = false;
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            bool upper = (c >= 'A') && (c <= 'Z');
            bool lower = (c >= 'a') && (c <= 'z');
            if ((i == 0) && lower)
            {
                c = (char)(c - ('a' - 'A'));
            }
            else if (upper)
            {
                bool nextLower = ((i + 1) < name.Length) && (name[i + 1] >= 'a')
                    && (name[i + 1] <= 'z');
                if (prevLower || (prevUpper && nextLower))
                {
                    _ = outText.Append(' ');
                }
            }

            _ = outText.Append(c);
            prevLower = lower;
            prevUpper = upper;
        }

        return outText.ToString();
    }
}
