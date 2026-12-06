using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Runtime;

/// The kind of process enabling plugins.
public enum HostRole : byte
{
    Player,
    Editor,
    Cook,
    Export,
    Mcp,
}

public static class HostRoles
{
    public const int Count = 5;

    /// Whether a host of this role takes parts of <paramref name="kind"/>: a player has no use
    /// for an asset importer, and a cook has no window to put an editor page in.
    public static bool Loads(this HostRole role, PluginPartKind kind)
    {
        if (kind == PluginPartKind.Engine)
        {
            return true;
        }

        if (kind == PluginPartKind.Pipeline)
        {
            return role != HostRole.Player;
        }

        if (kind == PluginPartKind.Tooling)
        {
            return role is HostRole.Editor or HostRole.Export or HostRole.Mcp;
        }

        return role == HostRole.Editor; // an Editor part
    }
}

/// What a part's load and unload are handed: the host's services, as far as its role has them,
/// and the project's settings for the plugin. One context per plugin, shared by its parts, alive
/// from the plugin's load to its unload.
public sealed class PluginContext
{
    private readonly HostRole m_role;
    private readonly SubsystemManager m_subsystems;
    private readonly string m_pluginId;

    /// The host's, which outlives every context; null for none.
    private readonly Dictionary<Type, object>? m_services;

    /// The project entry's settings, read by Settings&lt;T&gt;.
    private readonly List<byte> m_settingsXml = [];

    /// The settings object a part asked for; null until one did.
    private object? m_settings;
    private bool m_settingsRead = true;

    /// <paramref name="subsystems"/> and <paramref name="services"/> outlive the context;
    /// <paramref name="settings"/> is copied.
    public PluginContext(HostRole role, SubsystemManager subsystems, string pluginId,
        Dictionary<Type, object>? services = null, ReadOnlySpan<byte> settings = default)
    {
        m_role = role;
        m_subsystems = subsystems;
        m_pluginId = pluginId ?? string.Empty;
        m_services = services;
        m_settingsXml.AddRange(settings);
    }

    public HostRole Role => m_role;

    public SubsystemManager Subsystems => m_subsystems;

    public string PluginId => m_pluginId;

    /// The host's service of type T, or null when this host has none (a cook has no window, so no
    /// application host): a part checks, and leaves out what the host cannot support. Foundation's
    /// Runtime cannot name the engine's, the pipeline's or the editor's services; the layer that
    /// owns each provides it (PluginHost.Provide).
    public T? Find<T>()
        where T : class =>
        m_services is not null && m_services.TryGetValue(typeof(T), out object? found)
            ? (T)found
            : null;

    /// The plugin's settings, read from the project's entry into T, its settings type, on the
    /// first call (T's defaults when the entry has none); every part asking for them shares one
    /// object, alive until the plugin unloads. A plugin has one settings type: null when an
    /// earlier call named another. When the entry's settings do not read as a T, the defaults are
    /// used and SettingsRead says so, so an editor never writes them over what it could not read.
    public T? Settings<T>()
        where T : class, ISerializable, new()
    {
        if (m_settings is not null)
        {
            return m_settings.GetType() == typeof(T) ? (T)m_settings : null;
        }

        T settings = new T();
        m_settings = settings;

        if (ReadSettings(settings).IsError)
        {
            m_settingsRead = false;
            m_settings = new T(); // the defaults, not what the reader left
        }

        return (T)m_settings;
    }

    /// The settings object a part asked for (Settings&lt;T&gt;), or null when none did.
    public object? SettingsObject => m_settings;

    /// False when the project's settings did not read into the plugin's type.
    public bool SettingsRead => m_settingsRead;

    private Diligent.Core.Result ReadSettings(ISerializable into) =>
        EnabledPlugin.ReadSettings(m_settingsXml.ToArray(), into);
}

/// One part of a plugin package, compiled into this binary: its load and unload, nothing else. A
/// part linked in but not enabled does no work: its load runs only when the host enables its
/// plugin. Every registration is explicit in Load; what the loader records (serializable types,
/// the recorders' tables) it reverses itself, and Unload removes the rest, such as a subsystem. A
/// package's part registers itself (PluginRegistry) and carries its package's manifest.
public abstract class PluginPart
{
    /// The manifest's id, checked against it when the plugin is enabled.
    public abstract string PluginId { get; }

    public abstract PluginPartKind Kind { get; }

    /// The package's Plugin.xml, carried in the binary, so a player with no package files on disk
    /// still checks versions, dependencies and slots. A registered part must have one; a part
    /// handed to PluginHost.AddLinked with its manifest needs none.
    ///
    /// Beef read the file at COMPILE time (`Compiler.ReadText`). A C# part has no comptime to do
    /// that in, so it supplies the text itself: an embedded resource, a generated constant or a
    /// raw string literal. What the host does with it is unchanged.
    public virtual string ManifestXml => string.Empty;

    public abstract void Load(PluginContext context);

    public virtual void Unload(PluginContext context)
    {
    }
}
