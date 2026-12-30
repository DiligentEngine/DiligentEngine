using System;
using System.Collections.Generic;
using Diligent.Core.Logging;
using Xunit;

namespace Diligent.Core.Tests;

/// A line carries its references to the loggers that keep them; the others get the text.
///
/// This is the one test class that touches the process-wide logger, which is why it puts back
/// whatever was installed. Nothing else in the suite installs one, so nothing races it.
public class LogReferenceTests
{
    [Fact]
    public void ALineCarriesItsReferencesToTheLoggersThatKeepThemOthersGetTheText()
    {
        Keeper keeper = new Keeper();
        RingLogger ring = new RingLogger(4, LogLevel.Trace, "Ring");
        using CompositeLogger composite = new CompositeLogger(LogLevel.Trace, "Both");
        composite.Add(keeper);
        composite.Add(ring);

        ILogger? previous = GlobalLogger.Detach();
        GlobalLogger.Init(composite);
        try
        {
            Guid id = Guid.Parse("0e9b3a52-1c1f-4c2e-9d3b-5a7f1e2d3c4b");
            LogReference asset = LogReference.ForAsset(id);
            string crate = "Crate";
            GlobalLogger.LogAt(LogLevel.Warning, asset, $"Cook: {crate} did not cook");

            LogReference source = LogReference.ForSource("/p/Code/Player.as", 12, 4);
            LogReference[] carried = [source];
            GlobalLogger.LogReferenced(LogLevel.Error, carried, $"Script: bad {1}");

            GlobalLogger.Log(LogLevel.Warning, $"Cook: plain");
        }
        finally
        {
            _ = GlobalLogger.Detach();
            if (previous is not null)
            {
                GlobalLogger.Init(previous);
            }
        }

        Assert.Equal(2, keeper.References.Count);
        Assert.Equal(LogReference.Asset, keeper.References[0].Kind);
        Assert.Equal("0e9b3a52-1c1f-4c2e-9d3b-5a7f1e2d3c4b", keeper.References[0].Field(0));

        // Attached: the whole line.
        Assert.Equal(0, keeper.References[0].Length);

        Assert.Equal(LogReference.Source, keeper.References[1].Kind);
        Assert.Equal("/p/Code/Player.as", keeper.References[1].Field(0));
        Assert.Equal("12", keeper.References[1].Field(1));
        Assert.Equal("4", keeper.References[1].Field(2));
        Assert.Equal(string.Empty, keeper.References[1].Field(3));

        // The line without references.
        Assert.Equal(1, keeper.Plain);
        Assert.Equal("Cook: plain", keeper.Message);

        // The ring keeps the text of each, without the references.
        Assert.Equal(3, ring.Count);
        Assert.Contains(
            "Cook: Crate did not cook", ring.GetMessage(0).ToString(), StringComparison.Ordinal);
        Assert.Contains("Script: bad 1", ring.GetMessage(1).ToString(), StringComparison.Ordinal);

        // A source reference with no line or column leaves both empty.
        LogReference bare = LogReference.ForSource("a.as");
        Assert.Equal(string.Empty, bare.Field(1));
        Assert.Equal(string.Empty, bare.Field(2));
    }

    /// With no logger installed, the global frontend does nothing and builds nothing.
    [Fact]
    public void WithNoGlobalLoggerNothingIsBuiltAndNothingFaults()
    {
        ILogger? previous = GlobalLogger.Detach();
        try
        {
            Assert.False(GlobalLogger.HasLogger);

            FormatProbe probe = new FormatProbe();
            GlobalLogger.Log(LogLevel.Critical, $"nobody is listening {probe.Value}");
            Assert.Equal(0, probe.Reads);

            LogReference reference = LogReference.ForSource("a.as");
            GlobalLogger.LogAt(LogLevel.Error, reference, $"still nobody {probe.Value}");
            Assert.Equal(0, probe.Reads);
        }
        finally
        {
            if (previous is not null)
            {
                GlobalLogger.Init(previous);
            }
        }
    }

    /// The run log hears every global line its level wants, beside whatever is installed or with
    /// nothing installed, and Init, Shutdown and Detach leave it in place.
    [Fact]
    public void TheRunLogHearsEveryGlobalLineWhateverIsInstalled()
    {
        CapturingLogger run = new CapturingLogger(LogLevel.Information, "Run");
        CapturingLogger installed = new CapturingLogger(LogLevel.Trace, "Installed");
        ILogger? previous = GlobalLogger.Detach();
        ILogger? previousRun = GlobalLogger.RunLog;
        GlobalLogger.RunLog = run;
        try
        {
            GlobalLogger.Log(LogLevel.Warning, $"alone {1}");
            GlobalLogger.Log(LogLevel.Debug, $"below the run log's level");

            GlobalLogger.Init(installed);
            GlobalLogger.Log(LogLevel.Information, $"both {2}");
            GlobalLogger.LogAt(LogLevel.Error, LogReference.ForSource("a.cs", 3), $"at a line");
            LogReference[] referenced = [LogReference.ForSource("b.cs")];
            GlobalLogger.LogReferenced(LogLevel.Error, referenced, $"referenced");
            GlobalLogger.Log(LogLevel.Debug, $"installed only");
            GlobalLogger.Shutdown();

            Assert.Same(run, GlobalLogger.RunLog);
            GlobalLogger.Log(LogLevel.Error, $"after shutdown");
        }
        finally
        {
            GlobalLogger.RunLog = previousRun;
            _ = GlobalLogger.Detach();
            if (previous is not null)
            {
                GlobalLogger.Init(previous);
            }
        }

        Assert.Equal(5, run.Count);
        Assert.Contains("alone 1", run.Lines[0], StringComparison.Ordinal);
        Assert.Contains("both 2", run.Lines[1], StringComparison.Ordinal);
        Assert.Contains("at a line", run.Lines[2], StringComparison.Ordinal);
        Assert.Contains("referenced", run.Lines[3], StringComparison.Ordinal);
        Assert.Contains("after shutdown", run.Lines[4], StringComparison.Ordinal);
        Assert.Equal(4, installed.Count);
        Assert.Contains("installed only", installed.LastLine, StringComparison.Ordinal);
    }

    /// Keeps the references it is handed, and counts the lines that came without any.
    private sealed class Keeper : ILogger
    {
        public LogLevel MinimumLogLevel { get; set; } = LogLevel.Trace;

        public string Name => "Keeper";

        public int Plain { get; private set; }

        public string Message { get; private set; } = string.Empty;

        public List<LogReference> References { get; } = [];

        public bool IsEnabled(LogLevel logLevel) =>
            logLevel >= MinimumLogLevel && logLevel < LogLevel.None;

        public void Write(LogLevel logLevel, ReadOnlySpan<char> message)
        {
            Plain++;
            Message = message.ToString();
        }

        public void WriteReferenced(
            LogLevel logLevel, ReadOnlySpan<LogReference> references, ReadOnlySpan<char> message)
        {
            Message = message.ToString();
            foreach (LogReference reference in references)
            {
                References.Add(reference.Clone());
            }
        }
    }
}
