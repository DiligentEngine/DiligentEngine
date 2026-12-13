using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Engine.Composition;
using Diligent.Engine.Domain;
using Diligent.Runtime;
using Diligent.Sequencing;

namespace Dialogue;

/// Dialogue.Engine: the dialogue plugin's runtime, the Engine part of the engine's official
/// dialogue package, loaded by every host whose project enables it. Its load registers the plugin's
/// cooked types and its sequence track kind (Dialogue Lines), reads the project's settings for the
/// plugin into DialogueSettings (the host holds them while the plugin is loaded; Project Settings
/// edits that object) and, in a host that offers the engine's service, adds the dialogue's domain
/// (the factories that load a cooked dialogue file and a cooked cast) and a runner to every run.
/// What it registers and adds is recorded and taken out again when the plugin unloads. The part
/// registers itself as its assembly loads, so linking it is all a host does; the project's entry
/// enables it.
///
/// THE SCRIPT SERVICE IS GONE with the scripting: the Beef also added a `Dialogue` facade to every
/// run and an idle one for a script outside every run, and published the plugin's script types. A
/// behaviour reaches the runner as a run service, so neither exists here.
public sealed class DialogueEnginePart : PluginPart
{
    public const string PluginIdentifier = "dialogue";

    /// The package's manifest, carried as this part's own resource: see DialoguePipelinePart.
    public const string ManifestResource = "Dialogue.Engine.Plugin.xml";

    private static string? s_manifest;
    private static DomainModule? s_domain;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    /// The dialogue's domain: its resources, no scene content. Built on first use, lives for the
    /// process (the composition borrows it while the plugin is loaded).
    public static DomainModule Domain => s_domain ??= new DomainModule(PluginIdentifier, null,
        [DialogueResources.Module]);

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        DialogueResources.RegisterAll();

        // The line track joins the engine's track kinds. A load is recorded and reversed on
        // unload, so it registers nothing of the engine's (their base kinds are the engine's to
        // register).
        SequenceTracks.Register<DialogueLineTrack>();
        DialogueSettings? settings = context.Settings<DialogueSettings>();
        EnginePluginServices? engine = context.Find<EnginePluginServices>();
        if (engine == null)
        {
            return;
        }

        _ = engine.AddDomain(Domain);
        if (settings != null)
        {
            _ = engine.AddRunService(DialogueRun.Contribution(settings));
        }
    }

    public override void Unload(PluginContext context) =>
        SequenceTracks.Unregister<DialogueLineTrack>();

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new DialogueEnginePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(DialogueEnginePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
