using System;
using System.Collections.Generic;
using Diligent.Scenes;

namespace Terrain;

/// The palette the splat panel shows: the first terrain in the scene with layers wins.
public sealed class LayerSet
{
    /// The palette layer count, unbounded.
    public uint Count;

    /// The BASE layer's albedo asset, separate and never painted.
    public Guid BaseId;

    /// The palette albedo asset guids.
    public List<Guid> Ids { get; } = [];

    public static void Resolve(Scene? scene, LayerSet outSet)
    {
        ArgumentNullException.ThrowIfNull(outSet);

        TerrainComponentManager? manager = scene?.GetSystem<TerrainComponentManager>();
        if (manager == null)
        {
            return;
        }

        manager.ForEach((ref TerrainComponent component, EntityHandle owner) =>
        {
            if (outSet.Count > 0)
            {
                return;
            }

            TerrainResource? res = component.Terrain.Get;
            if (res == null)
            {
                return;
            }

            outSet.BaseId = res.Base.Albedo.Id;
            foreach (TerrainLayer layer in res.Palette)
            {
                outSet.Ids.Add(layer.Albedo.Id);
            }

            outSet.Count = res.PaletteCount;
        });
    }
}
