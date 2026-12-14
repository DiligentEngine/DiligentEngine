using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics;

/// What a described body points into: heightfield samples and the rim of a holed heightfield. It
/// must outlive the description, until the body is made.
///
/// ARRAYS where the Beef held lists, since a `ShapeDesc` borrows them as memory (decision 33).
public sealed class BodyBuffers
{
    public List<float[]> Heights { get; } = [];

    public List<Float3[]> RimPoints { get; } = [];

    public List<uint[]> RimIndices { get; } = [];

    public void Clear()
    {
        Heights.Clear();
        RimPoints.Clear();
        RimIndices.Clear();
    }
}

/// The shapes a world shares among the bodies whose colliders name one collision shape resource.
public interface ISharedCookedShapes
{
    /// The world's shape for `shape` (the product `handle` holds), prepared on first ask; invalid
    /// when it builds nothing, or for a shape no resource holds (one set in code), which each body
    /// builds for itself.
    ShapeHandle ShapeFor(CollisionShape? shape, ResourceHandle? handle);
}

/// The body a RigidBodyComponent makes, described once: body creation and the static geometry the
/// navigation bake reads both describe bodies here, so the bake sees exactly what the bodies
/// collide with.
public static class PhysicsBodies
{
    /// The body `component` makes on `entity`: its settings, the entity's world pose, its own
    /// shape and the ColliderComponents under it (a compound at their offsets). Heightfield
    /// samples and a holed heightfield's rim are kept in `buffers` (OWNED by the caller), which
    /// the description points into and which must outlive it. False, logged, when the transform
    /// does not decompose or a shape's resource is missing. With `sharedShapes`, a cooked shape
    /// also names the world's shared shape for its resource (a body uses that, so the description
    /// carries no cache); its geometry is described either way (the navigation bake builds from
    /// it).
    ///
    /// With `features`, a collider of a shape kind the backend lacks is left out (said in the log).
    public static bool Describe(Scene scene, ref RigidBodyComponent component, EntityHandle entity,
        BodyDesc outDesc, BodyBuffers buffers, ISharedCookedShapes? sharedShapes = null,
        PhysicsFeatures? features = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outDesc);
        ArgumentNullException.ThrowIfNull(buffers);

        if (!Decompose(scene.GetWorldMatrix(entity), out Float3 position,
            out Quaternion rotation, out Float3 scale))
        {
            return false;
        }

        outDesc.Motion = component.Motion;
        outDesc.Layer = component.Layer;
        outDesc.Friction = component.Friction;
        outDesc.Restitution = component.Restitution;
        outDesc.LinearDamping = component.LinearDamping;
        outDesc.AngularDamping = component.AngularDamping;
        outDesc.IsTrigger = component.IsTrigger;
        outDesc.ContinuousCollision = component.ContinuousCollision;
        outDesc.MassOverride = component.Mass;
        outDesc.Group = component.CollisionGroup;

        // The reverse map, so a contact can name the entity again.
        outDesc.UserData = PhysicsEntityPacking.PackEntity(entity);
        outDesc.Position = position;
        outDesc.Rotation = rotation;

        ShapeDesc own = new ShapeDesc
        {
            Kind = component.Shape,
            HalfExtents = component.HalfExtents,
            Radius = component.Radius,
            HalfHeight = component.HalfHeight,
            PlaneHalfExtent = component.PlaneHalfExtent,
        };

        if (component.Shape == ShapeKind.Cooked)
        {
            CollisionShape? cooked = component.CollisionShape.Get;
            if (cooked == null)
            {
                string why = "has a cooked shape but no collision shape resource, so the "
                    + "body was skipped";
                GlobalLogger.Log(LogLevel.Warning,
                    $"Physics: '{scene.GetEntityName(entity)}' {why}");
                return false;
            }

            own.Geometry = cooked.Geometry.View;
            own.Shape = (sharedShapes != null)
                ? sharedShapes.ShapeFor(cooked, component.CollisionShape.Handle)
                : new ShapeHandle();

            // Cooked geometry is authored at unit scale, so the entity's scale applies here.
            own.Scale = scale;
        }
        else if (component.Shape != ShapeKind.Heightfield)
        {
            ScalePrimitive(ref own, scale);
        }
        else
        {
            if (!FillHeightfield(ref own, component.Heightfield, buffers))
            {
                string why = "has a heightfield shape but no heightfield resource, so the "
                    + "body was skipped";
                GlobalLogger.Log(LogLevel.Warning,
                    $"Physics: '{scene.GetEntityName(entity)}' {why}");
                return false;
            }

            // The terrain stretched as its entity is.
            own.Scale = scale;
        }

