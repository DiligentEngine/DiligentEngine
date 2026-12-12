using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Geometry;

namespace Diligent.Editor.Geometry;

/// The mesh page's read-only stat lines: counts, bounds, skinning, one row per submesh, and the LOD
/// chain when there is one; the page shows each as a row (Split).
public static class MeshStats
{
    /// Appends one line per stat.
    public static void Lines(StaticMesh mesh, List<string> outLines)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(outLines);

        outLines.Add($"Name: {mesh.Name}");
        outLines.Add(string.Create(CultureInfo.InvariantCulture, $"Vertices: {mesh.VertexCount}"));
        outLines.Add(string.Create(CultureInfo.InvariantCulture, $"Indices: {mesh.IndexCount}"));
        outLines.Add(string.Create(CultureInfo.InvariantCulture,
            $"Submeshes: {mesh.SubMeshes.Count}"));

        Float3 size = mesh.Bounds.Size();
        outLines.Add(string.Create(CultureInfo.InvariantCulture,
            $"Bounds: {size.X:F3} x {size.Y:F3} x {size.Z:F3}"));
        outLines.Add($"Skinned: {(mesh.IsSkinned ? "yes" : "no")}");

        for (int i = 0; i < mesh.SubMeshes.Count; i++)
        {
            SubMesh sm = mesh.SubMeshes[i];
            outLines.Add(string.Create(CultureInfo.InvariantCulture,
                $"  [{i}] material {sm.MaterialIndex}  |  {sm.IndexCount} indices"));
        }

        if (mesh.LodCount > 1)
        {
            outLines.Add(string.Create(CultureInfo.InvariantCulture,
                $"LOD levels: {mesh.LodCount}"));
            for (uint l = 0; l < mesh.LodCount; l++)
            {
                long indexTotal = 0;
                foreach (SubMesh sm in mesh.SubMeshesForLod(l))
                {
                    indexTotal += sm.IndexCount;
                }

                float threshold = (l < (uint)mesh.LodCoverage.Count)
                    ? mesh.LodCoverage[(int)l]
                    : 0.0f;
                outLines.Add((l == 0)
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"  LOD 0: {indexTotal / 3} triangles")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"  LOD {l}: {indexTotal / 3} triangles  |  below {threshold:F3} coverage"));
            }
        }
    }

    /// A stat line as a row: "Vertices: 1200" its name and value, "  [2] material 1 | 90 indices" a
    /// submesh's ("Submesh 2"), "  LOD 1: 400 triangles | ..." a level's.
    public static void Split(string line, out string outName, out string outValue)
    {
        ArgumentNullException.ThrowIfNull(line);

        outName = string.Empty;
        outValue = string.Empty;

        int start = 0;
        while ((start < line.Length) && (line[start] == ' '))
        {
            start++;
        }

        string text = line[start..];
        if ((text.Length != 0) && (text[0] == '['))
        {
            int close = 1;
            while ((close < text.Length) && (text[close] != ']'))
            {
                close++;
            }

            outName = string.Create(CultureInfo.InvariantCulture,
                $"Submesh {text[1..close]}");
            int rest = ((close + 2) < text.Length) ? (close + 2) : text.Length;
            outValue = text[rest..];
            return;
        }

        for (int i = 0; (i + 1) < text.Length; i++)
        {
            if ((text[i] == ':') && (text[i + 1] == ' '))
            {
                outName = text[..i];
                outValue = text[(i + 2)..];
                return;
            }
        }

        outName = text;
    }
}
