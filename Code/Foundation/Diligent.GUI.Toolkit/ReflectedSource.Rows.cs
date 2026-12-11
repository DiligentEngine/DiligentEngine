using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;

namespace Diligent.GUI;

// The reflected source's shapes, paths and rows: what a type is as the grid sees it, the place a
// path names in one object, and the rows a group, a struct, a list or a compound shows.

public partial class ReflectedPropertySource
{
    // A list of objects' types an add makes: those it names that have a creator.
    protected static void CreatableTypes(GuiListInfo list, List<GuiTypeInfo> outTypes)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(outTypes);

        List<GuiTypeInfo> named = [];
        list.GetTypes(named);
        foreach (GuiTypeInfo type in named)
        {
            if (type.CanCreate)
            {
                outTypes.Add(type);
            }
        }
    }

    // What an add of a type is called: its [DisplayName], else its name.
    protected static string TypeShownName(GuiTypeInfo type)
    {
        ArgumentNullException.ThrowIfNull(type);

        return (type.DisplayName.Length != 0) ? type.DisplayName : type.Type.Name;
    }

    protected static Shape BaseShapeOf(Type? type)
    {
        if (type == null)
        {
            return Shape.Other;
        }

        if (type == typeof(bool))
        {
            return Shape.Bool;
        }

        if (ReflectedSourceDetail.IsIntegerType(type))
        {
            return Shape.Integer;
        }

        if ((type == typeof(float)) || (type == typeof(double)))
        {
            return Shape.Float;
        }

        if (type == typeof(string))
        {
            return Shape.String;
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

        if (type == typeof(Guid))
        {
            // What something is known by, as a Ref<T>'s id is.
            return Shape.Reference;
        }

        if (type.IsEnum)
        {
            return Shape.Enum;
        }

        if (typeof(Curve).IsAssignableFrom(type))
        {
            return Shape.Curve;
        }

        if (typeof(ColorGradient).IsAssignableFrom(type))
        {
            return Shape.Gradient;
        }

        if (typeof(Node).IsAssignableFrom(type))
        {
            return Shape.Group;
        }

        return Shape.Other;
    }

    protected static bool IsGroup(Target target) =>
        (target.Part < 0) && (target.Table != null) && (target.Instance != null);

    // The type of the value at a place (a list's element type for an element).
    protected static Type? TypeOf(Target target)
    {
        if (target.Property == null)
        {
            return target.Table?.Type;
        }

        if (target.Depth == 0)
        {
            return target.Property.ValueType;
        }

        Link link = target.Links[target.Depth - 1];
        return (link.Field != null) ? link.Field.ValueType : link.Elements?.ElementType;
    }

    // What the value at a place is beyond its type; null when it is only its type.
    protected static GuiValueInfo? ValueInfoOf(Target target)
    {
        if (target.Property == null)
        {
            return null;
        }

        if (target.Depth == 0)
        {
            return target.Property.Value;
        }

        Link link = target.Links[target.Depth - 1];
        return (link.Field != null) ? link.Field.Value : link.Elements?.Element;
    }

    // Whether a member is read only: a property without a setter, unless it is a list (changed in
    // place); a value struct's field is written into its copy.
    protected static bool IsReadOnlyMember(GuiMemberInfo member)
    {
        ArgumentNullException.ThrowIfNull(member);

        if (member.Value?.ListInfo != null)
        {
            return false;
        }

        return (member is GuiPropertyInfo property) && !property.CanWrite;
    }

    // An object in a list: its own type's table (a node's, else the one of the types the list
    // makes that it is), else the list's element type's.
    protected static GuiTypeInfo? TableOf(GuiListInfo info, object element)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(element);

        if (element is Node node)
        {
            return node.GuiType;
        }

        List<GuiTypeInfo> types = [];
        info.GetTypes(types);
        Type type = element.GetType();
        foreach (GuiTypeInfo table in types)
        {
            if (table.Type == type)
            {
                return table;
            }
        }

        return info.ElementTable;
    }

    // An HDR colour's parts: its colour (rgb), its intensity (w).
    protected static int HdrPartIndex(ReadOnlySpan<char> segment)
    {
        if (segment.Equals("color", StringComparison.Ordinal))
        {
            return HdrColorPart;
        }

        return segment.Equals("intensity", StringComparison.Ordinal) ? 3 : -1;
    }

    protected static int PartIndex(Shape shape, ReadOnlySpan<char> segment)
    {
        if (shape == Shape.Quaternion)
        {
            string[] names = ["pitch", "yaw", "roll"];
            for (int i = 0; i < 3; i++)
            {
                if (segment.Equals(names[i], StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        int count = (shape == Shape.Float2)
            ? 2
            : ((shape == Shape.Float3) ? 3 : ((shape == Shape.Float4) ? 4 : 0));
        string[] parts = ["x", "y", "z", "w"];
        for (int i = 0; i < count; i++)
        {
            if (segment.Equals(parts[i], StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    // Whether every value listed after the `=` at `eq` is an integer (no `=`: nothing to read).
    protected static bool ListReads(ReadOnlySpan<char> condition, int eq)
    {
        if (eq >= condition.Length)
        {
            return true;
        }

        int start = eq + 1;
        while (start <= condition.Length)
        {
            int end = start;
            while ((end < condition.Length) && (condition[end] != ','))
            {
                end++;
            }

            if (!long.TryParse(
                ParseUtil.Trim(condition[start..end]), CultureInfo.InvariantCulture, out _))
            {
                return false;
            }

            start = end + 1;
        }

        return true;
    }

    // Whether `value` meets the condition after its name (`eq` is where its `=` is, if any):
    // nonzero, or one of the integers listed.
    protected static bool Matches(ReadOnlySpan<char> condition, int eq, long value)
    {
        if (eq == condition.Length)
        {
            return value != 0;
        }

        int start = eq + 1;
        while (start <= condition.Length)
        {
            int end = start;
            while ((end < condition.Length) && (condition[end] != ','))
            {
                end++;
            }

            if (long.TryParse(
                    ParseUtil.Trim(condition[start..end]),
                    CultureInfo.InvariantCulture,
                    out long number)
                && (number == value))
            {
                return true;
            }

            start = end + 1;
        }

        return false;
    }

    protected static void ListHdrParts(List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(outInfos);

        PropertyInfo color = new PropertyInfo
        {
            Name = "color",
            DisplayName = "Color",
            Kind = PropertyKind.Color,
            ShowsAlpha = false,
        };

        outInfos.Add(color);
        PropertyInfo intensity = new PropertyInfo
        {
            Name = "intensity",
            DisplayName = "Intensity",
            Kind = PropertyKind.Float,
            Hint = "stops",
        };

        outInfos.Add(intensity);
    }

    protected static void ListParts(Shape shape, List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(outInfos);

        string[] floats = ["x", "y", "z", "w"];
        string[] shownFloats = ["X", "Y", "Z", "W"];
        string[] angles = ["pitch", "yaw", "roll"];

        // Shown as the axes they turn about (pitch about X, yaw about Y, roll about Z), so a
        // rotation reads like the position and scale beside it.
        string[] shownAngles = ["X", "Y", "Z"];
        int count = (shape == Shape.Float2) ? 2 : ((shape == Shape.Float4) ? 4 : 3);
        for (int i = 0; i < count; i++)
        {
            bool euler = shape == Shape.Quaternion;
            PropertyInfo info = new PropertyInfo
            {
                Name = euler ? angles[i] : floats[i],
                DisplayName = euler ? shownAngles[i] : shownFloats[i],
                Kind = PropertyKind.Float,
                Step = euler ? 1.0 : 0.01,
            };

            outInfos.Add(info);
        }
    }

    // The most the list field `name` of a value struct holds (0: no limit, or no such list).
    protected static uint PartCapacity(GuiValueInfo? value, string name)
    {
        GuiListInfo? list = value?.FindField(name)?.Value?.ListInfo;
        return (list != null) ? (uint)list.MaxCount : 0;
    }

    // A type's shape: one the application registered (a curve, a gradient), else what it is, a
    // value's description (a list, a value struct) deciding what the type alone does not.
    protected Shape ShapeOf(Type? type, GuiValueInfo? value)
    {
        if (type == null)
        {
            return Shape.Other;
        }

        if (FindCurveType(type) != null)
        {
            return Shape.Curve;
        }

        if (FindGradientType(type) != null)
        {
            return Shape.Gradient;
        }

        if ((FindReferenceType(type) != null)
            || ((m_referenceShape != null) && m_referenceShape.IsReference(type)))
        {
            return Shape.Reference;
        }

        Shape shape = BaseShapeOf(type);
        if (shape != Shape.Other)
        {
            return shape;
        }

        if (value != null)
        {
            if (value.ListInfo != null)
            {
                return Shape.List;
            }

            if (value.IsStruct)
            {
                return Shape.Group;
            }
        }

        return Shape.Other;
    }

    // A place's shape: a group's (an object with a table), else its value's.
    protected Shape ShapeOf(Target target)
    {
        if ((target.Table != null) && (target.Instance != null))
        {
            return Shape.Group;
        }

        return (target.Property == null)
            ? Shape.Other
            : ShapeOf(TypeOf(target), ValueInfoOf(target));
    }

    // A member's HDR colour: a Float4 marked HdrColor.
    protected bool IsHdr(GuiMemberInfo member) =>
        ((member.Flags & GuiPropertyFlags.HdrColor) != 0)
            && (ShapeOf(member.ValueType, member.Value) == Shape.Float4);

    // A member's four floats kept as a colour: a Float4 marked Color.
    protected bool IsColor(GuiMemberInfo member) =>
        ((member.Flags & GuiPropertyFlags.Color) != 0)
            && (ShapeOf(member.ValueType, member.Value) == Shape.Float4);

    // The place `path` names in object `objectIndex`.
    protected bool Resolve(int objectIndex, ReadOnlySpan<char> path, out Target outTarget)
    {
        outTarget = Target.None;
        return (objectIndex >= 0) && (objectIndex < m_objects.Count)
            && ResolveIn(m_objects[objectIndex], m_type, path, out outTarget);
    }

    protected bool ResolveIn(object root, GuiTypeInfo? table, ReadOnlySpan<char> path,
        out Target outTarget)
    {
        outTarget = Target.None;
        Target at = Target.None;
        at.Table = table;
        at.Instance = root;
        int start = 0;
        while (start < path.Length)
        {
            int end = start;
            while ((end < path.Length) && (path[end] != '.'))
            {
                end++;
            }

            ReadOnlySpan<char> segment = path[start..end];
            start = end + 1;
            if (!Step(ref at, segment))
            {
                return false;
            }
        }

        outTarget = at;
        return true;
    }

    // One segment further from `at`: a property of an object, a field of a value struct, an
    // element of a list, or a part.
    protected bool Step(ref Target at, ReadOnlySpan<char> segment)
    {
        if (at.Part >= 0)
        {
            return false;
        }

        if (IsGroup(at))
        {
            GuiPropertyInfo? property = at.Table!.Find(segment);
            if (property == null)
            {
                return false;
            }

            Target next = Target.None;
            next.Owner = at.Instance;
            next.Property = property;
            next.ReadOnly = at.ReadOnly || IsReadOnlyMember(property);
            next.Hdr = IsHdr(property);
            next.AsColor = IsColor(property);
            if (BaseShapeOf(property.ValueType) == Shape.Group)
            {
                // A node it holds: a group of its own table.
                if (property.Get(at.Instance!) is Node node)
                {
                    next.Table = node.GuiType;
                    next.Instance = node;
                }
            }

            at = next;
            return true;
        }

        if ((at.Property == null) || (at.Depth >= MostLinks))
        {
            return false;
        }

        Shape shape = ShapeOf(at);
        if (shape == Shape.Group)
        {
            // A value struct: one of its fields.
            GuiFieldInfo? field = ValueInfoOf(at)?.FindField(segment);
            if (field == null)
            {
                return false;
            }

            at.Links[at.Depth] = new Link(field);
            at.Depth++;
            at.Hdr = IsHdr(field);
            at.AsColor = IsColor(field);
            return true;
        }

        if (shape == Shape.List)
        {
            GuiListInfo? info = ValueInfoOf(at)?.ListInfo;
            if ((info == null)
                || !int.TryParse(segment, CultureInfo.InvariantCulture, out int index))
            {
                return false;
            }

            object? held = ReadLink(at, at.Depth);
            object? list = IsReferenceValue(held) ? held : null;
            if ((list == null) || (index < 0) || (index >= info.Count(list)))
            {
                return false;
            }

            at.Links[at.Depth] = new Link(info, index);
            at.Depth++;
            at.Hdr = false;
            at.AsColor = false;
            if (info.HoldsObjects)
            {
                // An object of its own: a group of its table, written in place.
                object? element = info.GetAt(list, index);
                object? instance = IsReferenceValue(element) ? element : null;
                GuiTypeInfo? table = (instance != null) ? TableOf(info, instance) : null;
                if (table == null)
                {
                    return false;
                }

                at.Table = table;
                at.Instance = instance;
            }

            return true;
        }

        if (at.AsColor)
        {
            // A colour is one value, not its parts.
            return false;
        }

        int part = at.Hdr ? HdrPartIndex(segment) : PartIndex(shape, segment);
        if (part >= 0)
        {
            at.Part = part;
            return true;
        }

        return false;
    }

    // A group's properties, its type's bases first, as rows.
    protected void ListPropertiesOf(ReadOnlySpan<char> path, Target group,
        List<PropertyInfo> outInfos)
    {
        if ((group.Table == null) || (group.Instance == null))
        {
            return;
        }

        List<GuiTypeInfo> chain = [];
        for (GuiTypeInfo? t = group.Table; t != null; t = t.Base)
        {
            chain.Insert(0, t);
        }

        foreach (GuiTypeInfo t in chain)
        {
            foreach (GuiPropertyInfo property in t.OwnProperties)
            {
                PropertyInfo info = new PropertyInfo();
                Describe(path, group, property, info);
                outInfos.Add(info);
            }
        }
    }

    // A value struct's fields, as rows.
    protected void ListFieldsOf(ReadOnlySpan<char> path, Target group,
        List<PropertyInfo> outInfos)
    {
        GuiValueInfo? value = ValueInfoOf(group);
        if (value == null)
        {
            return;
        }

        foreach (GuiFieldInfo field in value.Fields)
        {
            PropertyInfo info = new PropertyInfo();
            Describe(path, group, field, info);
            outInfos.Add(info);
        }
    }

    // A member as a row: its kind, hint, names and what it carries for an inspector.
    protected void Describe(ReadOnlySpan<char> path, Target group, GuiMemberInfo member,
        PropertyInfo info)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(info);

        info.Name = member.Name;
        info.DisplayName = (member.Marks.DisplayName.Length != 0)
            ? member.Marks.DisplayName
            : Toolkit.ReadablePropertyName(member.Name);
        info.Description = member.Marks.Description;
        info.ReadOnly = group.ReadOnly || IsReadOnlyMember(member);
        DescribeType(
            member.ValueType,
            member.Value,
            (member.Flags & GuiPropertyFlags.BitFlags) != 0,
            info);
        if (info.Kind == PropertyKind.Color)
        {
            info.ShowsAlpha = (member.Flags & GuiPropertyFlags.NoAlpha) == 0;
        }

        if (IsHdr(member))
        {
            info.Hint = "ColorHdr";
        }
        else if (IsColor(member))
        {
            // Four floats kept as a colour (a particle's tint): one colour, as a Color is.
            info.Kind = PropertyKind.Color;
            info.Hint = string.Empty;
            info.ShowsAlpha = (member.Flags & GuiPropertyFlags.NoAlpha) == 0;
        }

        if (member.Marks.HasRange)
        {
            info.HasRange = true;
            info.Min = member.Marks.Min;
            info.Max = member.Marks.Max;
            info.Step = member.Marks.Step;

            // A ranged float slides over its range (an integer's range only bounds its field).
            if ((info.Kind == PropertyKind.Float) && (info.Hint.Length == 0))
            {
                info.Hint = "slider";
            }
        }

        // A bare Guid's member may name what it points at ([GuiReference]).
        if ((info.Kind == PropertyKind.Reference) && (info.ReferenceType == null))
        {
            info.ReferenceType = member.Marks.ReferenceType;
        }

        if (member.Marks.VisibleWhen.Length != 0)
        {
            info.Visible = Holds(path, member.Marks.VisibleWhen);
        }
    }

    // A type's kind as a row (`flags`: an enum read as flags), what a member or an element is.
    protected void DescribeType(Type? type, GuiValueInfo? value, bool flags, PropertyInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        switch (ShapeOf(type, value))
        {
            case Shape.Bool:
                info.Kind = PropertyKind.Bool;
                break;

            case Shape.Integer:
                info.Kind = PropertyKind.Integer;
                break;

            case Shape.Enum:
                info.Kind = flags ? PropertyKind.Flags : PropertyKind.Enum;
                if (value != null)
                {
                    foreach (GuiEnumCase c in value.Cases)
                    {
                        if (flags && (c.Value == 0))
                        {
                            // No bit: nothing to tick (a `None`).
                            continue;
                        }

                        info.AddChoice(Toolkit.ReadablePropertyName(c.Name), c.Value);
                    }
                }

                break;

            case Shape.Float:
                info.Kind = PropertyKind.Float;
                break;

            case Shape.String:
                info.Kind = PropertyKind.String;
                break;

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
                {
                    info.Kind = PropertyKind.Curve;
                    CurveTypeEntry? parts = FindCurveType(type);
                    if (parts != null)
                    {
                        info.MaxCount = PartCapacity(value, parts.Keys);
                    }

                    break;
                }

            case Shape.Gradient:
                {
                    info.Kind = PropertyKind.Gradient;
                    GradientTypeEntry? parts = FindGradientType(type);
                    if (parts != null)
                    {
                        uint colors = PartCapacity(value, parts.Colors);
                        uint alphas = PartCapacity(value, parts.Alphas);

                        // One most for both kinds.
                        info.MaxCount = (colors == 0)
                            ? alphas
                            : (((alphas == 0) || (colors < alphas)) ? colors : alphas);
                    }

                    break;
                }

            case Shape.Reference:
                info.Kind = PropertyKind.Reference;
                info.ReferenceType = ReferenceTargetOf(type);
                if (FindReferenceType(type) != null)
                {
                    // A registered one: its type's name, for the application's editor.
                    info.Hint = type!.Name;
                }

                break;

            case Shape.List:
                {
                    info.Kind = PropertyKind.List;
                    GuiListInfo list = value!.ListInfo!;
                    List<GuiTypeInfo> types = [];
                    if (list.HoldsObjects)
                    {
                        CreatableTypes(list, types);
                    }

                    if (!info.ReadOnly)
                    {
                        bool adds = !list.HoldsObjects || (types.Count != 0);
                        info.ListOps = (byte)((adds ? Toolkit.PropertyListAdd : 0)
                            | Toolkit.PropertyListRemove | Toolkit.PropertyListMove);
                    }

                    foreach (GuiTypeInfo made in types)
                    {
                        info.ElementTypes.Add(TypeShownName(made));
                    }

                    // A bounded array's most.
                    info.MaxCount = (uint)list.MaxCount;
                    break;
                }

            default:
                // Its type's name, for an editor of its own; else its rows.
                info.Kind = PropertyKind.Group;
                info.Hint = (type != null) ? type.Name : string.Empty;
                break;
        }
    }

    // A list's elements, the fewest any object has, each named by its index (and an object's or a
    // struct's by its type's name).
    protected void ListElements(ReadOnlySpan<char> path, List<PropertyInfo> outInfos)
    {
        if (m_objects.Count == 0)
        {
            return;
        }

        // A list of bare ids names what its elements point at as a bare id does, by its own
        // member's [GuiReference].
        Type? named = null;
        if (Resolve(0, path, out Target list))
        {
            if (list.Depth > 0)
            {
                named = list.Links[list.Depth - 1].Field?.Marks.ReferenceType;
            }
            else if (list.Property != null)
            {
                named = list.Property.Marks.ReferenceType;
            }
        }

        long count = long.MaxValue;
        for (int o = 0; o < m_objects.Count; o++)
        {
            count = System.Math.Min(count, GetValue(path, o).AsInt);
        }

        for (long i = 0; i < count; i++)
        {
            string element = Toolkit.JoinPropertyPath(
                path, i.ToString(CultureInfo.InvariantCulture));
            if (!Resolve(0, element, out Target target))
            {
                continue;
            }

            PropertyInfo info = new PropertyInfo
            {
                Name = i.ToString(CultureInfo.InvariantCulture),
                ReadOnly = target.ReadOnly,
            };

            if (IsGroup(target))
            {
                info.Kind = PropertyKind.Group;
                info.Hint = target.Table!.Type.Name;
                info.DisplayName = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{TypeShownName(target.Table)} {i + 1}");
            }
            else
            {
                DescribeType(TypeOf(target), ValueInfoOf(target), false, info);
                if ((info.Kind == PropertyKind.Reference) && (info.ReferenceType == null))
                {
                    info.ReferenceType = named;
                }

                info.DisplayName = (ShapeOf(target) == Shape.Group)
                    ? string.Create(CultureInfo.InvariantCulture, $"{info.Hint} {i + 1}")
                    : string.Create(CultureInfo.InvariantCulture, $"Element {i + 1}");
            }

            outInfos.Add(info);
        }
    }

    // `visibleWhen` ("prop", or "prop=1,2" of its raw integer): a sibling's value, in every
    // object. A condition that does not read so (no name, an empty or non-integer value) hides
    // nothing.
    protected bool Holds(ReadOnlySpan<char> group, ReadOnlySpan<char> condition)
    {
        int eq = 0;
        while ((eq < condition.Length) && (condition[eq] != '='))
        {
            eq++;
        }

        if ((eq == 0) || !ListReads(condition, eq))
        {
            return true;
        }

        string sibling = Toolkit.JoinPropertyPath(group, condition[..eq]);
        for (int o = 0; o < m_objects.Count; o++)
        {
            Variant value = GetValue(sibling, o);
            long held = (value.Kind == VariantType.Bool)
                ? (value.AsBool ? 1 : 0)
                : value.AsInt;
            if (!Matches(condition, eq, held))
            {
                return false;
            }
        }

        return true;
    }

    private void ListProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos)
    {
        if (m_objects.Count == 0)
        {
            return;
        }

        if (!Resolve(0, parent, out Target target))
        {
            return;
        }

        if ((parent.Length == 0) || IsGroup(target))
        {
            ListPropertiesOf(parent, target, outInfos);
            return;
        }

        if (target.Part >= 0)
        {
            return;
        }

        Shape shape = ShapeOf(target);
        if (shape == Shape.Group)
        {
            ListFieldsOf(parent, target, outInfos);
        }
        else if (shape == Shape.List)
        {
            ListElements(parent, outInfos);
        }
        else if (target.Hdr)
        {
            ListHdrParts(outInfos);
        }
        else if (!target.AsColor
            && ((shape == Shape.Float2) || (shape == Shape.Float3)
                || (shape == Shape.Float4) || (shape == Shape.Quaternion)))
        {
            ListParts(shape, outInfos);
        }
    }
}
