using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Core.Logging;
using Diligent.Engine.Composition;
using Diligent.Runtime;
using Diligent.Scenes;

namespace NativeSample;

/// NativeSample.Engine: the game's runtime code, the Engine part of its plugin package, loaded by
/// every host.
///
/// Load is the one registration point: it adds the spin manager, which turns the entities with a
/// spin component, to every scene, live ones included, where the host offers the engine's service
/// (a host without one, such as the cook, offers none, and nothing is added). What it adds is
/// recorded and taken out again when the plugin unloads (the project closing). The part registers
/// itself as its assembly loads, so the host loading the package's parts is all it takes; the
/// project's entry enables it.
public sealed class NativeSampleEnginePart : PluginPart
{
    public const string PluginIdentifier = "nativesample";

    /// The id the part contributes the manager under.
    public const string SpinContribution = "nativesample.spin";

    /// The package's manifest, carried as this part's own resource.
    public const string ManifestResource = "NativeSample.Engine.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EnginePluginServices? engine = context.Find<EnginePluginServices>();
        if (engine == null)
        {
            return;
        }

        // THE SCENE MANAGER GOES IN STATICALLY: the service reaches only the global
        // contributions, so the service a part found is what says the host offers one at all.
        EnginePluginServices.AddSceneManager(new SceneModuleContribution
        {
            Id = SpinContribution,
            Install = InstallSpin,
            SystemType = typeof(SpinManager),
        });
        GlobalLogger.Log(LogLevel.Information, $"NativeSample loaded");
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new NativeSampleEnginePart());

    private static void InstallSpin(Scene scene) => _ = scene.AddSystem<SpinManager>();

    private static string ReadManifest()
    {
        using Stream? stream = typeof(NativeSampleEnginePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
