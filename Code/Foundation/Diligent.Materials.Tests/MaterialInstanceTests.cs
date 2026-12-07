using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;

namespace Diligent.Materials.Tests;

/// Per use overrides, and the dirty notification that keeps the per frame pass proportional to
/// what changed.
public class MaterialInstanceTests
{
    /// An instance starts as a copy of the material's defaults, so one that overrides nothing
    /// still draws what the material says.
    [Fact]
    public void AnInstanceStartsFromTheMaterialsDefaults()
    {
        Material material = Lit();
        using MaterialInstance instance = new MaterialInstance(material);

        Assert.Same(material, instance.Material);
        Assert.Equal(0.5f, FirstFloat(instance.UniformData));
        Assert.False(instance.IsOverridden(0));
    }

    [Fact]
    public void AnOverrideNotifiesOnceAndTheDrainRePreps()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = Lit();

        using MaterialInstance instance = new MaterialInstance(material);

        // Registers the sink.
        Assert.True(fixture.System.PrepareInstance(instance).IsValid);

        instance.SetFloat("roughness", 0.9f);
        Assert.True(instance.IsUniformDirty);
        instance.SetFloat("roughness", 0.8f);

        // The next prepare (a draw's) writes it.
        Assert.True(fixture.System.PrepareInstance(instance).IsValid);
        Assert.False(instance.IsUniformDirty);

        // One float, rounded to sixteen.
        Assert.Equal(16, instance.UniformData.Length);

