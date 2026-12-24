using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Editor.Mcp;
using Diligent.GUI;
using Diligent.Json;
using Diligent.Scenes.Resource;
using Xunit;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.App.Tests;

/// The test's own hint attribute (an application's, as the engine's BoneName is).
[AttributeUsage(AttributeTargets.Field, Inherited = false, AllowMultiple = false)]
public sealed class FieldSourceBoneAttribute : Attribute
{
}

/// A joint of an application's: a bone named by a string its editor offers from a skeleton, and
/// rows whose conditions read or do not.
public sealed class FieldSourceJoint
{
    [FieldSourceBone]
    public string Bone = string.Empty;

    public string Label = string.Empty;

    public int Mode;

    [VisibleWhen("Mode=2")]
    public float WhenTwo;

    [VisibleWhen("=1")]
    public float NoName;

    [VisibleWhen("Mode=")]
    public float NoValue;

    [VisibleWhen("Mode=x")]
    public float NotANumber;

    [VisibleWhen("Mode=1,,2")]
    public float EmptyItem;
}

/// What a Guid list points at, by the full name of a type its library cannot see.
public sealed class FieldSourceTarget : ISerializable
{
    public void Serialize(ISerializer ar)
    {
    }
}

/// Tints a runtime keeps as four floats, and a list of bare Guids naming what they point at.
public sealed class FieldSourceTints
{
    [References("Diligent.Editor.App.Tests.FieldSourceTarget")]
    public List<Guid> Meshes = [];

    [AsColor]
    public Float4 Tint = new Float4(1.0f, 0.5f, 0.25f, 0.75f);

    [AsColor(false)]
    public Float4 Rim = new Float4(0.0f, 0.0f, 1.0f, 1.0f);

    public Float4 Plain = new Float4(1.0f, 2.0f, 3.0f, 4.0f);
}

/// A level's exit, naming the scene it leads to.
public sealed class FieldSourceExit
{
    public SceneRef Next;
}

/// A private list an inspector is given, beside a public value.
public sealed class FieldSourceSteps
{
    public int Count = 3;

    [InspectorField]
    [DisplayName("Steps")]
    private readonly List<int> m_steps = [];

    private readonly int m_hidden = 7;

    public List<int> Steps => m_steps;

    public int Hidden => m_hidden;
}

/// A curve kept as an array and a count, as a particle curve is. The Beef's field was a
/// FIXED-SIZE array (`CurveKey[4]`), which C# has no field form of: the array's Length is the
/// most keys it holds, which is what RegisterCurveType reads.
public struct FieldSourceCurve
{
    public CurveKey[] Keys;

    public int KeyCount;

    public FieldSourceCurve() => Keys = new CurveKey[4];
}

/// A gradient kept the same way.
public struct FieldSourceGradient
{
    public GradientColorStop[] Colors;

    public int ColorCount;

    public GradientAlphaStop[] Alphas;

    public int AlphaCount;

    public GradientInterpolation Interpolation;

    public FieldSourceGradient()
    {
        Colors = new GradientColorStop[3];
        Alphas = new GradientAlphaStop[2];
        Interpolation = GradientInterpolation.Srgb;
    }
}

public sealed class FieldSourceCurves
{
    public FieldSourceCurve Size = new FieldSourceCurve();

    public FieldSourceGradient Tint = new FieldSourceGradient();
}

/// A curve and a gradient whose parts are INLINE BUFFERS rather than arrays, which is the form a
/// value type keeps them in when it must copy with them (a particle curve inside a system's
/// module). The source reads and writes these through IInlineBuffer.
public struct FieldSourceBufferCurve
{
    public Buffer4<CurveKey> Keys;

    public int KeyCount;
}

public struct FieldSourceBufferGradient
{
    public Buffer4<GradientColorStop> Colors;

    public int ColorCount;

    public Buffer2<GradientAlphaStop> Alphas;

    public int AlphaCount;

    public GradientInterpolation Interpolation;
}

