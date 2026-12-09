using System.Collections.Generic;
using Xunit;

namespace Diligent.GUI.Tests;

/// A reflected type's table: finding a property by either of its names, the walk up to a base's
/// table, reading and writing through the thunks, a value struct's fields written through a copy,
/// and a list's elements.
///
/// THESE TABLES ARE BUILT BY HAND, which is what separates this suite from GuiReflectTests
/// beside it. That one declares [GuiReflect] types and checks the tables the generator really
/// emitted for them, as the Beef's suite did against its comptime. This one builds the same
/// records directly, which is the only way to reach the parts the generator does not emit yet:
/// a value struct's fields and a list's thunks, read by the inspector in GUI.Toolkit.
public class GuiRecordsTests
{
    private enum Size
    {
        Small,
        Large,
        Huge,
    }

    private sealed class Knob
    {
        public float Page { get; set; }

        public string Label { get; set; } = string.Empty;

        public int Clicks { get; set; }

        /// Reflected but read only, as the Beef's Turns is. Over a field, so that it reads as
        /// instance data: a property returning a constant would be asked to be static.
        private readonly int m_turns = 3;

        public int Turns => m_turns;
    }

    private sealed class FancyKnob
    {
        public float Tint { get; set; }
    }

    private struct Padding
    {
        public float Left;

        public float Right;
    }

    /// What the generator will emit for Knob: a property per [GuiProperty], in declared order.
    private static GuiTypeInfo KnobTable() => new GuiTypeInfo(
        typeof(Knob),
        "knob",
        baseInfo: null,
        properties:
        [
            new GuiPropertyInfo("Page", "page", typeof(float), GuiPropertyFlags.None, string.Empty,
                target => ((Knob)target).Page,
                (target, value) =>
                {
                    if (!GuiValue.TryCoerce(value, typeof(float), out object? coerced))
                    {
                        return false;
                    }

                    ((Knob)target).Page = (float)coerced!;
                    return true;
                },
                marks: new GuiMemberMarks(displayName: "Page size", hasRange: true, min: 0.0f,
                    max: 10.0f, step: 0.5f)),
            new GuiPropertyInfo("Label", string.Empty, typeof(string),
                GuiPropertyFlags.Translatable, "name",
                target => ((Knob)target).Label,
                (target, value) =>
                {
                    if (!GuiValue.TryCoerce(value, typeof(string), out object? coerced))
                    {
                        return false;
                    }

                    ((Knob)target).Label = (string)coerced!;
                    return true;
                }),
            new GuiPropertyInfo("Clicks", string.Empty, typeof(int), GuiPropertyFlags.TwoWay,
                "value",
                target => ((Knob)target).Clicks,
                (target, value) =>
                {
                    if (!GuiValue.TryCoerce(value, typeof(int), out object? coerced))
                    {
                        return false;
                    }

                    ((Knob)target).Clicks = (int)coerced!;
                    return true;
                }),

            // No setter: the Beef's generator writes null where the property declares no set.
            new GuiPropertyInfo("Turns", "turns", typeof(int), GuiPropertyFlags.None, string.Empty,
                target => ((Knob)target).Turns),
        ],
        create: () => new Knob(),
        displayName: "A knob");

    /// And for a type derived from a reflected one: its own property, chained to the base's table.
    private static GuiTypeInfo FancyTable(GuiTypeInfo baseInfo) => new GuiTypeInfo(
        typeof(FancyKnob),
        "fancy-knob",
        baseInfo,
        properties:
        [
            new GuiPropertyInfo("Tint", "tint-strength", typeof(float), GuiPropertyFlags.None,
                string.Empty,
                target => ((FancyKnob)target).Tint,
                (target, value) =>
                {
                    if (!GuiValue.TryCoerce(value, typeof(float), out object? coerced))
                    {
                        return false;
                    }

                    ((FancyKnob)target).Tint = (float)coerced!;
                    return true;
                }),
        ]);

    [Fact]
    public void ATableCarriesWhatTheTypeDeclares()
    {
        GuiTypeInfo table = KnobTable();

        Assert.Equal(typeof(Knob), table.Type);
        Assert.Equal("knob", table.Tag);
        Assert.Equal("A knob", table.DisplayName);
        Assert.Null(table.Base);
        Assert.Equal(4, table.OwnProperties.Count);

        // In the order they were declared, which is the order an inspector shows them in.
        Assert.Equal("Page", table.OwnProperties[0].Name);
        Assert.Equal("Turns", table.OwnProperties[3].Name);
    }

    [Fact]
    public void APropertyIsFoundByEitherOfItsNames()
    {
        GuiTypeInfo table = KnobTable();

        // Its CSS name exactly, which is what a sheet writes.
        Assert.Equal("Page", table.Find("page")?.Name);
        Assert.Equal("Page", table.FindCss("page")?.Name);

        // And its own name in any case, so markup's `clicks` and a binding's `Clicks` both land.
        Assert.Equal("Clicks", table.Find("Clicks")?.Name);
        Assert.Equal("Clicks", table.Find("clicks")?.Name);
        Assert.Equal("Label", table.Find("LABEL")?.Name);

        // FindCss answers only to a CSS name: Clicks has none, so a sheet cannot set it.
        Assert.Null(table.FindCss("Clicks"));
        Assert.Null(table.FindCss("clicks"));
        Assert.Null(table.Find("nothing"));
    }

