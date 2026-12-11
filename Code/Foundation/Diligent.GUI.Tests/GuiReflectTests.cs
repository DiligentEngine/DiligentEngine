using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

// The compile time GUI table: a property written down once serves sheets, markup and bindings.
// Ported from the Beef's GuiReflectTests, which declared types carrying [GuiReflect] and checked
// what its comptime emitted. These declare the same types and check what the generator emitted,
// which is why the table generator is attached to this project as well as to the module.
//
// ALL TEN OF THE BEEF'S CASES ARE HERE, and one more: an object property is assigned as it is
// rather than converted, which is a thunk the generator emits and the Beef's comptime did not.
// What the records themselves do with a value description is checked in GuiRecordsTests, which
// builds them by hand; these check what the generator emitted into them.

/// A reflected root, as Node is: it declares the virtual its reflected descendants override.
[GuiReflect(true)]
public partial class ReflectedKnob
{
    [GuiProperty("page")]
    public float Page { get; set; }

    [GuiProperty("label", GuiPropertyFlags.Translatable)]
    public string Label { get; set; } = string.Empty;

    [GuiProperty("", GuiPropertyFlags.TwoWay, "value")]
    public int Clicks { get; set; }

    private readonly int m_turns = 3;

    /// Reflected but read only. Over a field, so that it reads as instance data: a property
    /// returning a constant would be asked to be static.
    [GuiProperty("turns")]
    public int Turns => m_turns;

    /// Not reflected: no [GuiProperty].
    public float Hidden { get; set; }

    public virtual GuiTypeInfo GuiType => StaticGuiType;
}

[GuiReflect(true, "fancy-knob")]
public partial class FancyKnob : ReflectedKnob
{
    [GuiProperty("tint-strength")]
    public double TintStrength { get; set; }
}

/// A reflected type markup may not build.
[GuiReflect]
public partial class PlainKnob : ReflectedKnob
{
    public PlainKnob(int turnsAtStart)
    {
        Clicks = turnsAtStart;
    }
}

/// How a knob turns: an enum whose cases the table carries.
public enum KnobMode : byte
{
    Coarse,
    Fine = 4,
}

/// Where a knob clicks: a value struct, its marked fields a group. It declares the constructor
/// taking nothing SO THAT ITS INITIALIZERS RUN: `new KnobDetent()` and `default(KnobDetent)` are
/// not the same value in C# without it, and a list making a new element asks for the first.
public struct KnobDetent
{
    [GuiProperty]
    [Range(0.0f, 1.0f, 0.25f)]
    [Description("Where it clicks")]
    public float At = 0.5f;

    [GuiProperty("", GuiPropertyFlags.NoAlpha)]
    public Color Mark = new Color(1.0f, 1.0f, 1.0f, 1.0f);

    /// The id of the knob it belongs to, naming the type by name.
    [GuiProperty]
    [GuiReference("PlainKnob")]
    public Guid Owner;

    /// Not reflected: no [GuiProperty].
    public float Unmarked;

    public KnobDetent()
    {
    }
}

/// A reflected type carrying what an inspector reads of its members: a property's attributes, an
/// enum, lists of values, of structs and of objects, and a value struct.
[GuiReflect(true)]
[DisplayName("Annotated knob")]
public partial class AnnotatedKnob
{
    [GuiProperty]
    [DisplayName("Turning")]
    [Description("How far a step goes")]
    [VisibleWhen("Steps=1")]
    [Range(1.0f, 10.0f, 1.0f)]
    public KnobMode Mode { get; set; }

    [GuiProperty("", GuiPropertyFlags.BitFlags | GuiPropertyFlags.HdrColor)]
    public int Steps { get; set; }

    [GuiProperty]
    [GuiList(5)]
    public List<float> Stops { get; } = [];

    [GuiProperty]
    [GuiList(0, "FancyKnob")]
    public List<ReflectedKnob> Children { get; } = [];

    [GuiProperty]
    public KnobDetent Detent { get; set; }

    [GuiProperty]
    public List<KnobDetent> Detents { get; } = [];

    [GuiProperty]
    public List<KnobMode> Modes { get; } = [];

    /// Nothing beyond its type.
    [GuiProperty]
    public float Plain { get; set; }

