using System;
using System.IO;
using Xunit;

namespace Diligent.RHI.Tests;

/// The RHI's log by level: an error to standard error, anything else to standard output, since a
/// log that files every standard error line as an error (a phone's) would read a backend's
/// announcement as a fault.
///
/// The console is process-wide, so the class runs alone.
[Collection("RhiLogConsole")]
public class RhiLogTests
{
    [Fact]
    public void AnAnnouncementGoesToStandardOutputAndAnErrorToStandardError()
    {
        TextWriter oldOut = Console.Out;
        TextWriter oldError = Console.Error;
        using StringWriter output = new StringWriter();
        using StringWriter error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);
        try
        {
            RhiLog.Information("rhi-log-test: validation layers: DISABLED");
            RhiLog.Warning("rhi-log-test: a layer is missing");
            RhiLog.Error("rhi-log-test: no surface");
        }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldError);
        }

        string written = output.ToString();
        string failed = error.ToString();
        Assert.Contains("rhi-log-test: validation layers: DISABLED", written, StringComparison.Ordinal);
        Assert.Contains("rhi-log-test: a layer is missing", written, StringComparison.Ordinal);
        Assert.DoesNotContain("rhi-log-test: no surface", written, StringComparison.Ordinal);
        Assert.Contains("rhi-log-test: no surface", failed, StringComparison.Ordinal);
        Assert.DoesNotContain("DISABLED", failed, StringComparison.Ordinal);
    }
}
