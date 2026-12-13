using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Engine.Composition;
using Diligent.Engine.Render;
using Diligent.Runtime;
using Diligent.Scenes;

namespace Particles;

/// Particles.Engine: the Engine part of the engine's official particles package, loaded by every
/// host whose project enables it. Its load registers the cooked effect's types in every host (a
/// cook reads them as a player does) and, where the engine offers its service, adds the particle
/// manager to every scene, live ones included, and the particles domain (the effect's factory). A
/// host that renders gets the ParticleSubsystem, which registers its renderer. What it adds
/// through the service is recorded and taken out when the plugin unloads; Unload takes the
/// subsystem back, which the recording does not hold. The part registers itself as its assembly
/// loads, so linking it is all a host does; the project's entry enables it.
///
/// THE SCRIPT SURFACE IS GONE with the scripting: the Beef also published the `scene.Particles`
/// facade and the component to the script surfaces, and a behaviour reaches the manager as a
/// scene system instead.
public sealed class ParticlesEnginePart : PluginPart
{
    public const string PluginIdentifier = "particles";

    /// The package's manifest, carried as this part's own resource: see DialoguePipelinePart.
    public const string ManifestResource = "Particles.Engine.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ParticleResources.RegisterAll();
        EnginePluginServices? engine = context.Find<EnginePluginServices>();
        if (engine != null)
        {
            // THE SCENE MANAGER GOES IN STATICALLY, which the composition's own row records: it
            // reaches only the global contributions, so the service a part found is what says the
            // host offers one at all.
            EnginePluginServices.AddSceneManager(new SceneModuleContribution
            {
                Id = PluginIdentifier,
                Install = ParticleScene.AddParticleSceneManagers,
                SystemType = typeof(ParticleEffectComponentManager),
            });

            _ = engine.AddDomain(ParticlesDomain.Module);
        }

        if ((context.Subsystems != null)
            && (context.Subsystems.GetSubsystem<RenderSubsystem>() != null))
        {
            _ = context.Subsystems.AddSubsystem<ParticleSubsystem>();
        }
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Subsystems?.RemoveSubsystem<ParticleSubsystem>();
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new ParticlesEnginePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(ParticlesEnginePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
