using System;

namespace Diligent.Core.Serialization;

/// A stable identity for a serialized type.
public static class TypeId
{
    /// A stable type id, hashed from the type's qualified name with FNV-1a.
    ///
    /// A hand-maintained number per type would be one more thing to get wrong and one more thing
    /// to remember. A name hash needs nobody to maintain it and is stable across builds, which a
    /// runtime type id is not. The only thing that changes it is renaming or moving the type, and
    /// that IS a format change.
    ///
    /// The hash itself is unchanged from the Beef's, and its test keeps the Beef's own vectors so
    /// that the two are provably the same function. What the port DOES change is the names fed to
    /// it, since every namespace moves: that is open question 5, whether cooked content stays
    /// interchangeable.
    public static ulong Of(ReadOnlySpan<char> qualifiedName)
    {
        ulong hash = 0xCBF29CE484222325UL;
        foreach (char c in qualifiedName)
        {
            hash ^= (byte)c;

            // Unchecked because FNV RELIES on the multiply wrapping. C# is unchecked by default
            // where the Beef needed `&*`, but it is said here anyway: a build with /checked would
            // otherwise take the whole format down through a build setting rather than a code
            // change.
            unchecked
            {
                hash *= 0x100000001B3UL;
            }
        }

        return hash;
    }
}
