namespace Diligent.Editor.Generic;

public enum AssetFormFieldKind : byte
{
    /// bool, ints, floats; see the scalar kind.
    Scalar,

    /// A string.
    Text,

    /// A Guid: the canonical string plus an untyped asset picker in the UI.
    Guid,

    /// Opaque bytes, shown read-only and replayed verbatim.
    Blob,

    /// BeginArray's count: hidden from the UI, replayed verbatim.
    ArrayCount,
}
