using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Resource;
using Xunit;

namespace Diligent.Materials.Resource.Tests;

/// What a source targeting the built in forward shader has to declare, and what happens to
/// one that does not.
public class ForwardMaterialContractTests
{
    /// The forward constant buffer is BaseColor at zero, Metallic and Roughness after it,
    /// EmissiveColor on the next sixteen byte row, then the three stragglers packed into
    /// the row after that. The builder's packing has to land on exactly those offsets,
    /// because the shader was compiled against them.
    [Fact]
    public void ThePbrPresetPacksOntoTheShadersOffsets()
    {
        Material material = MaterialPresets.CreatePbr("m");

        Assert.True(material.FindProperty("BaseColor", out MaterialPropertyDef baseColor));
        Assert.Equal(0u, baseColor.Offset);
        Assert.Equal(16u, baseColor.Size);

        Assert.True(material.FindProperty("Metallic", out MaterialPropertyDef metallic));
        Assert.Equal(16u, metallic.Offset);
        Assert.True(material.FindProperty("Roughness", out MaterialPropertyDef roughness));
        Assert.Equal(20u, roughness.Offset);

        // Aligned up past the two scalars rather than packed against them.
        Assert.True(material.FindProperty("EmissiveColor", out MaterialPropertyDef emissive));
        Assert.Equal(32u, emissive.Offset);
        Assert.Equal(16u, emissive.Size);

        Assert.True(material.FindProperty("OcclusionStrength",
            out MaterialPropertyDef occlusion));
        Assert.Equal(48u, occlusion.Offset);
        Assert.True(material.FindProperty("NormalScale", out MaterialPropertyDef normalScale));
        Assert.Equal(52u, normalScale.Offset);
        Assert.True(material.FindProperty("AlphaCutoff", out MaterialPropertyDef cutoff));
        Assert.Equal(56u, cutoff.Offset);

        Assert.Equal(64u, material.UniformDataSize);

        // Black by default, so declaring the field changed nothing visually.
        ReadOnlySpan<float> emissiveDefault =
            MemoryMarshal.Cast<byte, float>(material.DefaultUniformData[32..]);
        Assert.Equal(0.0f, emissiveDefault[0]);
        Assert.Equal(0.0f, emissiveDefault[1]);
        Assert.Equal(0.0f, emissiveDefault[2]);
    }

    /// A source authored before those properties existed produces a SHORT buffer, and the
    /// shader then reads past the end of it.
    [Fact]
    public void AForwardSourceMissingThePropertiesIsIncomplete()
    {
        MaterialBuilder builder = new MaterialBuilder("legacy");
        Material old = builder
            .Shader("forward")
            .VertexLayout(VertexLayoutType.Mesh)
            .Color("BaseColor", new Float4(0.5f, 0.25f, 0.125f, 1))
            .Float("Metallic", 1.0f)
            .Float("Roughness", 0.25f)
            .Texture("AlbedoMap")
            .Sampler("MainSampler")
            .Build();

        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(old, default, source);

        Assert.False(ForwardMaterialContract.IsComplete(source, out string missing));
        Assert.Equal("EmissiveColor", missing);
        Assert.Equal(5, source.PropertyNames.Count);
    }

    [Fact]
    public void ACurrentForwardSourceIsComplete()
    {
        Material material = MaterialPresets.CreatePbr("current");

        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(material, default, source);
        Assert.True(ForwardMaterialContract.IsComplete(source, out _));
    }

    /// A source for any other shader passes UNEXAMINED: a custom shader declares its own
    /// block, and this layer knows nothing about it.
    [Fact]
    public void ANonForwardSourceIsNotExamined()
    {
        MaterialSource unlit = new MaterialSource { ShaderName = "unlit" };
        Assert.True(ForwardMaterialContract.IsComplete(unlit, out _));

        MaterialSource custom = new MaterialSource { ShaderName = "my_shader" };
        Assert.True(ForwardMaterialContract.IsComplete(custom, out _));

        // Including one with no shader name at all.
        MaterialSource anonymous = new MaterialSource();
        Assert.True(ForwardMaterialContract.IsComplete(anonymous, out _));
    }

    /// The factory REFUSES a stale source rather than upgrading it in memory. Upgrading
    /// would need this layer to know the offsets the shader expects, which is the coupling
    /// the data driven model exists to avoid, and a source that silently repairs itself on
    /// load never gets re-cooked.
    [Fact]
    public void TheFactoryRefusesAStaleForwardSource()
    {
        using MaterialFixture fixture = new MaterialFixture("scratch_material_stale");

        MaterialBuilder builder = new MaterialBuilder("legacy");
        Material old = builder
            .Shader("forward")
            .Color("BaseColor", new Float4(1, 1, 1, 1))
            .Float("Metallic", 0.0f)
            .Float("Roughness", 0.5f)
            .Build();

        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(old, default, source);

        Guid id = fixture.CookMaterial("legacy", source);
        Proxy<Material> material = fixture.Manager.Bind<Material>(id);

        Assert.Null(material.Get);
        Assert.Equal(ResourceState.Failed, material.State);
    }

    /// And a COMPLETE forward source builds, so the refusal is about the missing
    /// properties rather than about the shader name.
    [Fact]
    public void TheFactoryAcceptsACompleteForwardSource()
    {
        using MaterialFixture fixture = new MaterialFixture("scratch_material_complete");

        Material material = MaterialPresets.CreatePbr("current");
        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(material, default, source);

        Guid id = fixture.CookMaterial("current", source);
        Proxy<Material> built = fixture.Manager.Bind<Material>(id);

        Assert.NotNull(built.Get);
        Assert.Equal("forward", built.Get.ShaderName);
        Assert.Equal(64u, built.Get.UniformDataSize);
    }
}
