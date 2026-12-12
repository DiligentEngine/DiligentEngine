using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Settings;

namespace Diligent.Editor.Project;

/// A platform a game exports to: its tag (the platform name a template, a preset and a plugin
/// package's platforms use), the built-in icon its templates get unless their maker names another,
/// and how its build names the player made from a base name: an executable, a page, or the library
/// an Android app loads.
public readonly struct ExportPlatform : IEquatable<ExportPlatform>
{
    public ExportPlatform(string tag, string icon, string playerPrefix, string playerSuffix)
    {
        Tag = tag;
        Icon = icon;
        PlayerPrefix = playerPrefix;
        PlayerSuffix = playerSuffix;
    }

    /// The platforms a game exports to. A new package supports them all, and the tools that take a
    /// platform name them from here.
    ///
    /// THE BEEF HANDED OUT A POINTER into a mutable static array (`ExportPlatform* Find`). Here the
    /// platforms are a read-only list of immutable values and `Find` answers a nullable one: the
    /// callers only ever read the four fields, and a pointer into a static is a hazard C# has no
    /// reason to take on.
    public static System.Collections.ObjectModel.ReadOnlyCollection<ExportPlatform> All { get; } =
        new System.Collections.ObjectModel.ReadOnlyCollection<ExportPlatform>(
        [
            new ExportPlatform("Linux64", "linux", string.Empty, string.Empty),
            new ExportPlatform("Win64", "windows", string.Empty, ".exe"),
            new ExportPlatform("Web", "web", string.Empty, ".html"),
            new ExportPlatform("Android64", "phone", "lib", ".so"),
        ]);

    public string Tag { get; }

    public string Icon { get; }

    public string PlayerPrefix { get; }

    public string PlayerSuffix { get; }

    /// The export platform tagged `tag`, or null when no game exports to it.
    public static ExportPlatform? Find(string tag)
    {
        foreach (ExportPlatform platform in All)
        {
            if (platform.Tag == tag)
            {
                return platform;
            }
        }

        return null;
    }

    /// Whether `tag` is one of them.
    public static bool IsKnown(string tag) => Find(tag) != null;

    /// The file `platform`'s build makes of a player called `baseName` ("libmain.so" on Android);
    /// `baseName` itself on a platform not among them.
    public static string PlayerFile(string platform, string baseName)
    {
        ExportPlatform? known = Find(platform);
        return (known == null)
            ? baseName
            : $"{known.Value.PlayerPrefix}{baseName}{known.Value.PlayerSuffix}";
    }

    /// Their tags, comma separated ("Linux64, Win64, ..."), for a message or a tool's description.
    public static string List() => string.Join(", ", AllTags());

    public bool Equals(ExportPlatform other) => Tag == other.Tag;

    public override bool Equals(object? obj) => (obj is ExportPlatform other) && Equals(other);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Tag ?? string.Empty);

    public static bool operator ==(ExportPlatform left, ExportPlatform right) => left.Equals(right);

    public static bool operator !=(ExportPlatform left, ExportPlatform right) => !left.Equals(right);

    private static IEnumerable<string> AllTags()
    {
        foreach (ExportPlatform platform in All)
        {
            yield return platform.Tag;
        }
    }
}

/// What an Android export builds: an APK to install (on a phone, or from a store that takes one),
/// an Android App Bundle for Google Play, or both.
public enum AndroidPackageKind : byte
{
    Apk,

    Bundle,

    Both,
}

/// How an export makes its player. A template export copies the template's prebuilt player (no
/// toolchain needed); a native export ships the game's own player, built from the engine checkout
/// with the game's native parts linked in (its plugin packages). A project with native parts
/// exports natively only.
public enum ExportKind : byte
{
    Template,

    Native,
}

/// A preset field that is one platform's alone (the Android app's id is no desktop's), so an
/// editor of presets shows it only for a preset of that platform.
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
public sealed class PresetPlatformAttribute : Attribute
{
    public PresetPlatformAttribute(string platform)
    {
        Platform = platform;
    }

    public string Platform { get; }
}

