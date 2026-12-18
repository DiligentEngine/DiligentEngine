using System;

namespace Diligent.RHI;

/// Where the RHI reports what it finds: a misuse the device tables catch (a stale handle used), a
/// backend's state as it starts. An error goes to standard error, anything else to standard output,
/// since a log that files every standard error line as an error (a phone's) would read a backend's
/// announcement as a fault. A sink takes every line instead, which is how a test reads them.
public static class RhiLog
{
    private static Action<string>? s_sink;

    /// Routes lines to sink; null goes back to the console. The Beef said the caller owns the
    /// delegate and keeps it alive, which the collector does here.
    public static void SetSink(Action<string>? sink) => s_sink = sink;

    public static void Error(string line) => Write(true, line);

    public static void Warning(string line) => Write(false, line);

    public static void Information(string line) => Write(false, line);

    private static void Write(bool error, string line)
    {
        Action<string>? sink = s_sink;
        if (sink is not null)
        {
            sink(line);
        }
        else if (error)
        {
            Console.Error.WriteLine(line);
        }
        else
        {
            Console.Out.WriteLine(line);
        }
    }
}
