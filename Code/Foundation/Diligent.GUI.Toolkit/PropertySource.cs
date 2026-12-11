using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// What a property grid reads: a source of properties over one object or several. A property is one
// value (a bool, an integer, a float, a string, an enum or flags) at a path; a group (a vector's
// parts, a nested object) is a property whose children are the paths under it (`position.x`), so
// values that differ between the objects differ per part. The source says what is there and what
// each object holds; the grid edits through it as gestures: begun, previewed live on every object,
// then committed (the originals put back and the edit applied once, one undo entry) or cancelled
// (the originals put back). The undo is the source's (an application's), never the grid's.
//
// A source may say each object's default for a path: the grid marks what differs from it, and a
// revert puts each object's own back, one undo entry.
//
// Copying and pasting go through the source as edits do: it writes a path and what is under it as
// text and reads it back, one undo entry; the grid has the menu and the keys, and no format.
//
// A list's elements are its children by index, and a change to one (an insert, a removal, a move)
// is one call, one undo entry, made in each object.
//
// PropertyBag is a source of its own values in memory: what tests and a page without objects of
// its own edit, its commits told to whoever keeps the undo.
//
// WHAT THE PORT DROPPED: the Beef's values crossed this seam as a `Variant` whose owner had to
// dispose it, and the whole file was written around that (GetValue's "the caller disposes it",
// PropertyValue : IDisposable, a DisposeAll helper, a Store that copied before freeing). The GUI's
// Variant is a plain value here with no Dispose and no View, so those rules and the helpers that
// kept them are gone; `Copy()` remains, for the curve keys and gradient a Variant can carry.

public enum PropertyKind : byte
{
    /// No value of its own: its children are the paths under it.
    Group,
    Bool,
    Integer,
    Float,
    String,

    /// An integer, one of its choices.
    Enum,

    /// An integer, any of its choices' bits.
    Flags,

    /// Its elements are its children by index (`tags.0`); its value is their count.
    List,

    /// A colour, its sRGB values.
    Color,

    /// Core's curve keys, one value; MaxCount its most keys, a range its values'.
    Curve,

    /// A ColorGradient, one value; MaxCount its most stops of each kind.
    Gradient,

    /// What something kept elsewhere is known by (an asset, an entity): its Guid as text, empty
    /// for none; ReferenceType is what it points at.
    Reference,
}

public static partial class Toolkit
{
    // What a list allows (PropertyInfo.ListOps).
    public const byte PropertyListAdd = 1 << 0;
    public const byte PropertyListRemove = 1 << 1;
    public const byte PropertyListMove = 1 << 2;

    /// `path` joined under `parent` ("position" and "x": "position.x").
    public static string JoinPropertyPath(ReadOnlySpan<char> parent, ReadOnlySpan<char> name) =>
        (parent.Length == 0) ? new string(name) : string.Concat(parent, ".", name);

    /// The path `path` is under ("" for a top-level property).
    public static ReadOnlySpan<char> ParentPropertyPath(ReadOnlySpan<char> path)
    {
        for (int i = path.Length; i > 0; i--)
        {
            if (path[i - 1] == '.')
            {
                return path[..(i - 1)];
            }
        }

        return default;
    }

    /// `write` applied to `old`: flags keep the bits outside its mask.
    public static Variant ApplyPropertyWrite(Variant old, PropertyWrite write)
    {
        if (write.Mask == ~0UL)
        {
            return write.Value;
        }

        ulong bits = ((ulong)old.AsInt & ~write.Mask)
            | ((ulong)write.Value.AsInt & write.Mask);
        return new Variant((long)bits);
    }

    public static PropertyValue ReadPropertyValue(IPropertySource source, string path,
        PropertyKind kind)
    {
        ArgumentNullException.ThrowIfNull(source);

        PropertyValue result = default;
        int count = source.ObjectCount;
        if (count == 0)
        {
            return result;
        }

        result.Value = source.GetValue(path, 0);
        for (int i = 1; i < count; i++)
        {
            Variant other = source.GetValue(path, i);
            if (kind == PropertyKind.Flags)
            {
                result.MixedBits |= (ulong)result.Value.AsInt ^ (ulong)other.AsInt;
            }
            else if ((result.Value.Kind != other.Kind)
                || (result.Value.Compare(other) != 0))
            {
                result.Mixed = true;
            }
        }

        if (result.MixedBits != 0)
        {
            result.Mixed = true;
        }

        return result;
    }
}

