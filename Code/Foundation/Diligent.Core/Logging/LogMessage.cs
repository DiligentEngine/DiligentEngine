using System;
using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Diligent.Core.Logging;

/// The buffer a log line is built in, and the only place a log message is formatted.
///
/// It has no Beef counterpart. The Beef passed a format string and `params Object[]` down to
/// every logger so that an implementation could check the level before paying to format, which
/// cost the boxing of every argument whether the line was wanted or not. Decision 8 replaces that
/// pattern with an interpolated string handler, which does the same job better: the compiler asks
/// the handler, before evaluating a single hole, whether to build at all, so a filtered call pays
/// nothing and never even evaluates its arguments.
///
/// The text goes into a rented buffer and the finished line is handed to a logger as a span, so a
/// line that IS emitted allocates nothing either.
internal ref struct LogText
{
    /// What the framework's own handler guesses per hole, and a fair guess here too.
    private const int GuessPerHole = 12;

    private char[]? m_buffer;
    private int m_written;

    public LogText(int literalLength, int formattedCount, bool enabled)
    {
        m_buffer = enabled
            ? ArrayPool<char>.Shared.Rent(literalLength + (formattedCount * GuessPerHole))
            : null;
        m_written = 0;
    }

    /// Whether this message was built at all. An enabled message that came out empty is still a
    /// line to write, so this is the flag the frontend tests rather than the length.
    public readonly bool Enabled => m_buffer is not null;

    /// What has been built, or an empty span when this message was never going to be emitted.
    public readonly ReadOnlySpan<char> Written =>
        m_buffer is null ? default : m_buffer.AsSpan(0, m_written);

    private readonly Span<char> Free =>
        m_buffer is null ? default : m_buffer.AsSpan(m_written);

    public void AppendLiteral(string? value) => Append(value);

    public void AppendFormatted(string? value) => Append(value);

    public void AppendFormatted(ReadOnlySpan<char> value) => Append(value);

    public void AppendFormatted<T>(T value) => AppendFormatted(value, null);

    public void AppendFormatted<T>(T value, string? format)
    {
        if (m_buffer is null)
        {
            return;
        }

        // Two tries at writing it in place, growing in between, and then the allocating path.
        // TryFormat says false for a destination too small, and a formatter that says it for any
        // other reason must not spin here.
        if (value is ISpanFormattable spanFormattable)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (spanFormattable.TryFormat(
                        Free, out int written, format, CultureInfo.InvariantCulture))
                {
                    m_written += written;
                    return;
                }

                Grow(Math.Max(Free.Length, 64));
            }
        }

        if (value is IFormattable formattable)
        {
            Append(formattable.ToString(format, CultureInfo.InvariantCulture));
            return;
        }

        Append(value?.ToString());
    }

    public void AppendFormatted<T>(T value, int alignment, string? format = null)
    {
        int start = m_written;
        AppendFormatted(value, format);
        Pad(alignment, m_written - start);
    }

    public void AppendFormatted(string? value, int alignment, string? format = null)
    {
        int start = m_written;
        Append(value);
        Pad(alignment, m_written - start);
    }

    public void AppendFormatted(ReadOnlySpan<char> value, int alignment, string? format = null)
    {
        int start = m_written;
        Append(value);
        Pad(alignment, m_written - start);
    }

    public void Dispose()
    {
        char[]? buffer = m_buffer;
        m_buffer = null;
        m_written = 0;
        if (buffer is not null)
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    private void Append(ReadOnlySpan<char> value)
    {
        if (m_buffer is null || value.IsEmpty)
        {
            return;
        }

        if (value.Length > Free.Length)
        {
            Grow(value.Length);
        }

        value.CopyTo(Free);
        m_written += value.Length;
    }

    /// A negative alignment is left aligned, a positive one right aligned, which is what an
    /// interpolated string means by `{value,-8}` and `{value,8}`.
    private void Pad(int alignment, int length)
    {
        if (m_buffer is null)
        {
            return;
        }

        bool left = alignment < 0;
        int width = left ? -alignment : alignment;
        int spaces = width - length;
        if (spaces <= 0)
        {
            return;
        }

        if (spaces > Free.Length)
        {
            Grow(spaces);
        }

        if (left)
        {
            Free[..spaces].Fill(' ');
        }
        else
        {
            // Make room at the front of what was just written and pad into it.
            Span<char> all = m_buffer.AsSpan(m_written - length, length + spaces);
            all[..length].CopyTo(all[spaces..]);
            all[..spaces].Fill(' ');
        }

        m_written += spaces;
    }

    private void Grow(int needed)
    {
        char[] old = m_buffer!;
        char[] bigger = ArrayPool<char>.Shared.Rent(Math.Max(old.Length * 2, m_written + needed));
        old.AsSpan(0, m_written).CopyTo(bigger);
        m_buffer = bigger;
        ArrayPool<char>.Shared.Return(old);
    }
}

