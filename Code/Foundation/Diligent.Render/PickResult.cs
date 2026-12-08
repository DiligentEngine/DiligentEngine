using System.Collections.Generic;

namespace Diligent.Render;

/// The answer to one request: the unique hits inside its rect, in first seen order, row major over
/// the rect. Not rendered means the view never rendered within the expiry window.
public sealed class PickResult
{
    public uint Id { get; set; } = PickSystem.InvalidRequest;

    public List<PickHit> Hits { get; } = [];

    public bool Rendered { get; set; }
}
