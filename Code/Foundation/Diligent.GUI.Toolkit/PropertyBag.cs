using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;

namespace Diligent.GUI;

/// A source of its own values in memory: properties declared by path, each object's values kept
/// here, and lists of values (each object's elements its own), or of groups whose fields a list
/// declares (AddElementField). A commit is told (path, each object's value before, each after) to
/// whoever keeps the undo, which puts values back with SetValue; a list's change is told as it was
/// asked.
///
/// WHERE THE BEEF TOOK A POINTER, this takes a Slot: the Beef's private `Slot` handed back a
/// `Variant*` into one of its lists, which C# cannot do for a list. A Slot is the list and
/// the index, so reading and writing go through it exactly where the Beef dereferenced.
public sealed class PropertyBag : IPropertySource
{
    /// Every object's default (SetDefault).
    public const int AllObjects = -1;

    private readonly List<Entry> m_properties = [];
    private readonly List<Original> m_originals = [];
    private readonly List<Default> m_defaults = [];
    private readonly int m_objects;

    private System.Action<Commit>? m_onCommit;
    private System.Action<string>? m_onPreview;
    private System.Action<string>? m_onCancel;
    private System.Action<string, ListEdit>? m_onListEdited;
    private System.Action<string>? m_onReverted;

    /// SetOnDescribe's.
    private System.Action<string, PropertyInfo>? m_onDescribe;

    public PropertyBag(int objects = 1) => m_objects = objects;

    /// The edits begun and not yet ended.
    public int OpenEdits => m_originals.Count;

    public override int ObjectCount => m_objects;

    /// Declares the property `path` (its name the last segment, under its parent's path), empty
    /// for every object; returns its info to fill in.
    public PropertyInfo Add(string path, PropertyKind kind) => Add(path, kind, default);

    /// Declares the property `path` with `value` for every object (the bag keeps its own copies);
    /// returns its info to fill in.
    public PropertyInfo Add(string path, PropertyKind kind, Variant value)
    {
        ArgumentNullException.ThrowIfNull(path);

        Entry entry = new Entry
        {
            Path = path,
        };

        int parent = Toolkit.ParentPropertyPath(path).Length;
        entry.Info.Name = (parent == 0) ? path : path[(parent + 1)..];
        entry.Info.Kind = kind;
        for (int i = 0; i < m_objects; i++)
        {
            entry.Values.Add(value.Copy());
            entry.Elements.Add([]);
        }

        m_properties.Add(entry);
        NotifyPropertiesChanged();
        return entry.Info;
    }

    /// Declares the list `path` of values of `elementKind` (a new element `element`), with `count`
    /// elements in every object; returns its info to fill in (by default it may add, remove and
    /// move its elements).
    public PropertyInfo AddList(string path, PropertyKind elementKind, Variant element,
        int count = 0)
    {
        PropertyInfo info = Add(path, PropertyKind.List);
        info.ListOps = Toolkit.PropertyListAdd | Toolkit.PropertyListRemove
            | Toolkit.PropertyListMove;
        Entry entry = m_properties[^1];
        entry.ElementKind = elementKind;
        entry.ElementDefault = element.Copy();
        foreach (List<Variant> elements in entry.Elements)
        {
            for (int i = 0; i < count; i++)
            {
                elements.Add(element.Copy());
            }
        }

        return info;
    }

    /// The info of `path`, to change; PropertiesChanged after.
    public PropertyInfo? FindInfo(ReadOnlySpan<char> path) => Find(path)?.Info;

    /// What every element of the list `path` says beyond its name, kind and read-only state (a
    /// range, a reference's type), to fill in; null when `path` is no list.
    public PropertyInfo? FindElementInfo(ReadOnlySpan<char> path)
    {
        Entry? entry = Find(path);
        return ((entry != null) && (entry.Info.Kind == PropertyKind.List))
            ? entry.ElementInfo
            : null;
    }

    /// Gives every element of the list `path` a field `name` of `kind` (new elements `value`, the
    /// bag keeping its own copy): its elements are groups of their fields from then on
    /// (`path.N.name`), as a reflected list's struct elements are. Declared before the list has
    /// elements; returns the field's info to fill in, null when `path` is no list.
    public PropertyInfo? AddElementField(ReadOnlySpan<char> path, string name, PropertyKind kind,
        Variant value)
    {
        Entry? list = Find(path);
        if ((list == null) || (list.Info.Kind != PropertyKind.List))
        {
            return null;
        }

        list.ElementKind = PropertyKind.Group;
        ElementField field = new ElementField
        {
            Value = value.Copy(),
        };

        field.Info.Name = name;
        field.Info.Kind = kind;
        list.Fields.Add(field);
        NotifyPropertiesChanged();
        return field.Info;
    }

