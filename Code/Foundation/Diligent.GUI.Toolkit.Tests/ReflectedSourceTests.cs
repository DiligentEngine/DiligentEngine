using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;
using Curve = Diligent.Core.Curve;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.ToolkitTests;

// WHERE THE BEEF TOOK A POINTER, THE SHAPE TAKES A BOX: TestReferenceShape read and wrote its
// reference through a `void*` to the holder's copy, which let one cast serve both TestRef<T>
// instantiations because they are laid out alike. A C# box is a typed object, so this one unboxes
// each in turn. What it stands for is unchanged: an application telling the source how to read and
// write a reference of its own.

public enum LampKind : byte
{
    Point,
    Spot,
    Area,
}

/// A lamp's layers: flags (None, no bit, is no choice).
[Flags]
public enum LampLayers : uint
{
    None = 0,
    Main = 1,
    Shadows = 2,
    Reflections = 4,
}

/// A value struct a lamp holds: a group of its fields, read from a copy and written back whole.
public struct LampShape
{
    [GuiProperty]
    public float Radius = 1.0f;

    [GuiProperty]
    public float Softness = 0.5f;

    /// Declared because C# runs a struct's field initialisers only from a constructor, which the
    /// Beef's `.()` did without one.
    public LampShape()
    {
    }
}

/// The effects a lamp's list holds: added by type, each by its [DisplayName].
[GuiReflect]
public partial class TestEffect
{
    private float m_strength = 1.0f;

    [GuiProperty]
    public float Strength
    {
        get => m_strength;
        set => m_strength = value;
    }
}

[GuiReflect(true)]
[DisplayName("Flicker")]
public partial class TestFlicker : TestEffect
{
    private float m_speed = 4.0f;

    [GuiProperty]
    public float Speed
    {
        get => m_speed;
        set => m_speed = value;
    }
}

[GuiReflect(true)]
[DisplayName("Pulse")]
public partial class TestPulse : TestEffect
{
    private float m_period = 2.0f;

    [GuiProperty]
    public float Period
    {
        get => m_period;
        set => m_period = value;
    }
}

[GuiReflect(true)]
public partial class TestLamp
{
    private string m_name = "Lamp";
    private bool m_enabled = true;
    private byte m_priority = 3;
    private int m_bounces = 2;
    private float m_intensity = 5.0f;
    private double m_range = 10.0;
    private LampKind m_kind = LampKind.Point;
    private LampLayers m_layers = LampLayers.Main;
    private float m_coneAngle = 45.0f;
    private Float2 m_cone = new Float2(20.0f, 35.0f);
    private Float3 m_position = new Float3(1.0f, 2.0f, 3.0f);
    private Quaternion m_rotation = Quaternion.Identity;
    private LampShape m_shape = new LampShape();
    private Color m_tint = new Color(1.0f, 1.0f, 1.0f, 1.0f);
    private Color m_edge = new Color(0.2f, 0.2f, 0.2f, 1.0f);

    /// sRGB rgb, a linear intensity in w.
    private Float4 m_glow = new Float4(1.0f, 0.5f, 0.0f, 4.0f);
    private float m_exposure;
    private readonly long m_id = 101;
    private readonly List<float> m_weights = [];
    private readonly List<TestEffect> m_effects = [];
    private readonly List<float> m_steps = [];

    public TestLamp()
    {
        m_steps.Add(1.0f);
        m_steps.Add(2.0f);
    }

    [GuiProperty]
    [Description("What the scene calls it")]
    public string Name
    {
        get => m_name;
        set => m_name = value;
    }

    [GuiProperty]
    public bool Enabled
    {
        get => m_enabled;
        set => m_enabled = value;
    }

    [GuiProperty]
    public byte Priority
    {
        get => m_priority;
        set => m_priority = value;
    }

    [GuiProperty]
    public int Bounces
    {
        get => m_bounces;
        set => m_bounces = value;
    }

    [GuiProperty]
    [Range(0.0f, 100.0f, 0.5f)]
    public float Intensity
    {
        get => m_intensity;
        set => m_intensity = value;
    }

    [GuiProperty]
    [DisplayName("Reach")]
    public double Range
    {
        get => m_range;
        set => m_range = value;
    }

    [GuiProperty]
    public LampKind Kind
    {
        get => m_kind;
        set => m_kind = value;
    }

    [GuiProperty("", GuiPropertyFlags.BitFlags)]
    public LampLayers Layers
    {
        get => m_layers;
        set => m_layers = value;
    }

    /// A spot's alone.
    [GuiProperty]
    [VisibleWhen("Kind=1")]
    public float ConeAngle
    {
        get => m_coneAngle;
        set => m_coneAngle = value;
    }

    [GuiProperty]
    public Float2 Cone
    {
        get => m_cone;
        set => m_cone = value;
    }

    [GuiProperty]
    public Float3 Position
    {
        get => m_position;
        set => m_position = value;
    }

    [GuiProperty]
    public Quaternion Rotation
    {
        get => m_rotation;
        set => m_rotation = value;
    }

    [GuiProperty]
    public LampShape Shape
    {
        get => m_shape;
        set => m_shape = value;
    }

    [GuiProperty]
    public Color Tint
    {
        get => m_tint;
        set => m_tint = value;
    }

    [GuiProperty("", GuiPropertyFlags.NoAlpha)]
    public Color Edge
    {
        get => m_edge;
        set => m_edge = value;
    }

    [GuiProperty("", GuiPropertyFlags.HdrColor)]
    public Float4 Glow
    {
        get => m_glow;
        set => m_glow = value;
    }

    /// Read only: no setter. Over a field, so that it reads as instance data: a property
    /// returning a constant would be asked to be static.
    [GuiProperty]
    public long Id => m_id;

    /// Written through its setter, held apart.
    [GuiProperty]
    public float Exposure
    {
        get => m_exposure;
        set => m_exposure = value;
    }

    /// A list, changed in place: no setter.
    [GuiProperty]
    public List<float> Weights => m_weights;

    [GuiProperty]
    [GuiList(0, "TestFlicker, TestPulse")]
    public List<TestEffect> Effects => m_effects;

    /// A bounded array: at most three.
    [GuiProperty]
    [GuiList(3)]
    public List<float> Steps => m_steps;
}

/// A node a property holds: a group of its own table's rows.
[GuiReflect(true)]
public partial class LampBulb : Node
{
    private float m_watts = 60.0f;

    [GuiProperty]
    public float Watts
    {
        get => m_watts;
        set => m_watts = value;
    }
}

[GuiReflect(true)]
public partial class TestSconce : IDisposable
{
    private LampBulb m_bulb = new LampBulb();

    /// The Beef counted the node's references here; this holds the node it was given.
    [GuiProperty]
    public LampBulb Bulb
    {
        get => m_bulb;
        set => m_bulb = value;
    }

    /// Where the Beef released its reference: the sconce made the bulb, so it ends it.
    public void Dispose()
    {
        m_bulb?.Dispose();
        GC.SuppressFinalize(this);
    }
}

/// An emitter of Core's curve and the GUI's gradient, one value each.
[GuiReflect(true)]
public partial class TestEmitter
{
    private readonly Curve m_size = new Curve();
    private readonly ColorGradient m_shade = new ColorGradient();
    private float m_rate = 10.0f;

    public TestEmitter()
    {
        m_size.Keys.Add(new CurveKey(0.0f, 1.0f));
        m_size.Keys.Add(new CurveKey(1.0f, 0.0f));
        m_shade.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 1.0f, 1.0f, 1.0f)));
        m_shade.Alphas.Add(new GradientAlphaStop(0.0f, 1.0f));
        m_shade.Alphas.Add(new GradientAlphaStop(1.0f, 0.0f));
    }

    [GuiProperty]
    public Curve Size
    {
        get => m_size;
        set
        {
            if (ReferenceEquals(value, m_size))
            {
                return;
            }

            m_size.Keys.Clear();
            m_size.Keys.AddRange(value.Keys);
        }
    }

    [GuiProperty]
    public ColorGradient Shade
    {
        get => m_shade;
        set => m_shade.Set(value);
    }

    [GuiProperty]
    public float Rate
    {
        get => m_rate;
        set => m_rate = value;
    }
}

