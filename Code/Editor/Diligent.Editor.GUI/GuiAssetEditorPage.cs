using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Engine.GUI;
using Diligent.GUI;
using Diligent.GUI.Pipeline;
using Diligent.RHI;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.GUI;

/// The engine GUI's asset page: a `.xml` document or a `.css` sheet on the GUI from its markup
/// (Data/Editor/GuiPage.xml), on the code pages' base (the source file, the shared XML or CSS
/// colours, one history, the problems list). Its check is what the cook would report (the loader's
/// and the parser's diagnostics), and beside the code a live preview the RUNTIME context's
/// GuiSubsystem draws into a viewport of the page (CreatePreview / RenderPreview): the game's
/// fonts, theme and sheets, so what shows is what the game will show. A sheet is previewed over
/// markup of the page's own (edited above the preview, "Preview Over a Document" copying a
/// document's in), kept for the sheet in the project's editor settings: never an edit of the asset,
/// its problems in the list under its own name. Markup that does not build keeps the last good
/// preview, and says so.
[UnconditionalSuppressMessage("Reliability", "CA1001",
    Justification = "The content's tree owns the viewport, as it owns every node the markup made; "
        + "the page only clears its render handler, which may outlive it.")]
public sealed class GuiAssetEditorPage : CodeAssetPage
{
    public const string MarkupPath = "Editor/GuiPage.xml";

    private readonly GuiAssetKind m_kind;

    /// The RUNTIME context's; null in a headless host.
    private readonly GuiSubsystem? m_gui;

    /// The markup's; the content's tree owns it.
    private readonly Viewport m_viewport;

    /// A sheet's preview markup (the markup's; null on a document's page).
    private readonly CodeEditor? m_markup;

    private readonly uint m_markupListener;

    /// What the preview shows now; the page holds the only reference, and lets it go on close.
    private SceneRoot? m_previewRoot;

    private bool m_stale;

    [RequiresUnreferencedCode("Reads the asset's fields by reflection.")]
    public GuiAssetEditorPage(EditorContext context, AssetPageServices services, Instance instance,
        GuiAssetKind kind)
        : base(context, services, instance,
            (kind == GuiAssetKind.Document)
                ? typeof(GuiDocumentAsset)
                : typeof(GuiStyleSheetAsset),
            MarkupPath)
    {
        m_kind = kind;
        m_gui = Services.Host?.Subsystems.GetSubsystem<GuiSubsystem>();

        // A sheet's preview markup: the page's, kept for the sheet in the project's editor settings
        // (first from what an older page kept on the asset, else a little of everything).
        m_markup = Find<CodeEditor>("gui-preview-markup");
        ButtonBase? document = Find<ButtonBase>("gui-preview-document");
        if (m_kind == GuiAssetKind.StyleSheet)
        {
            string markup = string.Empty;
            SettingsStore? store = Context.ProjectEditorSettings;
            GuiSheetPreviewSettings? kept = store?.Find<GuiSheetPreviewSettings>();
            GuiSheetPreview? sheetMarkup = kept?.Find(InstanceId);
            if (sheetMarkup != null)
            {
                markup = sheetMarkup.Markup;
            }

            if (markup.Length == 0)
            {
                GuiStyleSheetAsset? sheet = ObjectAs<GuiStyleSheetAsset>();
                if (sheet != null)
                {
                    markup = sheet.PreviewMarkup;
                }
            }

            if (markup.Length == 0)
            {
                markup = GuiPages.StockPreviewMarkup;
            }

            if (m_markup != null)
            {
                m_markup.SetText(markup);
                if (Services.Languages != null)
                {
                    m_markup.SetLanguage(Services.Languages.Find("xml"));
                }

                // Its edits are the page's preview, not the asset: checked again, never dirtying
                // it.
                m_markupListener = m_markup.Document!.AddChangeListener(change => CheckSoon());
            }

            document?.SetOnClick(PickPreviewDocument);
        }
        else
        {
            // A document is previewed as it is: no markup of the page's, no document to choose.
            Node? side = Find<Node>("gui-preview-side");
            Node? pane = Find<Node>("gui-markup-pane");
            if ((side != null) && (pane != null))
            {
                side.RemoveChild(pane);
            }

            m_markup = null;
            if (document != null)
            {
                document.Displayed = false;
            }
        }

        // The preview: a viewport of the page's, the runtime's GUI drawing into it each frame.
        m_viewport = new Viewport();

        // Fills its stage, as the preview pages' viewports do.
        m_viewport.AddClass("preview-view");

        // sRGB, like every GUI colour.
        m_viewport.ClearColor = new Color(0.313f, 0.332f, 0.366f, 1.0f);
        m_viewport.OnRender = RenderPreview;

        Node? stage = Find<Node>("gui-preview-stage");
        if (stage != null)
        {
            _ = stage.AddChild(m_viewport);
        }

        if (Services.Gui != null)
        {
            m_viewport.HostIn(Services.Gui);
        }

        OpenCode((m_kind == GuiAssetKind.Document) ? "xml" : "css");
    }

