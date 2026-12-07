using System;

namespace Diligent.Fonts.HarfBuzz;

/// Real text shaping behind the engine's ITextShaper: ligatures, Arabic joining, Indic
/// reordering, marks placed by the font's own tables. Install makes it the shaper every font
/// service hands out (TextShaperFactory); a font whose file is not at hand (a hand-built table)
/// is shaped by the basic shaper instead. No HarfBuzz type crosses this interface.
public static class HarfBuzzShaping
{
    /// The SAME delegate every time, so Register deduplicates it and Unregister finds it.
    ///
    /// The Beef wrote `=> CreateShaper` at both call sites and its method references compared
    /// equal. A C# lambda or method group written twice is two objects, so Install and Uninstall
    /// would register one and fail to remove the other; holding one instance is what makes the
    /// pair honest.
    private static readonly Func<ITextShaper> Creator = CreateShaper;

    public static bool IsInstalled { get; private set; }

    /// Registers the HarfBuzz shaper with TextShaperFactory (idempotent): fonts made after this
    /// shape through it.
    public static void Install()
    {
        TextShaperFactory.Register(Creator);
        IsInstalled = true;
    }

    /// Unregisters it: fonts made after this get the basic shaper again.
    public static void Uninstall()
    {
        TextShaperFactory.Unregister(Creator);
        IsInstalled = false;
    }

    /// A HarfBuzz shaper, which the caller owns.
    public static ITextShaper CreateShaper() => new HarfBuzzTextShaper();
}