/// An enum's value or a flag's bit, and what it is called.
public sealed class PropertyChoice
{
    public PropertyChoice()
    {
    }

    public PropertyChoice(string name, long value)
    {
        Name = name;
        Value = value;
    }

    public string Name { get; set; } = string.Empty;

    public long Value { get; set; }

    public void Set(PropertyChoice other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Name = other.Name;
        Value = other.Value;
    }
}

/// What a source says of one property. Read afresh each time the grid asks, so whether it shows or
/// may be edited can follow other values (`visibleWhen`).
public sealed class PropertyInfo
{
    /// Its segment of the path.
    public string Name { get; set; } = string.Empty;

    /// What its row says; empty: its name.
    public string DisplayName { get; set; } = string.Empty;

    /// A top-level property's group in the grid; empty: none.
    public string Category { get; set; } = string.Empty;

    /// Its row's tooltip.
    public string Description { get; set; } = string.Empty;

    public PropertyKind Kind { get; set; } = PropertyKind.String;

    /// An editor asked for by name ("slider"), before its kind's.
    public string Hint { get; set; } = string.Empty;

    /// A number kept between Min and Max; else unbounded.
    public bool HasRange { get; set; }

    public double Min { get; set; }

    public double Max { get; set; }

    /// A number's step; 0: the editor's own.
    public double Step { get; set; }

    /// An enum's values, flags' bits.
    public List<PropertyChoice> Choices { get; } = [];

    public bool ReadOnly { get; set; }

    public bool Visible { get; set; } = true;

    /// A group's: what it holds, said in a line on its row while it is closed.
    public string Summary { get; set; } = string.Empty;

    /// A short line beside its editor: what the value does here, or why it is read only.
    public string Note { get; set; } = string.Empty;

    /// A colour's alpha is edited (not an HDR colour's, nor one with `noAlpha`).
    public bool ShowsAlpha { get; set; } = true;

    /// A list's: the PropertyList* bits.
    public byte ListOps { get; set; }

    /// A list's most elements (a bounded array's), a curve's most keys, a gradient's most stops;
    /// 0: no limit.
    public uint MaxCount { get; set; }

    /// A list's types an add chooses from; empty: its one.
    public List<string> ElementTypes { get; } = [];

    /// A reference's: the type it points at (an application finds what may fill it); null when it
    /// says not.
    public Type? ReferenceType { get; set; }

    public string ShownName => (DisplayName.Length != 0) ? DisplayName : Name;

    /// Adds a choice (an enum's value, a flag's bit).
    public void AddChoice(string name, long value) =>
        Choices.Add(new PropertyChoice(name, value));

    /// Makes this a copy of `other`.
    public void Set(PropertyInfo other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        DisplayName = other.DisplayName;
        Category = other.Category;
        Description = other.Description;
        Kind = other.Kind;
        Hint = other.Hint;
        HasRange = other.HasRange;
        Min = other.Min;
        Max = other.Max;
        Step = other.Step;
        Choices.Clear();
        foreach (PropertyChoice choice in other.Choices)
        {
            PropertyChoice copy = new PropertyChoice();
            copy.Set(choice);
            Choices.Add(copy);
        }

        ReadOnly = other.ReadOnly;
        Visible = other.Visible;
        Summary = other.Summary;
        Note = other.Note;
        ShowsAlpha = other.ShowsAlpha;
        ListOps = other.ListOps;
        MaxCount = other.MaxCount;
        ElementTypes.Clear();
        ElementTypes.AddRange(other.ElementTypes);
        ReferenceType = other.ReferenceType;
    }
}

/// A value written by an edit. For flags only `Mask`'s bits change, each object keeping its others,
/// so a flag set on several objects leaves the flags they differ in as they were.
public readonly struct PropertyWrite : IEquatable<PropertyWrite>
{
    public PropertyWrite(Variant value)
    {
        Value = value;
        Mask = ~0UL;
    }

    public PropertyWrite(Variant value, ulong mask)
    {
        Value = value;
        Mask = mask;
    }

    public Variant Value { get; }

    public ulong Mask { get; }

    public static bool operator ==(PropertyWrite a, PropertyWrite o) => a.Equals(o);

    public static bool operator !=(PropertyWrite a, PropertyWrite o) => !a.Equals(o);

    public bool Equals(PropertyWrite other) =>
        (Mask == other.Mask) && (Value.Compare(other.Value) == 0);

    public override bool Equals(object? obj) => (obj is PropertyWrite other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Mask, Value.Kind);
}

