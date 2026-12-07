namespace Diligent.Render;

/// Which forward pass emits a category.
public enum PassAffinity : byte
{
    /// The multiple target opaque pass.
    Opaque,

    /// The colour only pass after temporal antialiasing.
    Blended,

    /// After tone mapping, so the colours reach the screen as authored.
    PostTonemap,

    /// Emitted by no forward pass: the sky, the decals and the lights have passes of their own or
    /// are shading inputs rather than draws.
    None,
}
