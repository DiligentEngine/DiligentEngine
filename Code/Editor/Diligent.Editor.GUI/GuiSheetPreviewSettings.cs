using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Editor.GUI;

/// The settings section holding each sheet's preview markup, kept in the project's editor settings
/// (never cooked, never an edit of the sheet).
[Serialized(1)]
public sealed partial class GuiSheetPreviewSettings
{
    public List<GuiSheetPreview> Sheets = [];

    /// The markup kept for `asset`; null when none was.
    public GuiSheetPreview? Find(Guid asset) => Sheets.Find(sheet => sheet.Asset == asset);
}

/// One sheet's preview markup, keyed by the sheet asset's guid.
[Serialized(1)]
public sealed partial class GuiSheetPreview
{
    public Guid Asset = Guid.Empty;
    public string Markup = string.Empty;
}

/// Registers the GUI pages' serializable types (a sheet's kept preview markup), so a settings store
/// can rebuild them from a file.
[SerializableRegistry]
public static partial class GuiEditorSerializables
{
}
