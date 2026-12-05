using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.Logging;

namespace Diligent.Core.Tests;

/// A logger that records what reached it, so tests can assert on delivery rather than on console
/// output.
internal sealed class CapturingLogger : BaseLogger
{
    public CapturingLogger(
        LogLevel minimumLogLevel, string name = "Test", ILogFormatter? formatter = null)
        : base(minimumLogLevel, name, formatter)
    {
    }

    public List<string> Lines { get; } = [];

    public List<LogLevel> Levels { get; } = [];

    public int Count => Lines.Count;

    public string LastLine => Lines.Count == 0 ? string.Empty : Lines[^1];

    public LogLevel LastLevel => Levels[^1];

    public void Reset()
    {
        Lines.Clear();
        Levels.Clear();
    }

    protected override void WriteFormatted(LogLevel logLevel, StringBuilder line)
    {
        Lines.Add(line.ToString());
        Levels.Add(logLevel);
    }
}
