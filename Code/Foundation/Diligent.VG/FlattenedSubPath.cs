using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.VG;

/// One subpath reduced to a polyline.
public sealed class FlattenedSubPath
{
    public FlattenedSubPath()
    {
    }

    public FlattenedSubPath(bool isClosed) => IsClosed = isClosed;

    public List<Float2> Points { get; } = [];

    public bool IsClosed { get; set; }
}
