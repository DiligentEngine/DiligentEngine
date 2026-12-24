using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Diligent.Core.Reflection;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Diligent.Core.Generators.Tests;

/// The field accessors the generator writes: for which types (a manager's component, a [Reflect]
/// type, a type using an attribute marked [NeedsAccessors], the types they hold and derive into,
/// and nothing else), that a get and a set through them reach the field, a struct's in its box,
/// that the field's and the type's attributes come with their values, and the inspector's members
/// and the type table beside them.
public class MemberAccessGeneratorTests
{
    private const string Preamble = """
        using System;
        using Diligent.Core.Reflection;

        namespace Diligent.Scenes
        {
            public class ComponentManager<T>
            {
            }
        }

        namespace Probe
        {
            public sealed class MarkedAttribute : Attribute
            {
            }

            public struct Inner
            {
                public float Amount;
            }

            public struct Spinner
            {
                [Marked]
                public float Speed;
                public Inner Inner;
                public readonly int Fixed;
                private int m_hidden;

                public int Hidden => m_hidden;
            }

            public sealed class SpinnerManager : Diligent.Scenes.ComponentManager<Spinner>
            {
            }

            [Reflect]
            public sealed class Settings
            {
                public string? Title;
            }

            public struct Unused
            {
                public float Value;
            }

            public struct Direct
            {
                public float Value;
            }

            public static class Uses
            {
                public static object Make() => new Diligent.Scenes.ComponentManager<Direct>();
            }

            [NeedsAccessors]
            public sealed class OfferedAttribute : Attribute
            {
                public OfferedAttribute(string label) => Label = label;

                public OfferedAttribute(string label, string? group)
                {
                    Label = label;
                    Group = group;
                }

                public string Label { get; }

                public string? Group { get; }

                public float Least { get; set; }
            }

            public sealed class TaggedAttribute : Attribute
            {
                public TaggedAttribute(string name, Type kind)
                {
                    Name = name;
                    Kind = kind;
                }

                public string Name { get; }

                public Type Kind { get; }
            }

            [Tagged("block", typeof(Inner))]
            public sealed class Offered
            {
                [Offered("Title", null, Least = 2.5f)]
                public string? Title;
            }
        }
        """;

