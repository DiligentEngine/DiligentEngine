using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Physics;
using Diligent.Runtime;

namespace PhysicsJolt;

/// PhysicsJolt.Engine: the Engine part of the engine's official Jolt package, loaded by every host
/// whose project enables it. It provides the physics.backend slot: its load registers the Jolt
/// backend and makes it the active one, so a scene's world and the collision cook are Jolt's, and
/// its unload takes the backend out again. The part registers itself as its assembly loads, so
/// linking it is all a host does; the project's entry enables it.
public sealed class PhysicsJoltEnginePart : PluginPart
{
    public const string PluginIdentifier = "physics_jolt";

    /// The package's manifest, carried as this part's own resource: see ParticlesEnginePart.
    public const string ManifestResource = "PhysicsJolt.Engine.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        JoltPhysics.Register();
        _ = PhysicsBackends.SetActive(JoltPhysics.BackendId);
    }

    public override void Unload(PluginContext context) => JoltPhysics.Unregister();

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new PhysicsJoltEnginePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(PhysicsJoltEnginePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
