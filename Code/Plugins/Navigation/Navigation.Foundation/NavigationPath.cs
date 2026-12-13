using System.Collections.Generic;
using Diligent.Core;

namespace Navigation;

/// A straight line path across the mesh: the corners from the start to the end.
///
/// Not COMPLETE when the destination could not be reached, in which case the corners lead to
/// the nearest reachable point instead. That is reported rather than failing: an agent
/// walking as far as it can is almost always what a caller wants.
public sealed class NavigationPath
{
    public List<Float3> Corners { get; } = [];

    public bool Complete { get; set; }

    public void Clear()
    {
        Corners.Clear();
        Complete = false;
    }
}