    /// A field with no value of its own for new elements.
    public PropertyInfo? AddElementField(ReadOnlySpan<char> path, string name,
        PropertyKind kind) =>
        AddElementField(path, name, kind, default);

    /// Tells the grid what FindInfo's changes were.
    public void PropertiesChanged() => NotifyPropertiesChanged();

    /// Sets object `objectIndex`'s value at `path` (a property's or an element's) from code; the
    /// bag keeps its own copy.
    public void SetValue(ReadOnlySpan<char> path, int objectIndex, Variant value)
    {
        Slot slot = SlotAt(path, objectIndex);
        if (slot.Valid)
        {
            slot.Set(value.Copy());
            NotifyValuesChanged();
        }
    }

    /// Gives object `objectIndex`'s list `path` `count` elements from code (new ones its default).
    public void ResizeList(ReadOnlySpan<char> path, int objectIndex, int count)
    {
        Entry? list = Find(path);
        if ((list == null) || (list.Info.Kind != PropertyKind.List) || (objectIndex < 0)
            || (objectIndex >= list.Elements.Count))
        {
            return;
        }

        List<Variant> elements = list.Elements[objectIndex];
        while (elements.Count > count * list.Stride)
        {
            elements.RemoveAt(elements.Count - 1);
        }

        while (elements.Count < count * list.Stride)
        {
            list.AppendElement(elements);
        }

        NotifyPropertiesChanged();
    }

    /// How many elements object `objectIndex`'s list `path` has.
    public int ElementCount(ReadOnlySpan<char> path, int objectIndex)
    {
        Entry? entry = Find(path);
        return ((entry != null) && (objectIndex >= 0) && (objectIndex < entry.Elements.Count))
            ? (entry.Elements[objectIndex].Count / entry.Stride)
            : 0;
    }

    /// Object `objectIndex`'s default at `path` (a property's or an element's); every object's
    /// with AllObjects.
    public void SetDefault(string path, Variant value, int objectIndex = AllObjects)
    {
        ArgumentNullException.ThrowIfNull(path);

        foreach (Default known in m_defaults)
        {
            if (string.Equals(known.Path, path, StringComparison.Ordinal)
                && ((objectIndex == AllObjects) || (known.Object == objectIndex)))
            {
                known.Value = value.Copy();
            }
        }

        for (int i = 0; i < m_objects; i++)
        {
            if ((objectIndex != AllObjects) && (objectIndex != i))
            {
                continue;
            }

            bool found = false;
            foreach (Default known in m_defaults)
            {
                found = found
                    || (string.Equals(known.Path, path, StringComparison.Ordinal)
                        && (known.Object == i));
            }

            if (!found)
            {
                m_defaults.Add(new Default
                {
                    Path = path,
                    Object = i,
                    Value = value.Copy(),
                });
            }
        }

        NotifyValuesChanged();
    }

    /// Told each revert (the path), to keep it for undo.
    public void SetOnReverted(System.Action<string>? onReverted) => m_onReverted = onReverted;

    /// Told each commit, to keep it for undo.
    public void SetOnCommit(System.Action<Commit>? onCommit) => m_onCommit = onCommit;

    /// Told of each preview of a gesture (a drag, a scrub, a picker open) as it goes, the values
    /// in the bag by then: an owner that shows them live (a preview) reads them; the gesture ends
    /// in a commit or a cancel.
    public void SetOnPreview(System.Action<string>? onPreview) => m_onPreview = onPreview;

    /// Told of a gesture given up (Escape): the values are back as they were before it.
    public void SetOnCancel(System.Action<string>? onCancel) => m_onCancel = onCancel;

    /// Told each list change made.
    public void SetOnListEdited(System.Action<string, ListEdit>? onEdited) =>
        m_onListEdited = onEdited;

    /// Told of each row as it is listed, its info to change: what the bag's entries cannot say (a
    /// list element's name from its values, a closed group's line). The hook reads the values
    /// through GetValue.
    public void SetOnDescribe(System.Action<string, PropertyInfo>? onDescribe) =>
        m_onDescribe = onDescribe;

    public override void GetProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(outInfos);

