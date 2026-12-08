namespace Diligent.Render;

/// One entry of a view's draw list: a sort key worked out against that view's camera, and the
/// shared data it refers to.
///
/// The data is BORROWED from the extracted scene, which is immutable and shared by every view of
/// it. The key is the only per view part, which is why it lives here rather than on the data.
public struct DrawItem
{
    public ulong Key = 0;
    public RenderData? Data = null;

    public DrawItem()
    {
    }

    public DrawItem(ulong key, RenderData? data)
    {
        Key = key;
        Data = data;
    }
}
