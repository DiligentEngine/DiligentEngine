namespace Diligent.VG.Renderer;

/// What one slice of a frame slot's buffers holds: everything its uploaded bytes depend on, the
/// batch's content, where they went, and the extent and uniform slot that decide its layers'
/// bounds, which a composite's texcoords come from.
internal readonly record struct UploadedGeometry(ulong Revision, int VertexCount, int IndexCount,
    int BoxCount, uint VertexOffset, uint IndexOffset, uint UniformSlot, uint Width, uint Height);
