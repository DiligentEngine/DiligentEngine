using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Materials.Tests;

/// Material.Clone: a copy with its own uid and everything else the same, for a caller that draws a
/// variant without touching the shared material; a change to the copy leaves the original.
public class MaterialCloneTests
{
    private uint m_nextStub;

    [Fact]
    public void ACopyHasItsOwnUidAndEverythingElseTheSameChangingItLeavesTheOriginal()
    {
        Material material = new MaterialBuilder("pbr")
            .Shader("forward")
            .Flags(ShaderFlags.NormalMap)
            .Color("baseColor", new Float4(1, 0, 0, 1))
            .Float("roughness", 0.5f)
            .Texture("albedoMap")
            .Texture("normalMap")
            .Build();

        TextureViewHandle albedo = StubView();
        material.SetDefaultTexture("albedoMap", albedo);
        material.SamplerU = AddressMode.ClampToEdge;

        Material copy = material.Clone();
        Assert.NotEqual(material.Uid, copy.Uid);
        Assert.Equal(material.Name, copy.Name);
        Assert.Equal(material.ShaderName, copy.ShaderName);
        Assert.Equal(material.ShaderFlags, copy.ShaderFlags);
        Assert.Equal(material.Pipeline, copy.Pipeline);

        // The Beef compared the two views' POINTERS here, to check that the copy's config named
        // the copy's own name storage rather than the original's, which it would outlive.
        // Reference equality says the same thing about the same two fields, and a C# string
        // outlives anything holding it either way.
        Assert.Same(copy.ShaderName, copy.Pipeline.ShaderName);

        Assert.Equal(AddressMode.ClampToEdge, copy.SamplerU);
        Assert.Equal(material.PropertyCount, copy.PropertyCount);
        Assert.Equal(material.UniformDataSize, copy.UniformDataSize);
        Assert.Equal(material.GetPropertyIndex("roughness"), copy.GetPropertyIndex("roughness"));
        Assert.Equal(1.0f, MemoryMarshal.Cast<byte, float>(copy.DefaultUniformData)[0]);

        int albedoIndex = copy.GetPropertyIndex("albedoMap");
        Assert.True(albedoIndex >= 0);
        Assert.Equal(albedo, copy.GetDefaultTexture(albedoIndex));

        // The copy drawn without its texture: the original keeps it.
        copy.SetDefaultTexture("albedoMap", TextureViewHandle.Invalid);
        copy.SetDefaultFloat("roughness", 0.9f);
        Assert.False(copy.GetDefaultTexture(albedoIndex).IsValid);
        Assert.Equal(albedo,
            material.GetDefaultTexture(material.GetPropertyIndex("albedoMap")));
        Assert.True(material.FindProperty("roughness", out MaterialPropertyDef roughness));
        Assert.Equal(0.5f,
            MemoryMarshal.Read<float>(material.DefaultUniformData[(int)roughness.Offset..]));
    }

    /// A view stand-in, never bound: a distinct handle each time, as a device's are.
    private TextureViewHandle StubView() =>
        new TextureViewHandle(m_nextStub++, (1 << 24) | 1);
}
