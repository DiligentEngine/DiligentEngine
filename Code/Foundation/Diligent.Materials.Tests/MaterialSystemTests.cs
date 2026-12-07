using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.Materials.Tests;

/// Inferring a bind group layout from a material's declarations, and building an instance's GPU
/// resources from it.
public class MaterialSystemTests
{
    /// The fallbacks an unbound texture slot needs, chosen by intent.
    [Fact]
    public void InitialisingCreatesTheNeutralFallbacks()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Assert.Same(fixture.Device, fixture.System.Device);
        Assert.True(fixture.System.DefaultSampler.IsValid);
        Assert.True(fixture.System.WhiteTexture.IsValid);
        Assert.True(fixture.System.NormalTexture.IsValid);
        Assert.True(fixture.System.BlackTexture.IsValid);
    }

    [Fact]
    public void TheLayoutIsInferredAndCached()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = Lit();

        BindGroupLayoutHandle first = fixture.System.GetOrCreateLayout(material);
        BindGroupLayoutHandle second = fixture.System.GetOrCreateLayout(material);
        Assert.True(first.IsValid);

        // The same property shape gives the same layout.
        Assert.Equal(first, second);
    }

    /// Cached by CONTENT, so two materials that declare the same shape share one layout rather
    /// than each making its own.
    [Fact]
    public void TwoMaterialsWithTheSameShapeShareALayout()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();

        Material first = Lit();
        Material second = new MaterialBuilder("other")
            .Shader("different")
            .Color("colour", new Float4(0, 0, 0, 1))
            .Texture("map")
            .Sampler("s")
            .Build();

        Assert.Equal(fixture.System.GetOrCreateLayout(first),
            fixture.System.GetOrCreateLayout(second));
    }

    /// And a different shape gets a different one.
    [Fact]
    public void ADifferentShapeGetsADifferentLayout()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();

        Material lit = Lit();
        Material plain = new MaterialBuilder("plain").Shader("s").Float("value").Build();

        Assert.NotEqual(fixture.System.GetOrCreateLayout(lit),
            fixture.System.GetOrCreateLayout(plain));
    }

    /// A material declaring nothing has no layout to make. Not a failure: it binds nothing.
    [Fact]
    public void AMaterialDeclaringNothingHasNoLayout()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = new MaterialBuilder("empty").Shader("s").Build();

        Assert.False(fixture.System.GetOrCreateLayout(material).IsValid);
    }

    [Fact]
    public void PreparingAnInstanceBuildsItsBindGroupAndClearsItsDirtyFlags()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = Lit();
        BindGroupLayoutHandle layout = fixture.System.GetOrCreateLayout(material);

        using MaterialInstance instance = new MaterialInstance(material);

        // Nothing on the GPU yet.
        Assert.True(instance.IsUniformDirty);
        Assert.True(instance.IsBindGroupDirty);

        BindGroupHandle group = fixture.System.PrepareInstance(instance);
        Assert.True(group.IsValid);
        Assert.Equal(layout, instance.BindGroupLayout);
        Assert.False(instance.IsUniformDirty);
        Assert.False(instance.IsBindGroupDirty);
        Assert.Equal(group, fixture.System.GetBindGroup(instance));
    }

    /// A renderer with its own fixed layout can still source its packed uniform data from here,
    /// which is what the buffer accessor is for.
    [Fact]
    public void TheUniformBufferCanBeTakenWithoutTheBindGroup()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = Lit();

        using MaterialInstance instance = new MaterialInstance(material);
        BufferHandle buffer = fixture.System.EnsureUniformBuffer(instance);
        Assert.True(buffer.IsValid);
        Assert.False(instance.IsUniformDirty);

        // Only the buffer was asked for.
        Assert.True(instance.IsBindGroupDirty);
    }

    /// A material with no uniforms has no buffer to make, which is not a failure.
    [Fact]
    public void AMaterialWithNoUniformsHasNoBuffer()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = new MaterialBuilder("maps")
            .Shader("s").Texture("t").Sampler("s0").Build();

        using MaterialInstance instance = new MaterialInstance(material);
        Assert.False(fixture.System.EnsureUniformBuffer(instance).IsValid);

        // It still preps: the textures and sampler are the whole bind group.
        Assert.True(fixture.System.PrepareInstance(instance).IsValid);
    }

    /// An unbound cube slot binds a cube, an unbound 2D slot a 2D texture: the layout declares a
    /// cube view for a TextureCube property, and the unbound fallback was the 2D white texture, a
    /// bind group no backend accepts.
    [Fact]
    public void AnUnboundCubeSlotBindsACubeAndAnUnbound2DSlotA2DTexture()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = new MaterialBuilder("sky")
            .Shader("forward")
            .Texture("AlbedoMap")
            .TextureCube("EnvMap")
            .Sampler("MainSampler")
            .Build();

        using MaterialInstance instance = new MaterialInstance(material);
        NullBindGroup? group = ((NullDevice)fixture.Device)
            .BindGroupOf(fixture.System.PrepareInstance(instance));
        Assert.NotNull(group);

        // t0, t1, s0 (no uniforms).
        Assert.Equal(3, group.Entries.Length);

        TextureViewHandle albedo = group.Entries[0].TextureView;
        TextureViewHandle env = group.Entries[1].TextureView;
        Assert.True(albedo.IsValid);
        Assert.True(env.IsValid);
        Assert.Equal(TextureViewDimension.Texture2D,
            fixture.Device.Describe(albedo)?.Dimension);
        Assert.Equal(TextureViewDimension.TextureCube,
            fixture.Device.Describe(env)?.Dimension);
        Assert.Equal(6u, fixture.Device.Describe(env)?.ArrayLayerCount);
        Assert.Equal(6u,
            fixture.Device.Describe(fixture.Device.TextureOf(env))?.ArrayLayerCount);
    }

    /// A sampler combination is cached, so a thousand materials wanting repeat and linear share
    /// one.
    [Fact]
    public void SamplersAreCachedByCombination()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();

        SamplerHandle wrapping =
            fixture.System.GetOrCreateSampler(AddressMode.Repeat, AddressMode.Repeat);
        Assert.True(wrapping.IsValid);
        Assert.Equal(wrapping,
            fixture.System.GetOrCreateSampler(AddressMode.Repeat, AddressMode.Repeat));

        Assert.NotEqual(wrapping,
            fixture.System.GetOrCreateSampler(AddressMode.ClampToEdge, AddressMode.Repeat));
        Assert.NotEqual(wrapping, fixture.System.GetOrCreateSampler(
            AddressMode.Repeat, AddressMode.Repeat, FilterMode.Nearest));
    }

    /// Detaching hands the resources over WITHOUT destroying them, so a caller can retire them
    /// once in flight frames are done. Both halves are needed together: freeing the bind group
    /// while its buffer is still bound is what a validating backend complains about on every hot
    /// reload.
    [Fact]
    public void DetachingHandsOverBothHalves()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = Lit();

        using MaterialInstance instance = new MaterialInstance(material);
        BindGroupHandle group = fixture.System.PrepareInstance(instance);
        Assert.True(group.IsValid);

        Assert.Equal(group, fixture.System.DetachBindGroup(instance));

        // The system let go of it.
        Assert.False(fixture.System.GetBindGroup(instance).IsValid);

        BufferHandle buffer = fixture.System.DetachUniformBuffer(instance);
        Assert.True(buffer.IsValid);

        // Nothing left to detach twice.
        Assert.False(fixture.System.DetachBindGroup(instance).IsValid);
        Assert.False(fixture.System.DetachUniformBuffer(instance).IsValid);

        // Retiring BOTH, which is what the contract above says. The group goes first, since
        // freeing it while its buffer is still bound is the complaint a validating backend makes.
        BindGroupHandle doomedGroup = group;
        fixture.Device.DestroyBindGroup(ref doomedGroup);

        BufferHandle doomedBuffer = buffer;
        fixture.Device.DestroyBuffer(ref doomedBuffer);
    }

    /// A replaced bind group is destroyed as its replacement is made: its handle is stale at once,
    /// and the device keeps the group itself while a frame in flight binds it.
    [Fact]
    public void AReplacedBindGroupIsDestroyedAsItsReplacementIsMade()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = Lit();

        using MaterialInstance instance = new MaterialInstance(material);
        BindGroupHandle first = fixture.System.PrepareInstance(instance);
        Assert.True(first.IsValid);

        instance.SetTexture("albedoMap", fixture.System.WhiteTexture);
        BindGroupHandle second = fixture.System.PrepareInstance(instance);
        Assert.True(second.IsValid);

        // A new group, and the old one destroyed.
        Assert.NotEqual(first, second);
        Assert.False(fixture.Device.LayoutOf(first).IsValid);
        Assert.True(fixture.Device.LayoutOf(second).IsValid);
    }

    private static Material Lit() =>
        new MaterialBuilder("lit")
            .Shader("forward")
            .Color("tint", new Float4(1, 1, 1, 1))
            .Texture("albedoMap")
            .Sampler("samp")
            .Build();
}
