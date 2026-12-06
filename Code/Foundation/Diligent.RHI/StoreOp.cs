namespace Diligent.RHI;

/// Whether a render pass writes an attachment back when it ends. DontCare lets a tiler skip
/// the resolve entirely, which is what makes a transient depth buffer cheap.
public enum StoreOp : uint
{
    Store,
    DontCare,
}
