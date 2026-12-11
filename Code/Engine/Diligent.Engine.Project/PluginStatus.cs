using System;
using System.Collections.Generic;
using Diligent.Runtime;

namespace Diligent.Engine.Project;

/// What became of a project's plugin entry in a host.
public enum PluginState : byte
{
    Loaded,

    /// Not enabled on the host's platform: absent, as the entry asks.
    NotEnabled,

    /// Compiled in, and refused (the reason says why).
    Refused,

    /// Not in this host: its entry and settings are kept as written.
    Missing,

    /// In this host, enabled since it opened the project: it loads when the project next opens.
    Pending,
}

/// A plugin state's name as the tools report it.
public static class PluginStateNames
{
    public static string NameOf(PluginState state) => state switch
    {
        PluginState.Loaded => "loaded",
        PluginState.NotEnabled => "notEnabled",
        PluginState.Refused => "refused",
        PluginState.Pending => "pending",

        // Missing.
        _ => "missing",
    };
}

/// What became of one entry, so the editor and the tools report a project's plugins the same way.
public sealed class PluginStatus
{
    public PluginState State = PluginState.Missing;

    /// Why it is not loaded; empty when it is.
    public string Reason = string.Empty;

    /// The platforms the entry names that its manifest lacks.
    public List<string> UnsupportedPlatforms { get; } = [];

    /// Its state's name as the tools report it.
    public string StateName => PluginStateNames.NameOf(State);

    /// The status of `entry` in `host`, the process's plugin host after it enabled the project's
    /// entries; a null host is one that enables no plugins, where every entry is missing.
    public static void Of(EnabledPlugin entry, PluginHost? host, PluginStatus outStatus)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(outStatus);

        string id = entry.Id;
        if (host == null)
        {
            outStatus.State = PluginState.Missing;
            outStatus.Reason = $"plugin '{id}' is not loaded: this host loads no plugins";
            return;
        }

        PluginManifest? manifest = host.Manifest(id);
        if (manifest != null)
        {
            entry.UnsupportedPlatforms(manifest, outStatus.UnsupportedPlatforms);
        }

        if (host.IsLoaded(id))
        {
            outStatus.State = PluginState.Loaded;
            return;
        }

        PluginLoadReport report = host.Report;
        foreach (string absent in report.NotEnabled)
        {
            if (string.Equals(absent, id, StringComparison.Ordinal))
            {
                outStatus.State = PluginState.NotEnabled;
                outStatus.Reason = $"plugin '{id}' is not enabled on {host.Platform}";
                return;
            }
        }

        PluginRefusal? refusal = report.FindRefusal(id);
        if ((refusal != null) && host.Knows(id))
        {
            outStatus.State = PluginState.Refused;
            outStatus.Reason = refusal.Reason;
            return;
        }

        if (host.Knows(id) && (refusal == null))
        {
            // The host offers it, but did not load the project's plugins with it enabled.
            outStatus.State = PluginState.Pending;
            outStatus.Reason =
                $"plugin '{id}' was enabled after the project opened: it loads when the project next opens";
            return;
        }

        outStatus.State = PluginState.Missing;
        outStatus.Reason = $"plugin '{id}' is not in this build";
    }
}
