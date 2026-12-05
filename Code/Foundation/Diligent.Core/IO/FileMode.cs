namespace Diligent.Core.IO;

/// How a file is opened.
///
/// Four modes. The framework spreads the same ground over <see cref="System.IO.FileMode"/>,
/// <see cref="System.IO.FileAccess"/> and <see cref="System.IO.FileShare"/>, which is more than a
/// stream needs to be told; FileStream maps these onto that triple.
///
/// It shares its name with the framework's enum, as it shared it with the Beef's corlib, and
/// means something different. Nothing silently mixes them up: no enumerator here is spelled like
/// one there, so a mix-up is a compile error rather than a wrong mode.
public enum FileMode
{
    /// An existing file, read only.
    Read,

    /// Created, or truncated if it exists. Write only.
    Write,

    /// Created if missing. Read and write.
    ReadWrite,

    /// Created if missing. Written at the end.
    Append,
}
