using System.Collections.Generic;
using Xunit;

namespace Diligent.Core.Generators.Tests;

/// A struct reached to read and then written through one of its methods: the write lands in a copy
/// the compiler makes without a word. Each form that is refused sits beside the one that is right.
public class ReadOnlyReceiverAnalyzerTests
{
    private const string Pool = """
        namespace Probe;

        public struct Steering
        {
            public float Angle;

            public void Straighten() => Angle = 0.0f;
        }

        public struct Agent
        {
            public float Speed;

            public Steering Steering;

            public bool Moving => Speed > 0.0f;

            public void Stop() => Speed = 0.0f;

            public readonly float Doubled() => Speed * 2.0f;
        }

        public sealed class Agents
        {
            private Agent m_agent;

            public ref readonly Agent Get(int entity) => ref m_agent;

            public ref Agent Edit(int entity) => ref m_agent;

            public delegate void Reader(in Agent agent);

            public void ForEach(Reader read) => read(in m_agent);

            public System.ReadOnlySpan<Agent> Dense => new System.ReadOnlySpan<Agent>(in m_agent);
        }

        public static class Game
        {
            public static void Run(Agents agents)
            {
                BODY
            }
        }
        """;

    private static List<string> Reports(string body)
    {
        AnalyzerRun run = GeneratorHarness.Analyze(new ReadOnlyReceiverAnalyzer(),
            Pool.Replace("BODY", body, System.StringComparison.Ordinal));
        Assert.Empty(run.Errors);
        Assert.All(run.Reported, d => Assert.Equal("DLG1002", d.Id));
        return run.Messages();
    }

    [Fact]
    public void AWritingMethodCalledThroughGetIsRefused()
    {
        string report = Assert.Single(Reports("agents.Get(1).Stop();"));
        Assert.Contains("'Stop' may write to its 'Agent'", report,
            System.StringComparison.Ordinal);
        Assert.Contains("'Get' gives it to read", report, System.StringComparison.Ordinal);
    }

    [Fact]
    public void TheSameMethodThroughEditIsSilent() =>
        Assert.Empty(Reports("agents.Edit(1).Stop();"));

    [Fact]
    public void AReadOnlyLocalFromGetIsRefusedToo() =>
        Assert.Single(Reports("ref readonly Agent agent = ref agents.Get(1); agent.Stop();"));

    [Fact]
    public void AFieldOfWhatGetReturnsIsRefusedToo() =>
        Assert.Single(Reports("agents.Get(1).Steering.Straighten();"));

    /// What a read-only walk hands over, and an element of a read-only span.
    [Fact]
    public void AReadOnlyParameterAndASpansElementAreRefusedToo()
    {
        Assert.Single(Reports("agents.ForEach((in Agent agent) => agent.Stop());"));
        Assert.Single(Reports("agents.Dense[0].Stop();"));
        Assert.Empty(Reports("agents.ForEach((in Agent agent) => agent.Doubled());"));
    }

    /// A method marked readonly, a property and what object declares write nothing.
    [Fact]
    public void WhatOnlyReadsIsSilent() => Assert.Empty(Reports("""
        float doubled = agents.Get(1).Doubled();
        bool moving = agents.Get(1).Moving;
        string? text = agents.Get(1).ToString();
        """));

    /// A copy taken by name is the author's to change.
    [Fact]
    public void ACopyTakenByNameIsSilent() =>
        Assert.Empty(Reports("Agent copy = agents.Get(1); copy.Stop();"));
}
