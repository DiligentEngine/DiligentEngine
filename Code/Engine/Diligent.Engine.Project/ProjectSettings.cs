using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Runtime;
using Diligent.Settings;

namespace Diligent.Engine.Project;

/// The shared, committed part of a project: the Project.xml payload.
///
/// Also the distribution manifest, which is the same shape without the editor's concerns. It lives
/// in the runtime rather than the editor so a shipping binary carries no editor code to read the
/// project it was built from.
///
/// A guid is the AUTHORITATIVE reference in every pair below and survives a rename or a move; the
/// string beside it is the readable mirror, and the fallback for a manifest written before its guid
/// existed.
///
/// A field marked [Setting] is one the Project Settings dialog and the MCP tools offer, on the tab
/// its category names (General, Startup, Audio, UI, Display, Quality, in the order first named).
///
/// FIELD ORDER IS THE WIRE: the generator walks the declaration, so inserting a field in the middle
/// changes what existing manifests mean. Append, and bump the version when the shape has to change.
/// Version 10 dropped the old UI's theme and loading document (Engine.UI, deleted); a version 9
/// manifest still reads, its keyed reader passing the two by. A field dropped without a version
/// bump is passed by the same way: nativeModule, the library path of a game's native module, went
/// when a game's native code became a package of the project's (Plugins/&lt;Name&gt;), and a manifest
/// that names one reads with the path dropped. Version 11 dropped the scene pass's MSAA count, a
/// quality level's now: a manifest of 9 or 10 still reads, its count into MsaaSamplesBeforeLevels.
/// Version 12 named the run behavior for what it is: a manifest of 9 to 11 carries it as
/// startupScript and startupScriptId, which still read, and a manifest saved again writes the new
/// keys alone. Version 13 is the one particles left the engine at, for its official plugin: a
/// manifest of 9 to 12 had them built in, and reads with the plugin enabled (AfterRead), so nothing
/// it did with them stops working. Version 14 is the one terrain left at, its vegetation with it: a
/// manifest of 9 to 13 reads with the terrain plugin enabled the same way. Version 15 is
/// navigation's: a manifest of 9 to 14 reads with the navigation plugin enabled. Version 16 was
/// AngelScript's, which the port does not have (the host language is the script language): the
/// version is kept, because a project written at 16 by that engine must still read here, and the
/// languages table below is empty rather than removed, since what asks it is the editor's project
/// open. Version 17 is physics': a manifest of 9 to 16 had physics, with Jolt, in the engine, and
/// reads with the physics and physics_jolt plugins enabled. Version 18 is audio's: a manifest of 9
/// to 17 had audio, with miniaudio, in the engine and its default bus layout here, and reads with
/// the audio and audio_miniaudio plugins enabled and the layout moved into audio's settings.
[Serialized(19, true, 9)]
public sealed partial class ProjectSettings
{
    [Setting("Name", "General")]
    public string Name = string.Empty;

    /// The engine that last saved this project. Re-stamped on every save. Named for the WIRE KEY,
    /// which the generator derives from the field name.
    public string EngineVersion = string.Empty;

    [Setting("Default scene", "SceneDocument", "(none)", "Startup")]
    [SettingSummary("Default scene")]
    public Guid DefaultSceneId;

    /// The default scene's source database path.
    public string DefaultScene = string.Empty;

    /// The run behavior's asset path a manifest of version 18 or before carried beside its id.
    /// Read from such a manifest alone and never written.
    [Retired(19, "runBehavior")]
    public string RunBehaviorPathBeforeClassNames = string.Empty;

    /// The input map bound at startup. Nil for none.
    [Setting("Default input map", "InputMapAsset", "(none)", "Startup")]
    [SettingSummary("Input map")]
    public Guid DefaultInputMapId;

    /// The mixer layout a manifest of version 17 or before carried, before it was the audio
    /// plugin's setting: AfterRead moves it into audio's settings. Read from such a manifest alone
    /// and never written; empty when the manifest has none.
    [Retired(18, "defaultBusLayoutId")]
    public Guid BusLayoutBeforeAudioPlugin;

    /// The run behavior's class asset a manifest of version 18 or before named, before classes
    /// were named by their type: the editor's migration finds the class it named. Read from such a
    /// manifest alone and never written.
    [Retired(19, "runBehaviorId")]
    public Guid RunBehaviorIdBeforeClassNames;

    /// The same, as a manifest of version 11 or before named it (startupScriptId): AfterRead
    /// carries it into RunBehaviorIdBeforeClassNames. Read from such a manifest alone.
    [Retired(12, "startupScriptId")]
    public Guid StartupScriptIdBeforeRename;