    /// The id of a knob kept elsewhere: what it points at, by its type's name.
    [GuiProperty]
    [GuiReference("FancyKnob")]
    public Guid Twin { get; set; }

    /// An object property, which is assigned as it is rather than converted.
    [GuiProperty]
    public ReflectedKnob? Partner { get; set; }
}

public class GuiReflectTests
{
    [Fact]
    public void ATypesTableListsItsMarkedPropertiesWithTheirNamesAndFlags()
    {
        GuiTypeInfo info = ReflectedKnob.StaticGuiType;
        Assert.Equal(typeof(ReflectedKnob), info.Type);
        Assert.Equal("ReflectedKnob", info.Tag);
        Assert.Null(info.Base);
        Assert.Equal(4, info.OwnProperties.Count);

        GuiPropertyInfo? page = info.FindCss("page");
        Assert.NotNull(page);
        Assert.Equal("Page", page.Name);
        Assert.Equal(typeof(float), page.ValueType);
        Assert.True(page.CanWrite);

        GuiPropertyInfo label = info.Find("label")!;
        Assert.True(label.IsTranslatable);
        Assert.False(label.IsTwoWay);

        GuiPropertyInfo? clicks = info.Find("clicks");
        Assert.NotNull(clicks);
        Assert.Empty(clicks.Css);
        Assert.True(clicks.IsTwoWay);
        Assert.Equal("value", clicks.Access);
        Assert.Null(info.FindCss("clicks"));

        Assert.False(info.Find("turns")!.CanWrite);
        Assert.Null(info.Find("hidden"));
    }

    [Fact]
    public void APropertyIsReadAndWrittenThroughItsThunksConverted()
    {
        ReflectedKnob knob = new ReflectedKnob();
        GuiTypeInfo info = knob.GuiType;

        Assert.True(info.Find("page")!.Set(knob, 4));
        Assert.Equal(4.0f, knob.Page);

        Assert.True(info.Find("page")!.Set(knob, " 2.5 "));
        Assert.Equal(2.5f, knob.Page);

        Assert.False(info.Find("page")!.Set(knob, "many"));
        Assert.Equal(2.5f, knob.Page);

        Assert.True(info.Find("label")!.Set(knob, 7));
        Assert.Equal("7", knob.Label);

        // Where the Beef had to say a read is its own copy, because its getter handed out a view
        // of the node's own String and the next write would move it underneath the reader. A
        // string cannot change, so a read stays what it was with nothing done about it.
        object? read = info.Find("label")!.Get(knob);
        knob.Label = "changed";
        Assert.Equal("7", read);

        Assert.Equal(2.5f, info.Find("page")!.Get(knob));
        Assert.False(info.Find("turns")!.Set(knob, 9));
    }

    [Fact]
    public void ADerivedTypeChainsToItsBaseAndAnswersForItself()
    {
        FancyKnob fancy = new FancyKnob();
        ReflectedKnob asBase = fancy;
        Assert.Same(FancyKnob.StaticGuiType, asBase.GuiType);

        GuiTypeInfo info = FancyKnob.StaticGuiType;
        Assert.Equal("fancy-knob", info.Tag);
        Assert.Same(ReflectedKnob.StaticGuiType, info.Base);
        Assert.True(info.Is(ReflectedKnob.StaticGuiType));
        Assert.False(ReflectedKnob.StaticGuiType.Is(info));
        Assert.Single(info.OwnProperties);
        Assert.NotNull(info.FindCss("page"));
        Assert.NotNull(info.Find("clicks"));

        Assert.True(info.FindCss("tint-strength")!.Set(fancy, 0.75f));
        Assert.Equal(0.75, fancy.TintStrength);
    }

    [Fact]
    public void MarkupBuildsOnlyATypeWithACreator()
    {
        Assert.True(FancyKnob.StaticGuiType.CanCreate);
        Assert.IsType<FancyKnob>(FancyKnob.StaticGuiType.Create());

        // PlainKnob's only constructor takes an argument, so the generator writes no creator.
        Assert.False(PlainKnob.StaticGuiType.CanCreate);
        Assert.Null(PlainKnob.StaticGuiType.Create());
    }