        // A shape that can only be static, the backend's MustBeStatic: a plane, a heightfield, a
        // cooked triangle mesh. Under a moving body the world makes it static rather than tripping
        // the backend's mass assert, by the backend's own rule; named HERE, where the entity is
        // known, so the author can find the component.
        bool staticOnly = (component.Shape == ShapeKind.Plane)
            || (component.Shape == ShapeKind.Heightfield)
            || ((component.Shape == ShapeKind.Cooked) && (component.CollisionShape.Get != null)
                && !component.CollisionShape.Get!.Convex);
        if ((component.Motion != MotionKind.Static) && staticOnly)
        {
            string motion = (component.Motion == MotionKind.Kinematic) ? "kinematic" : "dynamic";
            string shapeName = (component.Shape == ShapeKind.Plane)
                ? "plane"
                : (component.Shape == ShapeKind.Heightfield) ? "heightfield" : "triangle mesh";
            string why = $"a {motion} body cannot use a {shapeName} shape, which is static "
                + "only, having no mass and no mesh against mesh collision; simulated as static";
            GlobalLogger.Log(LogLevel.Error,
                $"Physics: '{scene.GetEntityName(entity)}': {why}");
        }

        // A holed heightfield's drawn rim goes beside it, after the body's other shapes.
        List<ShapeDesc> rims = [];
        if (component.Shape == ShapeKind.Heightfield)
        {
            AddRim(rims, own, component.Heightfield.Get, buffers);
        }

        outDesc.Shapes.Add(own);
        AddDescendantColliders(scene, outDesc, entity, buffers, rims, sharedShapes, features);
        outDesc.Shapes.AddRange(rims);

        // A referenced SURFACE wins over the inline fields.
        PhysicalMaterial? material = component.Material.Get;
        if (material != null)
        {
            outDesc.Friction = material.Friction;
            outDesc.Restitution = material.Restitution;
            outDesc.Density = material.Density;
        }

