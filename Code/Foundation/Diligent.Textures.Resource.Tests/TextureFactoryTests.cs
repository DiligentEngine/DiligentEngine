using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Diligent.Content;
using Diligent.Core;
using Diligent.Resource;
using Diligent.RHI;
using Xunit;

namespace Diligent.Textures.Resource.Tests;

/// The whole runtime load: a cooked record and its pixel stream in a content database, through the
/// manager, onto a device.
public class TextureFactoryTests
{
    [Fact]
    public void ACookedRecordBecomesALiveTexture()
    {
        using TextureFixture fixture = new TextureFixture("scratch_texture_factory");
        Guid id = fixture.AuthorSimple("tex");

        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(fixture.Textures);

        Proxy<Texture> texture = manager.Bind<Texture>(id);
        Assert.Equal(Diligent.Resource.ResourceState.Ready, texture.State);
        Assert.NotNull(texture.Get);

        Assert.Equal(2u, texture.Get.Width);
        Assert.Equal(2u, texture.Get.Height);
        Assert.Equal(TextureFormat.RGBA8UnormSrgb, texture.Get.Format);
        Assert.True(texture.Get.GpuTexture.IsValid);

        // The default sampled view a material binds.
        Assert.True(texture.Get.View.IsValid);
        Assert.True(texture.Get.Sampler.IsValid);
        Assert.False(texture.Get.IsCube);

        // Adopted, so it has an identity.
        Assert.NotEqual(0ul, texture.Get.Uid);
    }

    /// Binding the same identity twice shares one product, so the GPU texture is created once
    /// rather than per caller.
    [Fact]
    public void BindingTwiceSharesOneProduct()
    {
        using TextureFixture fixture = new TextureFixture("scratch_texture_shared");
        Guid id = fixture.AuthorSimple("tex");

        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(fixture.Textures);

        Proxy<Texture> first = manager.Bind<Texture>(id);
        Proxy<Texture> second = manager.Bind<Texture>(id);
        Assert.Same(first.Get, second.Get);
        Assert.Equal(first.Get!.Uid, second.Get!.Uid);
    }

    /// A cube asset gets a real cube VIEW, so a skybox can be sampled as one rather than as six
    /// unrelated layers.
    [Fact]
    public void ACubeRecordBuildsACubeView()
    {
        using TextureFixture fixture = new TextureFixture("scratch_texture_cube");

        TextureResource record = new TextureResource
        {
            Width = 4,
            Height = 4,
            Shape = TextureShape.Cubemap,
            Format = TextureFormat.RGBA8Unorm,
        };

        byte[] pixels = new byte[4 * 4 * 4 * 6];
        Guid id = fixture.Author("sky", record, pixels);

        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(fixture.Textures);

        Proxy<Texture> texture = manager.Bind<Texture>(id);
        Assert.NotNull(texture.Get);
        Assert.True(texture.Get.IsCube);
        Assert.True(texture.Get.View.IsValid);
        Assert.Equal(4u, texture.Get.Width);
    }

    /// A record with no pixel stream still builds. The record describes a texture, and an empty
    /// payload uploads nothing rather than failing the whole load.
    [Fact]
    public void ARecordWithNoPixelsStillBuilds()
    {
        using TextureFixture fixture = new TextureFixture("scratch_texture_nopixels");

        TextureResource record = new TextureResource
        {
            Width = 8,
            Height = 8,
        };

        Guid id = fixture.Author("blank", record, default);

        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(fixture.Textures);

        Proxy<Texture> texture = manager.Bind<Texture>(id);
        Assert.NotNull(texture.Get);
        Assert.True(texture.Get.GpuTexture.IsValid);
        Assert.Equal(8u, texture.Get.Width);
    }

    /// Something else stored under a texture's type name is not a texture. The build fails rather
    /// than handing back a product that would fault later, somewhere less obvious.
    [Fact]
    public void AnInstanceHoldingSomethingElseFailsToBuild()
    {
        using TextureFixture fixture = new TextureFixture("scratch_texture_wrongtype");

        // An instance whose stored type name resolves to nothing this registry knows.
        Instance instance = fixture.Database.RootGroup.CreateInstance("stranger",
            "demo.NotATexture")!;
        TextureResource record = new TextureResource
        {
            Width = 2,
            Height = 2,
        };

        Assert.True(instance.WriteObject(record).IsOk);

        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(fixture.Textures);

        Proxy<Texture> texture = manager.Bind<Texture>(instance.Id);

        // No product came back; it tried and failed, which is not never tried; but the handle
        // stays, so a recook can fill it in.
        Assert.Null(texture.Get);
        Assert.Equal(Diligent.Resource.ResourceState.Failed, texture.State);
        Assert.False(texture.IsNull);
    }

    /// An identity nothing was authored under fails rather than building an empty texture.
    [Fact]
    public void AMissingInstanceFails()
    {
        using TextureFixture fixture = new TextureFixture("scratch_texture_missing");
        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(fixture.Textures);

        Proxy<Texture> texture = manager.Bind<Texture>(Guid.NewGuid());
        Assert.Null(texture.Get);

        // No instance is a failure, not an empty texture.
        Assert.Equal(Diligent.Resource.ResourceState.Failed, texture.State);
    }

