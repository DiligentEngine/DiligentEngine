using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Geometry;
using Diligent.Physics.Pipeline;
using Diligent.Physics.Resource;
using Xunit;

namespace Diligent.Editor.Physics.Tests;

/// The collision shape editor's registration, labels and outline mesh.
public class CollisionShapeEditorTests
{
    [Fact]
    public void TheFactoryReportsTheCollisionShapeAssetPrimaryType()
    {
        AssetPageServicesSource none = new AssetPageServicesSource();
        CollisionShapeEditorPageFactory factory = new CollisionShapeEditorPageFactory(none);
        Assert.Equal(typeof(CollisionShapeAsset), factory.PrimaryType);
        Assert.Equal("Convex hull (dynamic)",
            CollisionShapeEditorPage.CookLabel(CollisionCookKind.ConvexHull));
        Assert.Equal("Triangle mesh (static)",
            CollisionShapeEditorPage.CookLabel(CollisionCookKind.TriangleMesh));
    }

    [Fact]
    public void RegisteringRoutesTheAssetAndAddsTheThumbnailGenerator()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        CollisionShapeEditor.Register(context, none);

        IEditorPageFactory? found = context.Pages.FindFactory(typeof(CollisionShapeAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(CollisionShapeAsset), found.PrimaryType);

        CollisionThumbnailGenerator generator = new CollisionThumbnailGenerator();
        List<string> names = [];
        generator.AssetTypeNames(names);
        Assert.Equal("CollisionShapeAsset", Assert.Single(names));
        Assert.False(generator.NeedsPrivateScene);
    }

    [Fact]
    public void TheOutlineBecomesALitTriangleMesh()
    {
        CollisionShape shape = new CollisionShape();
        shape.Outline.Add(new Float3(0, 0, 0));
        shape.Outline.Add(new Float3(1, 0, 0));
        shape.Outline.Add(new Float3(0, 0, 1));
        shape.Outline.Add(new Float3(0, 1, 0));
        shape.Outline.Add(new Float3(1, 1, 0));
        shape.Outline.Add(new Float3(0, 1, 1));

        // A stray vertex, dropped.
        shape.Outline.Add(new Float3(5, 5, 5));

        StaticMesh mesh = new StaticMesh();
        Assert.True(CollisionOutlineMesh.Build(shape, mesh));
        Assert.Equal(6u, mesh.VertexCount);
        Assert.Equal(6u, mesh.IndexCount);
        Assert.Single(mesh.SubMeshes);
        Assert.Equal(1.0f, mesh.Bounds.Max.Y);

        // Too few vertices for a triangle: nothing.
        CollisionShape flat = new CollisionShape();
        flat.Outline.Add(new Float3(0, 0, 0));
        flat.Outline.Add(new Float3(1, 0, 0));
        Assert.False(CollisionOutlineMesh.Build(flat, mesh));
        Assert.Equal(0u, mesh.VertexCount);
    }

    [Fact]
    public void StagingWithoutTheRenderManagersFails()
    {
        CollisionThumbnailGenerator generator = new CollisionThumbnailGenerator();
        using Diligent.Scenes.Scene stage = new Diligent.Scenes.Scene();
        ThumbnailFraming framing = new ThumbnailFraming();
        Assert.Equal(ThumbnailStageStep.Failed,
            generator.Stage(Guid.Empty, stage, null!, ref framing));
        generator.Unstage(stage);
    }
}
