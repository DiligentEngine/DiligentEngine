using System;
using Diligent.Core.Logging;
using Xunit;

namespace Diligent.Core.Tests;

/// Retained messages, for tools and in-app consoles: the ring keeps the most recent records.
public class RingLoggerTests
{
    [Fact]
    public void KeepsTheMostRecentRecords()
    {
        RingLogger ring = new RingLogger(3, LogLevel.Trace, "Ring");
        Assert.Equal(0, ring.Count);

        ILogger log = ring;
        for (int i = 0; i < 5; i++)
        {
            log.LogInformation($"m{i}");
        }

        // Capacity three, so the last three survive.
        Assert.Equal(3, ring.Count);
        Assert.Contains("m2", ring.GetMessage(0).ToString(), StringComparison.Ordinal);
        Assert.Contains("m3", ring.GetMessage(1).ToString(), StringComparison.Ordinal);
        Assert.Contains("m4", ring.GetMessage(2).ToString(), StringComparison.Ordinal);
        Assert.Equal(LogLevel.Information, ring.GetLevel(0));
    }

    /// Index zero is the oldest, which only shows up once the ring has wrapped: before that, head
    /// is still zero and any indexing scheme agrees.
    [Fact]
    public void IndexZeroIsTheOldestAfterWrapping()
    {
        RingLogger ring = new RingLogger(3, LogLevel.Trace, "Ring");
        ILogger log = ring;

        log.LogInformation($"a");
        log.LogInformation($"b");
        Assert.Contains("a", ring.GetMessage(0).ToString(), StringComparison.Ordinal);

        log.LogInformation($"c");
        log.LogInformation($"d"); // wraps, evicting "a"
        Assert.Contains("b", ring.GetMessage(0).ToString(), StringComparison.Ordinal);
        Assert.Contains("d", ring.GetMessage(2).ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void FiltersBeforeRetaining()
    {
        RingLogger ring = new RingLogger(8, LogLevel.Warning, "Ring");
        ILogger log = ring;

        log.LogInformation($"dropped");
        log.LogDebug($"dropped");
        Assert.Equal(0, ring.Count);

        log.LogWarning($"kept");
        Assert.Equal(1, ring.Count);
        Assert.Equal(LogLevel.Warning, ring.GetLevel(0));
    }

    [Fact]
    public void ClearEmptiesIt()
    {
        RingLogger ring = new RingLogger(3, LogLevel.Trace, "Ring");
        ILogger log = ring;
        log.LogInformation($"a");
        log.LogInformation($"b");
        Assert.Equal(2, ring.Count);

        ring.Clear();
        Assert.Equal(0, ring.Count);

        // And it still works afterwards, with the head reset.
        log.LogInformation($"c");
        Assert.Equal(1, ring.Count);
        Assert.Contains("c", ring.GetMessage(0).ToString(), StringComparison.Ordinal);
    }

    /// A message longer than the record truncates rather than overflowing, and the length that
    /// was stored is what bounds the read back.
    [Fact]
    public void LongMessagesTruncate()
    {
        RingLogger ring = new RingLogger(2, LogLevel.Trace, "Ring");
        ILogger log = ring;

        string wide = new string('x', LogRecord.MessageCapacity * 2);
        log.LogInformation($"{wide}");

        Assert.Equal(1, ring.Count);
        Assert.Equal(LogRecord.MessageCapacity, ring.GetMessage(0).Length);
    }

    /// A capacity of zero or less would make the modulo divide by zero, so it clamps.
    [Fact]
    public void DegenerateCapacityIsClamped()
    {
        RingLogger ring = new RingLogger(0, LogLevel.Trace, "Ring");
        ILogger log = ring;
        log.LogInformation($"a");
        log.LogInformation($"b");
        Assert.Equal(1, ring.Count);
        Assert.Contains("b", ring.GetMessage(0).ToString(), StringComparison.Ordinal);
    }

    /// A retained message is a span into the ring's own storage rather than a copy, which is what
    /// the Beef could not hand out. It reads the record that is there now, so the one thing to
    /// say about it is that the next write may move on.
    [Fact]
    public void AMessageIsReadWithoutCopyingItOut()
    {
        RingLogger ring = new RingLogger(2, LogLevel.Trace, "Ring");
        ring.Formatter = new DefaultLogFormatter("[message]");
        ILogger log = ring;

        log.LogInformation($"first");
        ReadOnlySpan<char> text = ring.GetMessage(0);
        Assert.True(text.SequenceEqual("first"));

        // Reading the same index again answers the same thing.
        Assert.True(ring.GetMessage(0).SequenceEqual("first"));
    }
}