    [Fact]
    public void AMembersAttributesRideInItsRecord()
    {
        GuiTypeInfo info = AnnotatedKnob.StaticGuiType;
        Assert.Equal("Annotated knob", info.DisplayName);
        Assert.Empty(ReflectedKnob.StaticGuiType.DisplayName);

        GuiPropertyInfo mode = info.Find("Mode")!;
        Assert.Equal("Turning", mode.Marks.DisplayName);
        Assert.Equal("How far a step goes", mode.Marks.Description);
        Assert.Equal("Steps=1", mode.Marks.VisibleWhen);
        Assert.True(mode.Marks.HasRange);
        Assert.Equal(1.0f, mode.Marks.Min);
        Assert.Equal(10.0f, mode.Marks.Max);
        Assert.Equal(1.0f, mode.Marks.Step);

        GuiPropertyInfo steps = info.Find("Steps")!;
        Assert.True((steps.Flags & GuiPropertyFlags.BitFlags) != 0);
        Assert.True((steps.Flags & GuiPropertyFlags.HdrColor) != 0);
        Assert.True((steps.Flags & GuiPropertyFlags.NoAlpha) == 0);
        Assert.Equal(default, steps.Marks);

        // A value that is only its type carries nothing more.
        Assert.Null(info.Find("Plain")!.Value);
    }

    [Fact]
    public void AGuidMembersReferenceTypeRidesInItsRecordResolvedWhereItIsDeclared()
    {
        GuiTypeInfo info = AnnotatedKnob.StaticGuiType;

        GuiPropertyInfo twin = info.Find("Twin")!;
        Assert.Equal(typeof(Guid), twin.ValueType);

        // The name is written into the generated file as `typeof(FancyKnob)`, in the declaring
        // type's own namespace, which is what the Beef meant by resolving it where the type that
        // holds it is declared: a name no type has fails the build rather than reading as null.
        Assert.Equal(typeof(FancyKnob), twin.Marks.ReferenceType);
        Assert.Null(info.Find("Plain")!.Marks.ReferenceType);
    }

    [Fact]
    public void AnObjectPropertyIsAssignedAsItIsRatherThanConverted()
    {
        // Not a case of the Beef's own, but the one branch of the emitted setter its suite never
        // reaches: the Beef checked the variant held a subtype and assigned it, where a value or
        // a string goes through the conversion.
        AnnotatedKnob knob = new AnnotatedKnob();
        GuiPropertyInfo partner = AnnotatedKnob.StaticGuiType.Find("Partner")!;

        FancyKnob fancy = new FancyKnob();
        Assert.True(partner.Set(knob, fancy));
        Assert.Same(fancy, knob.Partner);
        Assert.Same(fancy, partner.Get(knob));

        // Something that is not one of them does not go in, and nothing is formatted into it.
        Assert.False(partner.Set(knob, 7));
        Assert.False(partner.Set(knob, "a knob"));
        Assert.Same(fancy, knob.Partner);
    }

    [Fact]
    public void AnEnumsCasesAsDeclared()
    {
        GuiValueInfo mode = AnnotatedKnob.StaticGuiType.Find("mode")!.Value!;
        Assert.Equal(2, mode.Cases.Count);
        Assert.Equal("Coarse", mode.Cases[0].Name);
        Assert.Equal(0L, mode.Cases[0].Value);
        Assert.Equal("Fine", mode.Cases[1].Name);
        Assert.Equal(4L, mode.Cases[1].Value);

        GuiListInfo modes = AnnotatedKnob.StaticGuiType.Find("modes")!.Value!.ListInfo!;
        Assert.Equal(typeof(KnobMode), modes.ElementType);

        // A list's elements carry their enum's cases.
        Assert.Equal(2, modes.Element!.Cases.Count);
    }

