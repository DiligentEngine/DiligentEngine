using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Engine.Physics;
using Diligent.ModelImporter;
using Diligent.Models;
using Diligent.Models.Resource;
using Diligent.Pipeline.Importer;
using Diligent.Scenes.Pipeline;

namespace Diligent.Physics.Pipeline;

/// Physics' settings in a model import: whether each static mesh gets a collision shape, and which
/// kind. The names are the ones the model import's own settings had, so what an import recorded
/// before still applies.
[Reflect]
public sealed class CollisionImportSettings
{
    /// A collision shape per static mesh, with colliders on the generated prefab.
    [DisplayName("Generate collision")]
    [Description("Cook a collision shape per mesh and add colliders (and a static rigid body) to the generated prefab")]
    public bool GenerateCollision;

    /// Hulls, which a dynamic body can use, rather than exact triangle meshes.
    [DisplayName("Convex collision")]
    [Description("Simplified convex hulls (dynamic-capable) instead of exact triangle meshes")]
    [VisibleWhen("GenerateCollision")]
    public bool CollisionConvex;
}

/// The import half of physics' part of a model import: a CollisionShapeAsset for each static mesh
/// the selection keeps (a convex hull or the exact triangles, as the settings say), recorded in
/// the model's manifest. A skinned mesh gets none: what it collides as follows the pose, and a
/// shape cooked from the bind pose would be wrong the moment anything animated.
public sealed class CollisionImportContributor : ModelImportContributor
{
    private const string AssetTypeName = "Diligent.Physics.Pipeline.CollisionShapeAsset";

    private readonly ImportResourceKind m_kind;

    public CollisionImportContributor(ImportResourceKind kind)
    {
        m_kind = kind;
    }

    public override string Id => PhysicsModelContributors.Id;

    public override ImportResourceKind Kind => m_kind;

    public override object? CreateSettings() => new CollisionImportSettings();

    public override void PlanMesh(ModelMesh mesh, string sourceName, bool skinned,
        object? settings, List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        if ((settings is CollisionImportSettings collision) && collision.GenerateCollision
            && !skinned)
        {
            outParts.Add(PartName(sourceName));
        }
    }

    public override void DescribePart(ModelMesh mesh, string sourceName, object? settings,
        string part, List<ImportPartFact> outFacts)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(outFacts);

        outFacts.Add(new ImportPartFact("From the mesh", sourceName));
        outFacts.Add(new ImportPartFact("Shape",
            ((settings is CollisionImportSettings collision) && collision.CollisionConvex)
                ? "Convex hull"
                : "Triangle mesh"));
        outFacts.Add(new ImportPartFact("Triangles",
            ModelFileImporter.Grouped(ModelFileImporter.MeshTriangles(mesh))));
    }

    /// One shape per static mesh the selection keeps, named after the mesh asset (a renamed mesh
    /// renames its shape) unless the selection renamed the shape itself. The plan's key is the
    /// mesh's source name, stable under a rename.
    public override void Import(ModelContribution contribution)
    {
        ArgumentNullException.ThrowIfNull(contribution);

        if ((contribution.Settings is not CollisionImportSettings collision)
            || !collision.GenerateCollision)
        {
            return;
        }

        ImportOptions options = contribution.Options;
        foreach (ContributedMesh mesh in contribution.Meshes)
        {
            if (mesh.Skinned)
            {
                continue;
            }

            string key = PartName(mesh.SourceName);
            if (!options.SelectionEnabled(m_kind, key))
            {
                continue;
            }

            string name = PartName(mesh.AssetName);
            string renamed = options.SelectionName(m_kind, key);
            if (!string.Equals(renamed, key, StringComparison.Ordinal))
            {
                // An explicit rename beats the derived name.
                name = renamed;
            }

            Instance? instance = contribution.Claim(name, AssetTypeName);
            if (instance == null)
            {
                continue;
            }

            CollisionShapeAsset asset = new CollisionShapeAsset
            {
                SourceMesh = mesh.Id,
                Cook = collision.CollisionConvex
                    ? CollisionCookKind.ConvexHull
                    : CollisionCookKind.TriangleMesh,
            };
            if (!instance.WriteObject(asset).IsOk)
            {
                continue;
            }

            contribution.Manifest.AddExtra(PhysicsModelContributors.Id, mesh.Index, instance.Id);
        }
    }

    /// A mesh's shape's name: the mesh's and ".collision".
    private static string PartName(string meshName) => meshName + ".collision";
}

/// The scene half: each node drawing a mesh with a shape gets a collider of it, compounding into
/// one static body on the model's root.
public sealed class CollisionSceneContributor : ModelSceneContributor
{
    public override string Id => PhysicsModelContributors.Id;

    public override void Build(ModelSceneBuild build, ReadOnlySpan<ModelMeshExtra> mine)
    {
        ArgumentNullException.ThrowIfNull(build);

        ModelManifestSource manifest = build.Manifest;
        ColliderComponentManager colliders = build.Scene.AddSystem<ColliderComponentManager>();
        bool any = false;
        for (int i = 0; i < int.Min(manifest.NodeMesh.Count, build.Nodes.Count); i++)
        {
            int mesh = manifest.NodeMesh[i];
            if ((mesh < 0) || (mesh >= manifest.MeshGuid.Count)
                || (manifest.MeshGuid[mesh] == Guid.Empty))
            {
                continue;
            }

            foreach (ModelMeshExtra extra in mine)
            {
                if ((extra.Mesh == mesh) && (extra.Id != Guid.Empty))
                {
                    ref ColliderComponent collider = ref colliders.Add(build.Nodes[i]);
                    collider.Shape = ShapeKind.Cooked;
                    collider.CollisionShape.SetId(extra.Id);
                    any = true;
                    break;
                }
            }
        }

        if (!any)
        {
            return;
        }

        // A static body on the root, so the child colliders have something to hang off. Its own
        // shape stays a degenerate box; the real geometry comes from the colliders compounding in.
        ref RigidBodyComponent body =
            ref build.Scene.AddSystem<RigidBodyComponentManager>().Add(build.Root);
        body.Motion = MotionKind.Static;
        body.Layer = PhysicsLayer.Static;
        body.HalfExtents = new Float3(0.01f, 0.01f, 0.01f);
    }
}

/// Physics' part of a model import.
public static class PhysicsModelContributors
{
    /// The id physics' part of a model import goes by: its kind of part, its settings and its
    /// records in a model's manifest.
    public const string Id = "physics.collision";

    /// Registers physics' part of a model import (idempotent): the collision shapes a model's
    /// static meshes get, their kind of part in the import window, and the colliders and the root's
    /// static body they put on the model's prefab.
    public static void Register()
    {
        ImportResourceKind kind = ImportResourceKinds.Register(Id, "Collision", "Collision shape");
        ModelImportContributors.Register(new CollisionImportContributor(kind));
        ModelSceneContributors.Register(new CollisionSceneContributor());
    }

    /// Takes them out again.
    public static void Unregister()
    {
        _ = ModelSceneContributors.Unregister(Id);
        _ = ModelImportContributors.Unregister(Id);
        _ = ImportResourceKinds.Unregister(Id);
    }
}
