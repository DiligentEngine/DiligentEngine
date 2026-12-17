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

        namespace Diligent.Core
        {
            public struct Float3 { }
            public struct Float4 { }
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
