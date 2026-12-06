namespace Diligent.Shaders;

/// What a compile produced: bytecode, diagnostics, or both.
///
/// Messages are populated even on SUCCESS, because a compile that warns still warns.
///
/// Not IDisposable, where the Beef's freed both arrays: the collector owns them, and the
/// result holds no unmanaged resource. See the ledger's row about a container that owned
/// memory losing its destructor.
public struct CompileResult
{
    public byte[]? Bytecode;

    public string? Messages;

    public bool Success;
}
