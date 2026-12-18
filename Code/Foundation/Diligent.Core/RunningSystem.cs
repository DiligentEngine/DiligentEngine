using System;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// Which operating system the program runs on, where the framework's own answer is not enough.
///
/// A player compiled ahead of time for Android is built for linux-bionic: its runtime is Linux's,
/// so OperatingSystem.IsAndroid() answers false and IsLinux() true on the phone. The engine asks
/// here instead, which knows that build by its runtime identifier.
public static class RunningSystem
{
    /// Android, under the Android runtime or a linux-bionic build.
    public static bool IsAndroid { get; } = OperatingSystem.IsAndroid()
        || RuntimeInformation.RuntimeIdentifier.StartsWith("linux-bionic", StringComparison.Ordinal);

    /// Linux, not counting Android.
    public static bool IsLinux { get; } = OperatingSystem.IsLinux() && !IsAndroid;
}
