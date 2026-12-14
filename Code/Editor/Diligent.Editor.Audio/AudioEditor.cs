using System;
using Diligent.Audio.Pipeline;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;

namespace Diligent.Editor.Audio;

/// Opens an AudioClipAsset in the clip page; a page asks for its services when it is made.
public sealed class AudioClipPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public AudioClipPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(AudioClipAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset's fields by reflection; the editor is not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new AudioClipEditorPage(context, m_services.Make(), instance);
}

/// Opens a SoundCueAsset in the cue page; a page asks for its services when it is made.
public sealed class SoundCuePageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public SoundCuePageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(SoundCueAsset);

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset's fields by reflection; the editor is not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new SoundCueEditorPage(context, m_services.Make(), instance);
}

/// Opens an AudioBusLayoutAsset in the bus layout page; a page asks for its services when it is
/// made.
public sealed class AudioBusLayoutPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public AudioBusLayoutPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(AudioBusLayoutAsset);

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset's fields by reflection; the editor is not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new AudioBusLayoutEditorPage(context, m_services.Make(), instance);
}

/// The audio editor's composition: the asset serializables, the clip, sound cue and bus layout
/// pages, the sound files' import preview, the clip thumbnails when the context has a thumbnail
/// service, and the game audio preference.
public static class AudioEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context) for
    /// its services when it is made (the window exists by then).
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        AudioPipeline.RegisterAll();
        AudioEditorSerializables.Register();
        _ = context.Pages.Register(new AudioClipPageFactory(services));
        _ = context.Pages.Register(new SoundCuePageFactory(services));
        _ = context.Pages.Register(new AudioBusLayoutPageFactory(services));
        context.ImportPreviews.Register(
            new SoundFilePreviewFactory(typeof(AudioClipAsset), services));
        context.Thumbnails?.RegisterGenerator(new AudioClipThumbnailGenerator());
        GameAudioEditorSettings.Register(context, services);
    }
}
