using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Runtime;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// Which player a preset's dist runs, and whether the project's plugins let the export go ahead.
public sealed class PlayerChoice
{
    /// The project's own player (ProjectBuild's), not the template's.
    public bool OwnPlayer;

    /// Which player and why, for the result and the log.
    public string Reason = string.Empty;

    /// Why the export cannot go ahead (empty when it can).
    public string Refusal = string.Empty;

    /// The plugins the project enables on the preset's platform.
    public List<string> Enabled { get; } = [];
}

/// What the project's plugins mean for an export: the player it ships, the refusals, and the
/// plugins' deploy files beside it.
///
/// WHAT THE SCRIPTING TOOK WITH IT. The Beef had two more jobs here, and both were a script
/// language's: `AbsentPluginTypes` asked every script surface which TYPES a plugin contributed, and
/// `CheckScriptsOn` then re-checked every script asset with those types hidden, so an export was
/// refused when a script used a plugin the project did not enable on that platform. There is no
/// script surface in this engine and a behaviour is C#: a behaviour that uses a plugin's types
/// names them at compile time, so its assembly would not build without the plugin, and the question
/// is the compiler's rather than the exporter's. `ChoosePlayer` keeps its own plugin refusals, which
/// are about the PLAYER and not about scripts; the language loop it ended with went the same way,
/// since `ProjectSettings.LanguagesBecamePlugins` is empty here.
public static class ExportPlugins
{
    /// The manifest of the plugin `entry` names: its project package's, else the copy the template
    /// carries (plugins/&lt;id&gt;/ in an imported one, the checkout's package for the host template).
    /// False when there is none.
    public static bool FindManifest(EditorProject project, ExportTemplate template,
        EnabledPlugin entry, PluginManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string directory = PackageDirectory(project, template, entry);
        if (directory.Length == 0)
        {
            return false;
        }

        return PluginManifest.Load(directory, manifest).IsOk && (manifest.Id == entry.Id);
    }

