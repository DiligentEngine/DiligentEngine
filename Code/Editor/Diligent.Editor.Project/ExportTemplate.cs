using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Project;

/// A prebuilt per platform export bundle: a player binary, its runtime sidecars and a
/// template.xml. Templates live in a machine local templates root, not committed, importable and
/// removable, decoupled from any one machine's paths; a preset names one by id or by platform and
/// config. The HOST implicit template is synthesized from the running tool's own build, so a dev
/// export for the current platform needs no setup.
[Serialized(2)]
public sealed partial class ExportTemplate
{
    /// "diligent-linux64-release-0.1.0", unique within the templates root.
    public string Id = string.Empty;

    /// "Linux64 Release 0.1.0"
    public string Name = string.Empty;

    /// "Win64" / "Linux64" / "Web"
    public string Platform = string.Empty;

    /// The engine this was built against; soft matched, a mismatch warns.
    public string EngineVersion = string.Empty;

    /// The player file within the template directory.
    public string PlayerBinary = string.Empty;

    /// The required runtime files, relative to the template directory, always staged.
    public List<string> Sidecars = [];

    public string Notes = string.Empty;

    /// "Debug" / "Release", the identity; empty reads as Release.
    public string Config = string.Empty;

    /// Metadata, not a selector.
    public string Compiler = string.Empty;

    /// Optional symbol files, staged only when the preset opts in.
    public List<string> Symbols = [];

    /// The template's icon, an SVG file in its bundle (TemplateIcons.IconFile when Create made
    /// it), which the editor shows it by. Empty in a manifest from before it: the editor shows its
    /// platform's built-in icon. [Appended], so an older manifest reads as none.
    [Appended]
    public string Icon = string.Empty;

    /// The plugins the player links (its --plugins), each carrying its Plugin.xml and its deploy
    /// files for the platform under plugins/&lt;id&gt;/. None in a manifest from before it, and for a
    /// web template, whose player links none. [Appended].
    [Appended]
    public List<TemplatePlugin> Plugins = [];

    /// The absolute directory the bundle lives in; the host's build directory for the synthesized
    /// one. Set by the registry.
    [NotSerialized]
    public string Directory = string.Empty;

    /// The synthesized host template, against one imported from disk.
    [NotSerialized]
    public bool IsHost;

    /// The host template's plugin packages (its checkout's Code/Plugins), since its bundle is a
    /// build directory with no plugins/ folder; empty for an imported one. Set by the synthesis.
    [NotSerialized]
    public string PackagesRoot = string.Empty;

    public string EffectiveConfig => (Config.Length == 0) ? "Release" : Config;

    /// The plugin of `id` the player links, or null.
    public TemplatePlugin? FindPlugin(string id)
    {
        foreach (TemplatePlugin plugin in Plugins)
        {
            if (plugin.Id == id)
            {
                return plugin;
            }
        }

        return null;
    }
}

/// A plugin a template's player links: its id and the version its manifest names.
[Serialized]
public sealed partial class TemplatePlugin
{
    public string Id = string.Empty;

    public string Version = string.Empty;
}
