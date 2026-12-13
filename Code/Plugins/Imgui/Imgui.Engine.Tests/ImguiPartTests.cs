using Diligent.Runtime;
using Xunit;

namespace Imgui.Tests;

/// The package's manifest, which the part carries compiled in.
///
/// ADDED BY THE PORT: the Beef had no case over the manifest, and the port's own manifest type
/// has a different stable id from the Beef's, so a manifest brought over unchanged did not read
/// and a host refused the plugin before any part of it ran. One case over the shipped file is
/// what tells the id apart from a working one.
public class ImguiPartTests
{
    [Fact]
    public void ThePackagesManifestReadsAndNamesItsParts()
    {
        PluginManifest manifest = new PluginManifest();
        Assert.True(PluginManifest.Read(new ImguiEnginePart().ManifestXml, manifest).IsOk);
        Assert.Equal(ImguiEnginePart.PluginIdentifier, manifest.Id);
        Assert.NotEmpty(manifest.Parts);
    }
}
