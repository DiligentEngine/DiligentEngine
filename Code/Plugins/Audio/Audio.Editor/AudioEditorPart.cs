using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Runtime;

namespace Diligent.Editor.Audio;

/// Audio.Editor: the Editor part of the engine's official audio package, which only the editor
/// loads. Load adds the audio pages (the clip's audition page, the sound cue, the bus layout), the
/// sound file import preview, the clip thumbnails and the Game audio preference; Unload takes each
/// back, since they run this part's code.
public sealed class AudioEditorPart : PluginPart
{
    /// The package's manifest, carried as this part's own resource: see ParticlesEnginePart.
    public const string ManifestResource = "Audio.Editor.Plugin.xml";

    private static string? s_manifest;

    /// What Load added, while loaded.
    private AudioEditorRegistration m_added;

    public override string PluginId => "audio";

    public override PluginPartKind Kind => PluginPartKind.Editor;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        AudioEditorSerializables.Register();
        EditorContext? editor = context.Find<EditorContext>();
        AssetPageServicesSource? services = context.Find<AssetPageServicesSource>();
        if ((editor == null) || (services == null))
        {
            return;
        }

        m_added = AudioEditor.Register(editor, services);
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EditorContext? editor = context.Find<EditorContext>();
        if (editor != null)
        {
            AudioEditor.Unregister(editor, m_added);
        }

        m_added = default;
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new AudioEditorPart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(AudioEditorPart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
