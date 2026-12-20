using System;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Projects.Tests;

/// Where an Android build's tools are: the SDK the editor's preferences name, else ANDROID_HOME, and
/// the NDK.
public sealed class AndroidToolsTests
{
    [Fact]
    public void TheSdkIsThePreferencesElseTheVariables()
    {
        using ScopedVariable home = new ScopedVariable(AndroidTools.SdkVariable, "/opt/sdk");
        Assert.Equal("/opt/sdk", AndroidTools.SdkFolder(null));
        Assert.Equal("/opt/sdk", AndroidTools.SdkFolder(new EditorExportSettings()));
        Assert.Equal("/mine", AndroidTools.SdkFolder(new EditorExportSettings
        {
            AndroidSdk = "/mine",
        }));
    }

    /// The NDK: the one ANDROID_NDK_HOME names, else the newest under the SDK's ndk/ by version
    /// (30 over 9, which a sort by name would put first), skipping a folder that is not one.
    [Fact]
    public void TheNdkIsTheNamedOneElseTheNewestUnderTheSdk()
    {
        string sdk = CorePath.Join(FileSystem.CurrentDirectory, "scratch_android_ndk_sdk");
        _ = FileSystem.RemoveDirectoryRecursive(sdk);
        try
        {
            FakeNdk(sdk, "9.0.1");
            FakeNdk(sdk, "30.0.1");
            Assert.True(FileSystem.CreateDirectory(CorePath.Join(sdk, "ndk/31.0.0")));
            using ScopedVariable none = new ScopedVariable(AndroidTools.NdkVariable, string.Empty);
            Assert.True(AndroidTools.FindNdk(sdk, out string ndk));
            Assert.Equal(CorePath.Join(sdk, "ndk/30.0.1"), ndk);

            string named = CorePath.Join(sdk, "ndk/9.0.1");
            using (ScopedVariable given = new ScopedVariable(AndroidTools.NdkVariable, named))
            {
                Assert.True(AndroidTools.FindNdk(sdk, out ndk));
                Assert.Equal(named, ndk);
            }

            Assert.False(AndroidTools.FindNdk(CorePath.Join(sdk, "missing"), out _));
            Assert.False(AndroidTools.FindNdk(string.Empty, out _));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(sdk);
        }
    }

    private static void FakeNdk(string sdk, string version) =>
        Assert.True(FileSystem.CreateDirectory(
            CorePath.Join(sdk, "ndk/" + version + "/toolchains/llvm/prebuilt")));

    private sealed class ScopedVariable : IDisposable
    {
        private readonly string m_name;
        private readonly string? m_was;

        public ScopedVariable(string name, string value)
        {
            m_name = name;
            m_was = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        public void Dispose() => Environment.SetEnvironmentVariable(m_name, m_was);
    }
}