        int first = outInfos.Count;
        ListProperties(parent, outInfos);

        // What the owner says of each (a list element named for what it holds, a closed group's
        // line), as a reflected source's describe hook does: last.
        if (m_onDescribe != null)
        {
            for (int i = first; i < outInfos.Count; i++)
            {
                m_onDescribe(
                    Toolkit.JoinPropertyPath(parent, outInfos[i].Name), outInfos[i]);
            }
        }
    }

    public override Variant GetValue(ReadOnlySpan<char> path, int objectIndex)
    {
        Entry? list = Find(path);
        if ((list != null) && (list.Info.Kind == PropertyKind.List))
        {
            return ((objectIndex >= 0) && (objectIndex < list.Elements.Count))
                ? new Variant(list.Elements[objectIndex].Count / list.Stride)
                : default;
        }

        Slot slot = SlotAt(path, objectIndex);
        return slot.Valid ? slot.Get().Copy() : default;
    }

    public override void BeginEdit(ReadOnlySpan<char> path)
    {
        if ((FindOriginal(path) != null) || !SlotAt(path, 0).Valid)
        {
            return;
        }

        Original original = new Original
        {
            Path = new string(path),
        };

        for (int i = 0; i < m_objects; i++)
        {
            original.Values.Add(GetValue(path, i));
        }

        m_originals.Add(original);
    }

    public override void PreviewEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        if (IsReadOnly(path))
        {
            return;
        }

        for (int i = 0; i < m_objects; i++)
        {
            Slot slot = SlotAt(path, i);
            if (slot.Valid)
            {
                slot.Set(Toolkit.ApplyPropertyWrite(slot.Get(), write).Copy());
            }
        }

        NotifyValuesChanged();
        m_onPreview?.Invoke(new string(path));
    }

    public override void CommitEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        if (IsReadOnly(path) || !SlotAt(path, 0).Valid)
        {
            EndEdit(path);
            return;
        }

        Commit commit = new Commit
        {
            Path = new string(path),
        };

        Original? original = FindOriginal(path);
        for (int i = 0; i < m_objects; i++)
        {
            Slot slot = SlotAt(path, i);
            Variant before = ((original != null) && (i < original.Values.Count))
                ? original.Values[i].Copy()
                : (slot.Valid ? slot.Get().Copy() : default);
            commit.Before.Add(before);
            if (slot.Valid)
            {
                // From the original, not the previews.
                slot.Set(Toolkit.ApplyPropertyWrite(before, write).Copy());
            }

            commit.After.Add(slot.Valid ? slot.Get().Copy() : default);
        }

        EndEdit(path);
        NotifyValuesChanged();
        m_onCommit?.Invoke(commit);
    }

    public override void CancelEdit(ReadOnlySpan<char> path)
    {
        Original? original = FindOriginal(path);
        if (original != null)
        {
            for (int i = 0; (i < m_objects) && (i < original.Values.Count); i++)
            {
                Slot slot = SlotAt(path, i);
                if (slot.Valid)
                {
                    slot.Set(original.Values[i].Copy());
                }
            }
        }

        EndEdit(path);
        NotifyValuesChanged();
        m_onCancel?.Invoke(new string(path));
    }

    public override Variant GetDefault(ReadOnlySpan<char> path, int objectIndex)
    {
        foreach (Default known in m_defaults)
        {
            if ((known.Object == objectIndex)
                && path.Equals(known.Path, StringComparison.Ordinal))
            {
                return known.Value.Copy();
            }
        }

        return default;
    }

    public override bool Revert(ReadOnlySpan<char> path)
    {
        bool changed = false;
        foreach (Default known in m_defaults)
        {
            ReadOnlySpan<char> at = known.Path;
            bool under = at.Equals(path, StringComparison.Ordinal)
                || ((at.Length > path.Length)
                    && at[..path.Length].Equals(path, StringComparison.Ordinal)
                    && (at[path.Length] == '.'));
            Slot slot = under ? SlotAt(at, known.Object) : default;
            if (slot.Valid
                && ((slot.Get().Kind != known.Value.Kind)
                    || (slot.Get().Compare(known.Value) != 0)))
            {
                slot.Set(known.Value.Copy());
                changed = true;
            }
        }

        if (!changed)
        {
            return false;
        }

        NotifyValuesChanged();
        m_onReverted?.Invoke(new string(path));
        return true;
    }

    public override string GetRevertText(ReadOnlySpan<char> path) => "Revert to default";

    // A single value as its text, the first object's; a group or a list is not copied here.
    public override string CopyValue(ReadOnlySpan<char> path)
    {
        Slot slot = SlotAt(path, 0);
        return slot.Valid ? slot.Get().ToString() : string.Empty;
    }

    public override bool PasteValue(ReadOnlySpan<char> path, ReadOnlySpan<char> text,
        out string reason)
    {
        reason = string.Empty;
        PropertyKind kind = KindAt(path);
        Variant value = default;
        switch (kind)
        {
            case PropertyKind.Bool:
                if (text.Equals("true", StringComparison.Ordinal)
                    || text.Equals("false", StringComparison.Ordinal))
                {
                    value = new Variant(text.Equals("true", StringComparison.Ordinal));
                }

                break;

            case PropertyKind.Integer:
            case PropertyKind.Enum:
            case PropertyKind.Flags:
                if (long.TryParse(
                    ParseUtil.Trim(text), CultureInfo.InvariantCulture, out long number))
                {
                    value = new Variant(number);
                }

                break;

            case PropertyKind.Float:
                if (double.TryParse(
                    ParseUtil.Trim(text), CultureInfo.InvariantCulture, out double real))
                {
                    value = new Variant(real);
                }

                break;

            case PropertyKind.String:
                value = new Variant(new string(text));
                break;

            case PropertyKind.Reference:
                {
                    // A Guid's text, or nothing (cleared).
                    ReadOnlySpan<char> trimmed = ParseUtil.Trim(text);
                    if (trimmed.IsEmpty || Guid.TryParse(trimmed, out _))
                    {
                        value = new Variant(new string(trimmed));
                    }

                    break;
                }

            case PropertyKind.Color:
                {
                    Color? color = CSSValues.ParseColor(ParseUtil.Trim(text));
                    if (color.HasValue)
                    {
                        value = new Variant(color.Value);
                    }

                    break;
                }

            default:
                break;
        }

        if (value.IsEmpty || IsReadOnly(path) || !SlotAt(path, 0).Valid)
        {
            reason = string.Create(
                CultureInfo.InvariantCulture,
                $"\"{text}\" is no {PropertyKindLabel(kind)}");
            return false;
        }

        BeginEdit(path);
        CommitEdit(path, new PropertyWrite(value));
        return true;
    }

    public override bool EditList(ReadOnlySpan<char> path, ListEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        Entry? list = Find(path);
        if ((list == null) || (list.Info.Kind != PropertyKind.List) || list.Info.ReadOnly)
        {
            return false;
        }

        byte needs = (edit.Kind == ListEdit.ListOp.Insert)
            ? Toolkit.PropertyListAdd
            : ((edit.Kind == ListEdit.ListOp.Remove)
                ? Toolkit.PropertyListRemove
                : Toolkit.PropertyListMove);
        if ((list.Info.ListOps & needs) == 0)
        {
            return false;
        }

        bool changed = false;

        // An element's values: one, or a group's fields, added, removed and moved whole.
        int stride = list.Stride;
        foreach (List<Variant> elements in list.Elements)
        {
            int count = elements.Count / stride;
            switch (edit.Kind)
            {
                case ListEdit.ListOp.Insert:
                    if ((list.Info.MaxCount == 0) || (count < list.Info.MaxCount))
                    {
                        List<Variant> element = [];
                        list.AppendElement(element);
                        int at = System.Math.Min(edit.Index, count) * stride;
                        for (int f = 0; f < stride; f++)
                        {
                            elements.Insert(at + f, element[f]);
                        }

                        changed = true;
                    }

                    break;

                case ListEdit.ListOp.Remove:
                    if ((edit.Index >= 0) && (edit.Index < count))
                    {
                        for (int f = 0; f < stride; f++)
                        {
                            elements.RemoveAt(edit.Index * stride);
                        }

                        changed = true;
                    }

                    break;

                default:
                    if ((edit.Index >= 0) && (edit.Index < count) && (edit.To >= 0)
                        && (edit.To < count) && (edit.Index != edit.To))
                    {
                        List<Variant> moved = [];
                        for (int f = 0; f < stride; f++)
                        {
                            moved.Add(elements[(edit.Index * stride) + f]);
                        }

                        for (int f = 0; f < stride; f++)
                        {
                            elements.RemoveAt(edit.Index * stride);
                        }

                        for (int f = 0; f < stride; f++)
                        {
                            elements.Insert((edit.To * stride) + f, moved[f]);
                        }

                        changed = true;
                    }

                    break;
            }
        }

        if (!changed)
        {
            return false;
        }

        NotifyPropertiesChanged();
        m_onListEdited?.Invoke(new string(path), edit);
        return true;
    }

    private static string PropertyKindLabel(PropertyKind kind) => kind switch
    {
        PropertyKind.Bool => "bool",
        PropertyKind.Integer or PropertyKind.Enum or PropertyKind.Flags => "integer",
        PropertyKind.Float => "number",
        PropertyKind.String => "text",
        PropertyKind.Color => "colour",
        PropertyKind.Reference => "guid",
        _ => "value it can take",
    };

    private void ListProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos)
    {
        // A list's elements: as many as the fewest any object has.
        Entry? list = Find(parent);
        if ((list != null) && (list.Info.Kind == PropertyKind.List))
        {
            int count = int.MaxValue;
            foreach (List<Variant> elements in list.Elements)
            {
                count = System.Math.Min(count, elements.Count / list.Stride);
            }

            for (int i = 0; (i < count) && (count != int.MaxValue); i++)
            {
                PropertyInfo info = new PropertyInfo();
                info.Set(list.ElementInfo);
                info.Name = i.ToString(CultureInfo.InvariantCulture);
                info.Kind = list.ElementKind;
                info.ReadOnly = list.Info.ReadOnly;
                outInfos.Add(info);
            }

            return;
        }

        // A group element's fields ("variants.2": its clip, its weight).
        Entry? outer = Find(Toolkit.ParentPropertyPath(parent));
        if ((outer != null) && (outer.Info.Kind == PropertyKind.List)
            && (outer.Fields.Count != 0))
        {
            foreach (ElementField field in outer.Fields)
            {
                PropertyInfo info = new PropertyInfo();
                info.Set(field.Info);
                info.ReadOnly = info.ReadOnly || outer.Info.ReadOnly;
                outInfos.Add(info);
            }

            return;
        }

        foreach (Entry entry in m_properties)
        {
            if (Toolkit.ParentPropertyPath(entry.Path).Equals(parent, StringComparison.Ordinal))
            {
                PropertyInfo info = new PropertyInfo();
                info.Set(entry.Info);
                outInfos.Add(info);
            }
        }
    }

    private Entry? Find(ReadOnlySpan<char> path)
    {
        foreach (Entry entry in m_properties)
        {
            if (path.Equals(entry.Path, StringComparison.Ordinal))
            {
                return entry;
            }
        }

        return null;
    }

    // Object `objectIndex`'s value at `path`: a property's, an element of a list ("tags.2"), or a
    // field of a group element ("variants.2.weight").
    private Slot SlotAt(ReadOnlySpan<char> path, int objectIndex)
    {
        if ((objectIndex < 0) || (objectIndex >= m_objects))
        {
            return default;
        }

        Entry? entry = Find(path);
        if (entry != null)
        {
            return (entry.Info.Kind == PropertyKind.List)
                ? default
                : new Slot(entry.Values, objectIndex);
        }

        ReadOnlySpan<char> parent = Toolkit.ParentPropertyPath(path);
        Entry? list = (parent.Length != 0) ? Find(parent) : null;
        if ((list != null) && (list.Info.Kind == PropertyKind.List))
        {
            if (list.Fields.Count != 0)
            {
                // A group element has no value of its own: its fields do.
                return default;
            }

            List<Variant> elements = list.Elements[objectIndex];
            if (long.TryParse(
                    path[(parent.Length + 1)..], CultureInfo.InvariantCulture, out long index)
                && (index >= 0) && (index < elements.Count))
            {
                return new Slot(elements, (int)index);
            }

            return default;
        }

        // A group element's field.
        ReadOnlySpan<char> element = parent;
        ReadOnlySpan<char> listPath = Toolkit.ParentPropertyPath(element);
        list = (listPath.Length != 0) ? Find(listPath) : null;
        if ((list == null) || (list.Info.Kind != PropertyKind.List)
            || (list.Fields.Count == 0))
        {
            return default;
        }

        bool hasNumber = long.TryParse(
            element[(listPath.Length + 1)..], CultureInfo.InvariantCulture, out long number);
        ReadOnlySpan<char> name = path[(element.Length + 1)..];
        for (int f = 0; f < list.Fields.Count; f++)
        {
            if (!name.Equals(list.Fields[f].Info.Name, StringComparison.Ordinal))
            {
                continue;
            }

            List<Variant> values = list.Elements[objectIndex];
            if (hasNumber)
            {
                int at = (number >= 0) ? (((int)number * list.Stride) + f) : values.Count;
                if (at < values.Count)
                {
                    return new Slot(values, at);
                }
            }

            return default;
        }

        return default;
    }

    private PropertyKind KindAt(ReadOnlySpan<char> path)
    {
        Entry? entry = Find(path);
        if (entry != null)
        {
            return entry.Info.Kind;
        }

        Entry? list = Find(Toolkit.ParentPropertyPath(path));
        if ((list != null) && (list.Info.Kind == PropertyKind.List))
        {
            return list.ElementKind;
        }

        // A group element's field: its own kind.
        ReadOnlySpan<char> element = Toolkit.ParentPropertyPath(path);
        Entry? outer = (element.Length != 0)
            ? Find(Toolkit.ParentPropertyPath(element))
            : null;
        if ((outer != null) && (outer.Info.Kind == PropertyKind.List))
        {
            ReadOnlySpan<char> name = path[(element.Length + 1)..];
            foreach (ElementField field in outer.Fields)
            {
                if (name.Equals(field.Info.Name, StringComparison.Ordinal))
                {
                    return field.Info.Kind;
                }
            }
        }

        return PropertyKind.Group;
    }

    private bool IsReadOnly(ReadOnlySpan<char> path)
    {
        Entry? entry = Find(path);
        if (entry != null)
        {
            return entry.Info.ReadOnly;
        }

        Entry? list = Find(Toolkit.ParentPropertyPath(path));
        if (list != null)
        {
            return list.Info.ReadOnly;
        }

        // A group element's field.
        Entry? outer = Find(
            Toolkit.ParentPropertyPath(Toolkit.ParentPropertyPath(path)));
        return (outer != null) && (outer.Info.Kind == PropertyKind.List)
            && outer.Info.ReadOnly;
    }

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

    private void EndEdit(ReadOnlySpan<char> path)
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

    /// One commit: the path, and each object's value before and after.
    public sealed class Commit
    {
        public string Path { get; set; } = string.Empty;

        public List<Variant> Before { get; } = [];

        public List<Variant> After { get; } = [];
    }

    // One value in one of the bag's lists, where the Beef took its address.
    private readonly struct Slot
    {
        private readonly List<Variant>? m_list;
        private readonly int m_index;

        public Slot(List<Variant> list, int index)
        {
            m_list = list;
            m_index = index;
        }

        public bool Valid => (m_list != null) && (m_index >= 0) && (m_index < m_list.Count);

        public Variant Get() => m_list![m_index];

        public void Set(Variant value) => m_list![m_index] = value;
    }

    // A group element's field: its info (name, kind, what else it says) and a new element's value.
    private sealed class ElementField
    {
        public PropertyInfo Info { get; } = new PropertyInfo();

        public Variant Value { get; set; }
    }

    private sealed class Entry
    {
        public string Path { get; set; } = string.Empty;

        public PropertyInfo Info { get; } = new PropertyInfo();

        /// Each object's.
        public List<Variant> Values { get; } = [];

        /// A list's: each object's elements, a group's fields one after another.
        public List<List<Variant>> Elements { get; } = [];

        public PropertyKind ElementKind { get; set; } = PropertyKind.Float;

        public Variant ElementDefault { get; set; }

        /// A list's: what each element says beyond its name and kind.
        public PropertyInfo ElementInfo { get; } = new PropertyInfo();

        /// A list of groups: each element's fields, in order.
        public List<ElementField> Fields { get; } = [];

        /// How many values an element is: one, or its group's fields.
        public int Stride => (Fields.Count == 0) ? 1 : Fields.Count;

        /// A new element's values onto `elements`, copies they own.
        public void AppendElement(List<Variant> elements)
        {
            if (Fields.Count == 0)
            {
                elements.Add(ElementDefault.Copy());
            }

            foreach (ElementField field in Fields)
            {
                elements.Add(field.Value.Copy());
            }
        }
    }

    private sealed class Original
    {
        public string Path { get; set; } = string.Empty;

        public List<Variant> Values { get; } = [];
    }

    private sealed class Default
    {
        public string Path { get; set; } = string.Empty;

        public int Object { get; set; }

        public Variant Value { get; set; }
    }
}
