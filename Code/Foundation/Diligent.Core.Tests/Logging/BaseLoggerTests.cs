using System;
using Diligent.Core.Logging;
using Xunit;

namespace Diligent.Core.Tests;

/// Level filtering, formatting and the formatter. The logger is constructed by the test rather
/// than reached through the global, which is the point of dropping the global from the contract.
public class BaseLoggerTests
{
    [Fact]
    public void DeliversAtOrAboveTheMinimumLevel()
    {
        CapturingLogger capture = new CapturingLogger(LogLevel.Information);

        // The level-named methods are extensions on ILogger, so they resolve when the logger is
        // held as the interface, which is how it is meant to be passed.
        ILogger log = capture;

        log.LogInformation($"loaded {12} meshes");
        Assert.Equal(1, capture.Count);
        Assert.Equal(LogLevel.Information, capture.LastLevel);
        Assert.Contains("loaded 12 meshes", capture.LastLine, StringComparison.Ordinal);

        // Below the minimum is dropped.
        log.LogDebug($"verbose {1}");
        Assert.Equal(1, capture.Count);

        // Above it is delivered.
        log.LogError($"device {3} lost");
        Assert.Equal(2, capture.Count);
        Assert.Equal(LogLevel.Error, capture.LastLevel);
        Assert.Contains("device 3 lost", capture.LastLine, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryLevelHasAFrontendMethod()
    {
        CapturingLogger capture = new CapturingLogger(LogLevel.Trace);
        ILogger log = capture;

        log.LogTrace($"t");
        log.LogDebug($"d");
        log.LogInformation($"i");
        log.LogWarning($"w");
        log.LogError($"e");
        log.LogCritical($"c");

        Assert.Equal(6, capture.Count);
        Assert.Equal(LogLevel.Trace, capture.Levels[0]);
        Assert.Equal(LogLevel.Debug, capture.Levels[1]);
        Assert.Equal(LogLevel.Information, capture.Levels[2]);
        Assert.Equal(LogLevel.Warning, capture.Levels[3]);
        Assert.Equal(LogLevel.Error, capture.Levels[4]);
        Assert.Equal(LogLevel.Critical, capture.Levels[5]);
    }

    /// None filters everything, including Critical, which is the whole reason it sits above the
    /// real levels rather than below them.
    [Fact]
    public void NoneSilencesEverything()
    {
        CapturingLogger capture = new CapturingLogger(LogLevel.None);
        ILogger log = capture;
        log.LogTrace($"t");
        log.LogCritical($"c");
        Assert.Equal(0, capture.Count);

        // And a logger cannot be asked to emit at None itself.
        log.MinimumLogLevel = LogLevel.Trace;
        log.Log(LogLevel.None, $"sentinel");
        Assert.Equal(0, capture.Count);
    }

    [Fact]
    public void TheLevelCanChangeAfterConstruction()
    {
        CapturingLogger capture = new CapturingLogger(LogLevel.Error);
        ILogger log = capture;
        log.LogInformation($"dropped");
        Assert.Equal(0, capture.Count);

        log.MinimumLogLevel = LogLevel.Trace;
        log.LogInformation($"kept");
        Assert.Equal(1, capture.Count);
    }

    /// The property that makes this design work: a filtered-out call never formats its message.
    /// The Beef's arguments still reached Log and were boxed on the way; here the interpolation's
    /// holes are not evaluated at all, which the probe's read count is what says.
    [Fact]
    public void AFilteredCallNeverFormatsItsMessageOrEvenReachesForIt()
    {
        CapturingLogger capture = new CapturingLogger(LogLevel.Warning);
        ILogger log = capture;

        FormatProbe dropped = new FormatProbe();
        log.LogDebug($"value is {dropped.Value}");
        Assert.Equal(0, capture.Count);
        Assert.Equal(0, dropped.Reads);
        Assert.Equal(0, dropped.Renders);

        // The same call at an enabled level does reach for it and render it.
        FormatProbe kept = new FormatProbe();
        log.LogError($"value is {kept.Value}");
        Assert.Equal(1, capture.Count);
        Assert.Equal(1, kept.Reads);
        Assert.Equal(1, kept.Renders);
        Assert.Contains("value is probe", capture.LastLine, StringComparison.Ordinal);
    }

    [Fact]
    public void IsEnabledMatchesWhatGetsDelivered()
    {
        CapturingLogger log = new CapturingLogger(LogLevel.Warning);

        Assert.False(log.IsEnabled(LogLevel.Trace));
        Assert.False(log.IsEnabled(LogLevel.Information));
        Assert.True(log.IsEnabled(LogLevel.Warning));
        Assert.True(log.IsEnabled(LogLevel.Critical));
        Assert.False(log.IsEnabled(LogLevel.None));
    }

    /// A logger given no formatter makes a default one, and the one it was given stays. The Beef
    /// carried an ownership flag through all of this because somebody had to delete the
    /// formatter; the collector does that here, so what is left is one property.
    [Fact]
    public void AFormatterDefaultsAndCanBeReplaced()
    {
        CapturingLogger owning = new CapturingLogger(LogLevel.Trace);
        Assert.NotNull(owning.Formatter);

        DefaultLogFormatter given = new DefaultLogFormatter();
        CapturingLogger user = new CapturingLogger(LogLevel.Trace, "Test", given);
        Assert.Same(given, user.Formatter);

        // Setting it to null restores a default.
        user.Formatter = null;
        Assert.NotNull(user.Formatter);
        Assert.NotSame(given, user.Formatter);
    }

    [Fact]
    public void NameIsCarriedOntoTheLine()
    {
        CapturingLogger capture = new CapturingLogger(LogLevel.Trace, "Renderer");
        ILogger log = capture;
        Assert.Equal("Renderer", log.Name);
        log.LogInformation($"hello");
        Assert.Contains("Renderer", capture.LastLine, StringComparison.Ordinal);
    }

    /// The default template's shape, bracket for bracket, and a template of the host's own.
    [Fact]
    public void TheTemplateDecidesTheLineAndBracketsSurviveIt()
    {
        CapturingLogger capture = new CapturingLogger(LogLevel.Trace, "Renderer");
        ILogger log = capture;

        log.LogWarning($"out of memory");
        Assert.Equal("[Renderer] [Warning] out of memory", capture.LastLine);

        capture.Formatter = new DefaultLogFormatter("[logLevel]/[loggerName]: [message]");
        log.LogError($"gone");
        Assert.Equal("Error/Renderer: gone", capture.LastLine);

        // A bracket that is not a placeholder is literal text, which is what carries the
        // default template's own brackets through.
        capture.Formatter = new DefaultLogFormatter("<[nope]> [message]");
        log.LogError($"x");
        Assert.Equal("<[nope]> x", capture.LastLine);
    }

    /// An interpolation's alignment and format specifiers are the handler's to apply, since it is
    /// the handler that builds the text now.
    [Fact]
    public void AlignmentAndFormatSpecifiersReachTheLine()
    {
        CapturingLogger capture = new CapturingLogger(LogLevel.Trace, "T");
        capture.Formatter = new DefaultLogFormatter("[message]");
        ILogger log = capture;

        log.LogInformation($"{1.5f:F2}");
        Assert.Equal("1.50", capture.LastLine);

        log.LogInformation($"{7,4}|");
        Assert.Equal("   7|", capture.LastLine);

        log.LogInformation($"{7,-4}|");
        Assert.Equal("7   |", capture.LastLine);

        log.LogInformation($"{"ab",3}|{"cd",-3}|");
        Assert.Equal(" ab|cd |", capture.LastLine);

        // A line long enough to outgrow the handler's first guess at a buffer.
        string long256 = new string('x', 256);
        log.LogInformation($"{long256}{long256}");
        Assert.Equal(512, capture.LastLine.Length);
    }

    /// An empty message is still a line, which is why the frontend tests whether the message was
    /// built rather than whether it came out non-empty.
    [Fact]
    public void AnEmptyMessageIsStillALine()
    {
        CapturingLogger capture = new CapturingLogger(LogLevel.Trace, "T");
        capture.Formatter = new DefaultLogFormatter("[[logLevel]] [message]");
        ILogger log = capture;

        log.LogInformation($"");
        Assert.Equal(1, capture.Count);
        Assert.Equal("[Information] ", capture.LastLine);
    }
}
