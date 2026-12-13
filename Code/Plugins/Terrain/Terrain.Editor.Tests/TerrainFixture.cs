using System;
using Diligent.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Scenes;

namespace Terrain.Tests;

/// A started scene with one terrain entity: a flat 65 grid over a 64 by 64 world with a Y
/// range of zero to ten, and a 32 by 32 pure base splat raster. The resources carry the
/// source guids the brushes persist back to.
///
/// DISPOSABLE where the Beef had a destructor, so a case lets its scene go at a point it
/// chose.
internal sealed class TerrainFixture : IDisposable
{
    public static readonly Guid HeightfieldId =
        new Guid(7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 99);

    public static readonly Guid WeightsId = new Guid(5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 55);

    public TerrainFixture(bool withWeights = true)
    {
        Scene = new Scene();
        Grid = new Diligent.Heightfield.Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        Weights = new SplatWeights(32, 32);
        Resource = new TerrainResource();

        TerrainScene.AddTerrainSceneManagers(Scene);
        Resource.Heightfield.SetDirect(Grid);
        Resource.Heightfield.SetId(HeightfieldId);
        if (withWeights)
        {
            Resource.Weights.SetDirect(Weights);
            Resource.Weights.SetId(WeightsId);
        }

        EntityHandle entity = Scene.CreateEntity("terrain");
        Scene.GetSystem<TerrainComponentManager>()!.Add(entity).Terrain.SetDirect(Resource);
        Scene.Start();
    }

    public Scene Scene { get; }

    public Diligent.Heightfield.Heightfield Grid { get; }

    public SplatWeights Weights { get; }

    public TerrainResource Resource { get; }

    /// A ray straight down onto the terrain at world (x, z).
    public static ViewportToolInput RayAt(float x, float z, float deltaSeconds = 1.0f / 60.0f)
    {
        ViewportToolInput input = new ViewportToolInput
        {
            PointerValid = true,
            PointerOver = true,
            DeltaSeconds = deltaSeconds,
        };

        input.Ray.Origin = new Float3(x, 100.0f, (z != 0.0f) ? z : 0.001f);
        input.Ray.Direction = new Float3(0.0f, -1.0f, 0.0f);
        return input;
    }

    public static ViewportToolInput CenterRay(float deltaSeconds = 1.0f / 60.0f) =>
        RayAt(0.0f, 0.0f, deltaSeconds);

    public static ViewportToolInput Press(float x = 0.0f, float z = 0.0f,
        float deltaSeconds = 1.0f / 60.0f)
    {
        ViewportToolInput input = RayAt(x, z, deltaSeconds);
        input.LeftPressed = true;
        input.LeftDown = true;
        return input;
    }

    public static ViewportToolInput Drag(float x = 0.0f, float z = 0.0f,
        float deltaSeconds = 1.0f / 60.0f)
    {
        ViewportToolInput input = RayAt(x, z, deltaSeconds);
        input.LeftDown = true;
        return input;
    }

    public static ViewportToolInput Release(float x = 0.0f, float z = 0.0f,
        float deltaSeconds = 1.0f / 60.0f)
    {
        ViewportToolInput input = RayAt(x, z, deltaSeconds);
        input.LeftReleased = true;
        return input;
    }

    public void Dispose() => Scene.Dispose();
}