/// A log line written as an interpolated string, built only if the logger wants it.
///
/// `logger.Log(LogLevel.Warning, $"device {id} lost")` reaches here: the constructor asks the
/// logger whether the level is enabled and says, through `shouldAppend`, whether the compiler
/// should evaluate the holes at all.
[InterpolatedStringHandler]
public ref struct LogMessage
{
    private LogText m_text;

    public LogMessage(
        int literalLength,
        int formattedCount,
        ILogger logger,
        LogLevel logLevel,
        out bool shouldAppend)
    {
        shouldAppend = logger is not null && logger.IsEnabled(logLevel);
        m_text = new LogText(literalLength, formattedCount, shouldAppend);
    }

    /// For the global frontend, where there may be no logger at all.
    public LogMessage(
        int literalLength, int formattedCount, LogLevel logLevel, out bool shouldAppend)
    {
        ILogger? logger = GlobalLogger.Current;
        shouldAppend = logger is not null && logger.IsEnabled(logLevel);
        m_text = new LogText(literalLength, formattedCount, shouldAppend);
    }

    public readonly bool Enabled => m_text.Enabled;

    public readonly ReadOnlySpan<char> Written => m_text.Written;

    public void AppendLiteral(string? value) => m_text.AppendLiteral(value);

    public void AppendFormatted(string? value) => m_text.AppendFormatted(value);

    public void AppendFormatted(ReadOnlySpan<char> value) => m_text.AppendFormatted(value);

    public void AppendFormatted<T>(T value) => m_text.AppendFormatted(value);

    public void AppendFormatted<T>(T value, string? format) => m_text.AppendFormatted(value, format);

    public void AppendFormatted<T>(T value, int alignment, string? format = null) =>
        m_text.AppendFormatted(value, alignment, format);

    public void Dispose() => m_text.Dispose();
}

/// The level named by a TYPE, so a level-named call can filter before it formats.
///
/// A handler learns its arguments from the method's parameters, and the constructor is the only
/// place that runs before the holes are evaluated. `LogTrace` has no level parameter to point at,
/// so the level arrives as a type argument instead. The Beef needed none of this: its `LogTrace`
/// passed `.Trace` along to `Log` and the filter ran inside, after the arguments had been boxed.
public interface ILogLevelTag
{
    static abstract LogLevel Level { get; }
}

public readonly struct TraceLevel : ILogLevelTag
{
    public static LogLevel Level => LogLevel.Trace;
}

public readonly struct DebugLevel : ILogLevelTag
{
    public static LogLevel Level => LogLevel.Debug;
}

public readonly struct InformationLevel : ILogLevelTag
{
    public static LogLevel Level => LogLevel.Information;
}

public readonly struct WarningLevel : ILogLevelTag
{
    public static LogLevel Level => LogLevel.Warning;
}

public readonly struct ErrorLevel : ILogLevelTag
{
    public static LogLevel Level => LogLevel.Error;
}

public readonly struct CriticalLevel : ILogLevelTag
{
    public static LogLevel Level => LogLevel.Critical;
}

/// <see cref="LogMessage"/> for a level named at compile time. One handler for all six levels,
/// so the forwarding below is written once rather than per level.
[InterpolatedStringHandler]
public ref struct LogMessage<TLevel>
    where TLevel : struct, ILogLevelTag
{
    private LogText m_text;

    public LogMessage(int literalLength, int formattedCount, ILogger logger, out bool shouldAppend)
    {
        shouldAppend = logger is not null && logger.IsEnabled(TLevel.Level);
        m_text = new LogText(literalLength, formattedCount, shouldAppend);
    }

    public readonly bool Enabled => m_text.Enabled;

    public readonly ReadOnlySpan<char> Written => m_text.Written;

    public void AppendLiteral(string? value) => m_text.AppendLiteral(value);

    public void AppendFormatted(string? value) => m_text.AppendFormatted(value);

    public void AppendFormatted(ReadOnlySpan<char> value) => m_text.AppendFormatted(value);

    public void AppendFormatted<T>(T value) => m_text.AppendFormatted(value);

    public void AppendFormatted<T>(T value, string? format) => m_text.AppendFormatted(value, format);

    public void AppendFormatted<T>(T value, int alignment, string? format = null) =>
        m_text.AppendFormatted(value, alignment, format);

    public void Dispose() => m_text.Dispose();
}