    /// Where `entry`'s plugin's files are for an export with `template`: the project's package, the
    /// template's plugins/&lt;id&gt;/, or for the host template the checkout's package. Empty for none.
    public static string PackageDirectory(EditorProject project, ExportTemplate template,
        EnabledPlugin entry)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Path.Length > 0)
        {
            return IoPath.Join(project.Directory, entry.Path);
        }

        if (template.IsHost)
        {
            _ = PluginPackages.FindPackage(template.PackagesRoot, entry.Id, out string found);
            return found;
        }

        string carried = IoPath.Join(template.Directory, ExportTemplates.PluginsDirectory, entry.Id);
        return FileSystem.DirectoryExists(carried) ? carried : string.Empty;
    }

    /// The player for `platform`'s dist, or why there is none: the project's own when a package of
    /// its own is enabled there (a host platform's preset only: another platform's export takes a
    /// template, and no template carries a project's package); else the template's, when it carries
    /// every plugin enabled there at a version at least the one the plugin's manifest names. Refused
    /// for an entry enabled on a platform its plugin does not support, a plugin in no package the
    /// export can find, and a plugin the template lacks or carries older, each named. For a
    /// `published` player (compiled for the export) only the first two refuse, and `template` gives
    /// only where the plugins' packages are.
    public static void ChoosePlayer(EditorProject project, ExportTemplate template, string platform,
        PlayerChoice outChoice, bool published = false)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(outChoice);
        foreach (EnabledPlugin entry in project.Settings.Plugins)
        {
            PluginManifest manifest = new PluginManifest();
            if (!FindManifest(project, template, entry, manifest))
            {
                outChoice.Refusal = string.Format(CultureInfo.InvariantCulture,
                    "plugin '{0}' is in no package the export can find (the project's or the template's)",
                    entry.Id);
                return;
            }

            PluginEnablement enablement = entry.EnablementOn(manifest, platform);
            if (enablement == PluginEnablement.NotEnabled)
            {
                continue;
            }

            if (enablement == PluginEnablement.Unsupported)
            {
                outChoice.Refusal = string.Format(CultureInfo.InvariantCulture,
                    "plugin '{0}' is enabled on {1}, which it does not support", entry.Id, platform);
                return;
            }

            outChoice.Enabled.Add(entry.Id);

            // A published player compiles in every plugin enabled on its platform, the project's
            // own packages among them: no template's player has to carry one.
            if (published)
            {
                continue;
            }

            if (entry.Path.Length > 0)
            {
                if (platform != BuildLayout.HostPlatformName)
                {
                    outChoice.Refusal = string.Format(CultureInfo.InvariantCulture,
                        "the project's own package '{0}' is enabled on {1}, whose export takes a template, and a template carries no project package",
                        entry.Id, platform);
                    return;
                }

                if (!outChoice.OwnPlayer)
                {
                    outChoice.OwnPlayer = true;
                    outChoice.Reason =
                        $"the project's own package '{entry.Id}' is enabled on {platform}";
                }

                continue;
            }

            TemplatePlugin? carried = template.FindPlugin(entry.Id);
            if (carried == null)
            {
                outChoice.Refusal = string.Format(CultureInfo.InvariantCulture,
                    "template '{0}' does not carry plugin '{1}' (make the template from a player that links it)",
                    template.Id, entry.Id);
                return;
            }

            Result<PluginVersion> have = PluginVersion.Parse(carried.Version);
            Result<PluginVersion> want = PluginVersion.Parse(manifest.Version);
            if (!have.TryGetValue(out PluginVersion haveVersion)
                || !want.TryGetValue(out PluginVersion wantVersion)
                || !PluginVersion.AtLeast(haveVersion, wantVersion))
            {
                outChoice.Refusal = string.Format(CultureInfo.InvariantCulture,
                    "template '{0}' carries plugin '{1}' {2}, older than {3}", template.Id,
                    entry.Id, carried.Version, manifest.Version);
                return;
            }
        }

        if (!outChoice.OwnPlayer)
        {
            outChoice.Reason =
                $"template '{template.Id}' carries every plugin enabled on {platform}";
        }
    }

    /// The deploy files of the plugins `choice` enables for `platform`, beside the player in
    /// `outDirectory`, from where each plugin's files are (PackageDirectory). False (logged) when a
    /// deploy file a manifest lists is missing.
    public static bool StageDeployFiles(EditorProject project, ExportTemplate template,
        PlayerChoice choice, string platform, string outDirectory, ref int staged)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(choice);
        foreach (EnabledPlugin entry in project.Settings.Plugins)
        {
            if (!choice.Enabled.Contains(entry.Id))
            {
                continue;
            }

            string directory = PackageDirectory(project, template, entry);
            PluginManifest manifest = new PluginManifest();
            if ((directory.Length == 0) || PluginManifest.Load(directory, manifest).IsError)
            {
                continue;
            }

            PluginPlatform? target = manifest.FindPlatform(platform);
            if (target == null)
            {
                continue;
            }

            foreach (string file in target.Deploy)
            {
                if (!ExportTemplates.CopyFile(directory, file, outDirectory,
                    IoPath.GetFileName(file)))
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"Export: plugin '{entry.Id}': its deploy file '{file}' for {platform} is missing");
                    return false;
                }

                staged++;
            }
        }

        return true;
    }
}

/// The presets dialog's headless half: the set loaded or defaulted, edited with unique names,
/// saved.
public sealed class ExportPresetsController
{
    private readonly ExportPresetSet m_set = new ExportPresetSet();

    /// The unread file is still there: Save never writes over it.
    private bool m_saveRefused;

    /// Why the last Load did not read the project's presets; empty when it did, or there were none.
    public string LoadProblem { get; private set; } = string.Empty;

