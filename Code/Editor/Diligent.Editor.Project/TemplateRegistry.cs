using System;
using System.Collections.Generic;
using Diligent.Core.IO;

using IoPath = System.IO.Path;
using Diligent.VFS;

namespace Diligent.Editor.Project;

/// The templates available to an Android export: every bundle under the templates root.
public sealed class TemplateRegistry
{
    private readonly List<ExportTemplate> m_templates = [];

    public int Count => m_templates.Count;

    /// Rescans the bundles under `templatesRoot`, empty for none.
    public void Refresh(string templatesRoot)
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
                    m_templates.Add(template);
                }
            }
        }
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

    /// The exact platform and config; else the best of the platform, preferring Release.
    public ExportTemplate? FindBy(string platform, string config)
    {
        string wantConfig = string.IsNullOrEmpty(config) ? "Release" : config;
        ExportTemplate? best = null;
        foreach (ExportTemplate template in m_templates)
        {
            if (template.Platform != platform)
            {
                continue;
            }

            if (template.EffectiveConfig == wantConfig)
            {
                return template;
            }

            if ((best == null) || ((template.EffectiveConfig == "Release")
                && (best.EffectiveConfig != "Release")))
            {
                best = template;
            }
        }

        return best;
    }

    public ExportTemplate? Resolve(ExportPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        return (preset.TemplateId.Length == 0)
            ? FindBy(preset.Platform, preset.Config)
            : FindById(preset.TemplateId);
    }
}
