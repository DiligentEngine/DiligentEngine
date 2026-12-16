using System;
using System.Collections.Generic;
using Diligent.Core.IO;

using IoPath = System.IO.Path;
using Diligent.VFS;

namespace Diligent.Editor.Project;

/// The templates available to an export: every bundle under the templates root, plus the host
/// implicit template synthesized from the player beside the running tool. An imported template
/// out-ranks the host for the same platform and config.
public sealed class TemplateRegistry
{
    private readonly List<ExportTemplate> m_templates = [];

    public int Count => m_templates.Count;

    /// Rescans: the bundles under `templatesRoot`, empty for none, and the host from `playerDir`.
    public void Refresh(string templatesRoot, string playerDirectory)
    {
        m_templates.Clear();
        if (!string.IsNullOrEmpty(templatesRoot) && FileSystem.DirectoryExists(templatesRoot))
        {
            List<string> names = [];
            _ = FileSystem.ListDirectory(templatesRoot, (name, isDirectory) =>
            {
                if (isDirectory)
                {
                    names.Add(name.ToString());
                }
            });

            names.Sort(StringComparer.Ordinal);
            NativeFileSystem rootFileSystem = new NativeFileSystem(templatesRoot);
            foreach (string name in names)
            {
                ExportTemplate template = new ExportTemplate();
                if (ExportTemplates.LoadManifest(rootFileSystem, template,
                    IoPath.Join(name, ExportTemplates.ManifestFile)).IsOk)
                {
                    template.Directory = IoPath.Join(templatesRoot, name);
                    template.IsHost = false;
                    m_templates.Add(template);
                }
            }
        }

        ExportTemplate host = new ExportTemplate();
        ExportTemplates.SynthesizeHost(playerDirectory, host);
        m_templates.Add(host);
    }

    public ExportTemplate At(int index) => m_templates[index];

    public ExportTemplate? FindById(string id)
    {
        foreach (ExportTemplate template in m_templates)
        {
            if (template.Id == id)
            {
                return template;
            }
        }

        return null;
    }

    /// The exact platform and config, an imported bundle before the host; else the best of the
    /// platform, preferring Release, imported before host.
    public ExportTemplate? FindBy(string platform, string config)
    {
        string wantConfig = string.IsNullOrEmpty(config) ? "Release" : config;
        ExportTemplate? exactHost = null;
        foreach (ExportTemplate template in m_templates)
        {
            if ((template.Platform != platform) || (template.EffectiveConfig != wantConfig))
            {
                continue;
            }

            if (template.IsHost)
            {
                exactHost = template;
            }
            else
            {
                return template;
            }
        }

        if (exactHost != null)
        {
            return exactHost;
        }

        ExportTemplate? bestImported = null;
        bool bestImportedRelease = false;
        ExportTemplate? bestHost = null;
        bool bestHostRelease = false;
        foreach (ExportTemplate template in m_templates)
        {
            if (template.Platform != platform)
            {
                continue;
            }

            bool isRelease = template.EffectiveConfig == "Release";
            if (template.IsHost)
            {
                if ((bestHost == null) || (isRelease && !bestHostRelease))
                {
                    bestHost = template;
                    bestHostRelease = isRelease;
                }
            }
            else if ((bestImported == null) || (isRelease && !bestImportedRelease))
            {
                bestImported = template;
                bestImportedRelease = isRelease;
            }
        }

        return bestImported ?? bestHost;
    }

    /// The host's own template for `platform`, the one beside the running tool; null when this
    /// host is another platform. What a published player's export reads its plugins' packages from,
    /// whatever template the preset names: the player itself comes from the publish.
    public ExportTemplate? Host(string platform)
    {
        foreach (ExportTemplate template in m_templates)
        {
            if (template.IsHost && (template.Platform == platform))
            {
                return template;
            }
        }

        return null;
    }

    public ExportTemplate? Resolve(ExportPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        return (preset.TemplateId.Length == 0)
            ? FindBy(preset.Platform, preset.Config)
            : FindById(preset.TemplateId);
    }
}
