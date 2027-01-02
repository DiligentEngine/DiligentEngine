namespace Diligent.Engine.Render.Tests;

using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Engine.Render.Tests.Near;

/// Sprite and decal texture references: the IDS have to survive a scene round trip. Resolving
/// one to a live product is the texture factory's own path.
public sealed class TextureRefTests
{
    [Fact]
    public void SpriteAndDecalTextureRefsRoundTripById()
    {
        Guid spriteTexture = new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]);
        Guid decalTexture = new Guid(11, 10, 9, [8, 7, 6, 5, 4, 3, 2, 1]);

        Core.IO.MemoryStream blob = new Core.IO.MemoryStream();
        using (Scene scene = new Scene())
        {
            SpriteComponentManager sprites = scene.AddSystem<SpriteComponentManager>();
            DecalComponentManager decals = scene.AddSystem<DecalComponentManager>();
            EntityHandle entity = scene.CreateEntity("Deco");

            ref SpriteComponent sprite = ref sprites.Add(entity);
            sprite.TextureAsset.SetId(spriteTexture);
            sprite.Size = new Float2(2.0f, 3.0f);
            sprite.Blend = SpriteBlend.Additive;
            sprite.Atlas.SetId(decalTexture);
            sprite.Frame = "walk_3.png";
            sprite.Pivot = new Float2(0.5f, 0.0f);
            sprite.PostTonemap = true;

            ref DecalComponent decal = ref decals.Add(entity);
            decal.TextureAsset.SetId(decalTexture);
            decal.FadeEnd = 0.5f;

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, scene);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = new Scene();
        _ = loaded.AddSystem<SpriteComponentManager>();
        _ = loaded.AddSystem<DecalComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        {
            BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
            SceneSerializer.SerializeScene(reader, loaded);
            Assert.True(reader.IsOk);
        }

        EntityHandle spriteOwner = EntityHandle.Invalid;
        loaded.GetSystem<SpriteComponentManager>()!.ForEach(
            (in SpriteComponent component, EntityHandle entity) => spriteOwner = entity);
        Assert.True(spriteOwner.IsAssigned);
        ref readonly SpriteComponent read =
            ref loaded.GetSystem<SpriteComponentManager>()!.Get(spriteOwner);
        Assert.False(Unsafe.IsNullRef(in read));
        Assert.Equal(spriteTexture, read.TextureAsset.Id);
        Assert.True(IsNear(read.Size.X, 2.0f));
        Assert.Equal(SpriteBlend.Additive, read.Blend);
        Assert.Equal(decalTexture, read.Atlas.Id);
        Assert.Equal("walk_3.png", read.Frame);
        Assert.Equal(new Float2(0.5f, 0.0f), read.Pivot);
        Assert.True(read.PostTonemap);

        // The raw view override is runtime only.
        Assert.False(read.Texture.IsValid);

        EntityHandle decalOwner = EntityHandle.Invalid;
        loaded.GetSystem<DecalComponentManager>()!.ForEach(
            (in DecalComponent component, EntityHandle entity) => decalOwner = entity);
        Assert.True(decalOwner.IsAssigned);
        ref readonly DecalComponent readDecal =
            ref loaded.GetSystem<DecalComponentManager>()!.Get(decalOwner);
        Assert.False(Unsafe.IsNullRef(in readDecal));
        Assert.Equal(decalTexture, readDecal.TextureAsset.Id);
        Assert.True(IsNear(readDecal.FadeEnd, 0.5f));
    }
}