/// A curve of an application's own (as a particle module's is): Core's keys in a bounded list,
/// registered with the source as one value. Its holder owns the list.
public struct TestCurve
{
    [GuiProperty]
    [GuiList(4)]
    public List<CurveKey> Keys;
}

/// A gradient of an application's own: Core's stops in bounded lists, and its blend.
///
/// The Beef gave Interpolation its Srgb initialiser; Srgb is zero, so a C# struct needs no
/// constructor of its own to start there.
public struct TestGradient
{
    [GuiProperty]
    [GuiList(3)]
    public List<GradientColorStop> Colors;

    [GuiProperty]
    [GuiList(3)]
    public List<GradientAlphaStop> Alphas;

    [GuiProperty]
    public GradientInterpolation Interpolation;
}

/// A particle module's of its own: a curve and a gradient registered by their parts.
[GuiReflect(true)]
public partial class TestModule
{
    private TestCurve m_size;
    private TestGradient m_shade;
    private float m_rate = 10.0f;

    public TestModule()
    {
        m_size.Keys = [];
        m_size.Keys.Add(new CurveKey(0.0f, 1.0f));
        m_size.Keys.Add(new CurveKey(1.0f, 0.0f));
        m_shade.Colors = [];
        m_shade.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 1.0f, 1.0f, 1.0f)));
        m_shade.Alphas = [];
        m_shade.Alphas.Add(new GradientAlphaStop(0.0f, 1.0f));
        m_shade.Alphas.Add(new GradientAlphaStop(1.0f, 0.0f));
    }

    [GuiProperty]
    [Range(0.0f, 4.0f)]
    public TestCurve Size
    {
        get => m_size;
        set => m_size = value;
    }

    [GuiProperty]
    public TestGradient Shade
    {
        get => m_shade;
        set => m_shade = value;
    }

    [GuiProperty]
    public float Rate
    {
        get => m_rate;
        set => m_rate = value;
    }
}

/// What a reference of the tests' own points at (as the resource types a Ref&lt;T&gt; names).
public sealed class TestTarget
{
    public int Payload { get; set; }
}

public sealed class TestOther
{
    public int Payload { get; set; }
}

/// A reference of the tests' own (as Ref&lt;T&gt; is): a Guid naming a TestTarget or a TestOther,
/// and a binding a write drops.
public struct TestRef<T>
{
    public Guid Id;
    public int Bound;
}

/// The tests' references told to the source, as an application tells it a resource's Ref&lt;T&gt;
/// through ReferenceShape: by their types, their Guid read and written through the box the source
/// hands over.
public sealed class TestReferenceShape : IPropertyReferenceShape
{
    public bool IsReference(Type type) =>
        (type == typeof(TestRef<TestTarget>)) || (type == typeof(TestRef<TestOther>));

    public Type? TargetOf(Type type)
    {
        if (type == typeof(TestRef<TestTarget>))
        {
            return typeof(TestTarget);
        }

        return (type == typeof(TestRef<TestOther>)) ? typeof(TestOther) : null;
    }

    public bool Id(Type type, object value, out Guid id)
    {
        id = Guid.Empty;
        if (!IsReference(type))
        {
            return false;
        }

        // The Beef read one layout through a pointer; each box is unboxed as what it is.
        id = (value is TestRef<TestTarget> target)
            ? target.Id
            : ((TestRef<TestOther>)value).Id;
        return true;
    }

    public bool Assign(Type type, ref object value, Guid id)
    {
        if (!IsReference(type))
        {
            return false;
        }

        if (value is TestRef<TestTarget> target)
        {
            target.Id = id;

            // The next resolve binds the new id.
            target.Bound = 0;
            value = target;
            return true;
        }

        TestRef<TestOther> other = (TestRef<TestOther>)value;
        other.Id = id;
        other.Bound = 0;
        value = other;
        return true;
    }
}

/// Something holding three references: two to a TestTarget, one to a TestOther.
[GuiReflect(true)]
public partial class TestSocket
{
    private TestRef<TestTarget> m_plug;
    private TestRef<TestTarget> m_spare;
    private TestRef<TestOther> m_other;

    [GuiProperty]
    public TestRef<TestTarget> Plug
    {
        get => m_plug;
        set => m_plug = value;
    }

    [GuiProperty]
    public TestRef<TestTarget> Spare
    {
        get => m_spare;
        set => m_spare = value;
    }

    [GuiProperty]
    public TestRef<TestOther> Other
    {
        get => m_other;
        set => m_other = value;
    }
}

/// Bare Guids: one naming what it points at by its type's name, one naming nothing.
[GuiReflect(true)]
public partial class TestIds
{
    private Guid m_mesh;
    private Guid m_anything;

    [GuiProperty]
    [GuiReference("TestTarget")]
    public Guid Mesh
    {
        get => m_mesh;
        set => m_mesh = value;
    }

    [GuiProperty]
    public Guid Anything
    {
        get => m_anything;
        set => m_anything = value;
    }
}

/// A list of bare Guids naming what they point at, and tints a runtime keeps as four floats.
[GuiReflect(true)]
public partial class TestIdList
{
    private readonly List<Guid> m_meshes = [];
    private Float4 m_tint = new Float4(1.0f, 0.5f, 0.25f, 0.75f);
    private Float4 m_rim = new Float4(0.0f, 0.0f, 1.0f, 1.0f);

    [GuiProperty]
    [GuiReference("TestTarget")]
    public List<Guid> Meshes => m_meshes;

    [GuiProperty("", GuiPropertyFlags.Color)]
    public Float4 Tint
    {
        get => m_tint;
        set => m_tint = value;
    }

    [GuiProperty("", GuiPropertyFlags.Color | GuiPropertyFlags.NoAlpha)]
    public Float4 Rim
    {
        get => m_rim;
        set => m_rim = value;
    }
}

/// A struct an application takes as a reference by its Guid (an editor's entity reference).
public struct TestLink
{
    [GuiProperty]
    public Guid Id;
}

/// Something holding two links.
[GuiReflect(true)]
public partial class TestLinks
{
    private TestLink m_target;
    private TestLink m_up;

    [GuiProperty]
    public TestLink Target
    {
        get => m_target;
        set => m_target = value;
    }

    [GuiProperty]
    public TestLink Up
    {
        get => m_up;
        set => m_up = value;
    }
}

/// Rows whose conditions read or do not.
[GuiReflect(true)]
public partial class TestJoint
{
    private int m_mode;
    private float m_whenTwo;
    private float m_noName;
    private float m_noValue;
    private float m_notANumber;
    private float m_emptyItem;

    [GuiProperty]
    public int Mode
    {
        get => m_mode;
        set => m_mode = value;
    }

    [GuiProperty]
    [VisibleWhen("Mode=2")]
    public float WhenTwo
    {
        get => m_whenTwo;
        set => m_whenTwo = value;
    }

    [GuiProperty]
    [VisibleWhen("=1")]
    public float NoName
    {
        get => m_noName;
        set => m_noName = value;
    }

    [GuiProperty]
    [VisibleWhen("Mode=")]
    public float NoValue
    {
        get => m_noValue;
        set => m_noValue = value;
    }

    [GuiProperty]
    [VisibleWhen("Mode=x")]
    public float NotANumber
    {
        get => m_notANumber;
        set => m_notANumber = value;
    }

    [GuiProperty]
    [VisibleWhen("Mode=1,,2")]
    public float EmptyItem
    {
        get => m_emptyItem;
        set => m_emptyItem = value;
    }
}

/// Two lamps, the source over the first (or both), its changes kept.
public sealed class ReflectedBed
{
    public ReflectedBed(bool both = false)
    {
        object?[] objects = both ? [A, B] : [A];
        Source.SetObjects(objects, TestLamp.StaticGuiType);
        Source.SetOnChange(change =>
        {
            ReflectedChange copy = new ReflectedChange();
            copy.Set(change);
            Changes.Add(copy);
        });
    }

    public TestLamp A { get; } = new TestLamp();

    public TestLamp B { get; } = new TestLamp();

    public ReflectedPropertySource Source { get; } = new ReflectedPropertySource();

    public BlobFormat Format { get; } = new BlobFormat();

    public List<ReflectedChange> Changes { get; } = [];

    public void Commit(string path, Variant value)
    {
        Source.BeginEdit(path);
        Source.CommitEdit(path, new PropertyWrite(value));
    }

