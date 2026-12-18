using Diligent.Core;
using Diligent.Core.Reflection;

namespace Diligent.ModelImporter;

/// One clip's own settings in an import (IFileImporter.PartSettings): whether it loops, and which
/// of its root's motion moves the character rather than playing in place. Reflected, drawn in the
/// import window's clip details and set by asset_import's `parts`; the import applies them to the
/// clip (ModelImportSkeleton).
///
/// The Beef's RefCounted base went with the collector: nothing here is shared by count.
[Reflect]
public sealed class ClipImportSettings
{
    /// Plays round again at its end (a walk, an idle); off, it plays once and holds its last pose
    /// (an attack, a death). A model file does not say, so a clip new to the import is off.
    [DisplayName("Loop")]
    [Description("Plays round again at its end (a walk, an idle); off, it plays once (an attack, a death)")]
    public bool Loop;

    /// The ground-plane translation.
    [DisplayName("Root travel")]
    [Description("The root's travel on the ground moves the character; the clip plays in place")]
    public bool Travel;

    /// Height: a climb; off for a walk, which keeps its bob.
    [DisplayName("Root height")]
    [Description("The root's rise and fall moves the character too (a climb; off for a walk, which keeps its bob)")]
    public bool Vertical;

    /// The turn about up.
    [DisplayName("Root turn")]
    [Description("The root's turn about up turns the character")]
    public bool Turn;
}
