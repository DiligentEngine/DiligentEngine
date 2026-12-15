using System;
using System.Collections.Generic;
using Diligent.Core.Logging;
using Diligent.Runtime;

namespace Diligent.Engine.Project;

/// A project's plugins into a host: the one step every host (the player, the editor, the tools)
/// takes when it opens a project.
public static class ProjectPlugins
{
    /// Enables the plugins `settings` enables into `host`, the process's plugin host for its role,
    /// after adding `parts`, the plugin parts this binary links (PluginRegistry.Parts in a host).
    /// What loaded is logged, and what did not, each with why; the report says the same. A plugin
    /// that does not load leaves its entry as it is.
    public static void Load(PluginHost host, ReadOnlySpan<PluginPart> parts,
        ProjectSettings settings, PluginLoadReport outReport)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Load(host, parts, settings.Plugins, outReport);
    }

    /// The same over `entries`, a part of the project's list: the plugins a host enables first,
    /// and the project's own packages it enables beside them once their code is in (a later load
    /// adds to what is loaded, PluginHost.Load).
    public static void Load(PluginHost host, ReadOnlySpan<PluginPart> parts,
        IReadOnlyList<EnabledPlugin> entries, PluginLoadReport outReport)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(outReport);

        if (host.AddParts(parts).IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Plugins: a plugin part linked into this build has a manifest that does not read");
        }

        PluginLoadReport report = new PluginLoadReport();
        host.Load(entries, report);
        foreach (string id in report.Loaded)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Plugins: plugin '{id}' loaded ({host.Role})");
        }

        foreach (PluginRefusal refusal in report.Refused)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Plugins: {refusal.Reason}; its entry and settings are kept");
        }

        report.CopyTo(outReport);
    }

    /// The same over the parts this binary links.
    public static void Load(PluginHost host, ProjectSettings settings,
        PluginLoadReport outReport) => Load(host, PluginRegistry.Parts, settings, outReport);
}
