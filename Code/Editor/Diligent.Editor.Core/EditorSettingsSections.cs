using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Core;

/// The editor level UI preferences, a settings section. UiScale multiplies the window's OS content
/// scale for the whole editor UI, layout, fonts and baked icons: an accessibility knob, and the way
/// to exercise the DPI path without a scaled monitor. The look's inputs sit beside it: the scheme,
/// the accent, the density and less motion.
///
/// The store is XML, so a field added later is [Appended] by its key: a file saved before it reads
/// with the field at its default, and the version stays (a bump would refuse those files).
[Serialized(1)]
public sealed partial class EditorUiSettings
{
    /// The range the slider offers and every clamp reads: 50%, a dense layout on a large monitor,
    /// up to 200%.
    public const float MinUiScale = 0.5f;

    public const float MaxUiScale = 2.0f;

    /// Clamped to [MinUiScale, MaxUiScale] on use.
    public float UiScale = 1.0f;

    /// Snapping a scene view to an axis (its orientation gizmo) turns it orthographic, and turning
    /// away turns it back.
    [Appended]
    public bool AutoOrthographic = true;

    /// "dark" or "light".
    [Appended]
    public string Scheme = "dark";

    /// A fill white text reads on, as #rrggbb (azure).
    [Appended]
    public string Accent = "#2f6fdf";

    /// "compact", "default" or "comfortable".
    [Appended]
    public string Density = "compact";

    /// What moves, still.
    [Appended]
    public bool ReduceMotion;

    /// How the editor's windows present: "vsync" (paced to the display), "mailbox" (uncapped,
    /// without tearing) or "immediate" (uncapped, tearing).
    [Appended]
    public string PresentMode = "vsync";

    /// The user's auto orthographic preference, on when there is no store or no section yet.
    public static bool AutoOrthographicViews(SettingsStore? user)
    {
        EditorUiSettings? ui = user?.Find<EditorUiSettings>();
        return (ui == null) || ui.AutoOrthographic;
    }
}

/// The editor's MCP host, a settings section: agent access to the OPEN project over localhost HTTP.
/// Off by default. Port is where it listens (one editor per port: a second editor takes another);
/// Token is the bearer secret the editor generates on first enable (see GenerateToken) and also
/// writes to &lt;user-data&gt;/mcp-token so a local agent configures itself. Edited in Preferences;
/// --mcp and --mcp-port override one run. AllowedFolders widens where the tools may read and write
/// by a given path (McpPathPolicy).
[Serialized(1)]
public sealed partial class EditorMcpSettings
{
    public const uint DefaultPort = 7405;

    public bool Enabled;

    public uint Port = DefaultPort;

    public string Token = string.Empty;

    /// Folders beyond the project, the user-data and the temp folder where MCP tools may read and
    /// write by a path an agent gives (a downloads folder to import from, say). Edited in the
    /// settings file; a file saved before it reads with none.
    [Appended]
    public List<string> AllowedFolders = [];

    /// A fresh bearer token: a Guid from OS entropy in its canonical text, 36 characters. A secret,
    /// so not an ordinary new Guid. Only when the OS refuses entropy does a clock and process seed
    /// stand in, with a warning.
    public static string GenerateToken()
    {
        if (GuidGeneration.TryGenerateFromSystemEntropy(out Guid secret))
        {
            return secret.ToString("D", CultureInfo.InvariantCulture);
        }

        GlobalLogger.Log(LogLevel.Warning,
            $"Editor: the OS gave no entropy for the MCP token; minted from the clock and the process id instead - treat it as guessable");
        System.Random rng = new System.Random((int)(DateTime.UtcNow.Ticks
            ^ ((long)Environment.ProcessId << 32)));
        byte[] bytes = new byte[16];
        rng.NextBytes(bytes);
        return new Guid(bytes).ToString("D", CultureInfo.InvariantCulture);
    }

    /// The Preferences fields as typed. portText must name a port in 1024..65535 (below needs
    /// elevation, 0 cannot be put in a client's URL): anything else leaves the port as it was and
    /// returns false. The token is taken verbatim; empty means mint a new one on the next enable.
    public bool ApplyFromPreferences(bool enable, string portText, string newToken)
    {
        Enabled = enable;
        Token = newToken;
        if (!long.TryParse(portText, CultureInfo.InvariantCulture, out long parsed))
        {
            return false;
        }

        if ((parsed < 1024) || (parsed > 65535))
        {
            return false;
        }

        Port = (uint)parsed;
        return true;
    }
}

/// The editor level export preferences, a settings section, NOT project local: the templates root
/// override. Non empty wins over $DILIGENT_TEMPLATES_DIR and the built in &lt;user-data&gt;/templates
/// default, pointing the editor at a shared or checked out templates directory.
///
/// It also holds the tools an Android export runs: the Android SDK's folder and a JDK's, each empty
/// (the default) for the environment's (ANDROID_HOME, JAVA_HOME or java on the PATH).
[Serialized(1)]
public sealed partial class EditorExportSettings
{
    public string TemplatesRoot = string.Empty;

    /// "" means $ANDROID_HOME.
    [Appended]
    public string AndroidSdk = string.Empty;

    /// "" means $JAVA_HOME, else java on the PATH.
    [Appended]
    public string JavaHome = string.Empty;
}

/// The environment variables an Android export's tools read, as the process was started with them,
/// kept so a setting cleared later gives them back: the SDK (Gradle's Android plugin and the
/// export's check) and the JDK (the Gradle wrapper).
public sealed class ExportToolEnvironment
{
    public const string AndroidHomeVariable = "ANDROID_HOME";

    public const string JavaHomeVariable = "JAVA_HOME";

