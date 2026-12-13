using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Runtime;

namespace Particles;

/// Particles.Editor: the Editor part of the engine's official particles package, which only the
/// editor loads. Load adds the particle effect's page to the editor's page registry and its
/// thumbnails to the thumbnail service, where the editor offers its context and page services;
/// Unload removes both, since they run this part's code.
public sealed class ParticlesEditorPart : PluginPart
{
    /// The package's manifest, carried as this part's own resource: see ParticlesEnginePart.
    public const string ManifestResource = "Particles.Editor.Plugin.xml";

    private static string? s_manifest;

    /// The page factory's key while loaded; nought while not.
    private ulong m_page;

    /// The thumbnail generator while loaded, the service's; null while not.
    private ParticleThumbnailGenerator? m_thumbnails;

    public override string PluginId => "particles";

    public override PluginPartKind Kind => PluginPartKind.Editor;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EditorContext? editor = context.Find<EditorContext>();
        AssetPageServicesSource? services = context.Find<AssetPageServicesSource>();
        if ((editor == null) || (services == null))
        {
            return;
        }

        m_page = ParticleEditor.Register(editor, services);
        if (editor.Thumbnails != null)
        {
            m_thumbnails = new ParticleThumbnailGenerator();
            editor.Thumbnails.RegisterSceneGenerator(m_thumbnails);
        }
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EditorContext? editor = context.Find<EditorContext>();
        if (editor != null)
        {
            if (m_page != 0)
            {
                editor.RemovePageFactory(m_page);
            }

            if ((m_thumbnails != null) && (editor.Thumbnails != null))
            {
                editor.Thumbnails.RemoveSceneGenerator(m_thumbnails);
            }
        }

        m_page = 0;
        m_thumbnails = null;
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new ParticlesEditorPart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(ParticlesEditorPart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