    // === For tests ===

    public GuiAssetKind AssetKind => m_kind;

    /// What the preview shows now (null before one built, or without the runtime's GUI).
    public SceneRoot? PreviewRoot => m_previewRoot;

    /// Whether the preview shows an older version than the code (the code does not build).
    public bool PreviewStale => m_stale;

    public CodeEditor? PreviewMarkupEditor => m_markup;

    /// A sheet's preview markup (empty on a document's page).
    public string PreviewMarkup() => (m_markup != null) ? m_markup.GetText() : string.Empty;

    public override void OnClose()
    {
        // Before the runtime's GUI goes.
        m_previewRoot = null;

        if (m_markup != null)
        {
            m_markup.Document?.RemoveChangeListener(m_markupListener);
        }

        // It may outlive the page in the content's tree.
        m_viewport.OnRender = null;
    }

    /// A sheet's preview over a copy of document `id`'s markup (the page's from then on).
    [RequiresUnreferencedCode("Reads the document asset through the serializable registry.")]
    public void PreviewOverDocument(Guid id)
    {
        if ((m_markup == null) || (id == Guid.Empty) || (Context.Project == null))
        {
            return;
        }

        Instance? instance = Context.Project.SourceDb.GetInstance(id);
        if (instance?.ReadObject() is not GuiDocumentAsset document
            || document.FileName.IsEmpty)
        {
            // An unlinked document has no markup to preview over.
            return;
        }

        List<byte> bytes = [];
        if (FileSystem.ReadFile(Context.Project.SourceFile(document.FileName.Value), bytes)
            .IsError)
        {
            return;
        }

        // Copied once: the page's to change from now on (the document is not touched).
        m_markup.SetText(System.Text.Encoding.UTF8.GetString([.. bytes]));
        CheckNow();
    }

    protected override void CheckCode(string text, List<CodeProblem> outProblems)
    {
        ArgumentNullException.ThrowIfNull(outProblems);

        // What the cook would report, on the lines it is about; a sheet's preview markup's under
        // its name.
        List<GuiDiagnostic> found = [];
        bool builds = true;
        if (m_kind == GuiAssetKind.Document)
        {
            builds = GuiPipeline.ValidateDocument(text, found);
        }
        else
        {
            GuiPipeline.ValidateStyleSheet(text, found);
        }

        GuiPages.AddProblems(found, string.Empty, outProblems);

        if (m_kind == GuiAssetKind.StyleSheet)
        {
            string markup = PreviewMarkup();
            List<GuiDiagnostic> markupFound = [];
            builds = GuiPipeline.ValidateDocument(markup, markupFound);
            GuiPages.AddProblems(markupFound, GuiPages.PreviewMarkupName, outProblems);

            // Its own lines marked in its own editor.
            CodeDocument? doc = m_markup?.Document;
            if ((m_markup != null) && (doc != null))
            {
                List<CodeDiagnostic> marks = [];
                foreach (GuiDiagnostic d in markupFound)
                {
                    uint line = (d.Line > 0) ? d.Line - 1 : 0;
                    uint end = (line < doc.LineCount) ? (uint)doc.LineText(line).Length : 0u;
                    marks.Add(new CodeDiagnostic(
                        new CodeRange(new CodePosition(line, 0), new CodePosition(line, end)),
                        (d.Level == GuiDiagnostic.Severity.Error)
                            ? CodeSeverity.Error
                            : CodeSeverity.Warning,
                        d.Message));
                }

                m_markup.SetDiagnostics([.. marks]);
            }

            KeepPreviewMarkup(markup);
        }

        RebuildPreview(text, builds);
    }