    // SETTABLE, which the Beef's fields were: a test stands up an environment as a process was
    // started with it (an SDK in the variable, no JDK) and applies settings over that, which is the
    // only way to check the restore without changing the machine's own variables. The editor itself
    // only ever fills them through ReadCurrent.
    public string AndroidHome { get; set; } = string.Empty;

    public bool HadAndroidHome { get; set; }

    public string JavaHome { get; set; } = string.Empty;

    public bool HadJavaHome { get; set; }

    /// What this process has now.
    public void ReadCurrent()
    {
        string? android = Environment.GetEnvironmentVariable(AndroidHomeVariable);
        HadAndroidHome = android != null;
        AndroidHome = android ?? string.Empty;
        string? java = Environment.GetEnvironmentVariable(JavaHomeVariable);
        HadJavaHome = java != null;
        JavaHome = java ?? string.Empty;
    }

    /// Sets this process's ANDROID_HOME and JAVA_HOME from `settings`, where the exports it runs and
    /// their Gradle builds read them: a folder the settings name, else what the process was started
    /// with (this).
    ///
    /// NULL, not an empty string, puts a variable back to unset, which is what the process started
    /// with: the Beef passed "" because its setenv faulted on a null, and an empty ANDROID_HOME is
    /// not the same as none.
    public void Apply(EditorExportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Environment.SetEnvironmentVariable(AndroidHomeVariable,
            (settings.AndroidSdk.Length > 0)
                ? settings.AndroidSdk
                : (HadAndroidHome ? AndroidHome : null));
        Environment.SetEnvironmentVariable(JavaHomeVariable,
            (settings.JavaHome.Length > 0) ? settings.JavaHome : (HadJavaHome ? JavaHome : null));
    }
}

/// One resolution the Game tab offers to preview at.
[Serialized(1)]
public sealed partial class GamePreviewResolution
{
    public GamePreviewResolution()
    {
    }

    public GamePreviewResolution(string name, uint width, uint height)
    {
        Name = name;
        Width = width;
        Height = height;
    }

    /// "Handheld"
    public string Name = string.Empty;

    public uint Width = 1920;

    public uint Height = 1080;
}

/// The user's preview resolutions, a settings section of the per user store: sizes to test a game
/// at on this machine, offered by the Game tab after the project's own resolution and its export
/// presets'. They say nothing about the game, which is why they are not the project's.
[Serialized(1)]
public sealed partial class GamePreviewSettings
{
    public List<GamePreviewResolution> Presets = [];

    /// The defaults went in once; a user who then removes them keeps them removed.
    public bool Seeded;

    /// The store's section, seeded on first use (and marked changed then, so it saves). Null with no
    /// store: headless and in tests.
    public static GamePreviewSettings? From(SettingsStore? store)
    {
        if (store == null)
        {
            return null;
        }

        GamePreviewSettings section = store.Section<GamePreviewSettings>();
        if (section.SeedDefaults())
        {
            store.MarkChanged<GamePreviewSettings>();
        }

        return section;
    }

    /// Seeds the common sizes the first time. True when it did, so the caller saves.
    public bool SeedDefaults()
    {
        if (Seeded)
        {
            return false;
        }

        Seeded = true;
        Presets.Add(new GamePreviewResolution("HD", 1280, 720));
        Presets.Add(new GamePreviewResolution("Full HD", 1920, 1080));
        Presets.Add(new GamePreviewResolution("QHD", 2560, 1440));
        Presets.Add(new GamePreviewResolution("Handheld", 1280, 800));
        Presets.Add(new GamePreviewResolution("Phone portrait", 1080, 2400));
        Presets.Add(new GamePreviewResolution("Phone landscape", 2400, 1080));
        return true;
    }
}

/// The editor's game audio preference, a section of the per user store (the Preferences dialog's
/// Game audio category): with several Game tabs running, hear only the focused one (the default) or
/// every instance at once.
[Serialized(1)]
public sealed partial class GameAudioEditorSettings
{
    public bool HearAllInstances;

    /// The preference's value; the default when no store or section exists (headless, tests).
    public static bool HearAllRunsPreference(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        GameAudioEditorSettings? section = context.UserEditorSettings?
            .Find<GameAudioEditorSettings>();
        return (section != null) && section.HearAllInstances;
    }

    /// Registers the Game audio category into the Preferences dialog; from registerEditors.
    public static void Register(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        EditorSettingsContribution contribution = new EditorSettingsContribution("Game audio");
        contribution.Bools.Add(new EditorSettingsBoolField("Hear every Game tab",
            "With several Game tabs running, mix every instance's sound. Off (the default): only the focused tab is heard, the others run muted.",
            () => HearAllRunsPreference(context),
            value =>
            {
                SettingsStore? store = context.UserEditorSettings;
                if (store != null)
                {
                    store.Section<GameAudioEditorSettings>().HearAllInstances = value;
                    store.MarkChanged<GameAudioEditorSettings>();
                }
            }));
        context.RegisterEditorSettingsContribution(contribution);
    }
}

/// A page that runs the game (a Game tab), as the editor's own tools ask it: whether its run holds
/// play in editor's saves, which it writes as it stops. Play in editor implements it.
public interface IGameRunPage
{
    /// A run is going, or waits on the cook to start.
    bool HoldsPlaySaves { get; }
}

public static class GameRunPages
{
    /// Whether a Game tab's run holds play in editor's saves now, so what would write them waits.
    public static bool AnyHoldsPlaySaves(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        foreach (EditorPage page in context.OpenPages)
        {
            if ((page is IGameRunPage run) && run.HoldsPlaySaves)
            {
                return true;
            }
        }

        return false;
    }
}
