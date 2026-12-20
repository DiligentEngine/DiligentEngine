using System;
using System.Collections.Generic;
using System.Globalization;

namespace Diligent.Editor.Project;

/// A package source `dotnet nuget list source` names.
public sealed class NugetSource
{
    public string Name = string.Empty;

    /// Its URL, or a folder for a local feed.
    public string Url = string.Empty;

    public bool Enabled;
}

/// What the dotnet tool says about this machine, read from its output: the SDKs installed, the
/// workloads, the package sources. Setup runs the tool and reads its answers here, so what it
/// shows is what a build would see.
public static class DotnetTool
{
    /// The tool, as a build runs it: the one on the PATH.
    public const string Executable = "dotnet";

    /// The GitHub Packages feed of `owner` (the organisation the releases are under).
    public static string GitHubFeed(string owner) =>
        string.Create(CultureInfo.InvariantCulture,
            $"https://nuget.pkg.github.com/{owner}/index.json");

    /// `dotnet --list-sdks`: one "11.0.101 [/path/sdk]" per line, into `outSdks`. A version with a
    /// prerelease part ("11.0.100-rc.2.25502.107") counts by its numbers.
    public static void ParseSdks(string output, List<Version> outSdks)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(outSdks);
        outSdks.Clear();
        foreach (string line in output.Split('\n'))
        {
            string text = line.Trim();
            int space = text.IndexOf(' ', StringComparison.Ordinal);
            string first = (space < 0) ? text : text[..space];
            int dash = first.IndexOf('-', StringComparison.Ordinal);
            if (dash >= 0)
            {
                first = first[..dash];
            }

            if (Version.TryParse(first, out Version? version))
            {
                outSdks.Add(version);
            }
        }
    }

    /// Whether `sdks` has one that builds for .NET `dotnet` ("11.0"): an SDK of that major
    /// version. An empty `dotnet` asks for any.
    public static bool HasSdkFor(IReadOnlyList<Version> sdks, string dotnet)
    {
        ArgumentNullException.ThrowIfNull(sdks);
        ArgumentNullException.ThrowIfNull(dotnet);
        if (dotnet.Length == 0)
        {
            return sdks.Count != 0;
        }

        if (!Version.TryParse(dotnet, out Version? wanted))
        {
            return false;
        }

        foreach (Version sdk in sdks)
        {
            if (sdk.Major == wanted.Major)
            {
                return true;
            }
        }

        return false;
    }

    /// `dotnet workload list`: the ids in the table under its dashed rule, into `outWorkloads`.
    public static void ParseWorkloads(string output, List<string> outWorkloads)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(outWorkloads);
        outWorkloads.Clear();
        bool table = false;
        foreach (string line in output.Split('\n'))
        {
            string text = line.Trim();
            if (text.StartsWith("----", StringComparison.Ordinal))
            {
                table = true;
                continue;
            }

            if (!table)
            {
                continue;
            }

            if (text.Length == 0)
            {
                break;
            }

            int space = text.IndexOf(' ', StringComparison.Ordinal);
            outWorkloads.Add((space < 0) ? text : text[..space]);
        }
    }

    /// `dotnet nuget list source`: each "  1.  name [Enabled]" with its URL on the line after,
    /// into `outSources`.
    public static void ParseSources(string output, List<NugetSource> outSources)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(outSources);
        outSources.Clear();
        NugetSource? named = null;
        foreach (string line in output.Split('\n'))
        {
            string text = line.Trim();
            if (named != null)
            {
                named.Url = text;
                outSources.Add(named);
                named = null;
                continue;
            }

            int dot = text.IndexOf(". ", StringComparison.Ordinal);
            int open = text.LastIndexOf(" [", StringComparison.Ordinal);
            if ((dot <= 0) || (open <= dot) || !text.EndsWith(']')
                || !int.TryParse(text.AsSpan(0, dot), NumberStyles.None,
                    CultureInfo.InvariantCulture, out _))
            {
                continue;
            }

            named = new NugetSource
            {
                Name = text[(dot + 2)..open].Trim(),
                Enabled = text[(open + 2)..^1] == "Enabled",
            };
        }
    }
}
