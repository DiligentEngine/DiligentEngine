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
        Justification = "Reaches AudioClipEditorPage.AudioClipEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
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
        Justification = "Reaches SoundCueEditorPage.SoundCueEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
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
        Justification = "Reaches AudioBusLayoutEditorPage.AudioBusLayoutEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new AudioBusLayoutEditorPage(context, m_services.Make(), instance);
}

/// What AudioEditor.Register added, for Unregister to take back.
public struct AudioEditorRegistration
{
    public ulong ClipPage;
    public ulong CuePage;
    public ulong BusLayoutPage;

    /// The clip thumbnail generator while registered (the service holds it).
    public AudioClipThumbnailGenerator? Thumbnails;

    public bool Registered;
}

/// The audio editor's composition: the asset serializables, the clip, sound cue and bus layout
/// pages, the sound files' import preview, the clip thumbnails when the context has a thumbnail
/// service, and the game audio preference.
public static class AudioEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context) for
    /// its services when it is made (the window exists by then). What it added, for Unregister.
    public static AudioEditorRegistration Register(EditorContext context,
        AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        AudioPipeline.RegisterAll();
        AudioEditorSerializables.Register();
        AudioEditorRegistration added = new AudioEditorRegistration
        {
            ClipPage = context.Pages.Register(new AudioClipPageFactory(services)),
            CuePage = context.Pages.Register(new SoundCuePageFactory(services)),
            BusLayoutPage = context.Pages.Register(new AudioBusLayoutPageFactory(services)),
        };
        context.ImportPreviews.Register(
            new SoundFilePreviewFactory(typeof(AudioClipAsset), services));
        if (context.Thumbnails != null)
        {
            added.Thumbnails = new AudioClipThumbnailGenerator();
            context.Thumbnails.RegisterGenerator(added.Thumbnails);
        }

        GameAudioEditorSettings.Register(context, services);
        added.Registered = true;
        return added;
    }

    /// Takes back what Register added: the pages, the import preview, the thumbnails (clips fall
    /// back to their icon) and the Game audio preference.
    public static void Unregister(EditorContext context, AudioEditorRegistration added)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!added.Registered)
        {
            return;
        }

        context.RemovePageFactory(added.ClipPage);
        context.RemovePageFactory(added.CuePage);
        context.RemovePageFactory(added.BusLayoutPage);
        context.ImportPreviews.Remove(typeof(AudioClipAsset));
        if ((added.Thumbnails != null) && (context.Thumbnails != null))
        {
            context.Thumbnails.RemoveGenerator(added.Thumbnails);
        }

        context.RemoveEditorSettingsContribution(GameAudioEditorSettings.Category);
    }
}
