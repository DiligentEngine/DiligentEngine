using System;
using System.Reflection;
using Diligent.Core.Reflection;
using Xunit;

namespace Diligent.Core.Generators.Tests;

/// The field accessors the generator writes: for which types (a manager's component, a [Reflect]
/// type, the structs they hold, and nothing else), and that a get and a set through them reach
/// the field, a struct's in its box.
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
}
