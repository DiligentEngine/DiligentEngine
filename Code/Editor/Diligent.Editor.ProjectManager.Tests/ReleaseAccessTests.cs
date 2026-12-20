using Diligent.Core.IO;
using Diligent.Engine.Project;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.ProjectManager.Tests;

/// Where the manager reads a release file: the release's own URL, a base URL --release-files
/// names, or a folder it names served on loopback.
public sealed class ReleaseAccessTests
{
    [Fact]
    public void WithNothingNamedAFileIsTheReleasesOwn()
    {
        using ReleaseAccess access = new ReleaseAccess(string.Empty);
        Assert.False(access.Overridden);
        Assert.Equal(EngineVersion.ReleaseDownloadUrl("samples.json"), access.FileUrl("samples.json"));
    }

    [Fact]
    public void ABaseUrlTakesTheFileAfterItsLastSlash()
    {
        using ReleaseAccess access = new ReleaseAccess("https://files.example/release/");
        Assert.True(access.Overridden);
        Assert.Equal("https://files.example/release/samples.json", access.FileUrl("samples.json"));
    }

    [Fact]
    public void AFolderIsServedOnLoopback()
    {
        string folder = CorePath.Join(FileSystem.CurrentDirectory, "scratch_release_access");
        _ = FileSystem.RemoveDirectoryRecursive(folder);
        Assert.True(FileSystem.CreateDirectory(folder));

        using ReleaseAccess access = new ReleaseAccess(folder);
        string url = access.FileUrl("samples.json");
        Assert.StartsWith("http://127.0.0.1:", url, System.StringComparison.Ordinal);
        Assert.EndsWith("/samples.json", url, System.StringComparison.Ordinal);

        // The same server answers the next file.
        string next = access.FileUrl("Sky.zip");
        Assert.Equal(url.Replace("samples.json", "Sky.zip", System.StringComparison.Ordinal), next);
    }
}