    public Color ColorOf(string path, int objectIndex) =>
        Source.GetValue(path, objectIndex).AsColor;

    /// A list edit made in each object.
    public bool Edit(string path, ListEdit.ListOp kind, int index, int to = 0,
        string elementType = "")
    {
        ListEdit edit = new ListEdit(kind, index, to)
        {
            ElementType = elementType,
        };

        return Source.EditList(path, edit);
    }
}

/// Two emitters, the source over both.
public sealed class EmitterBed
{
    public EmitterBed()
    {
        object?[] objects = [A, B];
        Source.SetObjects(objects, TestEmitter.StaticGuiType);
        Source.TextFormat = Format;
        Source.SetOnChange(change =>
        {
            ReflectedChange copy = new ReflectedChange();
            copy.Set(change);
            Changes.Add(copy);
        });
    }

    public TestEmitter A { get; } = new TestEmitter();

    public TestEmitter B { get; } = new TestEmitter();

    public ReflectedPropertySource Source { get; } = new ReflectedPropertySource();

    public BlobFormat Format { get; } = new BlobFormat();

    public List<ReflectedChange> Changes { get; } = [];

    public static CurveKey K(float time, float value) => new CurveKey(time, value);
}

/// Two particle modules, their curve and gradient registered as the application would.
public sealed class ModuleBed
{
    public ModuleBed()
    {
        Source.RegisterCurveType("TestCurve", new ReflectedCurveParts("Keys"));
        Source.RegisterGradientType(
            "TestGradient", new ReflectedGradientParts("Colors", "Alphas", "Interpolation"));
        object?[] objects = [A, B];
        Source.SetObjects(objects, TestModule.StaticGuiType);
        Source.TextFormat = Format;
        Source.SetOnChange(change =>
        {
            ReflectedChange copy = new ReflectedChange();
            copy.Set(change);
            Changes.Add(copy);
        });
    }

    public TestModule A { get; } = new TestModule();

    public TestModule B { get; } = new TestModule();

    public ReflectedPropertySource Source { get; } = new ReflectedPropertySource();

    public BlobFormat Format { get; } = new BlobFormat();

    public List<ReflectedChange> Changes { get; } = [];
}

/// The reflected property source: a reflected type's properties as rows (values, an enum's choices
/// and flags, Float2/3/4, a Quaternion as Euler degrees, a value struct and a node it holds as
/// groups, lists of values and of objects, an HDR colour, other types hinted with their names) with
/// what an inspector reads of each, writes through its table's setters, and each commit told as one
/// change the text format writes and Restore reads back; Core's curve and the GUI's gradient one
/// value each, and an application's own registered by their parts; references as their Guids naming
/// what they point at.
public class ReflectedSourceTests
{
    [Fact]
    public void ATypesPropertiesAsRowsEachOfItsKindWithTheAttributesTheInspectorReads()
    {
        ReflectedBed bed = new ReflectedBed();
        List<PropertyInfo> rows = [];
        bed.Source.GetProperties("", rows);
        Assert.Equal(21, rows.Count);
        Assert.Equal("Name", rows[0].Name);
        Assert.Equal("Name", rows[0].DisplayName);
        Assert.Equal("What the scene calls it", rows[0].Description);
        Assert.Equal(PropertyKind.String, rows[0].Kind);
        Assert.Equal(PropertyKind.Bool, Find(rows, "Enabled")!.Kind);

        // A byte.
        Assert.Equal(PropertyKind.Integer, Find(rows, "Priority")!.Kind);
        PropertyInfo intensity = Find(rows, "Intensity")!;
        Assert.Equal(PropertyKind.Float, intensity.Kind);
        Assert.True(intensity.HasRange);
        CheckNear(intensity.Max, 100.0);
        CheckNear(intensity.Step, 0.5);

        // A ranged float slides over its range.
        Assert.Equal("slider", intensity.Hint);

        // An unranged one keeps its field.
        Assert.Empty(Find(rows, "Range")!.Hint);

        // A double.
        Assert.Equal(PropertyKind.Float, Find(rows, "Range")!.Kind);
        Assert.Equal("Reach", Find(rows, "Range")!.DisplayName);
        PropertyInfo kind = Find(rows, "Kind")!;
        Assert.Equal(PropertyKind.Enum, kind.Kind);
        Assert.Equal(3, kind.Choices.Count);
        Assert.Equal("Spot", kind.Choices[1].Name);
        Assert.Equal(1, kind.Choices[1].Value);
        PropertyInfo layers = Find(rows, "Layers")!;
        Assert.Equal(PropertyKind.Flags, layers.Kind);

        // None, no bit, is no choice.
        Assert.Equal(3, layers.Choices.Count);
        Assert.Equal(4, layers.Choices[2].Value);
        Assert.Equal("Cone Angle", Find(rows, "ConeAngle")!.DisplayName);

        // A point light: visible when Kind=1.
        Assert.False(Find(rows, "ConeAngle")!.Visible);
        Assert.Equal("Float2", Find(rows, "Cone")!.Hint);
        Assert.Equal("Float3", Find(rows, "Position")!.Hint);

        // Euler degrees.
        Assert.Equal("Float3", Find(rows, "Rotation")!.Hint);
        Assert.Equal(PropertyKind.Group, Find(rows, "Shape")!.Kind);

        // No editor takes it: its rows.
        Assert.Equal("LampShape", Find(rows, "Shape")!.Hint);
        Assert.Equal(PropertyKind.Color, Find(rows, "Tint")!.Kind);
        Assert.True(Find(rows, "Tint")!.ShowsAlpha);
        Assert.False(Find(rows, "Edge")!.ShowsAlpha);
        Assert.Equal("ColorHdr", Find(rows, "Glow")!.Hint);
        Assert.True(Find(rows, "Id")!.ReadOnly);
        Assert.False(Find(rows, "Intensity")!.ReadOnly);

        // A setter's.
        Assert.Equal(PropertyKind.Float, Find(rows, "Exposure")!.Kind);
        Assert.Equal(PropertyKind.List, Find(rows, "Weights")!.Kind);

        // Changed in place: no setter needed.
        Assert.False(Find(rows, "Weights")!.ReadOnly);

        List<PropertyInfo> parts = [];
        bed.Source.GetProperties("Rotation", parts);
        Assert.Equal(3, parts.Count);
        Assert.Equal("pitch", parts[0].Name);

        // Shown as their axes, as a position's parts are.
        Assert.Equal("X", parts[0].DisplayName);
        Assert.Equal("Y", parts[1].DisplayName);
        Assert.Equal("Z", parts[2].DisplayName);
        parts.Clear();
        bed.Source.GetProperties("Shape", parts);
        Assert.Equal(2, parts.Count);
        Assert.Equal("Softness", parts[1].DisplayName);

        bed.A.Kind = LampKind.Spot;
        rows.Clear();
        bed.Source.GetProperties("", rows);
        Assert.True(Find(rows, "ConeAngle")!.Visible);
    }

