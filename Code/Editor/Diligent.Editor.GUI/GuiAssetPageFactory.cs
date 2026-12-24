using System;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.GUI.Pipeline;

namespace Diligent.Editor.GUI;

/// What the page edits: a document (its markup, previewed as it is) or a sheet (its CSS, previewed
/// over markup of the page's own).
public enum GuiAssetKind : byte
{
    Document,
    StyleSheet,
}

/// The page for one of the GUI's asset types: a GuiDocumentAsset or a GuiStyleSheetAsset; a page
/// asks for its services when it is made.
public sealed class GuiAssetPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    private readonly GuiAssetKind m_kind;

    /// `services` is borrowed and outlives it.
    public GuiAssetPageFactory(AssetPageServicesSource services, GuiAssetKind kind)
    {
        m_services = services;
        m_kind = kind;
    }

    public Type PrimaryType => (m_kind == GuiAssetKind.Document)
        ? typeof(GuiDocumentAsset)
        : typeof(GuiStyleSheetAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches GuiAssetEditorPage.GuiAssetEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new GuiAssetEditorPage(context, m_services.Make(), instance, m_kind);
}
