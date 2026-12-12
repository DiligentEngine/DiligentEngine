using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Materials;
using Diligent.Materials.Pipeline;
using Diligent.Materials.Resource;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Editor.Materials.Tests;

/// The material page's headless edits: named uniforms (an effect group's as `Effect.Property`), the
/// texture slot table, and the snapshot the undo step carries.
public class MaterialSourceEditTests
{
    [Fact]
    public void UniformsReadAndWriteByPropertyName()
    {
        MaterialSource source = PbrSource();

        Assert.Equal(0.5f, MaterialSourceEdit.ReadFloat(source, "Roughness"));
        Assert.Equal(0.0f, MaterialSourceEdit.ReadFloat(source, "Metallic"));

        Float4 white = MaterialSourceEdit.ReadFloat4(source, "BaseColor");
        Assert.Equal(1.0f, white.X);
        Assert.Equal(1.0f, white.W);

        Assert.True(MaterialSourceEdit.WriteFloat(source, "Metallic", 0.75f));
        Assert.Equal(0.75f, MaterialSourceEdit.ReadFloat(source, "Metallic"));

        // The neighbours are untouched.
        Assert.Equal(0.5f, MaterialSourceEdit.ReadFloat(source, "Roughness"));

        Assert.True(MaterialSourceEdit.WriteFloat4(source, "BaseColor",
            new Float4(0.2f, 0.4f, 0.6f, 0.8f)));

        Float4 tinted = MaterialSourceEdit.ReadFloat4(source, "BaseColor");
        Assert.Equal(0.2f, tinted.X);
        Assert.Equal(0.4f, tinted.Y);
        Assert.Equal(0.6f, tinted.Z);
        Assert.Equal(0.8f, tinted.W);

        // An unknown name is refused and the fallback comes back.
        Assert.False(MaterialSourceEdit.WriteFloat(source, "Nope", 1.0f));
        Assert.Equal(9.0f, MaterialSourceEdit.ReadFloat(source, "Nope", 9.0f));
    }

    [Fact]
    public void TextureSlotsBindReplaceAndUnbind()
    {
        MaterialSource source = PbrSource();
        Guid a = new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);
        Guid b = new Guid(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);

        // The preset binds nothing.
        Assert.Empty(source.TextureSlots);
        Assert.Equal(Guid.Empty, MaterialSourceEdit.TextureFor(source, "AlbedoMap"));

        // Bind adds the slot; a second bind replaces in place.
        MaterialSourceEdit.SetTexture(source, "AlbedoMap", a);
        MaterialSourceEdit.SetTexture(source, "NormalMap", b);
        Assert.Equal(2, source.TextureSlots.Count);
        Assert.Equal(a, MaterialSourceEdit.TextureFor(source, "AlbedoMap"));
        MaterialSourceEdit.SetTexture(source, "AlbedoMap", b);
        Assert.Equal(2, source.TextureSlots.Count);
        Assert.Equal(b, MaterialSourceEdit.TextureFor(source, "AlbedoMap"));

        // A nil id drops the slot entirely; unbinding an absent slot is a no-op.
        MaterialSourceEdit.SetTexture(source, "AlbedoMap", Guid.Empty);
        Assert.Single(source.TextureSlots);
        Assert.Single(source.TextureIds);
        Assert.Equal(Guid.Empty, MaterialSourceEdit.TextureFor(source, "AlbedoMap"));
        Assert.Equal(b, MaterialSourceEdit.TextureFor(source, "NormalMap"));
        MaterialSourceEdit.SetTexture(source, "EmissiveMap", Guid.Empty);
        Assert.Single(source.TextureSlots);
    }

    [Fact]
    public void SnapshotRestoresEveryEditedField()
    {
        MaterialsPipeline.RegisterAll();
        MaterialSource source = PbrSource();

        List<byte> before = [];
        MaterialSourceEdit.Snapshot(source, before);
        Assert.NotEmpty(before);

        // Edit a uniform, a texture, and a pipeline preset.
        _ = MaterialSourceEdit.WriteFloat(source, "Metallic", 1.0f);
        MaterialSourceEdit.SetTexture(source, "AlbedoMap",
            new Guid(5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5));
        source.BlendMode = BlendMode.Additive;

        List<byte> after = [];
        MaterialSourceEdit.Snapshot(source, after);
        Assert.NotEqual(before, after);

        // Undo: the before blob puts everything back.
        MaterialSourceEdit.Apply(source, [.. before]);
        Assert.Equal(0.0f, MaterialSourceEdit.ReadFloat(source, "Metallic"));
        Assert.Empty(source.TextureSlots);
        Assert.Equal(BlendMode.Opaque, source.BlendMode);

        // Redo: the after blob brings the edits back.
        MaterialSourceEdit.Apply(source, [.. after]);
        Assert.Equal(1.0f, MaterialSourceEdit.ReadFloat(source, "Metallic"));
        Assert.Equal("AlbedoMap", Assert.Single(source.TextureSlots));
        Assert.Equal(BlendMode.Additive, source.BlendMode);
    }

    /// `Wind.Strength` reaches the Wind group's values, never a shader property; a name of no
    /// group, or of no parameter in it, reaches nothing.
    [Fact]
    public void AnEffectsParameterReadsAndWritesAsEffectProperty()
    {
        ShaderEffectBlock block = new ShaderEffectBlock();
        ShaderProperties.ParseEffect(
            "effect Wind : WIND\n{\n    float Strength = 0 [0, 2] (gate);\n"
            + "    float Speed = 1 [0, 20];\n    float Height = 1 [0.01, 100];\n}\n", 0, block);
        Assert.True(block.IsOk);

        Material built = MaterialPresets.CreatePbr("M");
        built.AddEffectGroup(block.Effect);

        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(built, Guid.Empty, source);

        List<byte> defaultsBefore = [.. source.UniformDefaults];

        Assert.Equal(1.0f, MaterialSourceEdit.ReadFloat(source, "Wind.Speed", -1.0f));
        Assert.True(MaterialSourceEdit.WriteFloat(source, "Wind.Strength", 0.4f));
        Assert.Equal(0.4f, MaterialSourceEdit.ReadFloat(source, "Wind.Strength", -1.0f));
        Assert.Equal(0.4f, System.Runtime.InteropServices.MemoryMarshal.Read<float>(
            [.. source.Effects[0].Values]));

        // Its neighbour untouched.
        Assert.Equal(1.0f, MaterialSourceEdit.ReadFloat(source, "Wind.Speed", -1.0f));

        // The shader's buffer is not where the group lives.
        Assert.Equal(defaultsBefore, source.UniformDefaults);

        Assert.False(MaterialSourceEdit.WriteFloat(source, "Wind.Gust", 1.0f));
        Assert.False(MaterialSourceEdit.WriteFloat(source, "Fade.Amount", 1.0f));
        Assert.Equal(-1.0f, MaterialSourceEdit.ReadFloat(source, "Fade.Amount", -1.0f));
    }

    private static MaterialSource PbrSource()
    {
        Material built = MaterialPresets.CreatePbr("M");
        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(built, Guid.Empty, source);
        return source;
    }
}