    /// The async path decodes on a worker and uploads on the main thread, and must land on the
    /// same product the synchronous path does.
    [Fact]
    public void TheAsyncLoadMatchesTheSynchronousOne()
    {
        using TaskPool tasks = new TaskPool(2);
        using TextureFixture fixture = new TextureFixture("scratch_texture_async");
        Guid id = fixture.AuthorSimple("tex", 4, 2);

        using ResourceManager syncManager = new ResourceManager(fixture.Database);
        syncManager.AddFactory(fixture.Textures);
        Proxy<Texture> reference = syncManager.Bind<Texture>(id);
        Assert.NotNull(reference.Get);

        using ResourceManager asyncManager = new ResourceManager(fixture.Database, tasks);
        asyncManager.AddFactory(fixture.Textures);
        Proxy<Texture> loaded = asyncManager.BindAsync<Texture>(id);
        asyncManager.WaitAll();

        Assert.NotNull(loaded.Get);
        Assert.Equal(Diligent.Resource.ResourceState.Ready, loaded.State);

        // The null backend has no readback, so the equivalence check is the descriptor and live
        // GPU objects: the record and the upload path are the same code either way.
        Assert.Equal(reference.Get.Width, loaded.Get.Width);
        Assert.Equal(reference.Get.Height, loaded.Get.Height);
        Assert.Equal(reference.Get.Format, loaded.Get.Format);
        Assert.True(loaded.Get.GpuTexture.IsValid);
        Assert.True(loaded.Get.Sampler.IsValid);

        // Two products, two identities.
        Assert.NotEqual(reference.Get.Uid, loaded.Get.Uid);
    }

    /// Many at once, which is what a level load looks like: every decode reads the content
    /// database and the registries concurrently.
    [Fact]
    public void ManyConcurrentAsyncLoadsAllArrive()
    {
        using TaskPool tasks = new TaskPool(4);
        using TextureFixture fixture = new TextureFixture("scratch_texture_concurrent");

        List<Guid> ids = [];
        for (int i = 0; i < 12; i++)
        {
            ids.Add(fixture.AuthorSimple(string.Create(CultureInfo.InvariantCulture,
                $"tex{i:00}")));
        }

        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);
        manager.AddFactory(fixture.Textures);

        List<Proxy<Texture>> textures = [];
        foreach (Guid id in ids)
        {
            textures.Add(manager.BindAsync<Texture>(id));
        }

        manager.WaitAll();

        foreach (Proxy<Texture> texture in textures)
        {
            Assert.NotNull(texture.Get);
            Assert.Equal(Diligent.Resource.ResourceState.Ready, texture.State);
            Assert.Equal(2u, texture.Get.Width);
            Assert.True(texture.Get.GpuTexture.IsValid);
        }
    }

    /// A cooked RenderTextureResource is a texture a camera can draw into: an ordinary Texture
    /// product (a sprite, a material or a UI image takes it as is), a render target that is also
    /// sampled and copyable. A record with no size is refused, never a zero extent GPU texture.
    [Fact]
    public void ACookedRenderTextureIsATextureACameraCanDrawInto()
    {
        using TextureFixture fixture = new TextureFixture("scratch_render_texture_factory");

        Guid targetId = fixture.AuthorRenderTexture("target", new RenderTextureResource
        {
            Width = 320,
            Height = 180,
            Format = TextureFormat.RGBA16Float,
        });

        Guid badId = fixture.AuthorRenderTexture("bad", new RenderTextureResource
        {
            Width = 0,
        });

        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(fixture.Textures);
        Proxy<Texture> texture = manager.Bind<Texture>(targetId);
        Assert.Equal(Diligent.Resource.ResourceState.Ready, texture.State);
        Texture? product = texture.Get;
        Assert.NotNull(product);
        Assert.Equal(320u, product.Width);
        Assert.Equal(180u, product.Height);
        Assert.Equal(TextureFormat.RGBA16Float, product.Format);
        Assert.True(product.GpuTexture.IsValid);

        TextureDesc? described = fixture.Device.Describe(product.GpuTexture);
        Assert.NotNull(described);
        TextureUsage usage = described.Value.Usage;
        Assert.True(usage.HasFlag(TextureUsage.RenderTarget));
        Assert.True(usage.HasFlag(TextureUsage.Sampled));
        Assert.True(usage.HasFlag(TextureUsage.CopySrc));
        Assert.True(product.View.IsValid);
        Assert.True(product.Sampler.IsValid);

        Assert.Null(manager.Bind<Texture>(badId).Get);

        // The defaults: 256 x 256, low dynamic range.
        RenderTextureResource limits = new RenderTextureResource();
        Assert.True(limits.IsValid);
        limits.Width = RenderTextureResource.MaxSize + 1;
        Assert.False(limits.IsValid);
        limits.Width = 64;

        // A camera renders colour.
        limits.Format = TextureFormat.Depth32Float;
        Assert.False(limits.IsValid);
    }
}