    [Fact]
    public void AnApplicationDescribesEachRowAsItIsListed()
    {
        ReflectedBed bed = new ReflectedBed();
        List<string> told = [];
        bed.Source.SetOnDescribe((path, info) =>
        {
            told.Add(path);
            if (string.Equals(path, "Intensity", StringComparison.Ordinal))
            {
                // What reflection could not say.
                info.DisplayName = "Brightness";
            }

            if (string.Equals(path, "Shape", StringComparison.Ordinal))
            {
                info.Summary = "a lamp shade";
            }
        });

        List<PropertyInfo> rows = [];
        bed.Source.GetProperties("", rows);
        Assert.Equal("Brightness", Find(rows, "Intensity")!.DisplayName);
        Assert.Equal("a lamp shade", Find(rows, "Shape")!.Summary);
        Assert.Equal(rows.Count, told.Count);
        List<PropertyInfo> parts = [];
        bed.Source.GetProperties("Rotation", parts);

        // A group's parts by their paths.
        Assert.StartsWith("Rotation.", told[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void ValuesReadAndWrittenThroughSettersPartsAndEulerDegrees()
    {
        ReflectedBed bed = new ReflectedBed();
        Assert.True(TextIs(bed.Source, "Name", 0, "Lamp"));
        Assert.Equal(3, IntOf(bed.Source, "Priority", 0));
        CheckNear(FloatOf(bed.Source, "Position.y", 0), 2.0);
        CheckNear(FloatOf(bed.Source, "Shape.Softness", 0), 0.5);
        Assert.Equal(0, IntOf(bed.Source, "Kind", 0));

        bed.Commit("Priority", new Variant(7L));
        Assert.Equal(7, bed.A.Priority);

        // Past its field's range, the nearest value it holds, not its low bits (300 was 44).
        bed.Commit("Priority", new Variant(300L));
        Assert.Equal(255, bed.A.Priority);
        bed.Commit("Priority", new Variant(-5L));
        Assert.Equal(0, bed.A.Priority);
        bed.Commit("Bounces", new Variant(5000000000L));
        Assert.Equal(int.MaxValue, bed.A.Bounces);
        bed.Commit("Bounces", new Variant(-5000000000L));
        Assert.Equal(int.MinValue, bed.A.Bounces);
        bed.Commit("Priority", new Variant(7L));
        bed.Commit("Range", new Variant(2.5));
        CheckNear(bed.A.Range, 2.5);
        bed.Commit("Kind", new Variant(2L));
        Assert.Equal(LampKind.Area, bed.A.Kind);
        bed.Source.BeginEdit("Layers");

        // A flag alone.
        bed.Source.CommitEdit("Layers", new PropertyWrite(new Variant(4L), 4));
        Assert.Equal(5u, (uint)bed.A.Layers);
        bed.Commit("Position.z", new Variant(9.0));
        CheckNear(bed.A.Position.Z, 9.0);

        // Into a copy of the struct, written back whole.
        bed.Commit("Shape.Radius", new Variant(4.0));
        CheckNear(bed.A.Shape.Radius, 4.0);
        CheckNear(bed.A.Shape.Softness, 0.5);

        // Through its setter.
        bed.Commit("Exposure", new Variant(1.5));
        CheckNear(bed.A.Exposure, 1.5);
        CheckNear(FloatOf(bed.Source, "Exposure", 0), 1.5);
        bed.Commit("Name", new Variant("Key light"));
        Assert.Equal("Key light", bed.A.Name);

        // A Quaternion's yaw in degrees.
        bed.Commit("Rotation.yaw", new Variant(90.0));
        CheckNear(FloatOf(bed.Source, "Rotation.yaw", 0), 90.0, 0.001);
        CoreMath.ToYawPitchRoll(bed.A.Rotation, out float yaw, out _, out _);
        CheckNear(CoreMath.RadiansToDegrees(yaw), 90.0, 0.001);

        // Read only: refused.
        bed.Commit("Id", new Variant(5L));
        Assert.Equal(101, bed.A.Id);
        Assert.Equal(101, IntOf(bed.Source, "Id", 0));
    }

    [Fact]
    public void SeveralObjectsMixedAPreviewOnEachAndACommitToldAsOneChangeRestoreReadsBack()
    {
        ReflectedBed bed = new ReflectedBed(true);
        bed.Source.TextFormat = bed.Format;
        bed.B.Intensity = 8.0f;
        Assert.True(IsMixed(bed.Source, "Intensity", PropertyKind.Float));
        Assert.False(IsMixed(bed.Source, "Position.x", PropertyKind.Float));

        bed.Source.BeginEdit("Intensity");
        bed.Source.PreviewEdit("Intensity", new PropertyWrite(new Variant(20.0)));
        CheckNear(bed.A.Intensity, 20.0);
        CheckNear(bed.B.Intensity, 20.0);
        bed.Source.CommitEdit("Intensity", new PropertyWrite(new Variant(30.0)));
        Assert.Single(bed.Changes);
        ReflectedChange change = bed.Changes[0];
        Assert.Equal("Intensity", change.Path);
        Assert.Equal(2, change.Before.Count);

        // An undo: each its own value back.
        Assert.True(bed.Source.Restore(change, true));
        CheckNear(bed.A.Intensity, 5.0);
        CheckNear(bed.B.Intensity, 8.0);

        // A redo.
        Assert.True(bed.Source.Restore(change, false));
        CheckNear(bed.B.Intensity, 30.0);

        // A field of a struct, undone.
        bed.Commit("Shape.Radius", new Variant(6.0));
        LampShape shape = bed.A.Shape;

        // Changed beside it, outside the source.
        shape.Softness = 0.9f;
        bed.A.Shape = shape;
        Assert.True(bed.Source.Restore(bed.Changes[^1], true));
        CheckNear(bed.A.Shape.Radius, 1.0);

        // Cancelled: each back.
        bed.Source.BeginEdit("Range");
        bed.Source.PreviewEdit("Range", new PropertyWrite(new Variant(99.0)));
        bed.Source.CancelEdit("Range");
        CheckNear(bed.A.Range, 10.0);
    }

    [Fact]
    public void TheGridShowsIt()
    {
        ReflectedBed bed = new ReflectedBed();
        SceneRoot root = NewRoot(400.0f, 600.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        PropertyGrid grid = new PropertyGrid();
        grid.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(360.0f);
            s.Height = LayoutLength.Px(560.0f);
        });

        root.AddChild(grid);
        grid.Source = bed.Source;
        root.UpdateLayout();
        Assert.IsType<FloatsPropertyEditor>(grid.FindEditor("Position"));
        Assert.IsType<FloatsPropertyEditor>(grid.FindEditor("Rotation"));
        Assert.IsType<ColorPropertyEditor>(grid.FindEditor("Tint"));
        Assert.IsType<HdrColorPropertyEditor>(grid.FindEditor("Glow"));

        // A struct no editor takes: a group of its rows.
        Assert.Null(grid.FindEditor("Shape"));
        Assert.True(grid.GetRow(grid.FindRow("Shape"))!.HasChildren);
        Assert.IsType<EnumPropertyEditor>(grid.FindEditor("Kind"));
        Assert.IsType<FlagsPropertyEditor>(grid.FindEditor("Layers"));
        Assert.True(grid.FindRow("ConeAngle") < 0);
        grid.Source = null;
    }

    [Fact]
    public void ArraysAndBoundedArraysAreListsElementsByIndexChangedInEachObjectAsOneChange()
    {
        ReflectedBed bed = new ReflectedBed(true);
        bed.Source.TextFormat = bed.Format;
        bed.A.Weights.Add(0.5f);
        bed.A.Weights.Add(0.25f);
        bed.B.Weights.Add(0.5f);
        bed.B.Weights.Add(0.75f);
        bed.B.Weights.Add(1.0f);
        List<PropertyInfo> rows = [];
        bed.Source.GetProperties("", rows);
        PropertyInfo weights = Find(rows, "Weights")!;
        Assert.Equal(PropertyKind.List, weights.Kind);
        Assert.Equal(
            (byte)(Toolkit.PropertyListAdd | Toolkit.PropertyListRemove
                | Toolkit.PropertyListMove),
            weights.ListOps);

        // Two and three.
        Assert.True(IsMixed(bed.Source, "Weights", PropertyKind.List));
        List<PropertyInfo> elements = [];
        bed.Source.GetProperties("Weights", elements);

        // The fewest.
        Assert.Equal(2, elements.Count);
        Assert.Equal(PropertyKind.Float, elements[1].Kind);
        Assert.Equal("Element 2", elements[1].DisplayName);
        Assert.True(IsMixed(bed.Source, "Weights.1", PropertyKind.Float));

        bed.Commit("Weights.1", new Variant(2.0));
        CheckNear(bed.B.Weights[1], 2.0);
        Assert.True(bed.Edit("Weights", ListEdit.ListOp.Move, 1, 0));
        CheckNear(bed.A.Weights[0], 2.0);

        // B's third stays.
        CheckNear(bed.B.Weights[2], 1.0);
        Assert.True(bed.Edit("Weights", ListEdit.ListOp.Insert, 99));
        Assert.Equal(3, bed.A.Weights.Count);
        Assert.Equal(4, bed.B.Weights.Count);

        // An undo of the add puts each object's list back as it was.
        Assert.True(bed.Source.Restore(bed.Changes[^1], true));
        Assert.Equal(2, bed.A.Weights.Count);
        Assert.Equal(3, bed.B.Weights.Count);
        CheckNear(bed.B.Weights[2], 1.0);

        // A bounded array: its count, at most its capacity, which its row says; a List has no most.
        rows.Clear();
        bed.Source.GetProperties("", rows);
        Assert.Equal(3u, Find(rows, "Steps")!.MaxCount);
        Assert.Equal(0u, Find(rows, "Weights")!.MaxCount);
        elements.Clear();
        bed.Source.GetProperties("Steps", elements);
        Assert.Equal(2, elements.Count);
        Assert.True(bed.Edit("Steps", ListEdit.ListOp.Insert, 99));
        Assert.Equal(3, bed.A.Steps.Count);

        // Full.
        Assert.False(bed.Edit("Steps", ListEdit.ListOp.Insert, 99));
    }

    [Fact]
    public void APolymorphicListAddsByTypeItsElementsOwnPropertiesAndAnUndoRebuildsIt()
    {
        ReflectedBed bed = new ReflectedBed();
        bed.Source.TextFormat = bed.Format;
        List<PropertyInfo> rows = [];
        bed.Source.GetProperties("", rows);
        PropertyInfo effects = Find(rows, "Effects")!;
        Assert.Equal(2, effects.ElementTypes.Count);
        Assert.Equal("Flicker", effects.ElementTypes[0]);
        Assert.Equal("Pulse", effects.ElementTypes[1]);

        Assert.True(bed.Edit("Effects", ListEdit.ListOp.Insert, 0, 0, "Pulse"));
        Assert.True(bed.Edit("Effects", ListEdit.ListOp.Insert, 1, 0, "Flicker"));
        Assert.Equal(2, bed.A.Effects.Count);
        Assert.IsType<TestPulse>(bed.A.Effects[0]);

        List<PropertyInfo> elements = [];
        bed.Source.GetProperties("Effects", elements);
        Assert.Equal(2, elements.Count);
        Assert.Equal("Pulse 1", elements[0].DisplayName);
        List<PropertyInfo> pulse = [];
        bed.Source.GetProperties("Effects.0", pulse);

        // Its base's strength, then its period.
        Assert.Equal(2, pulse.Count);
        Assert.Equal("Period", pulse[1].Name);
        bed.Commit("Effects.0.Period", new Variant(5.0));
        CheckNear(((TestPulse)bed.A.Effects[0]).Period, 5.0);

        // Removing the pulse and undoing it makes a pulse again, with its period.
        int before = bed.Changes.Count;
        Assert.True(bed.Edit("Effects", ListEdit.ListOp.Remove, 0));
        Assert.Equal(before + 1, bed.Changes.Count);
        Assert.IsType<TestFlicker>(bed.A.Effects[0]);
        Assert.True(bed.Source.Restore(bed.Changes[^1], true));
        Assert.Equal(2, bed.A.Effects.Count);
        TestPulse? back = bed.A.Effects[0] as TestPulse;
        Assert.NotNull(back);
        CheckNear(back!.Period, 5.0);
    }

    [Fact]
    public void TheTypesDefaultsFromItsCreatorProvidersOverThemAndARevertOfEachObjectsOwn()
    {
        ReflectedBed bed = new ReflectedBed(true);
        bed.Source.TextFormat = bed.Format;
        CheckNear(DefaultFloatOf(bed.Source, "Intensity", 0), 5.0);
        CheckNear(DefaultFloatOf(bed.Source, "Position.z", 1), 3.0);
        Assert.Equal(0, IntOfDefault(bed.Source, "Weights", 0));

        // Read only: nothing to put back.
        Assert.True(HasNoDefault(bed.Source, "Id", 0));
        Assert.Equal("Revert to default", bed.Source.GetRevertText("Intensity"));

        // A prefab for the second object: its intensity 9.
        bed.Source.PushDefaults(
            (path, objectIndex) => ((objectIndex == 1) && path.SequenceEqual("Intensity"))
                ? new Variant(9.0)
                : default,
            "Revert to prefab");
        CheckNear(DefaultFloatOf(bed.Source, "Intensity", 1), 9.0);
        CheckNear(DefaultFloatOf(bed.Source, "Intensity", 0), 5.0);
        Assert.Equal("Revert to prefab", bed.Source.GetRevertText("Intensity"));

        bed.A.Intensity = 1.0f;
        bed.B.Intensity = 1.0f;
        LampShape shape = bed.A.Shape;
        shape.Radius = 7.0f;
        bed.A.Shape = shape;
        bed.B.Position = new Float3(8.0f, 2.0f, 3.0f);
        bed.A.Weights.Add(0.5f);
        Assert.True(bed.Source.Revert("Intensity"));
        CheckNear(bed.A.Intensity, 5.0);

        // Each its own.
        CheckNear(bed.B.Intensity, 9.0);
        Assert.True(bed.Source.Revert("Shape"));
        CheckNear(bed.A.Shape.Radius, 1.0);
        Assert.True(bed.Source.Revert("Position"));
        CheckNear(bed.B.Position.X, 1.0);

        // A list whole, from the type's instance.
        Assert.True(bed.Source.Revert("Weights"));
        Assert.Empty(bed.A.Weights);

        // Nothing left.
        Assert.False(bed.Source.Revert("Weights"));

        // One change each.
        Assert.Equal(4, bed.Changes.Count);

        // An undo of a revert puts the edit back.
        Assert.True(bed.Source.Restore(bed.Changes[0], true));
        CheckNear(bed.B.Intensity, 1.0);
    }

    [Fact]
    public void CopyAndPasteThroughTheTextFormatOneChangeItsLikeOnly()
    {
        ReflectedBed bed = new ReflectedBed(true);
        bed.Source.TextFormat = bed.Format;
        bed.A.Position = new Float3(4.0f, 5.0f, 6.0f);
        string position = bed.Source.CopyValue("Position");
        Assert.NotEqual(0, position.Length);

        // A Float3 onto a rotation's Euler degrees: each object turned the same.
        Assert.True(bed.Source.PasteValue("Rotation", position, out string reason));
        CheckNear(FloatOf(bed.Source, "Rotation.pitch", 1), 4.0, 0.001);
        Assert.Single(bed.Changes);

        // Onto a Float2: refused, saying why.
        Assert.False(bed.Source.PasteValue("Cone", position, out reason));
        Assert.Equal("A Float3 does not paste onto a Float2", reason);
        Assert.False(bed.Source.PasteValue("Id", position, out reason));

        // A value and a part.
        bed.A.Intensity = 3.0f;
        string intensity = bed.Source.CopyValue("Intensity");
        Assert.True(bed.Source.PasteValue("Intensity", intensity, out reason));
        CheckNear(bed.B.Intensity, 3.0);
        Assert.True(bed.Source.PasteValue("Position.y", intensity, out reason));
        CheckNear(bed.B.Position.Y, 3.0);

        // A struct whole, and a list with its elements.
        LampShape shape = bed.A.Shape;
        shape.Radius = 3.0f;
        bed.A.Shape = shape;
        string copiedShape = bed.Source.CopyValue("Shape");
        Assert.True(bed.Source.PasteValue("Shape", copiedShape, out reason));
        CheckNear(bed.B.Shape.Radius, 3.0);
        bed.A.Weights.Add(0.1f);
        bed.A.Weights.Add(0.2f);
        string weights = bed.Source.CopyValue("Weights");
        Assert.True(bed.Source.PasteValue("Weights", weights, out reason));
        Assert.Equal(2, bed.B.Weights.Count);
        CheckNear(bed.B.Weights[1], 0.2);

        // A paste undoes in one.
        Assert.True(bed.Source.Restore(bed.Changes[^1], true));
        Assert.Empty(bed.B.Weights);
    }

    [Fact]
    public void AColorIsAColourAnHdrColourItsColourAndItsIntensityInStopsOnItsRow()
    {
        ReflectedBed bed = new ReflectedBed(true);
        bed.Source.TextFormat = bed.Format;
        CheckNear(bed.ColorOf("Tint", 0).R, 1.0);
        bed.B.Tint = new Color(0.0f, 1.0f, 0.0f, 1.0f);
        Assert.True(IsMixed(bed.Source, "Tint", PropertyKind.Color));
        bed.Commit("Tint", new Variant(new Color(0.2f, 0.4f, 0.6f, 0.5f)));
        CheckNear(bed.B.Tint.G, 0.4);
        Assert.True(bed.Source.Restore(bed.Changes[^1], true));
        CheckNear(bed.B.Tint.G, 1.0);

        List<PropertyInfo> parts = [];
        bed.Source.GetProperties("Glow", parts);
        Assert.Equal(2, parts.Count);
        Assert.Equal(PropertyKind.Color, parts[0].Kind);
        Assert.False(parts[0].ShowsAlpha);
        Assert.Equal("stops", parts[1].Hint);
        CheckNear(bed.ColorOf("Glow.color", 0).G, 0.5);
        CheckNear(FloatOf(bed.Source, "Glow.intensity", 0), 4.0);
        bed.Commit("Glow.color", new Variant(new Color(0.0f, 0.0f, 1.0f, 1.0f)));
        CheckNear(bed.A.Glow.Z, 1.0);

        // Its intensity kept.
        CheckNear(bed.A.Glow.W, 4.0);
        bed.Commit("Glow.intensity", new Variant(8.0));
        CheckNear(bed.B.Glow.W, 8.0);
        CheckNear(bed.B.Glow.Z, 1.0);

        // A colour copied pastes onto an HDR colour's colour part; reverted, the type's comes back.
        string tint = bed.Source.CopyValue("Tint");
        Assert.True(bed.Source.PasteValue("Glow.color", tint, out _));
        CheckNear(bed.A.Glow.X, 1.0);
        Assert.True(bed.Source.Revert("Glow"));
        CheckNear(bed.A.Glow.Y, 0.5);
        CheckNear(bed.B.Glow.W, 4.0);
    }

    [Fact]
    public void TheStopsEditorShowsLog2OfTheIntensityAndWrites2ToItsStops()
    {
        ReflectedBed bed = new ReflectedBed();
        SceneRoot root = NewRoot(400.0f, 900.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        PropertyGrid grid = new PropertyGrid();
        grid.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(360.0f);
            s.Height = LayoutLength.Px(860.0f);
        });

        root.AddChild(grid);
        grid.Source = bed.Source;
        root.UpdateLayout();
        HdrColorPropertyEditor? glow = grid.FindEditor("Glow") as HdrColorPropertyEditor;
        Assert.NotNull(glow);
        NumberField stops = glow!.IntensityPart.Field;

        // 4 is two stops.
        CheckNear(stops.Value, 2.0);
        stops.RequestFocus();
        for (int i = 0; i < 10; i++)
        {
            // A stop more.
            _ = root.EventDispatcher!.InjectKeyDown((uint)KeyCode.Up);
        }

        CheckNear(bed.A.Glow.W, 8.0, 0.01);
        grid.Source = null;
    }

    // Further cases: a node a property holds is a group of its own table's rows,
    // written in place and serialized apart from its holder.
    [Fact]
    public void ANodeAPropertyHoldsIsAGroupOfItsOwnTablesRows()
    {
        TestSconce a = new TestSconce();
        ReflectedPropertySource source = new ReflectedPropertySource();
        BlobFormat format = new BlobFormat();
        source.TextFormat = format;
        object?[] objects = [a];
        source.SetObjects(objects, TestSconce.StaticGuiType);
        List<PropertyInfo> rows = [];
        source.GetProperties("", rows);
        Assert.Single(rows);
        Assert.Equal(PropertyKind.Group, rows[0].Kind);
        Assert.Equal("LampBulb", rows[0].Hint);
        rows.Clear();
        source.GetProperties("Bulb", rows);
        Assert.NotNull(Find(rows, "Watts"));

        CheckNear(FloatOf(source, "Bulb.Watts", 0), 60.0);
        source.BeginEdit("Bulb.Watts");
        source.CommitEdit("Bulb.Watts", new PropertyWrite(new Variant(100.0)));
        CheckNear(a.Bulb.Watts, 100.0);
        Assert.True(source.Revert("Bulb"));
        CheckNear(a.Bulb.Watts, 60.0);
    }

    [Fact]
    public void ACurveAndAGradientAreOneValueEachOfTheirKind()
    {
        EmitterBed bed = new EmitterBed();
        List<PropertyInfo> rows = [];
        bed.Source.GetProperties("", rows);
        Assert.Equal(3, rows.Count);
        Assert.Equal(PropertyKind.Curve, rows[0].Kind);
        Assert.Equal(PropertyKind.Gradient, rows[1].Kind);

        Variant size = bed.Source.GetValue("Size", 0);
        Assert.Equal(VariantType.Curve, size.Kind);
        Assert.Equal(2, size.AsCurve.Length);
        CheckNear(size.AsCurve[0].Value, 1.0);
        Variant color = bed.Source.GetValue("Shade", 1);
        Assert.Equal(VariantType.Gradient, color.Kind);
        Assert.Single(color.AsGradient.Colors);
        Assert.Equal(2, color.AsGradient.Alphas.Count);
    }

    [Fact]
    public void ACurveWrittenWholeOnEachObjectPreviewedCommittedAsOneChangeAnUndoReadsBack()
    {
        EmitterBed bed = new EmitterBed();
        CurveKey[] three =
            [EmitterBed.K(0.0f, 0.0f), EmitterBed.K(0.5f, 2.0f), EmitterBed.K(1.0f, 1.0f)];
        bed.Source.BeginEdit("Size");
        bed.Source.PreviewEdit("Size", new PropertyWrite(Variant.FromCurve(three)));
        Assert.Equal(3, bed.A.Size.KeyCount);
        CheckNear(bed.B.Size.Keys[1].Value, 2.0);
        bed.Source.CommitEdit("Size", new PropertyWrite(Variant.FromCurve(three)));
        Assert.Single(bed.Changes);
        Assert.Equal(3, bed.B.Size.KeyCount);

        // A cancel puts each back.
        CurveKey[] one = [EmitterBed.K(0.0f, 4.0f)];
        bed.Source.BeginEdit("Size");
        bed.Source.PreviewEdit("Size", new PropertyWrite(Variant.FromCurve(one)));
        Assert.Equal(1, bed.A.Size.KeyCount);
        bed.Source.CancelEdit("Size");
        Assert.Equal(3, bed.A.Size.KeyCount);

        // Undo the first: the two keys each had.
        Assert.True(bed.Source.Restore(bed.Changes[0], true));
        Assert.Equal(2, bed.A.Size.KeyCount);
        CheckNear(bed.B.Size.Keys[0].Value, 1.0);
        Assert.True(bed.Source.Restore(bed.Changes[0], false));
        Assert.Equal(3, bed.B.Size.KeyCount);
        CheckNear(bed.B.Size.Keys[1].Time, 0.5);
    }

    [Fact]
    public void AGradientWrittenWholeItsBlendTooMixedRevertedCopiedAndPastedAsOneValue()
    {
        EmitterBed bed = new EmitterBed();
        ColorGradient gradient = new ColorGradient();
        gradient.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        gradient.Colors.Add(new GradientColorStop(1.0f, new Color(0.0f, 0.0f, 1.0f, 1.0f)));
        gradient.Alphas.Add(new GradientAlphaStop(0.0f, 0.5f));
        gradient.Interpolation = GradientInterpolation.OkLab;
        bed.Source.BeginEdit("Shade");
        bed.Source.CommitEdit("Shade", new PropertyWrite(new Variant(gradient)));
        Assert.Equal(2, bed.A.Shade.Colors.Count);
        Assert.Single(bed.B.Shade.Alphas);
        Assert.Equal(GradientInterpolation.OkLab, bed.B.Shade.Interpolation);
        Variant read = bed.Source.GetValue("Shade", 0);
        Assert.True(read.AsGradient.Equals(gradient));

        // Mixed when one differs.
        CurveKey key = bed.B.Size.Keys[0];
        key.Value = 3.0f;
        bed.B.Size.Keys[0] = key;
        Assert.True(IsMixed(bed.Source, "Size", PropertyKind.Curve));
        Assert.False(IsMixed(bed.Source, "Shade", PropertyKind.Gradient));

        // Reverted to the type's own.
        Assert.True(bed.Source.Revert("Shade"));
        Assert.Single(bed.A.Shade.Colors);
        Assert.Equal(GradientInterpolation.Srgb, bed.B.Shade.Interpolation);

        // Copied from the first, pasted onto both: its like only.
        CurveKey second = bed.A.Size.Keys[1];
        second.Value = 2.5f;
        bed.A.Size.Keys[1] = second;
        string copied = bed.Source.CopyValue("Size");
        Assert.NotEqual(0, copied.Length);
        Assert.True(bed.Source.PasteValue("Size", copied, out string reason));
        CheckNear(bed.B.Size.Keys[0].Value, 1.0);
        CheckNear(bed.B.Size.Keys[1].Value, 2.5);
        Assert.False(bed.Source.PasteValue("Shade", copied, out reason));
        Assert.Equal("A Curve does not paste onto a ColorGradient", reason);
    }

    [Fact]
    public void ARegisteredCurveAndGradientAreOneValueEachOfTheirKindTheirMostTheirListsCapacity()
    {
        ModuleBed bed = new ModuleBed();
        List<PropertyInfo> rows = [];
        bed.Source.GetProperties("", rows);
        Assert.Equal(3, rows.Count);
        Assert.Equal(PropertyKind.Curve, rows[0].Kind);
        Assert.Equal(4u, rows[0].MaxCount);
        Assert.True(rows[0].HasRange);
        CheckNear(rows[0].Max, 4.0);
        Assert.Equal(PropertyKind.Gradient, rows[1].Kind);
        Assert.Equal(3u, rows[1].MaxCount);

        Variant size = bed.Source.GetValue("Size", 0);
        Assert.Equal(VariantType.Curve, size.Kind);
        Assert.Equal(2, size.AsCurve.Length);
        CheckNear(size.AsCurve[0].Value, 1.0);
        Variant color = bed.Source.GetValue("Shade", 1);
        Assert.Equal(VariantType.Gradient, color.Kind);
        Assert.Single(color.AsGradient.Colors);
        Assert.Equal(2, color.AsGradient.Alphas.Count);

        // Unregistered, the same type is a struct of its own rows.
        ReflectedPropertySource plain = new ReflectedPropertySource();
        object?[] one = [bed.A];
        plain.SetObjects(one, TestModule.StaticGuiType);
        rows.Clear();
        plain.GetProperties("", rows);
        Assert.Equal(PropertyKind.Group, rows[0].Kind);
        Assert.Equal("TestCurve", rows[0].Hint);
    }

    [Fact]
    public void ARegisteredCurveKeepsItsMostAndAGradientItsBlendEachUndoneAndPastedItsLikeOnly()
    {
        ModuleBed bed = new ModuleBed();
        CurveKey[] three =
            [EmitterBed.K(0.0f, 0.0f), EmitterBed.K(0.5f, 2.0f), EmitterBed.K(1.0f, 1.0f)];
        bed.Source.BeginEdit("Size");
        bed.Source.PreviewEdit("Size", new PropertyWrite(Variant.FromCurve(three)));
        Assert.Equal(3, bed.A.Size.Keys.Count);
        CheckNear(bed.B.Size.Keys[1].Value, 2.0);
        bed.Source.CommitEdit("Size", new PropertyWrite(Variant.FromCurve(three)));
        Assert.Single(bed.Changes);

        // Its most: five keys keep four.
        CurveKey[] five =
        [
            EmitterBed.K(0.0f, 0.0f),
            EmitterBed.K(0.2f, 1.0f),
            EmitterBed.K(0.4f, 0.0f),
            EmitterBed.K(0.6f, 1.0f),
            EmitterBed.K(0.8f, 0.0f),
        ];
        bed.Source.BeginEdit("Size");
        bed.Source.CommitEdit("Size", new PropertyWrite(Variant.FromCurve(five)));
        Assert.Equal(4, bed.A.Size.Keys.Count);

        // A cancel puts each back.
        bed.Source.BeginEdit("Size");
        bed.Source.PreviewEdit("Size", new PropertyWrite(Variant.FromCurve(three)));
        bed.Source.CancelEdit("Size");
        Assert.Equal(4, bed.A.Size.Keys.Count);

        // Undo the first: the two keys each had.
        Assert.True(bed.Source.Restore(bed.Changes[0], true));
        Assert.Equal(2, bed.A.Size.Keys.Count);
        CheckNear(bed.B.Size.Keys[0].Value, 1.0);
        Assert.True(bed.Source.Restore(bed.Changes[0], false));
        Assert.Equal(3, bed.B.Size.Keys.Count);
        CheckNear(bed.B.Size.Keys[1].Time, 0.5);

        // A gradient whole, its blend through a copy of the struct written back.
        ColorGradient gradient = new ColorGradient();
        gradient.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        gradient.Colors.Add(new GradientColorStop(1.0f, new Color(0.0f, 0.0f, 1.0f, 1.0f)));
        gradient.Alphas.Add(new GradientAlphaStop(0.0f, 0.5f));
        gradient.Interpolation = GradientInterpolation.OkLab;
        bed.Source.BeginEdit("Shade");
        bed.Source.CommitEdit("Shade", new PropertyWrite(new Variant(gradient)));
        Assert.Equal(2, bed.A.Shade.Colors.Count);
        Assert.Single(bed.B.Shade.Alphas);
        Assert.Equal(GradientInterpolation.OkLab, bed.B.Shade.Interpolation);
        Variant read = bed.Source.GetValue("Shade", 0);
        Assert.True(read.AsGradient.Equals(gradient));

        // Mixed when one differs.
        CurveKey key = bed.B.Size.Keys[0];
        key.Value = 3.0f;
        bed.B.Size.Keys[0] = key;
        Assert.True(IsMixed(bed.Source, "Size", PropertyKind.Curve));
        Assert.False(IsMixed(bed.Source, "Shade", PropertyKind.Gradient));

        // Reverted to the type's own.
        Assert.True(bed.Source.Revert("Shade"));
        Assert.Single(bed.A.Shade.Colors);
        Assert.Equal(GradientInterpolation.Srgb, bed.B.Shade.Interpolation);

        // Copied from the first, pasted onto both: its like only, the reason naming the types.
        CurveKey second = bed.A.Size.Keys[1];
        second.Value = 2.5f;
        bed.A.Size.Keys[1] = second;
        string copied = bed.Source.CopyValue("Size");
        Assert.NotEqual(0, copied.Length);
        Assert.True(bed.Source.PasteValue("Size", copied, out string reason));

        // The first's (redone to three keys), over the 3 it differed by.
        CheckNear(bed.B.Size.Keys[0].Value, 0.0);
        CheckNear(bed.B.Size.Keys[1].Value, 2.5);
        Assert.False(bed.Source.PasteValue("Shade", copied, out reason));
        Assert.Equal("A TestCurve does not paste onto a TestGradient", reason);
    }

    [Fact]
    public void AReferenceIsItsGuidAsTextNamingWhatItPointsAtAWriteDropsItsBindingEmptyClearsIt()
    {
        TestSocket socket = new TestSocket();
        TestReferenceShape shape = new TestReferenceShape();
        ReflectedPropertySource source = new ReflectedPropertySource();
        source.ReferenceShape = shape;
        object?[] objects = [socket];
        source.SetObjects(objects, TestSocket.StaticGuiType);
        List<PropertyInfo> rows = [];
        source.GetProperties("", rows);
        Assert.Equal(3, rows.Count);
        Assert.Equal(PropertyKind.Reference, rows[0].Kind);
        Assert.Equal(typeof(TestTarget), rows[0].ReferenceType);
        Assert.Equal(typeof(TestOther), rows[2].ReferenceType);

        // Nothing referenced.
        Assert.True(TextIs(source, "Plug", 0, ""));

        Guid wood = new Guid(0x1234, 0, 0, 0, 0, 0, 0, 0, 0, 0x56, 0x78);
        string woodText = wood.ToString();
        TestRef<TestTarget> plug = socket.Plug;
        plug.Bound = 1;
        socket.Plug = plug;
        source.BeginEdit("Plug");
        source.CommitEdit("Plug", new PropertyWrite(new Variant(woodText)));
        Assert.Equal(wood, socket.Plug.Id);

        // The next resolve binds the new id.
        Assert.Equal(0, socket.Plug.Bound);
        Assert.True(TextIs(source, "Plug", 0, woodText));

        // Not a Guid: refused, the reference kept.
        source.BeginEdit("Plug");
        source.CommitEdit("Plug", new PropertyWrite(new Variant("wood")));
        Assert.Equal(wood, socket.Plug.Id);

        // Copied onto a reference to its like, refused onto another's.
        BlobFormat format = new BlobFormat();
        source.TextFormat = format;
        string copied = source.CopyValue("Plug");
        Assert.True(source.PasteValue("Spare", copied, out string reason));
        Assert.Equal(wood, socket.Spare.Id);
        Assert.False(source.PasteValue("Other", copied, out reason));
        Assert.Equal(Guid.Empty, socket.Other.Id);

        // Empty clears it.
        source.BeginEdit("Plug");
        source.CommitEdit("Plug", new PropertyWrite(new Variant(string.Empty)));
        Assert.Equal(Guid.Empty, socket.Plug.Id);
    }

    [Fact]
    public void ABareGuidIsAReferenceToWhatItsMembersGuiReferenceNamesElseToNothingInParticular()
    {
        TestIds ids = new TestIds();
        ReflectedPropertySource source = new ReflectedPropertySource();
        object?[] objects = [ids];
        source.SetObjects(objects, TestIds.StaticGuiType);
        List<PropertyInfo> rows = [];
        source.GetProperties("", rows);
        Assert.Equal(2, rows.Count);
        Assert.Equal(PropertyKind.Reference, rows[0].Kind);
        Assert.Equal(typeof(TestTarget), rows[0].ReferenceType);
        Assert.Empty(rows[0].Hint);
        Assert.Equal(PropertyKind.Reference, rows[1].Kind);
        Assert.Null(rows[1].ReferenceType);
        Assert.True(TextIs(source, "Mesh", 0, ""));

        Guid crate = new Guid(0x42, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x7);
        string crateText = crate.ToString();
        source.BeginEdit("Mesh");
        source.CommitEdit("Mesh", new PropertyWrite(new Variant(crateText)));
        Assert.Equal(crate, ids.Mesh);
        Assert.True(TextIs(source, "Mesh", 0, crateText));
        source.BeginEdit("Mesh");

        // Not a Guid: refused.
        source.CommitEdit("Mesh", new PropertyWrite(new Variant("crate")));
        Assert.Equal(crate, ids.Mesh);
        source.BeginEdit("Mesh");
        source.CommitEdit("Mesh", new PropertyWrite(new Variant(string.Empty)));
        Assert.Equal(Guid.Empty, ids.Mesh);
    }

    [Fact]
    public void AListOfBareGuidsNamesItsElementsTypeByItsGuiReferenceAndAFloat4WithColorIsAColour()
    {
        TestIdList ids = new TestIdList();
        ids.Meshes.Add(Guid.Empty);
        ReflectedPropertySource source = new ReflectedPropertySource();
        BlobFormat format = new BlobFormat();
        source.TextFormat = format;
        List<ReflectedChange> changes = [];
        source.SetOnChange(change =>
        {
            ReflectedChange copy = new ReflectedChange();
            copy.Set(change);
            changes.Add(copy);
        });

        object?[] objects = [ids];
        source.SetObjects(objects, TestIdList.StaticGuiType);

        List<PropertyInfo> elements = [];
        source.GetProperties("Meshes", elements);
        Assert.Single(elements);
        Assert.Equal(PropertyKind.Reference, elements[0].Kind);
        Assert.Equal(typeof(TestTarget), elements[0].ReferenceType);

        List<PropertyInfo> rows = [];
        source.GetProperties("", rows);
        Assert.Equal(3, rows.Count);
        Assert.Equal(PropertyKind.Color, rows[1].Kind);
        Assert.True(rows[1].ShowsAlpha);
        Assert.Equal(PropertyKind.Color, rows[2].Kind);
        Assert.False(rows[2].ShowsAlpha);
        List<PropertyInfo> parts = [];
        source.GetProperties("Tint", parts);

        // One value, not its parts.
        Assert.Empty(parts);
        Variant tint = source.GetValue("Tint", 0);
        Assert.True(CoreMath.Abs(tint.AsColor.G - 0.5f) < 1e-5f);
        Assert.True(CoreMath.Abs(tint.AsColor.A - 0.75f) < 1e-5f);

        source.BeginEdit("Tint");
        source.CommitEdit(
            "Tint", new PropertyWrite(new Variant(new Color(0.1f, 0.2f, 0.3f, 0.4f))));
        Assert.True(CoreMath.Abs(ids.Tint.Y - 0.2f) < 1e-5f);
        Assert.True(CoreMath.Abs(ids.Tint.W - 0.4f) < 1e-5f);
        Assert.Single(changes);
        Assert.True(source.Restore(changes[^1], true));
        Assert.True(CoreMath.Abs(ids.Tint.Y - 0.5f) < 1e-5f);
        Assert.True(CoreMath.Abs(ids.Tint.W - 0.75f) < 1e-5f);
    }

    [Fact]
    public void AStructTheApplicationRegistersAsAReferenceIsOneByItsGuidNamingItself()
    {
        TestLinks links = new TestLinks();
        ReflectedPropertySource source = new ReflectedPropertySource();
        object?[] objects = [links];
        source.SetObjects(objects, TestLinks.StaticGuiType);
        List<PropertyInfo> rows = [];
        source.GetProperties("", rows);
        Assert.Equal(2, rows.Count);

        // Not registered: its own rows.
        Assert.Equal(PropertyKind.Group, rows[0].Kind);

        source.RegisterReferenceType("TestLink", new ReflectedReferenceParts("Id"));
        rows.Clear();
        source.GetProperties("", rows);
        Assert.Equal(2, rows.Count);
        Assert.Equal(PropertyKind.Reference, rows[0].Kind);
        Assert.Equal(typeof(TestLink), rows[0].ReferenceType);

        // Its own editor, before the asset references'.
        Assert.Equal("TestLink", rows[0].Hint);
        Assert.True(TextIs(source, "Target", 0, ""));

        Guid lamp = new Guid(0x42, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x7);
        string lampText = lamp.ToString();
        source.BeginEdit("Target");
        source.CommitEdit("Target", new PropertyWrite(new Variant(lampText)));
        Assert.Equal(lamp, links.Target.Id);
        Assert.True(TextIs(source, "Target", 0, lampText));
        Assert.Equal(Guid.Empty, links.Up.Id);
        source.BeginEdit("Target");

        // Empty clears it.
        source.CommitEdit("Target", new PropertyWrite(new Variant(string.Empty)));
        Assert.Equal(Guid.Empty, links.Target.Id);
    }

    // Further cases: a name as a row says it, and a source without objects.
    [Fact]
    public void ANameAsARowSaysItAndASourceWithoutObjectsHasNoRows()
    {
        Assert.Equal("Casts Shadows", Toolkit.ReadablePropertyName("castsShadows"));
        Assert.Equal("Fov Y Radians", Toolkit.ReadablePropertyName("fovYRadians"));
        Assert.Equal("IBL", Toolkit.ReadablePropertyName("IBL"));
        Assert.Equal("Cone Angle", Toolkit.ReadablePropertyName("ConeAngle"));

        ReflectedPropertySource source = new ReflectedPropertySource();
        source.SetObjects(ReadOnlySpan<object?>.Empty, TestLamp.StaticGuiType);
        List<PropertyInfo> rows = [];
        source.GetProperties("", rows);
        Assert.Empty(rows);
        Assert.Equal(0, source.ObjectCount);
        Assert.True(source.GetValue("Intensity", 0).IsEmpty);
    }

    [Fact]
    public void AConditionThatDoesNotReadHidesNothing()
    {
        TestJoint joint = new TestJoint();
        ReflectedPropertySource source = new ReflectedPropertySource();
        object?[] objects = [joint];
        source.SetObjects(objects, TestJoint.StaticGuiType);
        List<PropertyInfo> rows = [];
        source.GetProperties("", rows);

        // Mode 0.
        Assert.False(Find(rows, "WhenTwo")!.Visible);
        Assert.True(Find(rows, "NoName")!.Visible);
        Assert.True(Find(rows, "NoValue")!.Visible);
        Assert.True(Find(rows, "NotANumber")!.Visible);
        Assert.True(Find(rows, "EmptyItem")!.Visible);
        joint.Mode = 2;
        rows.Clear();
        source.GetProperties("", rows);
        Assert.True(Find(rows, "WhenTwo")!.Visible);
    }

    /// Object `objectIndex`'s default at `path` as a whole number.
    private static long IntOfDefault(IPropertySource source, ReadOnlySpan<char> path,
        int objectIndex) => source.GetDefault(path, objectIndex).AsInt;
}