/// One export target: which template, the player and its runtime sidecars, plus the game specific
/// extras and the output naming. References a template by id or platform, never an absolute path,
/// so a preset is portable and committable. The CLI and the editor's Export menu both drive the
/// export from these, so a preset produces the SAME dist whichever surface triggers it.
///
/// Each field a preset editor sets is a [Setting]: the MCP preset tools read and set them through
/// its reflection.
///
/// THE ANDROID PACKAGE FIELD IS `AndroidPackaging`, where the Beef named the field and its enum
/// both `AndroidPackage`. C# resolves a member's name before a type's inside the declaring class,
/// so a field of the same name hides the type for the rest of it, and CS0102 refuses the pair
/// outright when the enum is nested. The enum is `AndroidPackageKind` and the field says what it
/// is.
[Serialized(1)]
public sealed partial class ExportPreset
{
    /// "Linux64 Desktop"
    [Setting("Name")]
    public string Name = string.Empty;

    /// "Win64" / "Linux64" / "Web": the build platform tag.
    [Setting("Platform")]
    public string Platform = string.Empty;

    /// Which template; empty resolves by platform and config.
    [Setting("Template")]
    public string TemplateId = string.Empty;

    /// The output executable name; empty is the template's player basename.
    [Setting("Player name")]
    public string PlayerName = string.Empty;

    /// The export root relative output directory; empty is the sanitised Name.
    [Setting("Output subdir")]
    public string OutputSubdir = string.Empty;

    /// Game specific extra files, beyond the template's sidecars, project relative.
    [Setting("Extra files")]
    public List<string> AdditionalFiles = [];

    /// "Debug" / "Release"; empty is Release.
    [Setting("Config")]
    public string Config = string.Empty;

    /// Stage the template's symbol files into the dist; the default ships stripped.
    [Setting("Stage debug symbols")]
    public bool StageSymbols;

    /// The template's player, or the game's own.
    [Appended]
    [Setting("Export kind")]
    public ExportKind Kind = ExportKind.Template;

    /// Ship only the closure of the entry points; the default packs everything, the escape hatch
    /// for a team not managing reachability.
    [Setting("Prune to reachable content")]
    public bool PruneToReachable;

    /// This platform draws at its own resolution rather than the project's (a handheld's native
    /// panel, say): the dist carries these instead.
    [Appended]
    [Setting("Own render size")]
    public bool OverridesRender;

    [Appended]
    [Setting("Render width")]
    [Range(0, 16384, 1)]
    public uint RenderWidth;

    [Appended]
    [Setting("Render height")]
    [Range(0, 16384, 1)]
    public uint RenderHeight;

    [Appended]
    [Setting("Render fit")]
    public FitMode RenderFit = FitMode.Letterbox;

    /// This platform's window differs from the project's (fullscreen on a console-like device,
    /// say): the dist carries these instead.
    [Appended]
    [Setting("Own window")]
    public bool OverridesWindow;

    [Appended]
    [Setting("Window width")]
    [Range(1, 16384, 1)]
    public uint WindowWidth = 1280;

    [Appended]
    [Setting("Window height")]
    [Range(1, 16384, 1)]
    public uint WindowHeight = 720;

    [Appended]
    [Setting("Window mode")]
    public WindowMode WindowMode = WindowMode.Windowed;

    [Appended]
    [Setting("Window resizable")]
    public bool WindowResizable = true;

    [Appended]
    [Setting("Present mode")]
    public WindowPresentMode PresentMode = WindowPresentMode.Vsync;

    /// This platform is held its own way (a phone-facing Web preset says Landscape, so a game that
    /// takes any shape on a desktop is presented turned on a phone held upright).
    [Appended]
    [Setting("Own orientation")]
    public bool OverridesOrientation;

    [Appended]
    [Setting("Orientation")]
    public ScreenOrientation Orientation = ScreenOrientation.Any;

    /// The dist keeps its custom shaders' HLSL (a game that wants modders to read them). Off: the
    /// pack carries the shaders as bytecode and the dist ships no shader source, as the engine's
    /// own ship none.
    [Appended]
    [Setting("Include shader source")]
    public bool IncludeShaderSource;

    /// The quality level this platform starts at, one of the project's levels (a phone's lower
    /// than a desktop's); nil is the project's default.
    [Appended]
    [Setting("Quality level", "RenderQualityAsset", "(the project's default)")]
    public Guid QualityLevelId;

