namespace Diligent.Render;

/// The one layout of the tag a producer stamps on RenderData for picking: the scene entity's slot
/// index in the low word, its generation in the high word. Producers pack, the pick readback
/// unpacks; nothing in between interprets it.
public static class EntityTag
{
    public static ulong Pack(uint index, uint generation) => ((ulong)generation << 32) | index;

    public static uint Index(ulong tag) => (uint)(tag & 0xFFFFFFFF);

    public static uint Generation(ulong tag) => (uint)(tag >> 32);
}
