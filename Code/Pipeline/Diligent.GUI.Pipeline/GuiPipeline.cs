using System;
using System.Collections.Generic;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.GUI.Pipeline;

// The GUI's sources, cooked (tooling: never linked by the runtime, nor in a web or shipping build).
//
// * GuiDocumentAsset (`.xml` markup) and GuiStyleSheetAsset (`.css`): a LINKED source file in the
//   project's sources tree (Asset.FileName), as a script's; an asset with no linked file fails the
//   cook.
// * The builders VALIDATE: a document through the GUI's markup loader with every element type the
//   tools register (the core's, the gamekit's, the toolkit's, the code editor's), a sheet through
//   the CSS parser and the check of its property names. What cannot be read fails the cook (markup
//   that does not parse); what was dropped (an unknown element or attribute, an at-rule, a property
//   no style or element takes) is a warning, each with its file and line where known. The text then
//   goes through to the cooked record (Diligent.GUI.Resources).
// * What a document or a sheet names by asset guid (`url("{guid}")`, `source="{guid}"`, a document
//   pushed by its guid) is recorded as a runtime reference of the product; a guid naming no asset is
//   a warning.
// * One importer takes a dropped `.xml` or `.css` into the sources tree and links it; creators make
//   a new one from starter text (File > New, MCP's asset_create).

/// Registration for the GUI's authoring types, and what their cooks share.
[SerializableRegistry]
public static partial class GuiPipeline
{
    public const string DocumentStarter = """
        <Panel class="page" flex-direction="column" align-items="center" gap="12" padding="24">
            <Label id="title" text="New document"/>
            <Button id="ok" text="OK"/>
        </Panel>

        """;

    public const string StyleSheetStarter = """
        /* A game's sheet over the GUI's theme: set its tokens, or style elements and classes. */
        :root { --accent: #f3a047; }
        .page { background-color: var(--surface); }

        """;

    /// The canonical spelling, braces aside.
    private const int GuidForm = 36;

    /// Held while the element types register. A cook validates on several workers at once, and the
    /// libraries' registrations are not safe side by side: each marks itself done as it starts, so a
    /// second worker would validate against a half-filled set, and two workers building the same
    /// type's record lazily would leak one of them.
    private static readonly object RegisterLock = new object();

    /// Registers every element type a GUI document may name, once (the tools' set). Safe from any
    /// thread: a caller returns once the whole set is there.
    public static void RegisterValidationElements()
    {
        lock (RegisterLock)
        {
            ElementTypes.RegisterGuiElements();
            GamekitElements.Register();
            Toolkit.RegisterToolkitElements();
            Coding.RegisterCodeElements();
        }
    }

    /// Validates `markup` as a cook does: false when it cannot be read; what was dropped, and the
    /// reason it failed, added to `outDiagnostics`.
    public static bool ValidateDocument(string markup, List<GuiDiagnostic> outDiagnostics)
    {
        RegisterValidationElements();
        ElementSet elements = new ElementSet();
        MarkupLoader loader = new MarkupLoader(elements);
        loader.SetDiagnostics(outDiagnostics);
        return loader.LoadFromString(markup) != null;
    }

    /// Validates `css` as a cook does: what the parser skipped and the property names nothing takes,
    /// added to `outDiagnostics`. A sheet always reads (the parser is best effort): its problems are
    /// warnings.
    public static void ValidateStyleSheet(string css, List<GuiDiagnostic> outDiagnostics)
    {
        RegisterValidationElements();
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, default, outDiagnostics, sheet);
        StyleCheck.CheckStyleSheetNames(sheet, outDiagnostics);
    }

    /// The asset guids `text` names (`{xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx}`), each once, in order.
    public static void FindGuidReferences(string text, List<Guid> outFound)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(outFound);

        for (int i = 0; i + GuidForm + 1 < text.Length; i++)
        {
            if ((text[i] != '{') || (text[i + GuidForm + 1] != '}'))
            {
                continue;
            }

            if (!Guid.TryParse(text.AsSpan(i + 1, GuidForm), out Guid id))
            {
                continue;
            }

            if (!outFound.Contains(id))
            {
                outFound.Add(id);
            }

            i += GuidForm + 1;
        }
    }

    /// Says each diagnostic into the log with its asset's file and line.
    public static void LogDiagnostics(string file, List<GuiDiagnostic> said)
    {
        ArgumentNullException.ThrowIfNull(said);

        foreach (GuiDiagnostic diagnostic in said)
        {
            uint line = diagnostic.Line;
            string message = diagnostic.Message;
            GlobalLogger.Log(
                (diagnostic.Level == GuiDiagnostic.Severity.Error) ? LogLevel.Error : LogLevel.Warning,
                $"GUI: {file}:{line}: {message}");
        }
    }

    /// The guids `text` names that are assets of the source or cooked database, added to `outIds`;
    /// the others are warned of when `warn`.
    public static void AddGuidReferences(string file, string text, AssetBuildContext context,
        List<Guid> outIds, bool warn)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(outIds);

        List<Guid> found = [];
        FindGuidReferences(text, found);
        foreach (Guid id in found)
        {
            bool known = (context.SourceDatabase?.GetInstance(id) != null)
                || (context.Database?.GetInstance(id) != null);
            if (known)
            {
                outIds.Add(id);
            }
            else if (warn)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"GUI: {file}: names the guid {id}, which is no asset");
            }
        }
    }
}
