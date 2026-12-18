using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Materials;
using Xunit;

namespace Diligent.Render.Tests;

/// A mesh's own property value reaches its material instance at the property's width: a float, a
/// Float2, a Float3 and a Float4 each take their override. A float3 written as a Float4 was refused
/// as wider than the property, and the mesh kept the material's value.
public sealed class MaterialPropertyOverrideTests
{
    [Fact]
    public void EachWidthOfPropertyTakesItsOverride()
    {
        Material material = new MaterialBuilder("widths")
            .Shader("forward")
            .Float("One", 0.0f)
            .Float2("Two")
            .Float3("Three")
            .Float4("Four")
            .Build();
        MaterialInstance instance = new MaterialInstance(material);
        Float4 value = new Float4(0.25f, 0.5f, 0.75f, 1.0f);
        ReadOnlySpan<string> names = ["One", "Two", "Three", "Four"];
        for (int i = 0; i < names.Length; i++)
        {
            MaterialPropertyOverride o = new MaterialPropertyOverride
            {
                Name = names[i],
                Size = (uint)((i + 1) * sizeof(float)),
                Value = value,
            };
            o.ApplyTo(instance);
        }

        ReadOnlySpan<float> written = MemoryMarshal.Cast<byte, float>(instance.UniformData);
        for (int i = 0; i < names.Length; i++)
        {
            Assert.True(material.FindProperty(names[i], out MaterialPropertyDef def));
            int at = (int)def.Offset / sizeof(float);
            for (int c = 0; c <= i; c++)
            {
                Assert.True(written[at + c] == value[c], $"{names[i]}[{c}]");
            }
        }
    }
}
