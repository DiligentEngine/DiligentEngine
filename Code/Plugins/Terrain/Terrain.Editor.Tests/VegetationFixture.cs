using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Geometry;
using Diligent.Scenes;

namespace Terrain.Tests;

/// A headless scene with one terrain carrying a vegetation component and a mask.
///
/// DISPOSABLE where the Beef had a destructor, as the terrain fixture is.
internal sealed class VegetationFixture : IDisposable
{
    public static readonly Guid HeightfieldId =
        new Guid(7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 99);

    public static readonly Guid MaskId = new Guid(6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 66);

    public VegetationFixture(bool withMask = true)
    {
        Scene = new Scene();
        Grid = new Diligent.Heightfield.Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        Mask = new VegetationMask(32, 32, 2);
        Resource = new TerrainResource();

        TerrainScene.AddTerrainSceneManagers(Scene);
        VegetationScene.AddVegetationSceneManagers(Scene);
        Resource.Heightfield.SetDirect(Grid);
        Resource.Heightfield.SetId(HeightfieldId);

        Terrain = Scene.CreateEntity("terrain");
        Scene.GetSystem<TerrainComponentManager>()!.Add(Terrain).Terrain.SetDirect(Resource);

        TerrainVegetationComponentManager vegetation =
            Scene.GetSystem<TerrainVegetationComponentManager>()!;
        ref TerrainVegetationComponent component = ref vegetation.Add(Terrain);
        if (withMask)
        {
            component.Mask.SetDirect(Mask);
            component.Mask.SetId(MaskId);
        }

        ProceduralVegetationLayer layer = new ProceduralVegetationLayer
        {
            Name = "Grass",
            Placement = VegetationPlacement.Mask,
            MaskPlane = 0,
        };

        component.ProceduralLayers!.Add(layer);
        Scene.Start();
    }

    public Scene Scene { get; }

    public Diligent.Heightfield.Heightfield Grid { get; }

    public VegetationMask Mask { get; }

    public TerrainResource Resource { get; }

    public EntityHandle Terrain { get; }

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

/// A headless scene with a 128 metre terrain, two by two chunks, carrying a vegetation
/// component with a Uniform grass layer and, optionally, a rock PROP layer.
///
/// `rise` above nought makes the terrain a ramp climbing with x, which is how the slope rule
/// is put under test.
internal sealed class ScatterFixture : IDisposable
{
    private const int Grid = 129;

    public ScatterFixture(bool withPropLayer = true, float rise = 0.0f)
    {
        Scene = new Scene();
        Heightfield = new Diligent.Heightfield.Heightfield(Grid,
            new Float2(128.0f, 128.0f), 0.0f, 64.0f);
        Resource = new TerrainResource();

        TerrainScene.AddTerrainSceneManagers(Scene);
        VegetationScene.AddVegetationSceneManagers(Scene);
        Vegetation = Scene.GetSystem<TerrainVegetationComponentManager>()!;
        Vegetation.SetBuildBudget(100);

        for (int z = 0; z < Grid; z++)
        {
            for (int x = 0; x < Grid; x++)
            {
                float t = (float)x / (Grid - 1);
                Heightfield.SetSample(x, z, Heightfield.WorldYToSample(2.0f + (rise * t)));
            }
        }

        Resource.Heightfield.SetDirect(Heightfield);

        Terrain = Scene.CreateEntity("terrain");
        Scene.GetSystem<TerrainComponentManager>()!.Add(Terrain).Terrain.SetDirect(Resource);

        Mesh = Primitives.Cube(1.0f);
        ref TerrainVegetationComponent component = ref Vegetation.Add(Terrain);
        ProceduralVegetationLayer grass = new ProceduralVegetationLayer
        {
            Name = "Grass",
            Placement = VegetationPlacement.Uniform,
        };

        grass.Mesh.SetDirect(Mesh);
        component.ProceduralLayers!.Add(grass);
        if (withPropLayer)
        {
            PropVegetationLayer rocks = new PropVegetationLayer
            {
                Name = "Rocks",
                ScaleRange = new Float2(1.0f, 1.0f),
                MaxSlopeDegrees = 35.0f,
            };

            rocks.Mesh.SetDirect(Mesh);
            component.PropLayers!.Add(rocks);
        }

        Scene.Start();
    }

    public Scene Scene { get; }

    public Diligent.Heightfield.Heightfield Heightfield { get; }

    public TerrainResource Resource { get; }

    public StaticMesh Mesh { get; }

    public EntityHandle Terrain { get; }

    public TerrainVegetationComponentManager Vegetation { get; }

    /// The prop layer's placed instances.
    public List<Float4x4> Rocks => Vegetation.Get(Terrain).PropLayers![0].Instances;

    public static bool SameInstances(List<Float4x4> a, List<Float4x4> b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        if (a.Count != b.Count)
        {
            return false;
        }

        return MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(a))
            .SequenceEqual(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(b)));
    }

    /// Drives a press, some drags and a release along a terrain local line.
    public static void Stroke(VegetationScatterTool tool, float x0, float z0, float x1, float z1,
        int steps = 8)
    {
        ArgumentNullException.ThrowIfNull(tool);

        _ = tool.Update(VegetationFixture.Press(x0, z0));
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            _ = tool.Update(VegetationFixture.Drag(x0 + ((x1 - x0) * t),
                z0 + ((z1 - z0) * t)));
        }

        _ = tool.Update(VegetationFixture.Release(x1, z1));
    }

    public void Dispose() => Scene.Dispose();
}
