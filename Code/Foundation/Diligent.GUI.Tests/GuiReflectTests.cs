using System;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

// The compile time GUI table: a property written down once serves sheets, markup and bindings.
// Ported from the Beef's GuiReflectTests, which declared types carrying [GuiReflect] and checked
// what its comptime emitted. These declare the same types and check what the generator emitted,
// which is why the table generator is attached to this project as well as to the module.
//
// FIVE OF THE BEEF'S TEN CASES ARE HERE. The other five read the VALUE DESCRIPTION, which is an
// enum's cases, a value struct's marked fields and a list's thunks, and the generator does not
// emit those yet: they are read only by GUI.Toolkit's inspector sources, and that module is not
// ported. GuiReflectTests.bf is kept for them, as CalcTests.bf is being kept for its third case.
// What the records themselves do with a value description is checked in GuiRecordsTests, which
// builds them by hand.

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

/// A reflected type carrying what an inspector reads of its members.
[GuiReflect(true)]
[DisplayName("Annotated knob")]
public partial class AnnotatedKnob
{
    [GuiProperty]
    [DisplayName("Turning")]
    [Description("How far a step goes")]
    [VisibleWhen("Steps=1")]
    [Range(1.0f, 10.0f, 1.0f)]
    public float Span { get; set; }

    [GuiProperty("", GuiPropertyFlags.BitFlags | GuiPropertyFlags.HdrColor)]
    public int Steps { get; set; }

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

        GuiPropertyInfo span = info.Find("Span")!;
        Assert.Equal("Turning", span.Marks.DisplayName);
        Assert.Equal("How far a step goes", span.Marks.Description);
        Assert.Equal("Steps=1", span.Marks.VisibleWhen);
        Assert.True(span.Marks.HasRange);
        Assert.Equal(1.0f, span.Marks.Min);
        Assert.Equal(10.0f, span.Marks.Max);
        Assert.Equal(1.0f, span.Marks.Step);

        GuiPropertyInfo steps = info.Find("Steps")!;
        Assert.True((steps.Flags & GuiPropertyFlags.BitFlags) != 0);
        Assert.True((steps.Flags & GuiPropertyFlags.HdrColor) != 0);
        Assert.True((steps.Flags & GuiPropertyFlags.NoAlpha) == 0);
        Assert.Equal(default, steps.Marks);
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
}
