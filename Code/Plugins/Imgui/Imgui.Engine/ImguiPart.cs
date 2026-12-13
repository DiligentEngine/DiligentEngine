using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Runtime;
using Diligent.Runtime.Client;

namespace Imgui;

/// Imgui.Engine's part. Its load adds the ImguiSubsystem to the process's subsystems, from the
/// client services a windowed application offers (its graphics device and data mount); a process
/// with no window or no device offers none, and nothing is added. The application still drives it
/// each frame (NewFrame, then its widgets, then Render).
public sealed class ImguiEnginePart : PluginPart, IDisposable
{
    public const string PluginIdentifier = "imgui";

    /// The package's manifest, carried as this part's own resource: see ParticlesEnginePart.
    public const string ManifestResource = "Imgui.Engine.Plugin.xml";

    private static string? s_manifest;

    /// The subsystem its load added, OWNED here (the manager borrows it): one host per process.
    private ImguiSubsystem? m_subsystem;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ClientServices? client = context.Find<ClientServices>();
        if ((client == null) || (client.Host == null) || (client.Data == null))
        {
            return;
        }

        if ((client.Host.Graphics == null) || (client.Host.Graphics.Raw == null))
        {
            return;
        }

        if (context.Subsystems == null)
        {
            return;
        }

        m_subsystem = new ImguiSubsystem(client.Host.Graphics.Raw,
            client.Host.Graphics.FramesInFlight, client.Data);
        context.Subsystems.RegisterSubsystem(m_subsystem);
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (m_subsystem == null)
        {
            return;
        }

        context.Subsystems?.RemoveSubsystem<ImguiSubsystem>();

        // The part OWNS it, where the Beef deleted it here: a removed subsystem's shutdown has
        // already run, and this releases the shader host and the context it still holds.
        m_subsystem.Dispose();
        m_subsystem = null;
    }

    /// The part OWNS the subsystem it added, so it answers for it: a host that drops a part
    /// without unloading it still releases the shader host and the ImGui context.
    public void Dispose()
    {
        m_subsystem?.Dispose();
        m_subsystem = null;
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new ImguiEnginePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(ImguiEnginePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
