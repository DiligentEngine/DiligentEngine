namespace Diligent.Core.Tests;

/// An enum field for the generated walker to move. short backed, so the test proves the width is
/// taken from the type rather than assumed to be four bytes.
internal enum SampleKind : short
{
    None = 0,
    Alpha = 1,
    Beta = 300,
}