    private void RenderPreview(Viewport view, ICommandEncoder encoder, int frameIndex)
    {
        // The target defined every frame (the editor samples it), then the preview over it.
        RenderPassDesc pass = new RenderPassDesc();
        ColorAttachment color = new ColorAttachment
        {
            View = view.ColorView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = view.LinearClearColor,
        };

        pass.ColorAttachments.Add(color);
        IRenderPassEncoder? clear = encoder.BeginRenderPass(pass);
        clear?.End();

        if ((m_gui == null) || (m_previewRoot == null) || (view.RenderWidth == 0)
            || (view.RenderHeight == 0))
        {
            return;
        }

        m_gui.RenderPreview(m_previewRoot, encoder, view.ColorView, view.ColorFormat,
            view.RenderWidth, view.RenderHeight, (uint)frameIndex);
    }

    private void RebuildPreview(string text, bool builds)
    {
        if (!builds)
        {
            // The last good one stays.
            m_stale = m_previewRoot != null;
            ShowPreviewState();
            return;
        }

        if (m_gui != null)
        {
            string markup = (m_kind == GuiAssetKind.Document) ? text : PreviewMarkup();
            SceneRoot? root = m_gui.CreatePreview(markup,
                (m_kind == GuiAssetKind.StyleSheet) ? text : string.Empty);
            if (root != null)
            {
                m_previewRoot = root;
            }
        }

        m_stale = false;
        ShowPreviewState();
    }

    private void ShowPreviewState()
    {
        Node? stale = Find<Node>("gui-preview-stale");
        if (stale != null)
        {
            stale.Displayed = m_stale;
        }

        bool showing = m_previewRoot != null;
        Node? stage = Find<Node>("gui-preview-stage");
        if (stage != null)
        {
            stage.Displayed = showing;
        }

        Node? empty = Find<Node>("gui-preview-empty");
        if (empty != null)
        {
            empty.Displayed = !showing;
        }

        if (!showing)
        {
            Label? why = Find<Label>("gui-preview-empty-text");
            if (why != null)
            {
                why.Text = (m_gui == null)
                    ? "The runtime has no GUI: nothing draws a preview."
                    : "It shows once the markup builds.";
            }
        }
    }

    private void KeepPreviewMarkup(string markup)
    {
        SettingsStore? store = Context.ProjectEditorSettings;
        if ((store == null) || (m_markup == null) || (InstanceId == Guid.Empty))
        {
            return;
        }

        GuiSheetPreviewSettings kept = store.Section<GuiSheetPreviewSettings>();
        GuiSheetPreview? mine = kept.Find(InstanceId);
        if ((mine != null) && (mine.Markup == markup))
        {
            // Unchanged: nothing to write.
            return;
        }

        if (mine == null)
        {
            mine = new GuiSheetPreview
            {
                Asset = InstanceId,
            };

            kept.Sheets.Add(mine);
        }

        mine.Markup = markup;
        store.MarkChanged<GuiSheetPreviewSettings>();
        Context.RequestProjectEditorSettingsSave();
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The picked document is read through the serializable registry.")]
    private void PickPreviewDocument()
    {
        ResourceRefServices? refs = Services.Refs;
        if (refs?.Pick == null)
        {
            return;
        }

        refs.Pick(["GuiDocumentAsset"], Guid.Empty, PreviewOverDocument);
    }
}