    [Fact]
    public void AListOfValuesThroughItsThunksAtMostItsMost()
    {
        AnnotatedKnob knob = new AnnotatedKnob();
        GuiListInfo list = AnnotatedKnob.StaticGuiType.Find("stops")!.Value!.ListInfo!;
        Assert.Equal(typeof(float), list.ElementType);
        Assert.Equal(5, list.MaxCount);
        Assert.False(list.HoldsObjects);
        Assert.Null(list.Element);
        for (int i = 0; i < 5; i++)
        {
            Assert.True(list.Insert(knob.Stops, list.Count(knob.Stops)));
        }

        Assert.True(list.IsFull(knob.Stops));

        // Full.
        Assert.False(list.Insert(knob.Stops, 0));

        // A double for a float, as a sheet's text is for one: through the coercion.
        Assert.True(list.SetAt(knob.Stops, 1, 2.5));
        Assert.Equal(2.5f, knob.Stops[1]);
        Assert.Equal(2.5f, (float)list.GetAt(knob.Stops, 1)!);
        list.Move(knob.Stops, 1, 0);
        Assert.Equal(2.5f, knob.Stops[0]);
        list.RemoveAt(knob.Stops, 0);
        Assert.Equal(4, knob.Stops.Count);
        Assert.Equal(0.0f, knob.Stops[0]);
    }

    [Fact]
    public void AListOfObjectsMakesTheTypesItNamesAndLetsGoOfOneRemoved()
    {
        AnnotatedKnob knob = new AnnotatedKnob();
        GuiListInfo list = AnnotatedKnob.StaticGuiType.Find("children")!.Value!.ListInfo!;
        Assert.True(list.HoldsObjects);
        Assert.Same(ReflectedKnob.StaticGuiType, list.ElementTable);
        List<GuiTypeInfo> types = [];
        list.GetTypes(types);
        GuiTypeInfo made = Assert.Single(types);
        Assert.Same(FancyKnob.StaticGuiType, made);

        // An object is made by a type, not by a default.
        Assert.False(list.Insert(knob.Children, 0));
        Assert.True(list.InsertObject(knob.Children, 0, made.Create()!));
        Assert.IsType<FancyKnob>(knob.Children[0]);

        // Not of the list's type.
        Assert.False(list.InsertObject(knob.Children, 0, new object()));

        // By reference.
        Assert.Same(knob.Children[0], list.GetAt(knob.Children, 0));

        // An object is never replaced: a list of them has no setter at all, where a list of
        // values has one.
        Assert.False(list.SetAt(knob.Children, 0, knob));

        // WHERE THE BEEF DELETED THE ELEMENT HERE, and its leak check said so, the port simply
        // lets go of it.
        list.RemoveAt(knob.Children, 0);
        Assert.Empty(knob.Children);
    }

    [Fact]
    public void AValueStructsMarkedFieldsThroughTheBoxItArrivesIn()
    {
        GuiValueInfo detent = AnnotatedKnob.StaticGuiType.Find("detent")!.Value!;
        Assert.True(detent.IsStruct);

        // The unmarked one is left out.
        Assert.Equal(3, detent.Fields.Count);

        // By its name in any case.
        GuiFieldInfo at = detent.FindField("at")!;
        Assert.NotNull(at);
        Assert.Equal(typeof(float), at.ValueType);
        Assert.True(at.Marks.HasRange);
        Assert.Equal(1.0f, at.Marks.Max);
        Assert.Equal(0.25f, at.Marks.Step);
        Assert.Equal("Where it clicks", at.Marks.Description);
        Assert.True(detent.FindField("Mark")!.Flags.HasFlag(GuiPropertyFlags.NoAlpha));

        AnnotatedKnob knob = new AnnotatedKnob();

        // WHERE THE BEEF PASSED A POINTER TO A COPY of the struct, the port passes it BOXED: the
        // setter writes the field and boxes it back, and whatever holds the struct writes the
        // changed copy home, which is the same two steps.
        object copy = new KnobDetent
        {
            At = 0.5f,
        };

        Assert.Equal(0.5f, (float)at.Get(copy)!);
        Assert.True(at.TrySet(ref copy, 0.75f));
        Assert.Equal(0.75f, ((KnobDetent)copy).At);
        knob.Detent = (KnobDetent)copy;
        Assert.Equal(0.75f, knob.Detent.At);

        // A list's struct elements carry their fields.
        GuiListInfo detents = AnnotatedKnob.StaticGuiType.Find("detents")!.Value!.ListInfo!;
        Assert.True(detents.Element!.IsStruct);
        Assert.True(detents.Insert(knob.Detents, 0));

        // A new element is made by its constructor, so its initializers run.
        Assert.Equal(0.5f, knob.Detents[0].At);
    }
}
