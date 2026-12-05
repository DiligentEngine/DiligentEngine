namespace Diligent.Core.Serialization;

/// The kind of a scalar being moved.
///
/// It separates what kind of value this is from how many bytes it occupies, so a keyed or text
/// backend can emit the right token while a binary backend needs only the width.
public enum ScalarKind : byte
{
    Bool,
    Int8,
    UInt8,
    Int16,
    UInt16,
    Int32,
    UInt32,
    Int64,
    UInt64,
    Float32,
    Float64,
}

/// The Beef declared Size as a property on the enum itself, which Beef enums can carry and C#
/// enums cannot; an extension method is where it goes instead.
public static class ScalarKinds
{
    /// The width of one value of this kind, in bytes.
    public static int Size(this ScalarKind kind) => kind switch
    {
        ScalarKind.Bool or ScalarKind.Int8 or ScalarKind.UInt8 => 1,
        ScalarKind.Int16 or ScalarKind.UInt16 => 2,
        ScalarKind.Int32 or ScalarKind.UInt32 or ScalarKind.Float32 => 4,
        ScalarKind.Int64 or ScalarKind.UInt64 or ScalarKind.Float64 => 8,

        // The Beef's switch was exhaustive because Beef insists on it; C# admits a value that is
        // none of them, and a width it cannot name is no width at all.
        _ => 0,
    };
}
