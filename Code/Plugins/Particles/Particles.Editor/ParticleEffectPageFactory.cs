using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;

namespace Particles;

/// Opens a ParticleEffectAsset in the particle page; a page asks for its services when it is made.
public sealed class ParticleEffectPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public ParticleEffectPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(ParticleEffectAsset);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches ParticleEffectEditorPage.ParticleEffectEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new ParticleEffectEditorPage(context, m_services.Make(), instance);
}