        // The override, not the default.
        Assert.Equal(0.8f, FirstFloat(instance.UniformData));
        Assert.True(instance.IsOverridden(0));
    }

    [Fact]
    public void ResettingRestoresTheMaterialsDefault()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = Lit();

        using MaterialInstance instance = new MaterialInstance(material);
        _ = fixture.System.PrepareInstance(instance);

        instance.SetFloat("roughness", 0.9f);
        Assert.True(fixture.System.PrepareInstance(instance).IsValid);
        Assert.Equal(0.9f, FirstFloat(instance.UniformData));

        instance.ResetProperty("roughness");
        Assert.True(fixture.System.PrepareInstance(instance).IsValid);
        Assert.Equal(0.5f, FirstFloat(instance.UniformData));

        // And the override is gone, not merely equal.
        Assert.False(instance.IsOverridden(0));
    }

    /// A texture override reads back as the effective value, and resetting falls through to the
    /// material's default again.
    [Fact]
    public void ATextureOverrideWinsUntilItIsReset()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = Lit();
        material.SetDefaultTexture("albedoMap", fixture.System.WhiteTexture);

        using MaterialInstance instance = new MaterialInstance(material);
        int albedo = material.GetPropertyIndex("albedoMap");
        Assert.Equal(fixture.System.WhiteTexture, instance.GetTexture(albedo));

        instance.SetTexture("albedoMap", fixture.System.BlackTexture);
        Assert.Equal(fixture.System.BlackTexture, instance.GetTexture(albedo));
        Assert.True(instance.IsBindGroupDirty);

        instance.ResetProperty("albedoMap");
        Assert.Equal(fixture.System.WhiteTexture, instance.GetTexture(albedo));
    }

    /// Setting an unknown property, or one of the wrong kind, does nothing. Importers walk
    /// whatever a source file declared, and a property this shader does not have is the source
    /// being generous rather than an error.
    [Fact]
    public void SettingSomethingTheMaterialHasNotIsIgnored()
    {
        Material material = Lit();
        using MaterialInstance instance = new MaterialInstance(material);

        instance.SetFloat("missing", 1.0f);
        instance.SetTexture("missing", default);
        instance.SetTexture("roughness", default);
        instance.SetSampler("albedoMap", default);
        instance.ResetProperty("missing");

        // Nothing was touched.
        Assert.Equal(0.5f, FirstFloat(instance.UniformData));
        Assert.False(instance.IsOverridden(0));
    }

    /// A set of the WRONG SIZE is refused rather than writing past the property: a float2 into a
    /// float slot would overwrite whatever follows it.
    [Fact]
    public void AnOversizedWriteIsRefused()
    {
        // Four tightly packed scalars, so a four component write into the LAST one runs twelve
        // bytes past the end of the buffer.
        Material packed = new MaterialBuilder("packed")
            .Shader("s").Float("a").Float("b").Float("c").Float("d").Build();
        using MaterialInstance tight = new MaterialInstance(packed);

        tight.SetFloat4("d", new Float4(1, 2, 3, 4));

        // Twelve bytes past the end of a four byte slot.
        Assert.False(tight.IsOverridden(3));
    }

    /// A value wider than its property is refused even with room in the buffer behind it: a Float4
    /// into a float would write over the next property. A narrower one fits, setting the first
    /// component.
    [Fact]
    public void AValueWiderThanItsPropertyIsRefusedANarrowerOneFits()
    {
        Material material = new MaterialBuilder("lit")
            .Shader("forward")
            .Float("roughness", 0.5f)
            .Float("metallic", 0.25f)
            .Float4("tint", new Float4(1, 1, 1, 1))
            .Build();

        using MaterialInstance instance = new MaterialInstance(material);

        float At(string name)
        {
            MaterialPropertyDef def = material.GetProperty(material.GetPropertyIndex(name));
            return MemoryMarshal.Read<float>(instance.UniformData[(int)def.Offset..]);
        }

        instance.SetFloat4("roughness", new Float4(0.9f, 0.9f, 0.9f, 0.9f));

        // The wide write was refused, and the next property is untouched.
        Assert.Equal(0.5f, At("roughness"));
        Assert.Equal(0.25f, At("metallic"));

        // A float into a Float4 sets its first component.
        instance.SetFloat("tint", 0.5f);
        Assert.Equal(0.5f, At("tint"));
    }

    /// Disposing an instance takes its GPU resources with it, dirty or not.
    ///
    /// The Beef relied on its destructor firing at scope exit. Here Dispose is what tells the
    /// sink, which is why the case disposes explicitly rather than letting the collector decide.
    [Fact]
    public void DisposingAnInstanceReleasesItFromTheSystem()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        Material material = Lit();

        MaterialInstance instance = new MaterialInstance(material);
        Assert.True(fixture.System.PrepareInstance(instance).IsValid);
        Assert.True(fixture.System.GetBindGroup(instance).IsValid);

        // Dirty when it goes.
        instance.SetFloat("roughness", 0.1f);
        Assert.True(instance.IsUniformDirty);

        instance.Dispose();
        Assert.False(fixture.System.GetBindGroup(instance).IsValid);

        // Twice is nothing.
        instance.Dispose();
    }

    /// The mask is what makes "is this overridden" a shift and a test rather than a search.
    [Fact]
    public void TheOverrideMaskSpansBothWords()
    {
        PropertyOverrideMask mask = default;
        Assert.False(mask.HasAny);

        mask.Set(0);
        mask.Set(63);
        mask.Set(64);
        mask.Set(127);
        Assert.True(mask.HasAny);
        Assert.True(mask.IsSet(0));
        Assert.True(mask.IsSet(63));
        Assert.True(mask.IsSet(64));
        Assert.True(mask.IsSet(127));
        Assert.False(mask.IsSet(1));
        Assert.False(mask.IsSet(62));
        Assert.False(mask.IsSet(65));

        mask.Clear(63);
        Assert.False(mask.IsSet(63));

        // Clearing the last bit of the low word left the high one.
        Assert.True(mask.IsSet(64));

        // Past the end reads as not overridden, so it falls back to the material default.
        mask.Set(128);
        Assert.False(mask.IsSet(128));
        Assert.False(mask.IsSet(-1));

        mask.Reset();
        Assert.False(mask.HasAny);
    }

    private static Material Lit() =>
        new MaterialBuilder("lit")
            .Shader("forward")
            .Float("roughness", 0.5f)
            .Texture("albedoMap")
            .Build();

    private static float FirstFloat(ReadOnlySpan<byte> data) => MemoryMarshal.Read<float>(data);
}
