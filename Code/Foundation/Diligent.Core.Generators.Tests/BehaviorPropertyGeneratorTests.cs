using System;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Diligent.Core.Generators.Tests;

/// What the behaviour property generator writes and what it refuses, over source text. That the
/// accessors reach the fields is the behaviour suite's, whose classes are compiled with it.
public class BehaviorPropertyGeneratorTests
{
    private const string Preamble = """
        using System;
        using Diligent.Behavior;
        using Diligent.Core;

        namespace Diligent.Core
        {
            public struct Float3 { }
            public struct Float4 { }

            public sealed class DescriptionAttribute : Attribute { public DescriptionAttribute(string text) { } }
            public sealed class DisplayNameAttribute : Attribute { public DisplayNameAttribute(string name) { } }
            public sealed class HiddenAttribute : Attribute { }
            public sealed class RangeAttribute : Attribute { public RangeAttribute(float min, float max, float step = 0.0f) { } }
            public sealed class AsColorAttribute : Attribute { public AsColorAttribute(bool showsAlpha = true) { } }
            public sealed class ReferencesAttribute : Attribute
            {
                public ReferencesAttribute(Type target) { }
                public ReferencesAttribute(string targetName) { }
            }
        }

        namespace Lantern
        {
            public sealed class Lamp { public sealed class Wick { } }
        }

        namespace Diligent.Scenes
        {
            public struct EntityHandle { }
            public struct EntityRef { }
        }

        namespace Diligent.Behavior
        {
            [AttributeUsage(AttributeTargets.Field)]
            public sealed class BehaviorPropertyAttribute : Attribute
            {
                public BehaviorPropertyAttribute() { }
                public BehaviorPropertyAttribute(string name) { }
                public bool Replicated { get; set; }
            }

            public abstract class Behavior { }
            public abstract class EntityBehavior : Behavior { }
        }

        """;

    [Fact]
    public void APropertyIsNamedAfterItsFieldOrByItsAttributeInTheOrderDeclared()
    {
        string text = Run("""
            public sealed class Bike : EntityBehavior
            {
                [BehaviorProperty] private float m_maxSpeed = 11.0f;
                [BehaviorProperty(Replicated = true)] private int _laps;
                [BehaviorProperty("label")] public string Title = "";
                private float m_heading;
                public float Heading => m_heading + m_maxSpeed + _laps;
            }
            """).Only();

        int speed = text.IndexOf(
            "BehaviorField<global::Bike, float>(\"m_maxSpeed\", \"maxSpeed\", global::Diligent.Behavior.BehaviorValueKind.Float, false",
            StringComparison.Ordinal);
        int laps = text.IndexOf(
            "BehaviorField<global::Bike, int>(\"_laps\", \"laps\", global::Diligent.Behavior.BehaviorValueKind.Int, true",
            StringComparison.Ordinal);
        int title = text.IndexOf("(\"Title\", \"label\"", StringComparison.Ordinal);
        Assert.True((speed >= 0) && (laps > speed) && (title > laps), text);

        // A field not marked is not a property.
        Assert.DoesNotContain("m_heading", text, StringComparison.Ordinal);
    }

    /// What a field's attributes say is written with its registration, so nothing reflects to learn
    /// it; a field whose attributes say nothing takes the plain display.
    [Fact]
    public void AFieldsDisplayIsWrittenFromItsAttributes()
    {
        string text = Run("""
            [Flags] public enum Lights { None = 0, Red = 1, Green = 2 }

            public sealed class Signal : EntityBehavior
            {
                [BehaviorProperty, Description("How fast it blinks"), DisplayName("Blink rate"), Range(0, 2.5f, 0.25f)]
                private float m_rate = 1.0f;
                [BehaviorProperty, Hidden] private int m_secret;
                [BehaviorProperty] private Diligent.Core.Float4 m_offset;
                [BehaviorProperty, AsColor(false)] private Diligent.Core.Float4 m_tint;
                [BehaviorProperty] private Lights m_lights;
                [BehaviorProperty, References(typeof(Lantern.Lamp.Wick))] private Guid m_wick;
                [BehaviorProperty] private float m_plain;
            }
            """).Only();

        Assert.Contains("Description = \"How fast it blinks\", DisplayName = \"Blink rate\", HasRange = true, Min = 0f, Max = 2.5f, Step = 0.25f",
            text, StringComparison.Ordinal);
        Assert.Contains("Hidden = true", text, StringComparison.Ordinal);
        Assert.Contains("{ IsColor = false }", text, StringComparison.Ordinal);
        Assert.Contains("{ ShowsAlpha = false }", text, StringComparison.Ordinal);
        Assert.Contains("ChoiceNames = [\"None\", \"Red\", \"Green\"], ChoiceValues = [0L, 1L, 2L], ChoicesAreFlags = true",
            text, StringComparison.Ordinal);
        Assert.Contains("AssetType = \"Lantern.Lamp+Wick\"", text, StringComparison.Ordinal);

        // Nothing said: no display of its own.
        int plain = text.IndexOf("\"m_plain\"", StringComparison.Ordinal);
        Assert.True(plain >= 0, text);
        Assert.DoesNotContain("Display", text.Substring(plain, text.IndexOf('\n', plain) - plain),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AFieldThatCannotBeWrittenIsAnErrorAtTheField()
    {
        AssertRefused("DLG0011", "readonly",
            "public class A : EntityBehavior { [BehaviorProperty] private readonly float m_a = 1; }");
        AssertRefused("DLG0011", "belongs to the class",
            "public class A : EntityBehavior { [BehaviorProperty] private static float s_a; }");
        AssertRefused("DLG0011", "is not a behaviour",
            "public class A { [BehaviorProperty] public float B; }");
        AssertRefused("DLG0011", "generic",
            "public class A<T> : EntityBehavior { [BehaviorProperty] public float B; }");
        AssertRefused("DLG0011", "make it internal",
            "public class A { private class C : EntityBehavior { [BehaviorProperty] public float B; } }");
    }

    [Fact]
    public void ATypeAPropertyDoesNotHoldIsAnErrorThatSaysWhatToUse()
    {
        AssertRefused("DLG0010", "is not a bool",
            "public class A : EntityBehavior { [BehaviorProperty] public DateTime B; }");
        AssertRefused("DLG0010", "[References]",
            "public class A : EntityBehavior { [BehaviorProperty] public Guid B; }");
        AssertRefused("DLG0010", "EntityHandle",
            "public class A : EntityBehavior { [BehaviorProperty] public Diligent.Scenes.EntityRef B; }");
    }

    [Fact]
    public void TwoFieldsOfOneNameAreAnError() =>
        AssertRefused("DLG0012", "'speed'",
            "public class A : EntityBehavior { [BehaviorProperty] public float Speed; [BehaviorProperty] public float m_speed; }");

    private static GeneratorRun Run(string source)
    {
        GeneratorRun run = GeneratorHarness.Run(new BehaviorPropertyGenerator(), Preamble + source);
        Assert.Empty(run.Diagnostics);
        return run;
    }

    private static void AssertRefused(string id, string says, string source)
    {
        GeneratorRun run = GeneratorHarness.Run(new BehaviorPropertyGenerator(), Preamble + source);
        Diagnostic refused = Assert.Single(run.Diagnostics);
        Assert.Equal(id, refused.Id);
        Assert.Equal(DiagnosticSeverity.Error, refused.Severity);
        Assert.Contains(says,
            refused.GetMessage(System.Globalization.CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
        Assert.True(refused.Location.IsInSource);
    }
}
