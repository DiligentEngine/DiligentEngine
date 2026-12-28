using Diligent.Core;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Render.Tests;

/// Billboard extraction, and where a post tonemap sprite lands.
public sealed class SpriteExtractTests
{
    /// A world space panel wants its AUTHORED colours and still wants to be occluded, which is
    /// what the post tonemap category is for.
    [Fact]
    public void PostTonemapSpritesLandInTheWorldUiCategory()
    {
        using Scene scene = new Scene("world");
        SpriteComponentManager sprites = scene.AddSystem<SpriteComponentManager>();

        // Extraction only stores the view, so a handle no device made is enough.
        TextureViewHandle view = new TextureViewHandle(0, (1 << 24) | 1);

        EntityHandle entity = scene.CreateEntity("panel");
        ref SpriteComponent sprite = ref sprites.Add(entity);
        sprite.Texture = view;
        sprite.PostTonemap = true;
        sprite.Orientation = SpriteOrientation.EntityOriented;
        scene.UpdateTransforms();

        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractSpritesInto(scene, snapshot, 1);
            Assert.Equal(1, snapshot.Size);
            SpriteRenderData data = (SpriteRenderData)snapshot.Items[0]!;
            Assert.Equal(RenderCategories.WorldUI, data.Category);
            Assert.True(data.PostTonemap);

            CategoryRegistry categories = CategoryRegistry.Instance;
            Assert.Equal(PassAffinity.PostTonemap, categories.Affinity(data.Category));
            Assert.Equal(SortMode.BackToFront, categories.Sort(data.Category));
        }

        // The default path stays transparent.
        sprites.Edit(entity).PostTonemap = false;
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractSpritesInto(scene, snapshot, 1);
            Assert.Equal(1, snapshot.Size);
            Assert.Equal(RenderCategories.Transparent, snapshot.Items[0]!.Category);
        }
    }

    /// A camera facing sprite keeps its orientation and takes its roll to the draw, and the
    /// roll leaves the culling radius alone, since a turn about the quad's centre stays inside
    /// the circle its diagonal draws.
    [Fact]
    public void ARollReachesTheDrawWithTheSpritesOrientation()
    {
        using Scene scene = new Scene("world");
        SpriteComponentManager sprites = scene.AddSystem<SpriteComponentManager>();
        TextureViewHandle view = new TextureViewHandle(0, (1 << 24) | 1);

        EntityHandle entity = scene.CreateEntity("spark");
        ref SpriteComponent sprite = ref sprites.Add(entity);
        sprite.Texture = view;
        sprite.Size = new Float2(2.0f, 1.0f);
        scene.UpdateTransforms();

        float unturnedRadius;
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractSpritesInto(scene, snapshot, 1);
            SpriteRenderData data = (SpriteRenderData)snapshot.Items[0]!;
            Assert.Equal(0.0f, data.Roll);
            unturnedRadius = data.WorldRadius;
        }

        sprites.Edit(entity).Roll = 0.75f;
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractSpritesInto(scene, snapshot, 1);
            SpriteRenderData data = (SpriteRenderData)snapshot.Items[0]!;
            Assert.Equal(0.75f, data.Roll);
            Assert.Equal((uint)SpriteOrientation.CameraFacing, data.Orientation);
            Assert.Equal(unturnedRadius, data.WorldRadius);
        }
    }
}
