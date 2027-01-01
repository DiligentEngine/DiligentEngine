using System;
using Diligent.Behavior.Pipeline;
using Xunit;

using FileSystem = Diligent.Core.IO.FileSystem;
using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// The player an export generates: its project links the startup and the parts and keeps the
/// parts through trimming, and its Main registers the game's classes and loads the parts by name
/// only where a module does not initialize itself.
public sealed class PlayerProjectTests
{
    /// A library a part references, however deep, is a trimming root as the part is: a game's own
    /// code read by reflection would otherwise lose its members in a NativeAOT player without a
    /// word. An engine project, as a checkout's build references it, trims as a package would.
    /// Built for real, the roots reported back by a warning the build prints.
    [Fact]
    public void EveryProjectAPartReferencesIsARootButTheEnginesOwn()
    {
        string root = IoPath.Join(FileSystem.CurrentDirectory, "scratch_player_roots");
        _ = FileSystem.RemoveDirectoryRecursive(root);
        try
        {
            // Nothing of the checkout's own build settings above the scratch folder.
            Write(root, "Directory.Build.props", "<Project />");
            Write(root, "Directory.Build.targets", "<Project />");
            Library(root, "engine/Code/Eng", "Eng", string.Empty);
            Library(root, "game/Core", "Core", "../../engine/Code/Eng/Eng.csproj");
            Library(root, "game/Part", "Part", "../Core/Core.csproj");
            Write(root, "game/Player/P.cs", "class P { static void Main() { } }\n");
            Write(root, "game/Player/Player.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n"
                + "  <PropertyGroup>\n"
                + "    <TargetFramework>net11.0</TargetFramework>\n"
                + "    <OutputType>Exe</OutputType>\n"
                + "    <DiligentRoot>../../engine</DiligentRoot>\n"
                + "  </PropertyGroup>\n"
                + "  <ItemGroup><ProjectReference Include=\"../Part/Part.csproj\" /></ItemGroup>\n"
                + PlayerProject.RootProjectReferencesTarget
                + "  <Target Name=\"SayRoots\" AfterTargets=\"RootProjectReferences\">\n"
                + "    <Warning Code=\"ROOTS1\" Text=\"@(TrimmerRootAssembly)\" />\n"
                + "  </Target>\n"
                + "</Project>\n");

            BehaviorBuildResult built = BehaviorProjectBuilder.Build(
                IoPath.Join(root, "game/Player/Player.csproj"),
                cancel: TestContext.Current.CancellationToken);
            Assert.True(built.Succeeded, built.Output);
            BehaviorBuildDiagnostic? said = null;
            foreach (BehaviorBuildDiagnostic diagnostic in built.Diagnostics)
            {
                said = (diagnostic.Code == "ROOTS1") ? diagnostic : said;
            }

            Assert.NotNull(said);
            string[] roots = said.Message.Split(';');
            Assert.Contains("Part", roots);
            Assert.Contains("Core", roots);
            Assert.DoesNotContain("Eng", roots);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    private static void Library(string root, string folder, string name, string reference)
    {
        Write(root, $"{folder}/{name}.cs", $"namespace {name}; public class Kind {{ }}\n");
        Write(root, $"{folder}/{name}.csproj",
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n"
            + "  <PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup>\n"
            + (reference.Length == 0
                ? string.Empty
                : $"  <ItemGroup><ProjectReference Include=\"{reference}\" /></ItemGroup>\n")
            + "</Project>\n");
    }

    private static void Write(string root, string path, string text)
    {
        string full = IoPath.Join(root, path);
        _ = FileSystem.CreateDirectory(IoPath.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, text);
    }

    [Fact]
    public void TheProjectNamesTheEngineByPackageAndTheGameByPathAndKeepsThePartsThroughTrimming()
    {
        string text = PlayerProject.ProjectText("Lantern", ["Terrain.Engine"],
            ["/game/Code/Lantern/Lantern.Engine/Lantern.Engine.csproj"]);

        Assert.Contains("<AssemblyName>Lantern</AssemblyName>", text, StringComparison.Ordinal);

        // The engine at the version the project pins; inside a checkout the project's own
        // settings make these the checkout's projects.
        Assert.Contains(
            "<PackageReference Include=\"Diligent.Player.DesktopMain\" Version=\"$(DiligentVersion)\" />",
            text, StringComparison.Ordinal);
        Assert.Contains(
            "<PackageReference Include=\"Terrain.Engine\" Version=\"$(DiligentVersion)\" />", text,
            StringComparison.Ordinal);
        Assert.Contains(
            "<ProjectReference Include=\"/game/Code/Lantern/Lantern.Engine/Lantern.Engine.csproj\" />",
            text, StringComparison.Ordinal);
        Assert.DoesNotContain("<ProjectReference Include=\"/engine", text, StringComparison.Ordinal);
        Assert.Contains("<TrimmerRootAssembly Include=\"Terrain.Engine\" />", text,
            StringComparison.Ordinal);
        Assert.Contains("<TrimmerRootAssembly Include=\"Lantern.Engine\" />", text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("<TrimmerRootAssembly Include=\"Diligent.Player", text,
            StringComparison.Ordinal);

        // NativeAOT for Release, said by the project, so it never reaches a referenced project.
        Assert.Contains(
            "<PublishAot Condition=\"'$(Configuration)' == 'Release'\">true</PublishAot>", text,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlayersBuildSettingsContinueToTheProjectsAndFallBackToTheCheckout()
    {
        foreach (string text in new[] { PlayerProject.BuildPropsText, PlayerProject.BuildTargetsText })
        {
            Assert.Contains("GetPathOfFileAbove", text, StringComparison.Ordinal);
            Assert.Contains("$(MSBuildThisFileDirectory)..", text, StringComparison.Ordinal);
        }

        Assert.Contains("'Code/DiligentEngine.slnx'", PlayerProject.BuildPropsText,
            StringComparison.Ordinal);

        // Imported once: not again when the project's own targets brought it.
        Assert.Contains("'$(_DiligentSourceRoot)' == ''", PlayerProject.BuildTargetsText,
            StringComparison.Ordinal);
        Assert.Contains("pins no engine version", PlayerProject.BuildTargetsText,
            StringComparison.Ordinal);
    }

    [Fact]
    public void MainLoadsAPackagedPartByItsWholeName()
    {
        string text = PlayerProject.ProgramText("Startup.Run", ["Terrain.Engine"], []);

        Assert.Contains("System.Reflection.Assembly.Load(\"Terrain.Engine\")", text,
            StringComparison.Ordinal);
    }

    [Fact]
    public void MainRegistersTheGamesClassesAndLoadsThePartsOnlyUnderTheJit()
    {
        string text = PlayerProject.ProgramText("Startup.Run",
            ["/game/Code/Lantern/Lantern.Engine/Lantern.Engine.csproj"],
            [new PlayerBehaviorClass("Turret"), new PlayerBehaviorClass("Lantern.Doors+Gate")]);

        Assert.Contains("if (System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported)",
            text, StringComparison.Ordinal);
        Assert.Contains("System.Reflection.Assembly.Load(\"Lantern.Engine\")", text,
            StringComparison.Ordinal);
        Assert.Contains("Register<global::Turret>(\"Turret\");", text, StringComparison.Ordinal);

        // A nested class's type name, as C# writes it, and the name it is registered by.
        Assert.Contains("Register<global::Lantern.Doors.Gate>(\"Lantern.Doors.Gate\");", text,
            StringComparison.Ordinal);
        Assert.Contains("return Startup.Run(args);", text, StringComparison.Ordinal);

        // No namespace: a game's class named after the game would collide with one.
        Assert.DoesNotContain("namespace", text, StringComparison.Ordinal);
    }

    [Fact]
    public void APlatformWithoutAPublishedPlayerHasNoRuntime()
    {
        Assert.Equal("linux-x64", PlayerProject.RuntimeIdentifier("Linux64"));
        Assert.Equal("win-x64", PlayerProject.RuntimeIdentifier("Win64"));
        Assert.Equal("browser-wasm", PlayerProject.RuntimeIdentifier("Web"));
        Assert.Equal("linux-bionic-arm64", PlayerProject.RuntimeIdentifier("Android64"));
        Assert.Equal(string.Empty, PlayerProject.RuntimeIdentifier("Switch"));

        // The web player publishes from any desktop, Android's from Linux; another desktop's needs
        // that desktop.
        Assert.True(PlayerProject.Publishes("Web"));
        Assert.True(PlayerProject.Publishes("Android64", "Linux64"));
        Assert.False(PlayerProject.Publishes("Android64", "Win64"));
        Assert.False(PlayerProject.Publishes(OperatingSystem.IsWindows() ? "Linux64" : "Win64"));
    }

    [Fact]
    public void TheAndroidProjectIsANativeLibraryWithTheAndroidPlayersBuild()
    {
        string text = PlayerProject.AndroidProjectText("Lantern", ["Terrain.Engine"],
            ["/game/Code/Lantern/Lantern.Engine/Lantern.Engine.csproj"]);

        Assert.Contains("<OutputType>Library</OutputType>", text, StringComparison.Ordinal);
        Assert.Contains("<AllowUnsafeBlocks>true</AllowUnsafeBlocks>", text,
            StringComparison.Ordinal);
        Assert.Contains(
            "<PackageReference Include=\"Diligent.Player.Android\" Version=\"$(DiligentVersion)\" />",
            text, StringComparison.Ordinal);
        Assert.Contains(
            "<Import Project=\"$(DiligentRoot)/Code/Player/Diligent.Player.Android/android/Diligent.Player.Android.props\" Condition=\"'$(DiligentFromSource)' == 'true'\" />",
            text, StringComparison.Ordinal);
        Assert.Contains(
            "<Import Project=\"$(DiligentRoot)/Code/Player/Diligent.Player.Android/android/Diligent.Player.Android.targets\" Condition=\"'$(DiligentFromSource)' == 'true'\" />",
            text, StringComparison.Ordinal);
        Assert.Contains("<TrimmerRootAssembly Include=\"Lantern.Engine\" />", text,
            StringComparison.Ordinal);
        Assert.Contains("<TrimmerRootAssembly Include=\"Terrain.Engine\" />", text,
            StringComparison.Ordinal);

        // NativeAOT and the link are the build files' to set, for the Android build alone.
        Assert.DoesNotContain("PublishAot", text, StringComparison.Ordinal);
        Assert.True(text.IndexOf(".props", StringComparison.Ordinal)
            < text.IndexOf("<PropertyGroup>", StringComparison.Ordinal));
        Assert.True(text.IndexOf(".targets", StringComparison.Ordinal)
            > text.IndexOf("</ItemGroup>", StringComparison.Ordinal));
    }

    [Fact]
    public void TheAndroidMainIsTheLibrarysNativeEntry()
    {
        string text = PlayerProject.ProgramText(PlayerProject.AndroidStartupCall,
            ["Terrain.Engine"], [new PlayerBehaviorClass("Lantern.Lamp")],
            nativeEntry: true);

        Assert.Contains("[System.Runtime.InteropServices.UnmanagedCallersOnly(EntryPoint = \"DiligentMain\")]",
            text, StringComparison.Ordinal);
        Assert.Contains("Diligent.Player.Android.AndroidPlayerMain.Enter(argc, argv, &Main);", text,
            StringComparison.Ordinal);
        Assert.Contains(
            "Diligent.Behavior.BehaviorRegistry.Shared.Register<global::Lantern.Lamp>(\"Lantern.Lamp\");",
            text, StringComparison.Ordinal);
        Assert.Contains("return Diligent.Player.Android.AndroidPlayerMain.Run(args);", text,
            StringComparison.Ordinal);

        // A desktop or web Main has no native entry.
        Assert.DoesNotContain("UnmanagedCallersOnly",
            PlayerProject.ProgramText(PlayerProject.DesktopStartupCall, [], []),
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheWebProjectIsABrowserBuildWithTheWebPlayersSettingsAndPage()
    {
        string text = PlayerProject.WebProjectText("Lantern", [],
            ["/game/Code/Lantern/Lantern.Engine/Lantern.Engine.csproj"]);

        Assert.Contains("<Project Sdk=\"Microsoft.NET.Sdk.WebAssembly\">", text,
            StringComparison.Ordinal);
        Assert.Contains(
            "<PackageReference Include=\"Diligent.Player.Web\" Version=\"$(DiligentVersion)\" />",
            text, StringComparison.Ordinal);

        // The package brings the browser settings as its build files; from the checkout's source
        // there is no package, so the project imports the same files from there.
        Assert.Contains(
            "<Import Project=\"$(DiligentRoot)/Code/Player/Diligent.Player.Web/browser/Diligent.Player.Web.props\" Condition=\"'$(DiligentFromSource)' == 'true'\" />",
            text, StringComparison.Ordinal);
        Assert.Contains(
            "<Import Project=\"$(DiligentRoot)/Code/Player/Diligent.Player.Web/browser/Diligent.Player.Web.targets\" Condition=\"'$(DiligentFromSource)' == 'true'\" />",
            text, StringComparison.Ordinal);
        Assert.Contains("<DiligentPlayerPage>true</DiligentPlayerPage>", text,
            StringComparison.Ordinal);
        Assert.Contains("<AssemblyName>Lantern</AssemblyName>", text, StringComparison.Ordinal);
        Assert.Contains("<TrimmerRootAssembly Include=\"Lantern.Engine\" />", text,
            StringComparison.Ordinal);

        // The props come before the project's own settings and the targets after them.
        Assert.True(text.IndexOf(".props", StringComparison.Ordinal)
            < text.IndexOf("<PropertyGroup>", StringComparison.Ordinal));
        Assert.True(text.IndexOf(".targets", StringComparison.Ordinal)
            > text.IndexOf("</ItemGroup>", StringComparison.Ordinal));
        Assert.DoesNotContain("PublishAot", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWebMainLoadsThePartsWhateverTheRuntime()
    {
        string text = PlayerProject.ProgramText(PlayerProject.WebStartupCall,
            ["/game/Code/Lantern/Lantern.Engine/Lantern.Engine.csproj"], [],
            loadPartsAlways: true);

        Assert.DoesNotContain("IsDynamicCodeSupported", text, StringComparison.Ordinal);
        Assert.Contains("System.Reflection.Assembly.Load(\"Lantern.Engine\")", text,
            StringComparison.Ordinal);
        Assert.Contains("return Diligent.Player.Web.WebPlayerMain.Run(args);", text,
            StringComparison.Ordinal);
    }
}