    /// The run behavior the player and the Game tab start, by its class's full type name: a class
    /// deriving from RunBehavior. Empty for none.
    [Setting("Run behavior", "Startup")]
    [SettingSummary("Run behavior")]
    [BehaviorClass(BehaviorKind.Run)]
    [Appended(19)]
    public string RunBehaviorClass = string.Empty;

    /// The cooked font the game UI defaults to. Nil for the development fallback.
    [Setting("Default UI font", "FontAsset", "(built-in)", "UI")]
    [SettingSummary("UI font")]
    public Guid DefaultUiFontId;

    /// The scene pass's MSAA count a manifest of version 10 or before carried, before the count was
    /// a quality level's: what the editor's upgrade gives the project's first level. Read from such
    /// a manifest alone and never written, so a copy of the settings carries none; nought when the
    /// manifest has none.
    [Retired(11, "renderMsaaSamples")]
    public uint MsaaSamplesBeforeLevels;

    /// Cooked fonts the game UI loads BESIDE the default one, each its own family, which a label
    /// picks by `font-family` (a title face beside the body text). [Appended], so a manifest saved
    /// before it reads as none.
    [Appended]
    [Setting("Other UI fonts", "FontAsset", "(none)", "UI")]
    public List<Guid> UiFontIds = [];

    /// The resolution the game DRAWS at, fitted into whatever shows it (the player's window, the
    /// editor's Game tab) by RenderFit. Nought on either axis draws at the output's own size, which
    /// is what a game that adapts to any size wants.
    [Appended]
    [Setting("Render width", "Display")]
    [Range(0, 16384, 1)]
    public uint RenderWidth;

    [Appended]
    [Setting("Render height", "Display")]
    [Range(0, 16384, 1)]
    public uint RenderHeight;

    /// How a fixed render resolution maps onto an output of another shape.
    [Appended]
    [Setting("Render fit", "Display")]
    public FitMode RenderFit = FitMode.Letterbox;

    /// The player's window: its size (ignored by Borderless, which takes the display's), how it
    /// takes the screen, and whether the user may resize it. An export preset overrides these per
    /// platform.
    [Appended]
    [Setting("Window width", "Display")]
    [Range(1, 16384, 1)]
    public uint WindowWidth = 1280;

    [Appended]
    [Setting("Window height", "Display")]
    [Range(1, 16384, 1)]
    public uint WindowHeight = 720;

    [Appended]
    [Setting("Window mode", "Display")]
    public WindowMode WindowMode = WindowMode.Windowed;

    [Appended]
    [Setting("Window resizable", "Display")]
    public bool WindowResizable = true;

    /// How the window presents. [Appended], so a manifest saved before it reads vsync.
    [Appended]
    [Setting("Present mode", "Display")]
    public WindowPresentMode PresentMode = WindowPresentMode.Vsync;

    /// The shape the game is made for: Any takes the window's; Landscape or Portrait is presented
    /// turned on a window of the other shape (a landscape game on a phone held upright). An export
    /// preset overrides it per platform.
    [Appended]
    [Setting("Orientation", "Display")]
    public ScreenOrientation Orientation = ScreenOrientation.Any;

    /// The engine GUI's cooked sheets, in order over its built in theme, each over those before it
    /// (a game's own over a shared one). Its fonts are the UI's. [Appended], so a manifest saved
    /// before it reads as none.
    [Appended]
    [Setting("GUI sheets", "GuiStyleSheetAsset", "(none)", "UI")]
    public List<Guid> GuiStyleSheetIds = [];

    /// The size the game's screens (the screen GUI, outside any scene) are written for: they scale
    /// with the window as a reference-resolution canvas does, apart from the render resolution.
    /// Nought on either axis lays them out in the window's own pixels. [Appended], so a manifest
    /// saved before it reads as none.
    [Appended]
    [Setting("Screen reference width", "UI")]
    [Range(0, 16384, 1)]
    public uint GuiReferenceWidth;

    [Appended]
    [Setting("Screen reference height", "UI")]
    [Range(0, 16384, 1)]
    public uint GuiReferenceHeight;

    /// The cooked GUI document the player's boot splash shows through the engine GUI while the
    /// default scene loads, its progress the GUI's data value `bootProgress` (0 to 1). Nil for the
    /// engine's own loading screen. [Appended].
    [Appended]
    [Setting("Loading screen", "GuiDocumentAsset", "(built-in)", "Startup")]
    public Guid GuiLoadingDocumentId;

    /// The plugins the project enables, in order, each with its platforms and settings. An entry
    /// whose plugin is missing is kept as read and written back unchanged. [Appended], so a
    /// manifest saved before it reads none.
    [Appended]
    public List<EnabledPlugin> Plugins = [];