    [Fact]
    public void AccessorsAreWrittenForComponentsReflectedTypesAndTheStructsTheyHold()
    {
        GeneratorRun run = GeneratorHarness.Run(new MemberAccessGenerator(), Preamble);

        Assert.Empty(run.Errors);
        string text = run.Only();
        Assert.Contains("typeof(global::Probe.Spinner)", text, StringComparison.Ordinal);
        Assert.Contains("typeof(global::Probe.Inner)", text, StringComparison.Ordinal);
        Assert.Contains("typeof(global::Probe.Settings)", text, StringComparison.Ordinal);

        // A manager named in code, not derived, names its component too.
        Assert.Contains("typeof(global::Probe.Direct)", text, StringComparison.Ordinal);

        // A type with a field carrying an attribute marked [NeedsAccessors] has them, unmarked.
        Assert.Contains("typeof(global::Probe.Offered)", text, StringComparison.Ordinal);

        // A type nothing manages or marks, and a private field, have none.
        Assert.DoesNotContain("Unused", text, StringComparison.Ordinal);
        Assert.DoesNotContain("m_hidden", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AGetAndASetReachTheFieldAndAReadonlyOneRefusesTheSet()
    {
        Assembly probe = GeneratorHarness.Load(new MemberAccessGenerator(), Preamble);
        Type spinner = probe.GetType("Probe.Spinner")!;
        Type marked = probe.GetType("Probe.MarkedAttribute")!;

        object box = Activator.CreateInstance(spinner)!;
        FieldAccessor speed = FieldAccessors.Find(spinner, "Speed")!;
        Assert.Equal(typeof(float), speed.FieldType);
        Assert.True(speed.Has(marked));
        Assert.True(speed.SetBoxed(box, 2.5f));
        Assert.Equal(2.5f, (float)speed.GetBoxed(box)!);

        // A value of another type is refused, not converted.
        Assert.False(speed.SetBoxed(box, 3));

        FieldAccessor fixedField = FieldAccessors.Find(spinner, "Fixed")!;
        Assert.False(fixedField.CanWrite);
        Assert.False(fixedField.SetBoxed(box, 4));

        // A nested struct is a type of its own, walked into by name.
        FieldAccessor inner = FieldAccessors.Find(spinner, "Inner")!;
        FieldAccessor amount = FieldAccessors.Find(inner.FieldType, "Amount")!;
        object innerBox = inner.GetBoxed(box)!;
        Assert.True(amount.SetBoxed(innerBox, 7.0f));
        Assert.True(inner.SetBoxed(box, innerBox));
        Assert.Equal(7.0f, (float)amount.GetBoxed(inner.GetBoxed(box)!)!);

        // A class's field is set on the object itself.
        Type settings = probe.GetType("Probe.Settings")!;
        object block = Activator.CreateInstance(settings)!;
        Assert.True(FieldAccessors.Find(settings, "Title")!.SetBoxed(block, "Night"));
        Assert.Equal("Night", settings.GetField("Title")!.GetValue(block));
    }

    [Fact]
    public void AFieldsAndATypesAttributesComeWithTheirValues()
    {
        Assembly probe = GeneratorHarness.Load(new MemberAccessGenerator(), Preamble);
        Type offered = probe.GetType("Probe.Offered")!;
        Type offeredAttribute = probe.GetType("Probe.OfferedAttribute")!;
        Type tagged = probe.GetType("Probe.TaggedAttribute")!;

        // Its constructor's arguments, a null among them, and a named argument.
        FieldAccessor title = FieldAccessors.Find(offered, "Title")!;
        object made = typeof(FieldAccessor).GetMethod(nameof(FieldAccessor.Get))!
            .MakeGenericMethod(offeredAttribute).Invoke(title, null)!;
        Assert.Equal("Title", offeredAttribute.GetProperty("Label")!.GetValue(made));
        Assert.Null(offeredAttribute.GetProperty("Group")!.GetValue(made));
        Assert.Equal(2.5f, offeredAttribute.GetProperty("Least")!.GetValue(made));

        // The type's own, a type argument among them.
        Attribute? own = null;
        foreach (Attribute attribute in TypeAttributeTable.Of(offered))
        {
            if (attribute.GetType() == tagged)
            {
                own = attribute;
            }
        }

        Assert.NotNull(own);
        Assert.Equal("block", tagged.GetProperty("Name")!.GetValue(own));
        Assert.Equal(probe.GetType("Probe.Inner"), tagged.GetProperty("Kind")!.GetValue(own));
    }

    private const string Inspected = """
        using System;
        using System.Collections.Generic;
        using Diligent.Core;
        using Diligent.Core.Reflection;

        namespace Probe
        {
            public struct Point
            {
                public float X;
            }

            public abstract class Module
            {
                public float Weight;
            }

            public sealed class Push : Module
            {
                public float Force;
            }

            public sealed class Pull : Module
            {
                public Pull(int strength) => Strength = strength;

                public int Strength;
            }

            [Reflect]
            public sealed class Emitter
            {
                public string? Name;

                public List<Point> Points = [];

                [InspectorField]
                private readonly List<Module> m_modules = [];

                [InspectorField]
                private int m_budget = 3;

                private int m_unshown;

                public List<Module> Modules => m_modules;

                public int Unshown => m_unshown;

                [InspectorProperty("Budget", "SetBudget")]
                [DisplayName("Budget")]
                public int GetBudget() => m_budget;

                public void SetBudget(int budget) => m_budget = budget * 2;

                [InspectorProperty("Total")]
                public int Total() => Points.Count;
            }
        }
        """;

    [Fact]
    public void AnInspectorsMembersAreWrittenBesideThePublicFields()
    {
        Assembly probe = GeneratorHarness.Load(new MemberAccessGenerator(), Inspected);
        Type emitter = probe.GetType("Probe.Emitter")!;
        object made = TypeTable.Make(emitter)!;

        // The public fields alone stay what FieldAccessors.Of answers.
        List<string> publicNames = [];
        foreach (FieldAccessor field in FieldAccessors.Of(emitter))
        {
            publicNames.Add(field.Name);
        }

        Assert.Equal(["Name", "Points"], publicNames);

        // A private [InspectorField], through its UnsafeAccessor; one without the mark is not one.
        FieldAccessor? budget = null;
        FieldAccessor? modules = null;
        foreach (FieldAccessor field in FieldAccessors.InspectorFieldsOf(emitter))
        {
            budget = (field.Name == "m_budget") ? field : budget;
            modules = (field.Name == "m_modules") ? field : modules;
            Assert.NotEqual("m_unshown", field.Name);
        }

        Assert.NotNull(budget);
        Assert.Equal(3, (int)budget.GetBoxed(made)!);
        Assert.True(budget.SetBoxed(made, 5));
        Assert.Equal(5, (int)budget.GetBoxed(made)!);

        // A readonly one is read and not replaced.
        Assert.NotNull(modules);
        Assert.False(modules.CanWrite);
        Assert.Same(emitter.GetProperty("Modules")!.GetValue(made), modules.GetBoxed(made));

        // An [InspectorProperty] by its name: the getter, the named setter, the getter's attributes;
        // read only without a setter.
        FieldAccessor? shown = null;
        FieldAccessor? total = null;
        foreach (FieldAccessor property in FieldAccessors.InspectorPropertiesOf(emitter))
        {
            shown = (property.Name == "Budget") ? property : shown;
            total = (property.Name == "Total") ? property : total;
        }

        Assert.NotNull(shown);
        Assert.Equal("Budget", shown.Get<DisplayNameAttribute>()?.Name);
        Assert.True(shown.SetBoxed(made, 4));
        Assert.Equal(8, (int)shown.GetBoxed(made)!);
        Assert.NotNull(total);
        Assert.False(total.CanWrite);
        Assert.Equal(0, (int)total.GetBoxed(made)!);
    }

    [Fact]
    public void TheTypeTableMakesFindsAndDescribesWhatTheFieldsHold()
    {
        Assembly probe = GeneratorHarness.Load(new MemberAccessGenerator(), Inspected);
        Type emitter = probe.GetType("Probe.Emitter")!;
        Type module = probe.GetType("Probe.Module")!;
        Type push = probe.GetType("Probe.Push")!;
        Type pull = probe.GetType("Probe.Pull")!;
        Type point = probe.GetType("Probe.Point")!;

        // A list's element and the classes deriving from it have accessors; an abstract class or
        // one with no constructor taking nothing is described but not made.
        Assert.True(FieldAccessors.Has(module));
        Assert.True(FieldAccessors.Has(push));
        Assert.True(TypeTable.Has(pull));
        Assert.False(TypeTable.CanMake(module));
        Assert.False(TypeTable.CanMake(pull));
        Assert.IsType(push, TypeTable.Make(push));

        List<Type> makeable = [];
        TypeTable.Makeable(module, makeable);
        Assert.Equal([push], makeable);

        // Found by full name, and by a test of it.
        Assert.Same(emitter, TypeTable.Find("Probe.Emitter"));
        Assert.Same(point, TypeTable.Find(type => type.Name == "Point"));

        // Whether a value holds references, which a list's editing asks; a closed list of what a
        // field holds is made too.
        Assert.False(TypeTable.ContainsReferences(point));
        Assert.True(TypeTable.ContainsReferences(emitter));
        Type points = typeof(List<>).MakeGenericType(point);
        Assert.IsType(points, TypeTable.Make(points));

        // A null is written to a field that holds one.
        object made = TypeTable.Make(emitter)!;
        FieldAccessor name = FieldAccessors.Find(emitter, "Name")!;
        Assert.True(name.SetBoxed(made, "Rain"));
        Assert.True(name.SetBoxed(made, null));
        Assert.Null(name.GetBoxed(made));
        Assert.False(FieldAccessors.Find(point, "X")!.SetBoxed(TypeTable.Make(point)!, null));
    }

    [Fact]
    public void ANullableFieldsClassIsNamedPlainAndARefusedDerivedClassEndsTheWalk()
    {
        // A field holding a class as nullable reaches it; a class deriving from a chosen one that
        // generated code cannot name (private, nested) is left out and said, and the walk ends.
        const string Source = """
            #nullable enable
            using System.Collections.Generic;
            using Diligent.Core.Reflection;

            namespace Probe
            {
                public class Shade
                {
                    public float Tint;
                }

                [Reflect]
                public sealed class Lamp
                {
                    public Shade? Shade;

                    public List<Shade?> Spares = [];

                    private sealed class Hidden : Shade
                    {
                    }
                }
            }
            """;

        GeneratorRun run = GeneratorHarness.Run(new MemberAccessGenerator(), Source);

        Assert.Empty(run.Errors);
        string text = run.Only();
        Assert.Contains("typeof(global::Probe.Shade)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Shade?)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Hidden", text, StringComparison.Ordinal);
        Diagnostic said = Assert.Single(run.Diagnostics, d => d.Id == "DLG0013");
        Assert.Contains("Probe.Lamp.Hidden", said.GetMessage(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AMarkedInterfacesTypesAndATypeGivenToAMarkedParameterHaveAccessors()
    {
        const string Source = """
            using System;
            using Diligent.Core.Reflection;

            namespace Probe
            {
                [NeedsAccessors]
                public interface IRead
                {
                }

                public sealed class Stored : IRead
                {
                    public int Count;
                }

                public sealed class Shown
                {
                    public string? Label;
                }

                public sealed class Unshown
                {
                    public string? Label;
                }

                public static class Inspector
                {
                    public static void Over([NeedsAccessors] Type type)
                    {
                    }

                    public static void Elsewhere(Type type)
                    {
                    }

                    public static void Use()
                    {
                        Over(typeof(Shown));
                        Elsewhere(typeof(Unshown));
                    }
                }
            }
            """;

        GeneratorRun run = GeneratorHarness.Run(new MemberAccessGenerator(), Source);

        Assert.Empty(run.Errors);
        string text = run.Only();
        Assert.Contains("typeof(global::Probe.Stored)", text, StringComparison.Ordinal);
        Assert.Contains("typeof(global::Probe.Shown)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Unshown", text, StringComparison.Ordinal);
    }
}
