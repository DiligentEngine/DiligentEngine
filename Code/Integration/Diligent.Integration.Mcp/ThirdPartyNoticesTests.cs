using System;
using System.Diagnostics;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Integration.Mcp;

/// The committed third-party notices (Dependencies/THIRD-PARTY-NOTICES.txt) are what the licence
/// files beside the dependencies assemble to now: a licence added, updated or removed without
/// running Code/Tools/third-party-notices.py fails a test run, not only a later check.
public class ThirdPartyNoticesTests
{
    [Fact]
    public void TheCommittedNoticesAreCurrent()
    {
        // LINUX ONLY, as the Beef's was: the check runs python3 from the path, which the build
        // machines have there.
        if (!OperatingSystem.IsLinux())
        {
            Assert.Skip("the notices check runs on Linux");
            return;
        }

        string dataRoot = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, dataRoot);
        string repo = Diligent.Core.IO.Path.Parent(dataRoot.TrimEnd('/')).ToString();
        string script = Diligent.Core.IO.Path.Join(repo, "Code/Tools/third-party-notices.py");
        Assert.True(FileExists(script), script);

        using Process? run = Process.Start(new ProcessStartInfo("/usr/bin/env")
        {
            ArgumentList = { "python3", script, "--check" },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        });

        Assert.NotNull(run);
        string output = run!.StandardOutput.ReadToEnd() + run.StandardError.ReadToEnd();
        run.WaitForExit();
        Assert.True(run.ExitCode == 0, output);
    }
}
