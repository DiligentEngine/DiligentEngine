using System;
using Diligent.Animation.Pipeline;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;

namespace Diligent.Editor.Animation;

/// Opens an AnimationClipAsset in the clip page; a page asks for its services when it is made.
public sealed class AnimationClipPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public AnimationClipPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(AnimationClipAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches AnimationClipEditorPage.AnimationClipEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new AnimationClipEditorPage(context, m_services.Make(), instance);
}

/// Opens an AnimationGraphAsset in the graph page; a page asks for its services when it is made.
public sealed class AnimationGraphPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public AnimationGraphPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(AnimationGraphAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches AnimationGraphEditorPage.AnimationGraphEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new AnimationGraphEditorPage(context, m_services.Make(), instance);
}

/// Opens a SkeletonAsset in the skeleton page; a page asks for its services when it is made.
public sealed class SkeletonPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public SkeletonPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(SkeletonAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SkeletonEditorPage.SkeletonEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new SkeletonEditorPage(context, m_services.Make(), instance);
}

/// The animation clip editor's composition: the asset serializables, the preview preference
/// section and its page (asking for its services when it is made).
public static class AnimationClipEditor
{
    /// `services` is borrowed and outlives the page factory.
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        AnimationPipeline.RegisterAll();
        AnimationEditorSerializables.Register();
        _ = context.Pages.Register(new AnimationClipPageFactory(services));
    }
}

/// The animation graph editor's composition: the asset serializables, the preview preference
/// section and its page (asking for its services when it is made). A new graph comes from Create
/// Asset (Animation.Pipeline's creator).
public static class AnimationGraphEditor
{
    /// `services` is borrowed and outlives the page factory.
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        AnimationPipeline.RegisterAll();
        AnimationEditorSerializables.Register();
        _ = context.Pages.Register(new AnimationGraphPageFactory(services));
    }
}

/// The skeleton editor's composition: its page (asking for its services when it is made).
/// Skeletons come from import: there is no creator.
public static class SkeletonEditor
{
    /// `services` is borrowed and outlives the page factory.
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        _ = context.Pages.Register(new SkeletonPageFactory(services));
    }
}
