using System;

namespace Diligent.RHI;

/// Where the device tables report a misuse they find (a stale handle used). Standard error by
/// default; a sink takes the lines instead, which is how a test reads them.
public static class RhiLog
{
    private static Action<string>? s_sink;

    /// Routes lines to sink; null goes back to standard error. The Beef said the caller owns the
    /// delegate and keeps it alive, which the collector does here.
    public static void SetSink(Action<string>? sink) => s_sink = sink;

    public static void Error(string line)
    {
        Action<string>? sink = s_sink;
        if (sink is not null)
        {
            sink(line);
        }
        else
        {
            Console.Error.WriteLine(line);
        }
    }
}