    [Fact]
    public void FindWalksUpToTheBasesTable()
    {
        GuiTypeInfo bottom = KnobTable();
        GuiTypeInfo table = FancyTable(bottom);

        Assert.Single(table.OwnProperties);
        Assert.Equal("Tint", table.Find("tint-strength")?.Name);

        // The base's are reachable through it, and OwnProperties stays its own.
        Assert.Equal("Page", table.Find("page")?.Name);
        Assert.Equal("Page", table.FindCss("page")?.Name);
        Assert.Same(bottom, table.Base);

        // Derivation: a table is itself and its bases, and not the other way round.
        Assert.True(table.Is(table));
        Assert.True(table.Is(bottom));
        Assert.False(bottom.Is(table));
    }

    [Fact]
    public void APropertyReadsAndWritesThroughItsThunks()
    {
        GuiTypeInfo table = KnobTable();
        Knob knob = new Knob();

        GuiPropertyInfo page = table.Find("page")!;
        Assert.True(page.CanWrite);
        Assert.Equal(0.0f, page.Get(knob));

        Assert.True(page.Set(knob, 2.5f));
        Assert.Equal(2.5f, knob.Page);
        Assert.Equal(2.5f, page.Get(knob));

        // Through the coercion, so a sheet's text sets a float.
        Assert.True(page.Set(knob, "0.5"));
        Assert.Equal(0.5f, knob.Page);

        // And a value that does not convert leaves it as it was.
        Assert.False(page.Set(knob, "a word"));
        Assert.Equal(0.5f, knob.Page);
    }

    [Fact]
    public void AReadOnlyPropertyIsNotWritten()
    {
        GuiTypeInfo table = KnobTable();
        Knob knob = new Knob();

        GuiPropertyInfo turns = table.Find("turns")!;
        Assert.False(turns.CanWrite);
        Assert.Equal(3, turns.Get(knob));
        Assert.False(turns.Set(knob, 9));
        Assert.Equal(3, turns.Get(knob));
    }

    [Fact]
    public void AMembersFlagsAndMarksAreReadFromIt()
    {
        GuiTypeInfo table = KnobTable();

        GuiPropertyInfo label = table.Find("Label")!;
        Assert.True(label.IsTranslatable);
        Assert.False(label.IsTwoWay);
        Assert.Equal("name", label.Access);
        Assert.Empty(label.Css);

        GuiPropertyInfo clicks = table.Find("Clicks")!;
        Assert.True(clicks.IsTwoWay);
        Assert.False(clicks.IsTranslatable);

        GuiPropertyInfo page = table.Find("page")!;
        Assert.Equal("Page size", page.Marks.DisplayName);
        Assert.True(page.Marks.HasRange);
        Assert.Equal(0.0f, page.Marks.Min);
        Assert.Equal(10.0f, page.Marks.Max);
        Assert.Equal(0.5f, page.Marks.Step);

        // A property carrying no marks reads as empty rather than as null, which is what the
        // generated code spells `default`.
        Assert.Equal(default, clicks.Marks);
        Assert.Equal(string.Empty, clicks.Marks.DisplayName);
        Assert.Equal(string.Empty, clicks.Marks.Description);
        Assert.Equal(string.Empty, clicks.Marks.VisibleWhen);
        Assert.False(clicks.Marks.HasRange);
        Assert.Null(clicks.Marks.ReferenceType);
    }

    [Fact]
    public void MarkupBuildsOneOnlyWhereThereIsACreator()
    {
        GuiTypeInfo withCreator = KnobTable();
        Assert.True(withCreator.CanCreate);
        Assert.IsType<Knob>(withCreator.Create());

        GuiTypeInfo without = FancyTable(withCreator);
        Assert.False(without.CanCreate);
        Assert.Null(without.Create());
    }

    [Fact]
    public void AnEnumsCasesAreListedInTheirDeclaredOrder()
    {
        GuiValueInfo value = new GuiValueInfo(
            typeof(Size),
            cases:
            [
                new GuiEnumCase("Small", 0),
                new GuiEnumCase("Large", 1),
                new GuiEnumCase("Huge", 2),
            ]);

        Assert.Equal(typeof(Size), value.Type);
        Assert.Equal(3, value.Cases.Count);
        Assert.Equal("Small", value.Cases[0].Name);
        Assert.Equal(2, value.Cases[2].Value);
        Assert.False(value.IsStruct);
        Assert.Empty(value.Fields);
        Assert.Null(value.ListInfo);
    }

