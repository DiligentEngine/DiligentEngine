using System;
using Diligent.Core;

namespace Diligent.Fonts;

/// Renders a parsed font into an atlas.
///
/// The other half of the backend seam. A baker usually needs one particular concrete font type,
/// which is what CanBake tests.
public interface IFontAtlasBaker
{
    /// The extensions this baker is paired with, WITH their dots.
    ReadOnlySpan<string> SupportedExtensions { get; }

    bool SupportsExtension(ReadOnlySpan<char> fileExtension);

    bool CanBake(IFont font);

    /// The options aware pick, which is how two bakers sharing one font type tell each other
    /// apart: the same TTF can go to a coverage baker or to a distance field baker, and only the
    /// requested mode separates them.
    bool CanBake(IFont font, FontLoadOptions options) => CanBake(font);

    Result<IFontAtlas, FontLoadResult> Bake(IFont font, FontLoadOptions options);
}
