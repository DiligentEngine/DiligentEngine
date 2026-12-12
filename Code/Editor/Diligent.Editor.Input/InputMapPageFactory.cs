using System;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Input.Pipeline;

namespace Diligent.Editor.Input;

/// Opens an InputMapAsset in the input map page; a page asks for its services when it is made.
public sealed class InputMapPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public InputMapPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(InputMapAsset);

    /// The page reads the set's fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the set's fields by reflection; the editor is not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new InputMapEditorPage(context, m_services.Make(), instance);
}
