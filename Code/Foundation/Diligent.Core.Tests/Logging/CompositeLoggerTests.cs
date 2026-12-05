using System;
using Diligent.Core.Logging;
using Xunit;

namespace Diligent.Core.Tests;

/// The composite. These cover the parts that only exist because it is a logger rather than a
/// sink list: each child keeps its own level and its own formatter.
public class CompositeLoggerTests
{
    [Fact]
    public void FansOutToEveryChild()
    {
        CapturingLogger a = new CapturingLogger(LogLevel.Trace, "A");
        CapturingLogger b = new CapturingLogger(LogLevel.Trace, "B");

        using CompositeLogger composite = new CompositeLogger(LogLevel.Trace, "Both");
        composite.Add(a);
        composite.Add(b);
        Assert.Equal(2, composite.Count);

        ILogger log = composite;
        log.LogInformation($"hello {1}");

        Assert.Equal(1, a.Count);
        Assert.Equal(1, b.Count);
        Assert.Contains("hello 1", a.LastLine, StringComparison.Ordinal);
        Assert.Contains("hello 1", b.LastLine, StringComparison.Ordinal);

        // Each child formatted the line itself, which is what the composite exists to allow:
        // the name on each one is its own.
        Assert.Contains("[A]", a.LastLine, StringComparison.Ordinal);
        Assert.Contains("[B]", b.LastLine, StringComparison.Ordinal);
    }

    /// Each child applies its own filter, so a child can be quieter than the composite. This is
    /// the behaviour a sink list cannot express, because sinks have no level.
    [Fact]
    public void EachChildKeepsItsOwnLevel()
    {
        CapturingLogger chatty = new CapturingLogger(LogLevel.Trace, "Chatty");
        CapturingLogger quiet = new CapturingLogger(LogLevel.Error, "Quiet");

        using CompositeLogger composite = new CompositeLogger(LogLevel.Trace, "Both");
        composite.Add(chatty);
        composite.Add(quiet);
        ILogger log = composite;

        log.LogInformation($"routine");
        Assert.Equal(1, chatty.Count);
        Assert.Equal(0, quiet.Count);

        log.LogError($"bad");
        Assert.Equal(2, chatty.Count);
        Assert.Equal(1, quiet.Count);
    }

    /// The composite's own level gates the whole fan-out, so a child cannot be louder than the
    /// composite even if its own level would allow it.
    [Fact]
    public void TheCompositeLevelGatesEverything()
    {
        CapturingLogger child = new CapturingLogger(LogLevel.Trace, "Child");
        using CompositeLogger composite = new CompositeLogger(LogLevel.Error, "Loud");
        composite.Add(child);
        ILogger log = composite;

        log.LogInformation($"below the composite level");
        Assert.Equal(0, child.Count);

        log.LogCritical($"above it");
        Assert.Equal(1, child.Count);
    }

    /// A filtered call at the composite level must not format either, or the composite would
    /// reintroduce the cost its children avoid. The handler asks the composite, which is why
    /// IsEnabled is on the interface.
    [Fact]
    public void AFilteredCompositeCallNeverFormats()
    {
        CapturingLogger child = new CapturingLogger(LogLevel.Trace);
        using CompositeLogger composite = new CompositeLogger(LogLevel.Error, "Loud");
        composite.Add(child);
        ILogger log = composite;

        FormatProbe probe = new FormatProbe();
        log.LogInformation($"value {probe.Value}");
        Assert.Equal(0, child.Count);
        Assert.Equal(0, probe.Reads);
        Assert.Equal(0, probe.Renders);
    }

    [Fact]
    public void RemoveStopsDelivery()
    {
        CapturingLogger a = new CapturingLogger(LogLevel.Trace);
        using CompositeLogger composite = new CompositeLogger(LogLevel.Trace, "One");
        composite.Add(a);
        ILogger log = composite;

        log.LogError($"first");
        Assert.Equal(1, a.Count);

        Assert.True(composite.Remove(a));
        Assert.Equal(0, composite.Count);

        log.LogError($"ignored");
        Assert.Equal(1, a.Count);

        // Removing something that is not there is not an error.
        Assert.False(composite.Remove(a));
    }

    [Fact]
    public void AnEmptyCompositeIsHarmless()
    {
        using CompositeLogger composite = new CompositeLogger(LogLevel.Trace, "None");
        ILogger log = composite;
        log.LogError($"nowhere to go");
        Assert.Equal(0, composite.Count);
    }

    /// Adding null is ignored rather than storing a hole that would fault on dispatch.
    [Fact]
    public void AddingNullIsIgnored()
    {
        using CompositeLogger composite = new CompositeLogger(LogLevel.Trace, "None");
        composite.Add(null);
        Assert.Equal(0, composite.Count);
    }

    /// A composite can hold a composite, which is how a subsystem's own fan-out attaches to the
    /// application's without either knowing about the other.
    [Fact]
    public void CompositesNest()
    {
        CapturingLogger leaf = new CapturingLogger(LogLevel.Trace);
        CompositeLogger inner = new CompositeLogger(LogLevel.Trace, "Inner");
        inner.Add(leaf);

        using CompositeLogger outer = new CompositeLogger(LogLevel.Trace, "Outer");
        outer.Add(inner);

        ILogger log = outer;
        log.LogWarning($"through two levels");
        Assert.Equal(1, leaf.Count);
        Assert.Contains("through two levels", leaf.LastLine, StringComparison.Ordinal);
    }

    /// Adding a logger hands it over, which is the Beef's owns flag reduced to one rule: the
    /// composite disposes what it holds, and that is the chain a global logger relied on when it
    /// owned a composite that owned a file logger. Remove takes it back.
    [Fact]
    public void DisposingTheCompositeDisposesWhatItHolds()
    {
        DisposableLogger held = new DisposableLogger();
        DisposableLogger takenBack = new DisposableLogger();

        CompositeLogger composite = new CompositeLogger(LogLevel.Trace, "Owner");
        composite.Add(held);
        composite.Add(takenBack);
        Assert.True(composite.Remove(takenBack));

        composite.Dispose();
        Assert.True(held.Disposed);
        Assert.False(takenBack.Disposed);
        Assert.Equal(0, composite.Count);
    }

    private sealed class DisposableLogger : ILogger, IDisposable
    {
        public LogLevel MinimumLogLevel { get; set; } = LogLevel.Trace;

        public string Name => "Disposable";

        public bool Disposed { get; private set; }

        public bool IsEnabled(LogLevel logLevel) => logLevel < LogLevel.None;

        public void Write(LogLevel logLevel, ReadOnlySpan<char> message)
        {
        }

        public void Dispose() => Disposed = true;
    }
}