/// A change to a list: an element inserted at Index (of ElementType, for a list of several), the
/// one at Index removed, or moved to To (its place after the move).
public sealed class ListEdit
{
    public ListEdit()
    {
    }

    public ListEdit(ListOp kind, int index, int to = 0)
    {
        Kind = kind;
        Index = index;
        To = to;
    }

    public enum ListOp : byte
    {
        Insert,
        Remove,
        Move,
    }

    public ListOp Kind { get; set; } = ListOp.Insert;

    public int Index { get; set; }

    public int To { get; set; }

    public string ElementType { get; set; } = string.Empty;

    public void Set(ListEdit other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Kind = other.Kind;
        Index = other.Index;
        To = other.To;
        ElementType = other.ElementType;
    }
}

/// What a source tells its grid.
public interface IPropertySourceClient
{
    /// Which properties there are, or what they say of themselves, changed: read them again.
    void OnPropertiesChanged();

    /// Values changed (an undo, another editor, the objects themselves): show them again.
    void OnValuesChanged();
}

public abstract class IPropertySource
{
    // Not owned: the grid that reads it.
    private IPropertySourceClient? m_client;

    /// How many objects it stands for; their values differing is a row's mixed state.
    public abstract int ObjectCount { get; }

    public IPropertySourceClient? Client
    {
        get => m_client;
        set => m_client = value;
    }

    /// The properties under `parent` (empty: the top level), in their order, appended to
    /// `outInfos`.
    public abstract void GetProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos);

    /// The value at `path` of object `object`.
    public abstract Variant GetValue(ReadOnlySpan<char> path, int objectIndex);

    /// An edit of `path` begins: what each object holds now is what a cancel puts back.
    public abstract void BeginEdit(ReadOnlySpan<char> path);

    /// The edit as it goes (a scrub, a picker open): written to every object, live.
    public abstract void PreviewEdit(ReadOnlySpan<char> path, PropertyWrite write);

    /// The edit ends with `write`: the originals put back, then `write` applied as one change.
    public abstract void CommitEdit(ReadOnlySpan<char> path, PropertyWrite write);

    /// The edit is given up: the originals put back.
    public abstract void CancelEdit(ReadOnlySpan<char> path);

    /// Changes the list `path` in each object, one undo entry; false when nothing changed.
    public abstract bool EditList(ReadOnlySpan<char> path, ListEdit edit);

    /// What object `object` would hold at `path` by default (the type's, a prefab's: the source's
    /// to say); empty when it has none.
    public abstract Variant GetDefault(ReadOnlySpan<char> path, int objectIndex);

    /// Puts each object's own default back at `path` and under it, one undo entry; false when
    /// nothing changed.
    public abstract bool Revert(ReadOnlySpan<char> path);

    /// What a revert of `path` is called ("Revert to default", "Revert to prefab").
    public abstract string GetRevertText(ReadOnlySpan<char> path);

    /// `path` and what is under it as text for the clipboard (the engine's serialization is a
    /// source's to use); empty when it cannot be copied.
    public abstract string CopyValue(ReadOnlySpan<char> path);

    /// Reads `text` (CopyValue's) into `path` in each object, one undo entry; false, with `reason`
    /// filled, when it does not fit.
    public abstract bool PasteValue(ReadOnlySpan<char> path, ReadOnlySpan<char> text,
        out string reason);

    protected void NotifyPropertiesChanged() => m_client?.OnPropertiesChanged();

    protected void NotifyValuesChanged() => m_client?.OnValuesChanged();
}

/// A property's value over every object: the first object's, whether any differs, and for flags
/// which bits differ.
public struct PropertyValue : IEquatable<PropertyValue>
{
    public Variant Value;
    public bool Mixed;
    public ulong MixedBits;

    public static bool operator ==(PropertyValue a, PropertyValue o) => a.Equals(o);

    public static bool operator !=(PropertyValue a, PropertyValue o) => !a.Equals(o);

    public bool Equals(PropertyValue other) =>
        (Mixed == other.Mixed) && (MixedBits == other.MixedBits)
            && (Value.Compare(other.Value) == 0);

    public override bool Equals(object? obj) => (obj is PropertyValue other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Mixed, MixedBits, Value.Kind);
}