    /// The game's quality levels (Render Quality assets), in the order an options menu lists them,
    /// and the one it starts at where no export preset picks another (play-in-editor, a run from
    /// the project folder): nil is the list's last level, and a project with no list runs at the
    /// engine's own highest. An export preset picks its own among these. [Appended], so a manifest
    /// saved before them reads none.
    [Appended]
    [Setting("Quality levels", "RenderQualityAsset", "(none)", "Quality")]
    public List<Guid> QualityLevelIds = [];

    [Appended]
    [Setting("Default quality", "RenderQualityAsset", "(the last level)", "Quality")]
    public Guid DefaultQualityId;

    /// Folders outside the project its MCP tools work in (a game's sources beside it, "../Game"),
    /// relative to the project's folder. Listing one grants nothing by itself: a host lets its
    /// tools reach a listed folder only once the user has approved it for this project, a record
    /// kept in the user's data, never in the project. An export leaves the list out: it is the
    /// authoring machine's. [Appended], so a manifest saved before it reads none.
    [Appended]
    [Setting("MCP folders", "General")]
    public List<string> McpFolders = [];

    /// The entries of plugins turned off, kept with their platforms and settings so turning one on
    /// again brings its configuration back. Nothing loads or exports them. [Appended], so a
    /// manifest saved before it reads none.
    [Appended]
    public List<EnabledPlugin> DisabledPlugins = [];

    /// The asset upgrades every asset of the project has had (IUpgradableAsset's names), so an open
    /// reads no asset to ask again. [Appended], so a manifest saved before it reads none.
    [Appended]
    public List<string> AssetUpgrades = [];

    /// The data version the manifest was read at: nought when it carried none (a type unregistered
    /// where it was written). Never written. A project open asks it whether to enable what an older
    /// project used (ReadBefore).
    [NotSerialized]
    public uint ReadDataVersion;

    private static readonly FormerlyBuiltIn[] FormerlyBuiltInSystems =
    [
        new FormerlyBuiltIn("particles", 13),
        new FormerlyBuiltIn("terrain", 14),
        new FormerlyBuiltIn("navigation", 15),
        new FormerlyBuiltIn("physics_jolt", 17),
        new FormerlyBuiltIn("physics", 17),
        new FormerlyBuiltIn("audio_miniaudio", 18),
        new FormerlyBuiltIn("audio", 18),
    ];

    /// The script languages that became official plugins, each by its language id (its plugin's id)
    /// and the data version it left at. EMPTY here: the Beef's one entry was AngelScript, and the
    /// no-scripting decision means this engine has no script language to enable. The table stays
    /// because what reads it is the editor's project open, which still has the question to ask.
    private static readonly FormerlyBuiltIn[] LanguagePlugins = [];

    /// The script languages that became official plugins. See LanguagePlugins.
    public static ReadOnlySpan<FormerlyBuiltIn> LanguagesBecamePlugins => LanguagePlugins;

    /// Whether the game draws at a fixed resolution rather than at its output's size.
    public bool HasRenderResolution => (RenderWidth > 0) && (RenderHeight > 0);

    /// Whether the manifest was read at a version older than `version` (and recorded one).
    public bool ReadBefore(uint version) => (ReadDataVersion >= 9) && (ReadDataVersion < version);

    /// Once read (the [Serialized] hook): a system that left the engine for an official plugin
    /// stays on in a project written before it left. Nought is a read with no version recorded,
    /// never an old one.
    public void AfterRead(uint readVersion)
    {
        ReadDataVersion = readVersion;
        foreach (FormerlyBuiltIn former in FormerlyBuiltInSystems)
        {
            if ((readVersion >= 9) && (readVersion < former.LeftAt)
                && (FindPlugin(former.Id) == null))
            {
                Plugins.Add(new EnabledPlugin { Id = former.Id });
            }
        }

        if (RunBehaviorIdBeforeClassNames == Guid.Empty)
        {
            RunBehaviorIdBeforeClassNames = StartupScriptIdBeforeRename;
        }

        if (BusLayoutBeforeAudioPlugin != Guid.Empty)
        {
            MoveBusLayoutIntoAudio(BusLayoutBeforeAudioPlugin);
        }
    }

    /// A project written before audio was a plugin kept its bus layout here: it becomes the audio
    /// plugin's setting (Diligent.Audio.AudioSettings' defaultBusLayoutId), on an entry that has
    /// none of its own.
    private void MoveBusLayoutIntoAudio(Guid layout)
    {
        EnabledPlugin? audio = FindPlugin("audio");
        if ((audio == null) || (audio.Settings.Count != 0))
        {
            return;
        }

        // As the settings' serializer writes it.
        string text = layout.ToString("D", CultureInfo.InvariantCulture);
        string xml = $"<string name=\"defaultBusLayoutId\">{text}</string>";
        audio.Settings.AddRange(Encoding.UTF8.GetBytes(xml));
    }

