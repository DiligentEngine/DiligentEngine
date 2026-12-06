using System;
using System.Globalization;

namespace Diligent.RHI.Validation;

/// Where the validation layer reports what it found.
///
/// A CALLBACK rather than a return value, because the layer sits transparently between a caller
/// and a backend: it must not change what a call returns, and the caller could not act on the
/// reason anyway. It is process global for the same reason the logger and the profiler are: a
/// diagnostic channel that every layer writes to and nobody threads.
///
/// The callback is also what makes the rules testable. A test installs one, drives the misuse, and
/// asserts on what was reported.
public static class ValidationLog
{
    private static ValidationCallback? s_callback;
    private static ValidationSeverity s_minimumSeverity = ValidationSeverity.Warning;

    /// Below this, messages are dropped. Warning by default, so Info costs nothing until somebody
    /// asks for it.
    public static ValidationSeverity MinimumSeverity => s_minimumSeverity;

    /// Routes messages somewhere. The Beef made the caller keep the delegate alive; here it is
    /// held, so installing one is enough. Null goes back to the default.
    public static void SetCallback(ValidationCallback? callback) => s_callback = callback;

    public static void SetMinimumSeverity(ValidationSeverity severity) =>
        s_minimumSeverity = severity;

    public static void Error(string message) => Write(ValidationSeverity.Error, message);

    public static void Warn(string message) => Write(ValidationSeverity.Warning, message);

    public static void Info(string message) => Write(ValidationSeverity.Info, message);

    private static void Write(ValidationSeverity severity, string message)
    {
        if (severity < s_minimumSeverity)
        {
            return;
        }

        ValidationCallback? callback = s_callback;
        if (callback != null)
        {
            callback(severity, message);
            return;
        }

        string prefix = severity switch
        {
            ValidationSeverity.Error => "[Diligent.RHI ERROR] ",
            ValidationSeverity.Warning => "[Diligent.RHI WARN] ",
            _ => "[Diligent.RHI INFO] ",
        };
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{prefix}{message}"));
    }
}
