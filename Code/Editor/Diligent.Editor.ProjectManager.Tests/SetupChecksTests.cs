using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;

using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.ProjectManager.Tests;

/// Setup's lines from what a stand-in dotnet answers and what a scratch machine holds: the SDK
/// against the .NET the listed editors build for, the web's workload, the Android SDK and NDK the
/// editor's preferences name, the package feeds and a stored token; and storing a token, which
/// adds the feed or updates it.
public sealed class SetupChecksTests
{
    private const string Sdk10 = "10.0.115 [/usr/lib/dotnet/sdk]\n";

    private const string Sdk11 = "10.0.115 [/usr/lib/dotnet/sdk]\n11.0.101 [/home/me/.dotnet/sdk]\n";

    private const string NoWorkloads = """
        Installed Workload Id      Manifest Version       Installation Source
        ---------------------------------------------------------------------

        Use `dotnet workload search` to find additional workloads to install.
        """;

    private const string WasmTools = """
        Installed Workload Id      Manifest Version       Installation Source
        ---------------------------------------------------------------------
        wasm-tools                 11.0.101/11.0.100      SDK 11.0.100

        """;

    private const string GitHubListed = """
        Registered Sources:
          1.  nuget.org [Enabled]
              https://api.nuget.org/v3/index.json
          2.  DiligentEngine [Enabled]
              https://nuget.pkg.github.com/DiligentEngine/index.json
        """;

    [Fact]
    public void WithoutTheSdkTheEditorsNeedTheRestWaitsAndTheAndroidSdkIsAsked()
    {
        using Bed bed = new Bed("scratch_setup_no_sdk");
        bed.Answers["--list-sdks"] = Sdk10;
        using ScopedVariable home = new ScopedVariable(AndroidTools.SdkVariable, string.Empty);
        using SetupChecks setup = bed.Make();
        Assert.Equal(SetupState.Checking, setup.Line(SetupItem.Dotnet).State);
        Bed.Run(setup);

        SetupLine dotnet = setup.Line(SetupItem.Dotnet);
        Assert.Equal(SetupState.Missing, dotnet.State);
        Assert.Contains(".NET 11.0", dotnet.Detail, StringComparison.Ordinal);
        Assert.Contains("SDK 10.0.115", dotnet.Detail, StringComparison.Ordinal);
        Assert.Contains("dotnet/11.0", dotnet.Advice, StringComparison.Ordinal);
        Assert.Equal(SetupState.Missing, setup.Line(SetupItem.Web).State);
        Assert.StartsWith("Not checked", setup.Line(SetupItem.Web).Detail, StringComparison.Ordinal);
        Assert.Equal(SetupState.Missing, setup.Line(SetupItem.Packages).State);
        Assert.Equal(SetupState.Missing, setup.Line(SetupItem.Android).State);
        Assert.Equal("No Android SDK is named.", setup.Line(SetupItem.Android).Detail);

        // Nothing but the SDK list was asked: the rest needs the SDK.
        Assert.Equal(["--list-sdks"], bed.Asked);

        // No dotnet at all.
        bed.Answers.Remove("--list-sdks");
        Assert.True(setup.Check());
        Bed.Run(setup);
        Assert.Equal("There is no dotnet on the PATH.", setup.Line(SetupItem.Dotnet).Detail);
    }

