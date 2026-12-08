namespace Diligent.Render;

/// One decoded pick texel: the RenderData EntityId tag split back out.
public struct PickHit
{
    public uint EntityIndex = 0;
    public uint Generation = 0;

    public PickHit()
    {
    }

    public PickHit(uint entityIndex, uint generation)
    {
        EntityIndex = entityIndex;
        Generation = generation;
    }
}
