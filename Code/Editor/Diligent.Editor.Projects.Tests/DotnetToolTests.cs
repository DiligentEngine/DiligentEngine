using System;
using System.Collections.Generic;
using Diligent.Editor.Project;
using Xunit;

namespace Diligent.Editor.Projects.Tests;

/// The dotnet tool's answers as it prints them: the SDKs, the workloads and the package sources.
public sealed class DotnetToolTests
{
    [Fact]
    public void TheSdksAreReadAndOneOfTheMajorVersionBuildsForIt()
    {
        List<Version> sdks = [];
        DotnetTool.ParseSdks("""
            10.0.115 [/snap/dotnet-sdk-100/42/usr/lib/dotnet/sdk]
            11.0.100-rc.2.25502.107 [/home/me/.dotnet/sdk]

            """, sdks);
        Assert.Equal([new Version(10, 0, 115), new Version(11, 0, 100)], sdks);
        Assert.True(DotnetTool.HasSdkFor(sdks, "11.0"));
        Assert.True(DotnetTool.HasSdkFor(sdks, "10.0"));
        Assert.False(DotnetTool.HasSdkFor(sdks, "12.0"));
        Assert.True(DotnetTool.HasSdkFor(sdks, string.Empty));

        DotnetTool.ParseSdks(string.Empty, sdks);
        Assert.Empty(sdks);
        Assert.False(DotnetTool.HasSdkFor(sdks, string.Empty));
    }

    [Fact]
    public void TheWorkloadsAreTheIdsUnderTheRule()
    {
        List<string> workloads = [];
        DotnetTool.ParseWorkloads("""

            Workload version: 11.0.101.2

            Installed Workload Id      Manifest Version       Installation Source
            ---------------------------------------------------------------------
            android                    37.2.65/11.0.100       SDK 11.0.100
            wasm-tools                 11.0.101/11.0.100      SDK 11.0.100

            Use `dotnet workload search` to find additional workloads to install.
            """, workloads);
        Assert.Equal(["android", "wasm-tools"], workloads);

        DotnetTool.ParseWorkloads("""
            Installed Workload Id      Manifest Version       Installation Source
            ---------------------------------------------------------------------

            Use `dotnet workload search` to find additional workloads to install.
            """, workloads);
        Assert.Empty(workloads);
    }

    [Fact]
    public void TheSourcesAreEachNameWithItsUrlAndWhetherItIsOn()
    {
        List<NugetSource> sources = [];
        DotnetTool.ParseSources("""
            Registered Sources:
              1.  nuget.org [Enabled]
                  https://api.nuget.org/v3/index.json
              2.  Diligent Local [Disabled]
                  /home/me/Dev/DiligentEngine/Bin/packages
              3.  DiligentEngine [Enabled]
                  https://nuget.pkg.github.com/DiligentEngine/index.json
            """, sources);
        Assert.Equal(3, sources.Count);
        Assert.Equal("nuget.org", sources[0].Name);
        Assert.Equal("https://api.nuget.org/v3/index.json", sources[0].Url);
        Assert.True(sources[0].Enabled);
        Assert.Equal("Diligent Local", sources[1].Name);
        Assert.Equal("/home/me/Dev/DiligentEngine/Bin/packages", sources[1].Url);
        Assert.False(sources[1].Enabled);
        Assert.Equal(DotnetTool.GitHubFeed("DiligentEngine"), sources[2].Url);

        DotnetTool.ParseSources("No sources found.", sources);
        Assert.Empty(sources);
    }
}
