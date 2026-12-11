using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;

namespace Diligent.Textures.Pipeline;

/// Deriving a cubemap's six face paths from any one of them.
///
/// PURE STRING work, with no filesystem in it: pairing it with a load is what tells you the files are
/// actually there.
public static class CubemapFaces
{
    /// The naming conventions, each in the order a six layer cube expects: +X, -X, +Y, -Y, +Z, then
    /// -Z.
    private static readonly string[][] Conventions =
    [
        ["px", "nx", "py", "ny", "pz", "nz"],
        ["_px", "_nx", "_py", "_ny", "_pz", "_nz"],
        ["_posx", "_negx", "_posy", "_negy", "_posz", "_negz"],
        ["_right", "_left", "_top", "_bottom", "_front", "_back"],
        ["right", "left", "top", "bottom", "front", "back"],
    ];

    /// All six face paths, in cube order, appended to the list. Fails when the path matches no
    /// convention this knows.
    public static Result Detect(string oneFacePath, List<string> outPaths)
    {
        ArgumentNullException.ThrowIfNull(outPaths);

        string directory = Path.Parent(oneFacePath).ToString();
        string stem = Path.Stem(oneFacePath).ToString();
        string suffix = Path.Extension(oneFacePath).ToString();

        foreach (string[] convention in Conventions)
        {
            int matched = -1;
            for (int i = 0; i < 6; i++)
            {
                if (stem.EndsWith(convention[i], StringComparison.OrdinalIgnoreCase))
                {
                    matched = i;
                    break;
                }
            }

            if (matched < 0)
            {
                continue;
            }

            string prefix = stem[..(stem.Length - convention[matched].Length)];
            outPaths.Clear();
            for (int i = 0; i < 6; i++)
            {
                string name = prefix + convention[i] + suffix;
                outPaths.Add((directory.Length == 0) ? name : Path.Join(directory, name));
            }

            return Result.Ok;
        }

        return Result.Fail(ErrorCode.Unknown);
    }
}
