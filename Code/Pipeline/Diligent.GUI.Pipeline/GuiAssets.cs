using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.GUI.Pipeline;

/// A GUI document: a LINKED `.xml` in the sources tree. The markup lives only in that file.
[DisplayName("GUI Document")]
[Category("GUI")]
[Serialized]
public sealed partial class GuiDocumentAsset : Asset
{
}

/// A GUI style sheet: a LINKED `.css` in the sources tree.
[DisplayName("GUI Style Sheet")]
[Category("GUI")]
[Serialized]
public sealed partial class GuiStyleSheetAsset : Asset
{
    /// EDITOR ONLY: the markup the sheet's page previews it against, kept so its preview survives a
    /// session. Never read by the builder, so it stays out of the cooked sheet.
    public string PreviewMarkup = string.Empty;
}