    [Fact]
    public void AValueStructsFieldIsWrittenThroughACopyOfTheStruct()
    {
        GuiValueInfo value = new GuiValueInfo(
            typeof(Padding),
            fields:
            [
                new GuiFieldInfo("Left", typeof(float), GuiPropertyFlags.None,
                    data => ((Padding)data).Left,
                    (ref object data, object? given) =>
                    {
                        if (!GuiValue.TryCoerce(given, typeof(float), out object? coerced))
                        {
                            return false;
                        }

                        Padding copy = (Padding)data;
                        copy.Left = (float)coerced!;
                        data = copy;
                        return true;
                    }),

                // No setter, as a list a struct holds would have none.
                new GuiFieldInfo("Right", typeof(float), GuiPropertyFlags.None,
                    data => ((Padding)data).Right),
            ]);

        Assert.True(value.IsStruct);
        Assert.Equal(2, value.Fields.Count);
        Assert.Equal("Left", value.FindField("left")?.Name);
        Assert.Equal("Right", value.FindField("RIGHT")?.Name);
        Assert.Null(value.FindField("Top"));

        object boxed = new Padding { Left = 1.0f, Right = 2.0f };
        GuiFieldInfo left = value.FindField("Left")!;
        Assert.True(left.CanWrite);
        Assert.Equal(1.0f, left.Get(boxed));

        // The box is REPLACED, because unboxing copies: a setter taking it by value would set a
        // field on a copy and throw the result away. Whatever holds the struct writes the whole
        // thing back through its own setter after this.
        Assert.True(left.TrySet(ref boxed, "4.5"));
        Assert.Equal(4.5f, ((Padding)boxed).Left);
        Assert.Equal(2.0f, ((Padding)boxed).Right);

        GuiFieldInfo right = value.FindField("Right")!;
        Assert.False(right.CanWrite);
        Assert.False(right.TrySet(ref boxed, 9.0f));
        Assert.Equal(2.0f, ((Padding)boxed).Right);
    }

    [Fact]
    public void AListsElementsAreCountedReadWrittenAndMoved()
    {
        GuiListInfo info = new GuiListInfo(
            typeof(float),
            maxCount: 3,
            count: list => ((List<float>)list).Count,
            getAt: (list, index) => ((List<float>)list)[index],
            removeAt: (list, index) => ((List<float>)list).RemoveAt(index),
            move: (list, from, to) =>
            {
                List<float> values = (List<float>)list;
                float moved = values[from];
                values.RemoveAt(from);
                values.Insert(to, moved);
            },
            setAt: (list, index, value) =>
            {
                if (!GuiValue.TryCoerce(value, typeof(float), out object? coerced))
                {
                    return false;
                }

                ((List<float>)list)[index] = (float)coerced!;
                return true;
            },
            insert: (list, index) =>
            {
                ((List<float>)list).Insert(index, default);
                return true;
            });

        Assert.Equal(typeof(float), info.ElementType);
        Assert.Equal(3, info.MaxCount);
        Assert.False(info.HoldsObjects);

        List<float> values = [1.0f, 2.0f];
        Assert.Equal(2, info.Count(values));
        Assert.Equal(2.0f, info.GetAt(values, 1));

        Assert.True(info.SetAt(values, 1, "7"));
        Assert.Equal(7.0f, values[1]);

        Assert.True(info.Insert(values, 0));
        Assert.Equal(0.0f, values[0]);
        Assert.Equal(3, values.Count);

        // Full at its most, and nothing more goes in.
        Assert.True(info.IsFull(values));
        Assert.False(info.Insert(values, 0));
        Assert.Equal(3, values.Count);

        info.Move(values, 0, 2);
        Assert.Equal([1.0f, 7.0f, 0.0f], values);

        info.RemoveAt(values, 0);
        Assert.Equal([7.0f, 0.0f], values);
        Assert.False(info.IsFull(values));
    }

    [Fact]
    public void AListOfObjectsKnowsTheTypesAnAddMakes()
    {
        GuiTypeInfo knob = KnobTable();
        GuiTypeInfo fancy = FancyTable(knob);

        GuiListInfo info = new GuiListInfo(
            typeof(Knob),
            maxCount: 0,
            count: list => ((List<Knob>)list).Count,
            getAt: (list, index) => ((List<Knob>)list)[index],
            removeAt: (list, index) => ((List<Knob>)list).RemoveAt(index),
            move: (list, from, to) => { },
            insertObject: (list, index, made) =>
            {
                if (made is not Knob one)
                {
                    return false;
                }

                ((List<Knob>)list).Insert(index, one);
                return true;
            },
            elementTable: () => knob,
            types: [() => knob, () => fancy]);

        Assert.True(info.HoldsObjects);
        Assert.Same(knob, info.ElementTable);

        List<GuiTypeInfo> made = [];
        info.GetTypes(made);
        Assert.Equal([knob, fancy], made);

        // No limit, so it never reads as full.
        List<Knob> knobs = [];
        Assert.False(info.IsFull(knobs));
        Assert.True(info.InsertObject(knobs, 0, new Knob()));
        Assert.Single(knobs);

        // And an object of another type does not go in.
        Assert.False(info.InsertObject(knobs, 0, new FancyKnob()));
        Assert.Single(knobs);

        // A list of objects has no value insert and no element write: an object is added by the
        // caller and never replaced in place.
        Assert.False(info.Insert(knobs, 0));
        Assert.False(info.SetAt(knobs, 0, new Knob()));
    }
}