        return true;
    }

    /// A primitive's size in the entity's scale, as the mesh it stands for is drawn: a box takes
    /// each axis; a sphere, whose shape cannot stretch, the largest; a capsule its height from y
    /// and its radius from x and z; a plane its extent from x and z. Cooked shapes take the scale
    /// whole, and a heightfield has its own world size.
    public static void ScalePrimitive(ref ShapeDesc shape, Float3 scale)
    {
        Float3 s = new Float3(Abs(scale.X), Abs(scale.Y), Abs(scale.Z));
        switch (shape.Kind)
        {
            case ShapeKind.Box:
                shape.HalfExtents = new Float3(shape.HalfExtents.X * s.X,
                    shape.HalfExtents.Y * s.Y, shape.HalfExtents.Z * s.Z);
                break;

            case ShapeKind.Sphere:
                shape.Radius *= Max(s.X, Max(s.Y, s.Z));
                break;

            case ShapeKind.Capsule:
                shape.Radius *= Max(s.X, s.Z);
                shape.HalfHeight *= s.Y;
                break;

            case ShapeKind.Plane:
                shape.PlaneHalfExtent *= Max(s.X, s.Z);
                break;

            default:
                break;
        }
    }

    /// The drawn ground a holed heightfield's collision lacks. Physics cuts a whole triangle at a
    /// cut sample, while the terrain draws a cell until all four of its samples are cut, shaping
    /// the rim where the bilinear hole mask (cut samples 1) crosses one half. So each cell with
    /// some but not all samples cut is traced by marching squares at that half: the ground
    /// corners, the middles of the edges that cross the rim, and, where two diagonal corners are
    /// cut (a saddle), the cell's centre, where the two pieces meet. Heights are the samples' (a
    /// cut one still has its height), bilinear between them. In the heightfield shape's own frame
    /// (centred). False when the heightfield has no partly cut cell.
    public static bool TraceHoleRim(Heightfield.Heightfield heightfield, List<Float3> positions,
        List<uint> indices)
    {
        ArgumentNullException.ThrowIfNull(heightfield);
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(indices);

        positions.Clear();
        indices.Clear();
        int n = heightfield.Size;
        if (heightfield.Holes.IsEmpty || (n < 2))
        {
            return false;
        }

        Float2 size = heightfield.WorldSize;
        float sx = size.X / (n - 1);
        float sz = size.Y / (n - 1);

        bool Cut(int x, int z) => heightfield.Holes[(z * n) + x] != 0;
        float Height(int x, int z) =>
            heightfield.SampleToWorldY(heightfield.Samples[(z * n) + x]);

        // A point of the cell (x, z) at fractions (u, v) along x and z.
        Float3 At(int x, int z, float u, float v)
        {
            float h = (Height(x, z) * (1 - u) * (1 - v)) + (Height(x + 1, z) * u * (1 - v))
                + (Height(x + 1, z + 1) * u * v) + (Height(x, z + 1) * (1 - u) * v);
            return new Float3((-size.X * 0.5f) + ((x + u) * sx), h,
                (-size.Y * 0.5f) + ((z + v) * sz));
        }

        // A polygon as a fan, wound so its face looks up (+y), as the heightfield's does.
        void Fan(ReadOnlySpan<Float3> poly)
        {
            uint start = (uint)positions.Count;
            foreach (Float3 p in poly)
            {
                positions.Add(p);
            }

            for (uint i = 1; (i + 1) < (uint)poly.Length; i++)
            {
                indices.Add(start);
                indices.Add(start + i + 1);
                indices.Add(start + i);
            }
        }

        // The cell's corners in order around it, as fractions.
        ReadOnlySpan<float> cornerU = [0, 1, 1, 0];
        ReadOnlySpan<float> cornerV = [0, 0, 1, 1];

        // ONE scratch polygon for the whole walk: the Beef declared its fixed array per cell, and
        // a stackalloc per cell would grow the frame by every cell it visited.
        Span<Float3> poly = stackalloc Float3[8];
        for (int z = 0; (z + 1) < n; z++)
        {
            for (int x = 0; (x + 1) < n; x++)
            {
                ReadOnlySpan<bool> corner =
                    [Cut(x, z), Cut(x + 1, z), Cut(x + 1, z + 1), Cut(x, z + 1)];
                int cuts = 0;
                foreach (bool c in corner)
                {
                    if (c)
                    {
                        cuts++;
                    }
                }

                // Whole ground (the heightfield has it) or wholly cut.
                if ((cuts == 0) || (cuts == 4))
                {
                    continue;
                }

                if ((cuts == 2) && (corner[0] == corner[2]))
                {
                    // A saddle: each ground corner keeps the quarter of the cell at it.
                    for (int k = 0; k < 4; k++)
                    {
                        if (corner[k])
                        {
                            continue;
                        }

                        int prev = (k + 3) % 4;
                        int next = (k + 1) % 4;
                        ReadOnlySpan<Float3> quarter =
                        [
                            At(x, z, cornerU[k], cornerV[k]),
                            At(x, z, (cornerU[k] + cornerU[next]) * 0.5f,
                                (cornerV[k] + cornerV[next]) * 0.5f),
                            At(x, z, 0.5f, 0.5f),
                            At(x, z, (cornerU[k] + cornerU[prev]) * 0.5f,
                                (cornerV[k] + cornerV[prev]) * 0.5f),
                        ];
                        Fan(quarter);
                    }

                    continue;
                }

                int count = 0;
                for (int k = 0; k < 4; k++)
                {
                    int next = (k + 1) % 4;
                    if (!corner[k])
                    {
                        poly[count++] = At(x, z, cornerU[k], cornerV[k]);
                    }

                    if (corner[k] != corner[next])
                    {
                        poly[count++] = At(x, z, (cornerU[k] + cornerU[next]) * 0.5f,
                            (cornerV[k] + cornerV[next]) * 0.5f);
                    }
                }

                Fan(poly[..count]);
            }
        }

        return indices.Count != 0;
    }

    public static bool IsDescendantOf(Scene scene, EntityHandle child, EntityHandle ancestor)
    {
        ArgumentNullException.ThrowIfNull(scene);

        EntityHandle current = child;
        while (current.IsAssigned)
        {
            if (current == ancestor)
            {
                return true;
            }

            current = scene.GetParent(current);
        }

        return false;
    }

    /// The hierarchy's extra shapes fold into the body's compound at their offset relative to the
    /// body's entity, captured NOW.
    ///
    /// The physics body has no scale, only its position and rotation, so a child's place is
    /// measured in world units from the body and a cooked child keeps its WORLD scale: measured
    /// against a scaled body (a prefab scaled down) both would come out unscaled, the shape full
    /// size and off its place.
    private static void AddDescendantColliders(Scene scene, BodyDesc desc, EntityHandle entity,
        BodyBuffers buffers, List<ShapeDesc> rims, ISharedCookedShapes? sharedShapes,
        PhysicsFeatures? features)
    {
        ColliderComponentManager? colliders = scene.GetSystem<ColliderComponentManager>();
        if (colliders == null)
        {
            return;
        }

        if (!Decompose(scene.GetWorldMatrix(entity), out Float3 bodyPosition,
            out Quaternion bodyRotation, out _))
        {
            return;
        }

        Quaternion bodyInverse = Inverse(bodyRotation);
        colliders.ForEach((ref ColliderComponent extra, EntityHandle child) =>
        {
            if (!IsDescendantOf(scene, child, entity))
            {
                return;
            }

            if (features.HasValue && PhysicsUnsupported.LacksShape(features.Value, extra.Shape))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Physics: '{scene.GetEntityName(child)}': the physics backend has no {PhysicsUnsupported.ShapeName(extra.Shape)} shape: this collider is left out");
                return;
            }

            if (!Decompose(scene.GetWorldMatrix(child), out Float3 worldPosition,
                out Quaternion worldRotation, out Float3 worldScale))
            {
                return;
            }

            Float3 localPosition = RotateVector(bodyInverse, worldPosition - bodyPosition);
            Quaternion localRotation = bodyInverse * worldRotation;

            ShapeDesc shape = new ShapeDesc
            {
                Kind = extra.Shape,
                HalfExtents = extra.HalfExtents,
                Radius = extra.Radius,
                HalfHeight = extra.HalfHeight,
                PlaneHalfExtent = extra.PlaneHalfExtent,
            };

            if (extra.Shape == ShapeKind.Cooked)
            {
                CollisionShape? cooked = extra.CollisionShape.Get;
                if (cooked == null)
                {
                    return;
                }

                shape.Geometry = cooked.Geometry.View;
                shape.Shape = (sharedShapes != null)
                    ? sharedShapes.ShapeFor(cooked, extra.CollisionShape.Handle)
                    : new ShapeHandle();
                shape.Scale = worldScale;
            }
            else if (extra.Shape != ShapeKind.Heightfield)
            {
                ScalePrimitive(ref shape, worldScale);
            }
            else
            {
                if (!FillHeightfield(ref shape, extra.Heightfield, buffers))
                {
                    return;
                }

                shape.Scale = worldScale;
            }

            shape.LocalPosition = localPosition;
            shape.LocalRotation = localRotation;
            desc.Shapes.Add(shape);
            if (extra.Shape == ShapeKind.Heightfield)
            {
                AddRim(rims, shape, extra.Heightfield.Get, buffers);
            }
        });
    }

    /// Converts a heightfield's stored samples into the world heights the backend wants, into a
    /// buffer that outlives the description.
    private static bool FillHeightfield(ref ShapeDesc shape, Ref<Heightfield.Heightfield> reference,
        BodyBuffers buffers)
    {
        Heightfield.Heightfield? heightfield = reference.Get;
        if ((heightfield == null) || heightfield.IsEmpty)
        {
            return false;
        }

        Span<ushort> samples = heightfield.Samples;

        // A CUT sample has no surface: the no collision height takes every triangle that touches
        // it out of the body, which is the same rule the renderer's indices follow.
        Span<byte> holes = heightfield.Holes;
        float[] buffer = new float[samples.Length];
        buffers.Heights.Add(buffer);
        for (int i = 0; i < samples.Length; i++)
        {
            buffer[i] = ((i < holes.Length) && (holes[i] != 0))
                ? ShapeDesc.NoCollisionHeight
                : heightfield.SampleToWorldY(samples[i]);
        }

        shape.HeightSamples = buffer;
        shape.HeightSampleCount = (uint)heightfield.Size;
        shape.HeightWorldSize = heightfield.WorldSize;
        return true;
    }

    /// A holed heightfield's drawn rim as mesh geometry at the field's place and scale, added to
    /// `rims`; nothing for a heightfield with no partly cut cell.
    private static void AddRim(List<ShapeDesc> rims, ShapeDesc field,
        Heightfield.Heightfield? heightfield, BodyBuffers buffers)
    {
        if (heightfield == null)
        {
            return;
        }

        List<Float3> positions = [];
        List<uint> indices = [];
        if (!TraceHoleRim(heightfield, positions, indices))
        {
            return;
        }

        Float3[] points = positions.ToArray();
        buffers.RimPoints.Add(points);
        uint[] triangles = indices.ToArray();
        buffers.RimIndices.Add(triangles);
        ShapeDesc rim = new ShapeDesc
        {
            Kind = ShapeKind.Cooked,
            Scale = field.Scale,
            LocalPosition = field.LocalPosition,
            LocalRotation = field.LocalRotation,
        };
        rim.Geometry.Points = points;
        rim.Geometry.Indices = triangles;
        rims.Add(rim);
    }
}
