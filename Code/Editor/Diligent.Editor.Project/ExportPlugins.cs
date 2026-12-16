using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Runtime;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// Whether the project's plugins let an export go ahead, and which they enable on its platform.
public sealed class PlayerChoice
{
    /// Which player and why, for the result and the log.
    public string Reason = string.Empty;

    /// Why the export cannot go ahead (empty when it can).
    public string Refusal = string.Empty;

    /// The plugins the project enables on the preset's platform.
    public List<string> Enabled { get; } = [];
}

/// What the project's plugins mean for an export: the refusals, and the plugins' deploy files
/// beside the player.
///
/// A plugin's files are found in the project's own package, else the engine checkout's packages
/// (`packagesRoot`, its Code/Plugins), else, for an export that copies a template's player (an
/// Android app), the copy the template carries. A published player compiles in every plugin its
/// project enables, so only a template's player has to carry them.
public static class ExportPlugins
{
    /// The manifest of the plugin `entry` names, false when there is none (see the class for
    /// where it is looked for).
    public static bool FindManifest(EditorProject project, EnabledPlugin entry, string packagesRoot,
        ExportTemplate? template, PluginManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string directory = PackageDirectory(project, entry, packagesRoot, template);
        if (directory.Length == 0)
        {
            return false;
        }

        return PluginManifest.Load(directory, manifest).IsOk && (manifest.Id == entry.Id);
    }

    /// Where `entry`'s plugin's files are: the project's package, the template's plugins/&lt;id&gt;/
    /// when a template is given, else the checkout's package. Empty for none.
    public static string PackageDirectory(EditorProject project, EnabledPlugin entry,
        string packagesRoot, ExportTemplate? template)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Path.Length > 0)
        {
            return IoPath.Join(project.Directory, entry.Path);
        }

        if (template != null)
        {
            string carried = IoPath.Join(template.Directory, ExportTemplates.PluginsDirectory,
                entry.Id);
            return FileSystem.DirectoryExists(carried) ? carried : string.Empty;
        }

        _ = PluginPackages.FindPackage(packagesRoot, entry.Id, out string found);
        return found;
    }

    /// Whether the project's plugins let an export for `platform` go ahead. Refused for an entry
    /// enabled on a platform its plugin does not support, and a plugin in no package the export can
    /// find. With a `template` (whose prebuilt player ships), also for a project's own package
    /// enabled there, which no template carries, and a plugin the template lacks or carries older,
    /// each named.
    public static void ChoosePlayer(EditorProject project, string platform, string packagesRoot,
        ExportTemplate? template, PlayerChoice outChoice)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(outChoice);
        foreach (EnabledPlugin entry in project.Settings.Plugins)
        {
            PluginManifest manifest = new PluginManifest();
            if (!FindManifest(project, entry, packagesRoot, template, manifest))
            {
                outChoice.Refusal = string.Format(CultureInfo.InvariantCulture,
                    "plugin '{0}' is in no package the export can find", entry.Id);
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
            if (template == null)
            {
                continue;
            }

            if (entry.Path.Length > 0)
            {
                outChoice.Refusal = string.Format(CultureInfo.InvariantCulture,
                    "the project's own package '{0}' is enabled on {1}, whose export takes a template, and a template carries no project package",
                    entry.Id, platform);
                return;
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

        outChoice.Reason = (template == null)
            ? "the game is compiled into a player published for this export"
            : $"template '{template.Id}' carries every plugin enabled on {platform}";
    }

    /// The deploy files of the plugins `choice` enables for `platform`, beside the player in
    /// `outDirectory`, from where each plugin's files are (PackageDirectory). False (logged) when a
    /// deploy file a manifest lists is missing.
    public static bool StageDeployFiles(EditorProject project, string packagesRoot,
        ExportTemplate? template, PlayerChoice choice, string platform, string outDirectory,
        ref int staged)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(choice);
        foreach (EnabledPlugin entry in project.Settings.Plugins)
        {
            if (!choice.Enabled.Contains(entry.Id))
            {
                continue;
            }

            string directory = PackageDirectory(project, entry, packagesRoot, template);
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
