using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Audio;
using Diligent.Runtime;

namespace AudioMiniaudio;

/// AudioMiniaudio.Engine: the Engine part of the engine's official miniaudio package, loaded by
/// every host whose project enables it. It provides the audio.backend slot: its load registers the
/// miniaudio backend and makes it the active one, before the audio plugin's subsystem opens its
/// output (audio depends on the slot, so this loads first), and its unload takes it out again, as
/// its code goes with the plugin. The part registers itself as its assembly loads, so linking it is
/// all a host does; the project's entry enables it.
public sealed class AudioMiniaudioEnginePart : PluginPart
{
    public const string PluginIdentifier = "audio_miniaudio";

    /// The package's manifest, carried as this part's own resource: see ParticlesEnginePart.
    public const string ManifestResource = "AudioMiniaudio.Engine.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context) => MiniaudioAudioBackend.Register();

    public override void Unload(PluginContext context) => _ = MiniaudioAudioBackend.Unregister();

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new AudioMiniaudioEnginePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(AudioMiniaudioEnginePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