    [Fact]
    public void WithTheSdkEachLineSaysWhatItFoundOrWhatToDo()
    {
        using Bed bed = new Bed("scratch_setup_sdk");
        bed.Answers["--list-sdks"] = Sdk11;
        bed.Answers["workload list"] = NoWorkloads;
        bed.Answers["nuget list source"] = GitHubListed;

        // The SDK the editor's preferences name, with no NDK under it.
        string sdk = CorePath.Join(bed.Root, "android");
        Assert.True(FileSystem.CreateDirectory(sdk));
        SettingsStore store = new SettingsStore();
        store.Section<EditorExportSettings>().AndroidSdk = sdk;
        Bed.WriteStore(bed.EditorSettings, store);
        using ScopedVariable ndkNone = new ScopedVariable(AndroidTools.NdkVariable, string.Empty);

        using SetupChecks setup = bed.Make();
        Bed.Run(setup);
        Assert.Equal(SetupState.Ready, setup.Line(SetupItem.Dotnet).State);
        Assert.Contains("11.0.101", setup.Line(SetupItem.Dotnet).Detail, StringComparison.Ordinal);
        SetupLine web = setup.Line(SetupItem.Web);
        Assert.Equal(SetupState.Missing, web.State);
        Assert.Equal("dotnet workload install wasm-tools", web.Command);
        SetupLine android = setup.Line(SetupItem.Android);
        Assert.Equal(SetupState.Missing, android.State);
        Assert.Contains("no NDK", android.Detail, StringComparison.Ordinal);
        SetupLine packages = setup.Line(SetupItem.Packages);
        Assert.Equal(SetupState.Missing, packages.State);
        Assert.Contains("no token", packages.Detail, StringComparison.Ordinal);

        // The workload, an NDK and a token stored: every line is ready.
        bed.Answers["workload list"] = WasmTools;
        Assert.True(FileSystem.CreateDirectory(
            CorePath.Join(sdk, "ndk/29.0.1/toolchains/llvm/prebuilt")));
        Assert.True(FileSystem.WriteFile(bed.NugetConfig, Encoding.UTF8.GetBytes("""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSourceCredentials>
                <DiligentEngine>
                  <add key="Username" value="me" />
                  <add key="ClearTextPassword" value="not-shown" />
                </DiligentEngine>
              </packageSourceCredentials>
            </configuration>
            """)).IsOk);
        Assert.True(setup.Check());
        Bed.Run(setup);
        foreach (SetupLine line in setup.Lines)
        {
            Assert.True(line.State == SetupState.Ready, line.Title + ": " + line.Detail);
        }

        Assert.Contains("with a token", setup.Line(SetupItem.Packages).Detail,
            StringComparison.Ordinal);
        Assert.DoesNotContain("not-shown", setup.Line(SetupItem.Packages).Detail,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ALocalFolderFeedIsEnoughAndIsAddedByName()
    {
        using Bed bed = new Bed("scratch_setup_local");
        string feed = CorePath.Join(bed.Root, "packages");
        Assert.True(FileSystem.CreateDirectory(feed));
        bed.Answers["--list-sdks"] = Sdk11;
        bed.Answers["workload list"] = WasmTools;
        bed.Answers["nuget list source"] = "Registered Sources:\n  1.  DiligentLocal [Enabled]\n      "
            + feed + "\n";
        using SetupChecks setup = bed.Make();
        Bed.Run(setup);
        Assert.Equal(SetupState.Ready, setup.Line(SetupItem.Packages).State);
        Assert.Contains(feed, setup.Line(SetupItem.Packages).Detail, StringComparison.Ordinal);

        Assert.False(setup.AddLocalFeed(CorePath.Join(bed.Root, "nowhere"), out string why));
        Assert.Equal("that folder is not there", why);
        Assert.True(setup.AddLocalFeed(feed, out _));
        Bed.Run(setup);
        Assert.Contains("nuget add source " + feed + " --name DiligentLocal", bed.Asked);
        Assert.False(setup.MessageIsProblem);
    }

    [Fact]
    public void AStoredTokenAddsTheFeedOrUpdatesItAndIsNeverShown()
    {
        using Bed bed = new Bed("scratch_setup_token");
        bed.Answers["--list-sdks"] = Sdk11;
        bed.Answers["nuget list source"] = "Registered Sources:\n  1.  nuget.org [Enabled]\n      https://api.nuget.org/v3/index.json\n";
        using SetupChecks setup = bed.Make();
        Bed.Run(setup);

        Assert.False(setup.SaveGitHubToken("me", " ", out string why));
        Assert.Contains("token", why, StringComparison.Ordinal);
        Assert.True(setup.SaveGitHubToken("me", "ghp_secret", out _));
        Bed.Run(setup);
        Assert.Contains("nuget add source https://nuget.pkg.github.com/DiligentEngine/index.json --name DiligentEngine --username me --password ghp_secret --store-password-in-clear-text",
            bed.Asked);
        Assert.False(setup.MessageIsProblem);
        Assert.DoesNotContain("ghp_secret", setup.Message, StringComparison.Ordinal);

        // Listed now: updated in place. A failure says the tool's last line, without the token.
        bed.Answers["nuget list source"] = GitHubListed;
        bed.Failing = "nuget update source";
        Assert.True(setup.SaveGitHubToken("me", "ghp_other", out _));
        Bed.Run(setup);
        Assert.Contains("nuget update source DiligentEngine --source https://nuget.pkg.github.com/DiligentEngine/index.json --username me --password ghp_other --store-password-in-clear-text",
            bed.Asked);
        Assert.True(setup.MessageIsProblem);
        Assert.Equal("That did not work: error: the source could not be updated", setup.Message);
    }

    /// A scratch folder, a registry listing one editor that builds for .NET 11.0, and a stand-in
    /// dotnet answering by its arguments (none: not on the PATH).
    private sealed class Bed : IDisposable
    {
        public Bed(string name)
        {
            EditorProjectsSerializables.Register();
            Root = CorePath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Root);
            Assert.True(FileSystem.CreateDirectory(Root));
            EditorSettings = CorePath.Join(Root, "editor.settings.xml");
            NugetConfig = CorePath.Join(Root, "NuGet.Config");

            string editor = CorePath.Join(Root, "Editor");
            Assert.True(FileSystem.CreateDirectory(editor));
            Assert.True(FileSystem.WriteFile(CorePath.Join(editor, EditorInfo.InfoFile),
                """{"version": "0.1.0", "dotnet": "11.0"}"""u8).IsOk);
            Assert.True(FileSystem.WriteFile(CorePath.Join(editor, EditorInfo.ExecutableFile),
                "#!/bin/sh\n"u8).IsOk);
            Registry = new EditorRegistry(CorePath.Join(Root, EditorRegistry.FileName));
            Assert.True(Registry.Register(editor).IsOk);
        }

        public string Root { get; }

        public string EditorSettings { get; }

        public string NugetConfig { get; }

        public EditorRegistry Registry { get; }

        /// Output by the arguments joined with spaces.
        public Dictionary<string, string> Answers { get; } = [];

        /// Arguments starting so exit 1.
        public string Failing { get; set; } = "never";

        public List<string> Asked { get; } = [];

        public SetupChecks Make() => new SetupChecks(new SetupChecksConfig
        {
            Run = Answer,
            Registry = Registry,
            EditorSettingsPath = EditorSettings,
            NugetConfigPath = NugetConfig,
            FeedOwner = "DiligentEngine",
            PasswordsEncrypted = false,
        });

        /// Checks, then ticks until what it started has ended.
        public static void Run(SetupChecks setup)
        {
            _ = setup.Check();
            for (int i = 0; (i < 2000) && (setup.Busy || !setup.Checked); i++)
            {
                setup.Tick();
                Thread.Sleep(1);
            }

            setup.Tick();
            Assert.False(setup.Busy);
        }

        public static void WriteStore(string path, SettingsStore store)
        {
            Diligent.Core.IO.MemoryStream buffer = new Diligent.Core.IO.MemoryStream();
            Assert.True(store.Save(buffer, XmlSerializerFactory()).IsOk);
            Assert.True(FileSystem.WriteFile(path, buffer.Bytes).IsOk);
        }

        public void Dispose() => _ = FileSystem.RemoveDirectoryRecursive(Root);

        private void Answer(string executable, IReadOnlyList<string> arguments,
            ProcessResult outResult)
        {
            Assert.Equal(DotnetTool.Executable, executable);
            string asked = string.Join(' ', arguments);
            lock (Asked)
            {
                Asked.Add(asked);
            }

            if (asked.StartsWith(Failing, StringComparison.Ordinal))
            {
                outResult.ExitCode = 1;
                outResult.Output = "Updating...\nerror: the source could not be updated\n";
                return;
            }

            if (asked.StartsWith("nuget add", StringComparison.Ordinal)
                || asked.StartsWith("nuget update", StringComparison.Ordinal))
            {
                outResult.ExitCode = 0;
                return;
            }

            if (Answers.TryGetValue(asked, out string? output))
            {
                outResult.ExitCode = 0;
                outResult.Output = output;
            }
        }
    }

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