public sealed class FieldSourceBufferCurves
{
    public FieldSourceBufferCurve Size;

    public FieldSourceBufferGradient Tint;
}

/// A module of a list that owns its modules: an add chooses its type.
public abstract class FieldSourceModule
{
}

[DisplayName("Spin")]
public sealed class FieldSourceSpin : FieldSourceModule
{
    public float Speed = 1.0f;
}

[DisplayName("Glow")]
public sealed class FieldSourceGlow : FieldSourceModule
{
    public float Strength = 2.0f;
}

public sealed class FieldSourceModules
{
    public List<FieldSourceModule> Modules = [];
}

/// A budget a setter guards (it reallocates), and a count only read.
public sealed class FieldSourceBudget
{
    public float Rate = 1.0f;

    public int Reallocations;

    private int m_budget = 16;

    [InspectorProperty("Budget", "SetBudget")]
    [DisplayName("Most Alive")]
    [Range(1, 1000, 1)]
    public int GetBudget() => m_budget;

    public void SetBudget(int budget)
    {
        m_budget = budget;
        Reallocations++;
    }

    [InspectorProperty("Twice")]
    public int GetTwice() => m_budget * 2;
}

/// The field source's colours kept as four floats, its lists of named ids, the private fields an
/// inspector is given and the computed rows.
///
/// THE BEEF HANDED THE SOURCE AN ADDRESS (`Internal.UnsafeCastToPtr`), and a write landed where
/// the value lived. The resolver answers the OBJECT here, and a value type comes back as the box
/// its owner keeps and writes back; for these cases the owner is a class, so the box is the
/// object itself.
/// THIS CASE'S OWN element type, derived from nothing the other cases touch. The race it proves is
/// a race to FILL the creatable types cache, so the entry has to be cold when the case runs, and a
/// type any other case has already listed would be warm.
public abstract class FieldSourceRaceModule
{
}

public sealed class FieldSourceRaceSpin : FieldSourceRaceModule
{
    public float Speed;
}

public sealed class FieldSourceRaceGlow : FieldSourceRaceModule
{
    public float Strength;
}

public sealed class FieldSourceRaceOwner
{
    public List<FieldSourceRaceModule> Modules = [];
}

public class FieldPropertySourceTests
{
    [Fact]
    public void AnInspectorPropertyIsARowReadByItsGetterAndWrittenThroughItsSetter()
    {
        FieldSourceBudget budget = new FieldSourceBudget();
        FieldPropertySource source = Over(typeof(FieldSourceBudget), budget);

        List<PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);

        PropertyInfo? shown = Find(rows, "Budget");
        PropertyInfo? twice = Find(rows, "Twice");

        // After the fields, by the attribute's name.
        Assert.NotNull(shown);
        Assert.NotNull(twice);
        Assert.Equal("Most Alive", shown.DisplayName);
        Assert.Equal(PropertyKind.Integer, shown.Kind);
        Assert.True(shown.HasRange);
        Assert.Equal(1000.0, shown.Max);
        Assert.False(shown.ReadOnly);

        // No setter: read only.
        Assert.True(twice.ReadOnly);

        Assert.Equal(16L, source.GetValue("Budget", 0).AsInt);
        source.BeginEdit("Budget");
        source.CommitEdit("Budget", new PropertyWrite(new Variant(64L)));
        Assert.Equal(64, budget.GetBudget());

        // Through the setter.
        Assert.True(budget.Reallocations >= 1);

        Assert.Equal(128L, source.GetValue("Twice", 0).AsInt);
        source.BeginEdit("Twice");
        source.CommitEdit("Twice", new PropertyWrite(new Variant(3L)));