    /// An Android export's app (Android64 presets alone): its id, the version a store and a phone
    /// compare (the code) and the one a person reads (the name), the name under its icon (empty:
    /// the project's), the launcher icon (a square PNG in the project, 512 pixels or more; empty:
    /// the platform's), what it builds, and the release keystore it is signed with (empty: the
    /// developer's debug key) by the key `AndroidKeyAlias`. The keystore's passwords are never in
    /// a preset: the export asks for them, or reads them from the environment.
    [Appended]
    [Setting("Application id")]
    [PresetPlatform("Android64")]
    public string AndroidApplicationId = string.Empty;

    /// Google Play's ceiling is the range's top.
    [Appended]
    [Setting("Version code")]
    [Range(1, 2100000000, 1)]
    public uint AndroidVersionCode = 1;

    [Appended]
    [Setting("Version name")]
    [PresetPlatform("Android64")]
    public string AndroidVersionName = "1.0";

    [Appended]
    [Setting("App name")]
    [PresetPlatform("Android64")]
    public string AndroidLabel = string.Empty;

    [Appended]
    [Setting("App icon")]
    [PresetPlatform("Android64")]
    public string AndroidIcon = string.Empty;

    [Appended]
    [Setting("Package")]
    [PresetPlatform("Android64")]
    public AndroidPackageKind AndroidPackaging = AndroidPackageKind.Apk;

    [Appended]
    [Setting("Keystore")]
    [PresetPlatform("Android64")]
    public string AndroidKeystore = string.Empty;

    [Appended]
    [Setting("Key alias")]
    [PresetPlatform("Android64")]
    public string AndroidKeyAlias = string.Empty;

    /// The config for resolution: empty reads as Release.
    public string EffectiveConfig => (Config.Length == 0) ? "Release" : Config;

    /// Why `id` cannot be an Android application id, in `why`, or true when it can: two or more
    /// parts joined by '.', each a letter followed by letters, digits or '_'
    /// ("com.studio.game").
    public static bool CheckAndroidApplicationId(string id, out string why)
    {
        if (string.IsNullOrEmpty(id))
        {
            why = "an Android export needs an application id (as com.studio.game)";
            return false;
        }

        int parts = 0;
        foreach (string part in id.Split('.'))
        {
            if ((part.Length == 0) || !char.IsAsciiLetter(part[0]))
            {
                why = string.Format(CultureInfo.InvariantCulture,
                    "'{0}' is not an application id: each part, between the dots, starts with a letter",
                    id);
                return false;
            }

            foreach (char c in part)
            {
                if (!char.IsAsciiLetterOrDigit(c) && (c != '_'))
                {
                    why = string.Format(CultureInfo.InvariantCulture,
                        "'{0}' is not an application id: its parts hold letters, digits and '_'", id);
                    return false;
                }
            }

            parts++;
        }

        if (parts < 2)
        {
            why = string.Format(CultureInfo.InvariantCulture,
                "'{0}' is not an application id: it has two parts or more (as com.studio.game)", id);
            return false;
        }

        why = string.Empty;
        return true;
    }

    public void CopyTo(ExportPreset other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other.Name = Name;
        other.Platform = Platform;
        other.TemplateId = TemplateId;
        other.PlayerName = PlayerName;
        other.OutputSubdir = OutputSubdir;
        other.AdditionalFiles.Clear();
        other.AdditionalFiles.AddRange(AdditionalFiles);
        other.Config = Config;
        other.StageSymbols = StageSymbols;
        other.Kind = Kind;
        other.PruneToReachable = PruneToReachable;
        other.OverridesRender = OverridesRender;
        other.RenderWidth = RenderWidth;
        other.RenderHeight = RenderHeight;
        other.RenderFit = RenderFit;
        other.OverridesWindow = OverridesWindow;
        other.WindowWidth = WindowWidth;
        other.WindowHeight = WindowHeight;
        other.WindowMode = WindowMode;
        other.WindowResizable = WindowResizable;
        other.PresentMode = PresentMode;
        other.OverridesOrientation = OverridesOrientation;
        other.Orientation = Orientation;
        other.IncludeShaderSource = IncludeShaderSource;
        other.QualityLevelId = QualityLevelId;
        other.AndroidApplicationId = AndroidApplicationId;
        other.AndroidVersionCode = AndroidVersionCode;
        other.AndroidVersionName = AndroidVersionName;
        other.AndroidLabel = AndroidLabel;
        other.AndroidIcon = AndroidIcon;
        other.AndroidPackaging = AndroidPackaging;
        other.AndroidKeystore = AndroidKeystore;
        other.AndroidKeyAlias = AndroidKeyAlias;
    }
}
