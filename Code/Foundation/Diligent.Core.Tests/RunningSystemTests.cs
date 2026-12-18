using System;
using System.Runtime.InteropServices;
using Xunit;

namespace Diligent.Core.Tests;

/// RunningSystem's answers, from where the suite runs.
public class RunningSystemTests
{
    [Fact]
    public void AndroidIsTheAndroidRuntimeOrALinuxBionicBuild()
    {
        bool bionic = RuntimeInformation.RuntimeIdentifier.StartsWith("linux-bionic", StringComparison.Ordinal);

        Assert.Equal(OperatingSystem.IsAndroid() || bionic, RunningSystem.IsAndroid);
    }

    [Fact]
    public void LinuxLeavesAndroidOut()
    {
        Assert.Equal(OperatingSystem.IsLinux() && !RunningSystem.IsAndroid, RunningSystem.IsLinux);
        Assert.False(RunningSystem.IsLinux && RunningSystem.IsAndroid);
    }
}