    /// The project's entry for plugin `id`, or null when it enables no such plugin. BORROWED.
    public EnabledPlugin? FindPlugin(string id) => Find(Plugins, id);

    /// The entry kept for plugin `id` while it is turned off, or null. BORROWED.
    public EnabledPlugin? FindDisabledPlugin(string id) => Find(DisabledPlugins, id);

    /// Turns plugin `id` off: its entry moves to DisabledPlugins, settings and all, over any entry
    /// kept there for it before. False when the project enables no such plugin.
    public bool DisablePlugin(string id)
    {
        for (int i = 0; i < Plugins.Count; i++)
        {
            EnabledPlugin entry = Plugins[i];
            if (!string.Equals(entry.Id, id, StringComparison.Ordinal))
            {
                continue;
            }

            Plugins.RemoveAt(i);
            ForgetDisabledPlugin(entry.Id);
            DisabledPlugins.Add(entry);
            return true;
        }

        return false;
    }

    /// Turns plugin `id` on and answers its entry (BORROWED): the enabled one when there is one,
    /// else the entry kept when it was turned off (its settings back), else a new entry with
    /// defaults.
    public EnabledPlugin EnablePlugin(string id)
    {
        EnabledPlugin? enabled = FindPlugin(id);
        if (enabled != null)
        {
            return enabled;
        }

        for (int i = 0; i < DisabledPlugins.Count; i++)
        {
            EnabledPlugin entry = DisabledPlugins[i];
            if (!string.Equals(entry.Id, id, StringComparison.Ordinal))
            {
                continue;
            }

            DisabledPlugins.RemoveAt(i);
            Plugins.Add(entry);
            return entry;
        }

        EnabledPlugin added = new EnabledPlugin { Id = id };
        Plugins.Add(added);
        return added;
    }

    /// Drops the entry kept for plugin `id` while it was off, if any.
    public void ForgetDisabledPlugin(string id)
    {
        for (int i = DisabledPlugins.Count - 1; i >= 0; i--)
        {
            if (string.Equals(DisabledPlugins[i].Id, id, StringComparison.Ordinal))
            {
                DisabledPlugins.RemoveAt(i);
            }
        }
    }

    /// Whether `id` is one of the game's quality levels, the only ones a default or a preset may
    /// start at (an options menu offers the list alone).
    public bool IsQualityLevel(Guid id) => QualityLevelIds.Contains(id);

    /// The quality level the game starts at: the player's own choice (`saved`, a level the game
    /// saved for it) while it is still one of the game's levels, else the manifest's default (a
    /// dist's is its export preset's) while it is one, else the list's last. Nil when the game lists
    /// none, which runs at the engine's own highest level.
    public Guid StartupQuality(Guid saved)
    {
        if ((saved != Guid.Empty) && IsQualityLevel(saved))
        {
            return saved;
        }

        if ((DefaultQualityId != Guid.Empty) && IsQualityLevel(DefaultQualityId))
        {
            return DefaultQualityId;
        }

        return (QualityLevelIds.Count == 0) ? Guid.Empty : QualityLevelIds[^1];
    }

    /// The player's window in a few words: "1280 × 720, windowed", "1280 × 720, fullscreen", or
    /// "borderless, the display's size".
    public string WindowSummary() => (WindowMode == WindowMode.Borderless)
        ? "borderless, the display's size"
        : string.Create(CultureInfo.InvariantCulture,
            $"{WindowWidth} × {WindowHeight}, {((WindowMode == WindowMode.Fullscreen) ? "fullscreen" : "windowed")}");

    /// Rewrites the readable path mirror of the default scene from its guid, after a settings
    /// editor changed the guid. `pathOf` answers an asset's path, or an empty
    /// string for a guid that names none.
    public void RefreshPathMirrors(Func<Guid, string> pathOf)
    {
        ArgumentNullException.ThrowIfNull(pathOf);
        DefaultScene = (DefaultSceneId != Guid.Empty) ? pathOf(DefaultSceneId) : string.Empty;
    }

    private static EnabledPlugin? Find(List<EnabledPlugin> entries, string id)
    {
        foreach (EnabledPlugin entry in entries)
        {
            if (string.Equals(entry.Id, id, StringComparison.Ordinal))
            {
                return entry;
            }
        }

        return null;
    }

    /// An engine system that became an official plugin, with the data version it left at.
    public readonly struct FormerlyBuiltIn
    {
        public FormerlyBuiltIn(string id, uint leftAt)
        {
            Id = id;
            LeftAt = leftAt;
        }

        public string Id { get; }

        public uint LeftAt { get; }
    }
}