    public int Count => m_set.Presets.Count;

    public ExportPresetSet Set => m_set;

    /// Loads the project's export_presets.xml. When it is absent (the first export), seeds the built
    /// in default so the panel always has something to show and export. When it is there but does
    /// not read, it is set aside first ("export_presets.xml.unreadable", LoadProblem says where) so
    /// saving the defaults never writes over the presets it held; when it cannot be moved, Save
    /// refuses instead.
    public void Load(VFS.IFileSystem projectFs)
    {
        m_set.Presets.Clear();
        LoadProblem = string.Empty;
        m_saveRefused = false;
        Result loaded = ExportPresetsFile.Load(projectFs, m_set);
        if (loaded.IsOk)
        {
            return;
        }

        ExportPresetsFile.Defaults(m_set);
        if (loaded.Error == ErrorCode.NotFound)
        {
            return;
        }

        if (VFS.UnreadableFiles.SetAside(projectFs, ExportPresetsFile.FileName,
            out string aside).IsOk)
        {
            LoadProblem = string.Format(CultureInfo.InvariantCulture,
                "{0} could not be read; it was moved to {1} and the presets start again",
                ExportPresetsFile.FileName, aside);
        }
        else
        {
            LoadProblem = string.Format(CultureInfo.InvariantCulture,
                "{0} could not be read, nor moved aside; the presets are not saved over it",
                ExportPresetsFile.FileName);
            m_saveRefused = true;
        }

        GlobalLogger.Log(LogLevel.Error, $"Export: {LoadProblem}");
    }

    /// Refused over a file Load could not read or set aside.
    public Result Save(VFS.IWritableFileSystem projectFs) =>
        m_saveRefused
            ? Result.Fail(ErrorCode.InvalidArgument)
            : ExportPresetsFile.Save(projectFs, m_set);

    public ExportPreset At(int index) => m_set.Presets[index];

    /// A COPY of `preset` appended under a unique name; the index it landed at.
    public int Add(ExportPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ExportPreset copy = new ExportPreset();
        preset.CopyTo(copy);
        copy.Name = UniqueName(copy.Name, -1);
        m_set.Presets.Add(copy);
        return m_set.Presets.Count - 1;
    }

    /// Replaces the preset at `index` with a copy of `preset`, its name unique among the others.
    public void Update(int index, ExportPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if ((index < 0) || (index >= m_set.Presets.Count))
        {
            return;
        }

        ExportPreset copy = new ExportPreset();
        preset.CopyTo(copy);
        copy.Name = UniqueName(copy.Name, index);
        m_set.Presets[index] = copy;
    }

    /// The original still present, the copy gets " Copy".
    public int Duplicate(int index)
    {
        if ((index < 0) || (index >= m_set.Presets.Count))
        {
            return index;
        }

        return Add(m_set.Presets[index]);
    }

    public void Remove(int index)
    {
        if ((index >= 0) && (index < m_set.Presets.Count))
        {
            m_set.Presets.RemoveAt(index);
        }
    }

    /// The stem, or "&lt;stem&gt; Copy", or "&lt;stem&gt; Copy N", whichever is free among the presets other
    /// than `skip`.
    public string UniqueName(string stem, int skip)
    {
        string root = string.IsNullOrEmpty(stem) ? "Preset" : stem;
        if (!Taken(root, skip))
        {
            return root;
        }

        string first = $"{root} Copy";
        if (!Taken(first, skip))
        {
            return first;
        }

        for (int n = 2; ; n++)
        {
            string candidate = $"{root} Copy {n}";
            if (!Taken(candidate, skip))
            {
                return candidate;
            }
        }
    }

    private bool Taken(string candidate, int skip)
    {
        for (int i = 0; i < m_set.Presets.Count; i++)
        {
            if ((i != skip) && (m_set.Presets[i].Name == candidate))
            {
                return true;
            }
        }

        return false;
    }
}