        // A read-only row writes nothing.
        Assert.Equal(64, budget.GetBudget());
        Assert.Equal("64", source.CopyValue("Budget"));
    }

    [Fact]
    public void AListOfObjectsAddsATypeDerivingFromItsElementsRemovesAndMoves()
    {
        FieldSourceModules owner = new FieldSourceModules();
        FieldPropertySource source = Over(typeof(FieldSourceModules), owner);

        List<PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);
        Assert.Single(rows);
        Assert.Equal(PropertyKind.List, rows[0].Kind);
        Assert.NotEqual(0, rows[0].ListOps & Toolkit.PropertyListAdd);
        Assert.NotEqual(0, rows[0].ListOps & Toolkit.PropertyListMove);

        // The concrete types deriving from the element type, by their shown names.
        Assert.Equal(2, rows[0].ElementTypes.Count);
        Assert.Equal("Glow", rows[0].ElementTypes[0]);
        Assert.Equal("Spin", rows[0].ElementTypes[1]);

        ListEdit spin = new ListEdit(ListEdit.ListOp.Insert, 0) { ElementType = "Spin" };
        Assert.True(source.EditList("Modules", spin));
        ListEdit glow = new ListEdit(ListEdit.ListOp.Insert, 1) { ElementType = "Glow" };
        Assert.True(source.EditList("Modules", glow));
        Assert.Equal(2, owner.Modules.Count);
        Assert.IsType<FieldSourceSpin>(owner.Modules[0]);
        Assert.IsType<FieldSourceGlow>(owner.Modules[1]);

        // Each element named by its own type, its own fields its rows.
        List<PropertyInfo> elements = [];
        source.GetProperties("Modules", elements);
        Assert.Equal(2, elements.Count);
        Assert.Equal("Spin 1", elements[0].DisplayName);
        Assert.Equal("Glow 2", elements[1].DisplayName);

        source.BeginEdit("Modules.1.Strength");
        source.CommitEdit("Modules.1.Strength", new PropertyWrite(new Variant(5.0)));
        Assert.Equal(5.0f, ((FieldSourceGlow)owner.Modules[1]).Strength);

        Assert.True(source.EditList("Modules", new ListEdit(ListEdit.ListOp.Move, 1, 0)));
        Assert.IsType<FieldSourceGlow>(owner.Modules[0]);
        Assert.True(source.EditList("Modules", new ListEdit(ListEdit.ListOp.Remove, 0)));

        // The removed one is gone, the other kept. The Beef deleted it; the collector takes it.
        Assert.Single(owner.Modules);
        Assert.IsType<FieldSourceSpin>(owner.Modules[0]);

        ListEdit unknown = new ListEdit(ListEdit.ListOp.Insert, 0) { ElementType = "Smoke" };
        Assert.False(source.EditList("Modules", unknown));
        Assert.Single(owner.Modules);
    }

    [Fact]
    public void ARegisteredCurveAndGradientAreOneValueEachForTheToolkitsEditors()
    {
        FieldPropertySource.RegisterCurveType(typeof(FieldSourceCurve),
            new FieldPropertySource.CurveParts("Keys", "KeyCount"));
        FieldPropertySource.RegisterGradientType(typeof(FieldSourceGradient),
            new FieldPropertySource.GradientParts("Colors", "ColorCount", "Alphas", "AlphaCount",
                "Interpolation"));

        FieldSourceCurves curves = new FieldSourceCurves();
        curves.Size.Keys[0] = new CurveKey(0.0f, 1.0f);
        curves.Size.Keys[1] = new CurveKey(1.0f, 0.5f);
        curves.Size.KeyCount = 2;
        curves.Tint.Colors[0] = new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f));
        curves.Tint.ColorCount = 1;

        FieldPropertySource source = Over(typeof(FieldSourceCurves), curves);

        List<PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);
        Assert.Equal(2, rows.Count);

        // Its most keys the array's length.
        Assert.Equal(PropertyKind.Curve, rows[0].Kind);
        Assert.Equal(4u, rows[0].MaxCount);

        // The smaller stop array's.
        Assert.Equal(PropertyKind.Gradient, rows[1].Kind);
        Assert.Equal(2u, rows[1].MaxCount);

        // One value, not its fields.
        List<PropertyInfo> parts = [];
        source.GetProperties("Size", parts);
        Assert.Empty(parts);

        Variant size = source.GetValue("Size", 0);
        Assert.Equal(2, size.AsCurve.Length);
        Assert.Equal(0.5f, size.AsCurve[1].Value);

        CurveKey[] three =
        [
            new CurveKey(0.0f, 0.0f),
            new CurveKey(0.5f, 2.0f),
            new CurveKey(1.0f, 1.0f),
        ];

        source.BeginEdit("Size");
        source.CommitEdit("Size", new PropertyWrite(Variant.FromCurve(three)));
        Assert.Equal(3, curves.Size.KeyCount);
        Assert.Equal(2.0f, curves.Size.Keys[1].Value);

        CurveKey[] five =
        [
            new CurveKey(0.0f, 0.0f),
            new CurveKey(0.25f, 1.0f),
            new CurveKey(0.5f, 2.0f),
            new CurveKey(0.75f, 3.0f),
            new CurveKey(1.0f, 4.0f),
        ];

        source.BeginEdit("Size");
        source.CommitEdit("Size", new PropertyWrite(Variant.FromCurve(five)));

        // Kept to the array.
        Assert.Equal(4, curves.Size.KeyCount);
        Assert.Equal(3.0f, curves.Size.Keys[3].Value);

        Variant tint = source.GetValue("Tint", 0);
        Assert.Single(tint.AsGradient.Colors);
        Assert.Equal(1.0f, tint.AsGradient.Colors[0].Color.R);
        Assert.Empty(tint.AsGradient.Alphas);

        ColorGradient wanted = new ColorGradient();
        wanted.Colors.Add(new GradientColorStop(0.0f, new Color(0.0f, 0.0f, 1.0f, 1.0f)));
        wanted.Colors.Add(new GradientColorStop(1.0f, new Color(0.0f, 1.0f, 0.0f, 1.0f)));
        wanted.Alphas.Add(new GradientAlphaStop(0.0f, 1.0f));
        wanted.Alphas.Add(new GradientAlphaStop(0.5f, 0.5f));

        // Past the array: dropped.
        wanted.Alphas.Add(new GradientAlphaStop(1.0f, 0.0f));
        wanted.Interpolation = GradientInterpolation.OkLab;

        source.BeginEdit("Tint");
        source.CommitEdit("Tint", new PropertyWrite(new Variant(wanted)));
        Assert.Equal(2, curves.Tint.ColorCount);
        Assert.Equal(1.0f, curves.Tint.Colors[1].Color.G);

        // Kept to the array.
        Assert.Equal(2, curves.Tint.AlphaCount);
        Assert.Equal(GradientInterpolation.OkLab, curves.Tint.Interpolation);
    }

    [Fact]
    public void APrivateFieldMarkedForTheInspectorIsARowAndStaysOutOfFieldJson()
    {
        FieldSourceSteps steps = new FieldSourceSteps();
        steps.Steps.Add(4);
        FieldPropertySource source = Over(typeof(FieldSourceSteps), steps);

        List<PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);

        // The public value and the marked list; the unmarked private not.
        Assert.Equal(2, rows.Count);
        Assert.Equal("m_steps", rows[1].Name);
        Assert.Equal("Steps", rows[1].DisplayName);
        Assert.Equal(PropertyKind.List, rows[1].Kind);
        Assert.Equal(1L, source.GetValue("m_steps", 0).AsInt);
        Assert.True(source.EditList("m_steps", new ListEdit(ListEdit.ListOp.Insert, 1)));
        Assert.Equal(2, steps.Steps.Count);

        // The MCP tools' JSON is unchanged: the public fields alone.
        JsonValue json = FieldJson.FieldsJson(typeof(FieldSourceSteps), steps);
        Assert.True(json.Has("Count"));
        Assert.False(json.Has("m_steps"));
        Assert.False(json.Has("m_hidden"));
    }

    [Fact]
    public void AFloat4AsAColourIsOneColourAndAGuidListNamesItsElementsTarget()
    {
        FieldSourceTints tints = new FieldSourceTints();
        tints.Meshes.Add(Guid.Empty);
        FieldPropertySource source = Over(typeof(FieldSourceTints), tints);

        List<PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);
        Assert.Equal(4, rows.Count);
        Assert.Equal(PropertyKind.Color, rows[1].Kind);
        Assert.Equal(string.Empty, rows[1].Hint);
        Assert.True(rows[1].ShowsAlpha);
        Assert.Equal(PropertyKind.Color, rows[2].Kind);
        Assert.False(rows[2].ShowsAlpha);

        // An unmarked Float4 stays its parts.
        Assert.Equal(PropertyKind.Group, rows[3].Kind);

        // One value, not its parts.
        List<PropertyInfo> parts = [];
        source.GetProperties("Tint", parts);
        Assert.Empty(parts);

        Variant tint = source.GetValue("Tint", 0);
        Assert.True(System.Math.Abs(tint.AsColor.G - 0.5f) < 1e-5f);
        Assert.True(System.Math.Abs(tint.AsColor.A - 0.75f) < 1e-5f);

        source.BeginEdit("Tint");
        source.CommitEdit("Tint",
            new PropertyWrite(new Variant(new Color(0.1f, 0.2f, 0.3f, 0.4f))));
        Assert.True(System.Math.Abs(tints.Tint.Y - 0.2f) < 1e-5f);
        Assert.True(System.Math.Abs(tints.Tint.W - 0.4f) < 1e-5f);

        // Copied as a colour, pasted back as one.
        string copied = source.CopyValue("Tint");
        tints.Tint = new Float4(0.0f, 0.0f, 0.0f, 0.0f);
        Assert.True(source.PasteValue("Tint", copied, out _), copied);
        Assert.True(System.Math.Abs(tints.Tint.Z - 0.3f) < 1e-5f);

        List<PropertyInfo> elements = [];
        source.GetProperties("Meshes", elements);
        Assert.Single(elements);
        Assert.Equal(PropertyKind.Reference, elements[0].Kind);
        Assert.Equal(typeof(FieldSourceTarget), elements[0].ReferenceType);
    }

    [Fact]
    public void ASceneFieldIsAReferenceToAScenePickedByItsId()
    {
        FieldSourceExit exit = new FieldSourceExit();
        FieldPropertySource source = Over(typeof(FieldSourceExit), exit);

        List<PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);
        Assert.Single(rows);
        Assert.Equal(PropertyKind.Reference, rows[0].Kind);

        // The picker offers scenes.
        Assert.Equal(typeof(SceneDocument), rows[0].ReferenceType);

        Guid level = Guid.NewGuid();
        source.BeginEdit("Next");
        source.CommitEdit("Next", new PropertyWrite(new Variant(level.ToString())));
        Assert.Equal(level, exit.Next.Id);
        Assert.Equal(level.ToString(), source.GetValue("Next", 0).AsString);
    }

    [Fact]
    public void AnAttributeTheApplicationRegistersHintsItsRows()
    {
        FieldSourceJoint joint = new FieldSourceJoint();
        FieldPropertySource source = Over(typeof(FieldSourceJoint), joint);

        List<PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);
        Assert.Equal(PropertyKind.String, Row(rows, "Bone").Kind);

        // Not registered: a string's field.
        Assert.Equal(string.Empty, Row(rows, "Bone").Hint);

        FieldPropertySource.RegisterHintAttribute<FieldSourceBoneAttribute>("fieldSourceBone");
        rows.Clear();
        source.GetProperties(string.Empty, rows);
        Assert.Equal(PropertyKind.String, Row(rows, "Bone").Kind);
        Assert.Equal("fieldSourceBone", Row(rows, "Bone").Hint);

        // A string without it.
        Assert.Equal(string.Empty, Row(rows, "Label").Hint);
    }

    [Fact]
    public void AConditionThatDoesNotReadHidesNothing()
    {
        FieldSourceJoint joint = new FieldSourceJoint();
        FieldPropertySource source = Over(typeof(FieldSourceJoint), joint);

        List<PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);

        // Mode 0.
        Assert.False(Row(rows, "WhenTwo").Visible);
        Assert.True(Row(rows, "NoName").Visible);
        Assert.True(Row(rows, "NoValue").Visible);
        Assert.True(Row(rows, "NotANumber").Visible);
        Assert.True(Row(rows, "EmptyItem").Visible);

        joint.Mode = 2;
        rows.Clear();
        source.GetProperties(string.Empty, rows);
        Assert.True(Row(rows, "WhenTwo").Visible);
    }

    /// A look each frame tells the grid only when a value it shows moved; Refresh still tells it
    /// every time.
    [Fact]
    public void ALookEachFrameTellsTheGridOnlyWhenAValueItShowsMoved()
    {
        FieldSourceSteps steps = new FieldSourceSteps();
        FieldPropertySource source = Over(typeof(FieldSourceSteps), steps);
        NoticeCounter counter = new NoticeCounter();
        source.Client = counter;

        // The first look tells it.
        source.RefreshIfChanged();
        Assert.Equal(1, counter.Properties);
        for (int frame = 0; frame < 3; frame++)
        {
            source.RefreshIfChanged();
        }

        // Nothing moved: nothing said.
        Assert.Equal(1, counter.Properties);

        // Moved under the source, as a gizmo's drag or a simulation does.
        steps.Count = 7;
        source.RefreshIfChanged();
        Assert.Equal(2, counter.Properties);
        source.RefreshIfChanged();
        Assert.Equal(2, counter.Properties);

        // A private list an inspector is given is a shown value too.
        steps.Steps.Add(4);
        source.RefreshIfChanged();
        Assert.Equal(3, counter.Properties);

        // Refresh tells it every time.
        source.Refresh();
        Assert.Equal(4, counter.Properties);

        // Nothing moved since the last look.
        Assert.False(source.TakeChanges());
        source.Client = null;
    }

    /// One object of `type`, resolved and committed as itself: `owner` is a class, so the box the
    /// source walks IS the object, and a write into it lands where the value lives.
    /// EIGHT THREADS READING THE SAME COLD TYPE AT ONCE, which is how a parallel suite reaches the
    /// property source and how this bit: the two lazy caches behind a read are process wide, and a
    /// plain Dictionary written from two threads at once corrupts its own state and throws
    /// "Operations that change non-concurrent collections must have exclusive access" out of an
    /// unrelated page's constructor.
    ///
    /// The barrier is the point. Without it the first thread fills the cache and the rest hit it,
    /// and the case proves nothing; with it every thread misses and they all insert together.
    [Fact]
    public async Task ReadingOneColdTypeFromManyThreadsAtOnceFillsTheCachesWithoutCorruptingThem()
    {
        const int Threads = 8;
        using Barrier start = new Barrier(Threads);

        Task<List<string>>[] readers = new Task<List<string>>[Threads];
        for (int i = 0; i < Threads; ++i)
        {
            readers[i] = Task.Run(() =>
            {
                FieldPropertySource source =
                    Over(typeof(FieldSourceRaceOwner), new FieldSourceRaceOwner());

                // Every thread arrives before any of them reads.
                start.SignalAndWait();

                List<PropertyInfo> rows = [];
                source.GetProperties(string.Empty, rows);
                return new List<string>(rows[0].ElementTypes);
            });
        }

        List<string>[] answers = await Task.WhenAll(readers);

        // Every thread saw the same answer, and the right one: both concrete types by their shown
        // names, there being no DisplayName on either to shorten them. A torn cache answers some
        // callers with a half built list instead.
        foreach (List<string> answer in answers)
        {
            Assert.Equal(["FieldSourceRaceGlow", "FieldSourceRaceSpin"], answer);
        }
    }

    // The type each test hands it is marked here, where it is given as typeof.
    private static FieldPropertySource Over([NeedsAccessors] Type type, object owner) =>
        new FieldPropertySource(type, 1, _ => owner, apply => apply(0, owner));

    private static PropertyInfo? Find(List<PropertyInfo> rows, string name)
    {
        foreach (PropertyInfo info in rows)
        {
            if (info.Name == name)
            {
                return info;
            }
        }

        return null;
    }

    private static PropertyInfo Row(List<PropertyInfo> rows, string name)
    {
        PropertyInfo? found = Find(rows, name);
        Assert.NotNull(found);
        return found;
    }

    /// Counts what a source tells its grid.
    private sealed class NoticeCounter : IPropertySourceClient
    {
        public int Properties { get; private set; }

        public int Values { get; private set; }

        public void OnPropertiesChanged() => Properties++;

        public void OnValuesChanged() => Values++;
    }

    /// The same two values with their parts kept INLINE, where reflection sees one element rather
    /// than the whole: a value type that copies with its keys cannot hold them in an array, so the
    /// source goes through the buffer, and the row reads, writes and bounds exactly as the array
    /// form does. It is the shape a particle curve has.
    [Fact]
    public void ACurveAndAGradientKeptInlineReadAndWriteThroughTheirBuffers()
    {
        FieldPropertySource.RegisterCurveType(typeof(FieldSourceBufferCurve),
            new FieldPropertySource.CurveParts("Keys", "KeyCount"));
        FieldPropertySource.RegisterGradientType(typeof(FieldSourceBufferGradient),
            new FieldPropertySource.GradientParts("Colors", "ColorCount", "Alphas", "AlphaCount",
                "Interpolation"));

        FieldSourceBufferCurves curves = new FieldSourceBufferCurves();
        curves.Size.Keys[0] = new CurveKey(0.0f, 1.0f);
        curves.Size.Keys[1] = new CurveKey(1.0f, 0.5f);
        curves.Size.KeyCount = 2;

        FieldPropertySource source = Over(typeof(FieldSourceBufferCurves), curves);

        List<PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);
        Assert.Equal(2, rows.Count);

        // Its most keys the buffer's capacity, which is what the array's length gave.
        Assert.Equal(PropertyKind.Curve, rows[0].Kind);
        Assert.Equal(4u, rows[0].MaxCount);
        Assert.Equal(PropertyKind.Gradient, rows[1].Kind);
        Assert.Equal(2u, rows[1].MaxCount);

        Variant size = source.GetValue("Size", 0);
        Assert.Equal(2, size.AsCurve.Length);
        Assert.Equal(0.5f, size.AsCurve[1].Value);

        CurveKey[] five =
        [
            new CurveKey(0.0f, 0.0f),
            new CurveKey(0.25f, 1.0f),
            new CurveKey(0.5f, 2.0f),
            new CurveKey(0.75f, 3.0f),
            new CurveKey(1.0f, 4.0f),
        ];

        source.BeginEdit("Size");
        source.CommitEdit("Size", new PropertyWrite(Variant.FromCurve(five)));

        // Kept to the buffer, and the write landed in the value itself.
        Assert.Equal(4, curves.Size.KeyCount);
        Assert.Equal(3.0f, curves.Size.Keys[3].Value);

        ColorGradient tint = new ColorGradient();
        tint.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        tint.Colors.Add(new GradientColorStop(1.0f, new Color(0.0f, 0.0f, 1.0f, 1.0f)));
        tint.Alphas.Add(new GradientAlphaStop(0.0f, 1.0f));
        tint.Interpolation = GradientInterpolation.LinearLight;

        source.BeginEdit("Tint");
        source.CommitEdit("Tint", new PropertyWrite(new Variant(tint)));
        Assert.Equal(2, curves.Tint.ColorCount);
        Assert.Equal(1, curves.Tint.AlphaCount);
        Assert.Equal(GradientInterpolation.LinearLight, curves.Tint.Interpolation);
        Assert.Equal(1.0f, curves.Tint.Colors[1].Time);

        Variant read = source.GetValue("Tint", 0);
        Assert.Equal(2, read.AsGradient!.Colors.Count);
        Assert.Single(read.AsGradient.Alphas);
    }
}
