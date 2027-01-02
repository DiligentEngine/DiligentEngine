namespace Diligent.Shaders.Tests;

using global::System;
using global::System.Collections.Generic;
using Diligent.Core.IO;
using Xunit;
using SeekOrigin = global::System.IO.SeekOrigin;

/// The cooked pack: what a shipped build reads instead of compiling.
public class CookedShaderPackTests
{
    /// Add, serialize, reload, look up. The round trip is what a shipped build depends on, so
    /// it is checked end to end rather than only in memory.
    [Fact]
    public void APackSerializesAndReloads()
    {
        byte[] vertexSpirv = [1, 2, 3, 4];
        byte[] fragmentWgsl = [(byte)'w', (byte)'g', (byte)'s', (byte)'l'];

        CookedShaderPack pack = new CookedShaderPack();
        pack.Add("forward", ShaderStage.Vertex, ShaderFlags.None, CookedShaderFormat.SpirV,
            vertexSpirv);
        pack.Add("forward", ShaderStage.Fragment, ShaderFlags.GBuffer,
            CookedShaderFormat.Wgsl, fragmentWgsl);
        pack.AddDeclaredMask("forward", ShaderStage.Fragment,
            ShaderFlags.AlphaTest | ShaderFlags.GBuffer);
        pack.AddEntryPoint("forward", ShaderStage.Vertex, "main");
        pack.AddEntryPoint("forward", ShaderStage.Fragment, "PSMain");
        Assert.Equal(2, pack.Count);

        MemoryStream buffer = new MemoryStream();
        Assert.True(pack.Write(buffer).IsOk);

        Assert.Equal(0, buffer.Seek(0, SeekOrigin.Begin));
        CookedShaderPack loaded = new CookedShaderPack();
        Assert.True(loaded.Read(buffer).IsOk, "the serialized pack reloads");
        Assert.Equal(2, loaded.Count);

        Assert.True(loaded.Find("forward", ShaderStage.Vertex, ShaderFlags.None,
            CookedShaderFormat.SpirV).TryGetValue(out ReadOnlyMemory<byte> vertexBlob));
        Assert.Equal(4, vertexBlob.Length);
        Assert.Equal(1, vertexBlob.Span[0]);

        Assert.True(loaded.Find("forward", ShaderStage.Fragment, ShaderFlags.GBuffer,
            CookedShaderFormat.Wgsl).TryGetValue(out ReadOnlyMemory<byte> fragmentBlob));
        Assert.Equal((byte)'w', fragmentBlob.Span[0]);

        // A wrong variant, format or stage is a MISS, which at runtime is a cook coverage bug
        // rather than something to paper over with a fallback.
        Assert.False(loaded.Find("forward", ShaderStage.Fragment, ShaderFlags.None,
            CookedShaderFormat.Wgsl).IsOk);
        Assert.False(loaded.Find("forward", ShaderStage.Fragment, ShaderFlags.GBuffer,
            CookedShaderFormat.SpirV).IsOk);
        Assert.False(loaded.Find("nope", ShaderStage.Vertex, ShaderFlags.None,
            CookedShaderFormat.SpirV).IsOk);

        List<string> names = [];
        loaded.CollectNames(names);
        Assert.Single(names);
        Assert.Equal("forward", names[0]);

        // The declared mask has to survive, because it is what a shipped runtime
        // canonicalizes with.
        Assert.Equal(ShaderFlags.AlphaTest | ShaderFlags.GBuffer,
            loaded.DeclaredMask("forward", ShaderStage.Fragment));
        Assert.Equal(ShaderFlags.None, loaded.DeclaredMask("forward", ShaderStage.Vertex));

        // Each stage's entry point survives too: the runtime gives it to the module it
        // creates.
        Assert.Equal("main", loaded.EntryPoint("forward", ShaderStage.Vertex));
        Assert.Equal("PSMain", loaded.EntryPoint("forward", ShaderStage.Fragment));
        Assert.Empty(loaded.EntryPoint("nope", ShaderStage.Vertex));
    }

    /// A version 2 pack has no entry points: read as one, every stage would run as "main", so
    /// it is refused and the export cooks it again.
    [Fact]
    public void APackFromBeforeEntryPointsIsRefused()
    {
        MemoryStream buffer = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(buffer);

        // "DSPK".
        writer.Write(0x4b505344u);
        writer.Write(2u);

        // Names, declared masks, entries.
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);

        Assert.Equal(0, buffer.Seek(0, SeekOrigin.Begin));
        CookedShaderPack loaded = new CookedShaderPack();
        Assert.False(loaded.Read(buffer).IsOk);
    }

    /// Re-adding a variant overwrites in place. A pushed duplicate would sit orphaned in the
    /// entry list and be serialized, and counted, twice.
    [Fact]
    public void ReAddingAVariantOverwritesInPlace()
    {
        CookedShaderPack pack = new CookedShaderPack();
        pack.Add("dup", ShaderStage.Vertex, ShaderFlags.None, CookedShaderFormat.SpirV, [1]);
        pack.Add("dup", ShaderStage.Vertex, ShaderFlags.None, CookedShaderFormat.SpirV, [2]);

        Assert.Equal(1, pack.Count);
        Assert.True(pack.Find("dup", ShaderStage.Vertex, ShaderFlags.None,
            CookedShaderFormat.SpirV).TryGetValue(out ReadOnlyMemory<byte> blob));
        Assert.Equal(2, blob.Span[0]);
    }

    /// Every variant of a name and stage can be listed, which is what the runtime miss path
    /// reports so a coverage gap shows its shape.
    [Fact]
    public void EveryVariantOfAStageCanBeListed()
    {
        byte[] blob = [7];
        CookedShaderPack pack = new CookedShaderPack();
        pack.Add("lit", ShaderStage.Fragment, ShaderFlags.None, CookedShaderFormat.SpirV,
            blob);
        pack.Add("lit", ShaderStage.Fragment, ShaderFlags.AlphaTest,
            CookedShaderFormat.SpirV, blob);
        pack.Add("lit", ShaderStage.Fragment, ShaderFlags.None, CookedShaderFormat.Dxil,
            blob);

        // A different stage must not be swept up.
        pack.Add("lit", ShaderStage.Vertex, ShaderFlags.None, CookedShaderFormat.SpirV, blob);

        int seen = 0;
        bool sawDxil = false;
        pack.ForEachVariant(ShaderFlagNames.ShaderNameHash("lit"), ShaderStage.Fragment,
            (flags, format) =>
            {
                seen++;
                if (format == CookedShaderFormat.Dxil)
                {
                    sawDxil = true;
                }
            });

        Assert.Equal(3, seen);
        Assert.True(sawDxil, "including the other format");
    }

    /// A corrupt count must fail cleanly rather than attempting an enormous allocation on a
    /// garbage length.
    [Fact]
    public void ACorruptCountFailsCleanly()
    {
        CookedShaderPack valid = new CookedShaderPack();
        valid.Add("x", ShaderStage.Vertex, ShaderFlags.None, CookedShaderFormat.SpirV, [9]);

        MemoryStream buffer = new MemoryStream();
        Assert.True(valid.Write(buffer).IsOk);

        // The name count sits at byte 8, after the magic and the version.
        Assert.Equal(8, buffer.Seek(8, SeekOrigin.Begin));
        Assert.Equal(4, buffer.Write(BitConverter.GetBytes(0x7FFFFFFFu)));
        Assert.Equal(0, buffer.Seek(0, SeekOrigin.Begin));

        CookedShaderPack loaded = new CookedShaderPack();
        Assert.False(loaded.Read(buffer).IsOk,
            "a count past the stream's end is refused");
    }

    /// A stream cut short is refused rather than read into whatever follows.
    [Fact]
    public void ATruncatedStreamFailsCleanly()
    {
        CookedShaderPack valid = new CookedShaderPack();
        valid.Add("x", ShaderStage.Vertex, ShaderFlags.None, CookedShaderFormat.SpirV, [9]);

        MemoryStream full = new MemoryStream();
        Assert.True(valid.Write(full).IsOk);
        Assert.Equal(0, full.Seek(0, SeekOrigin.Begin));

        byte[] head = new byte[16];
        Assert.Equal(16, full.Read(head));

        MemoryStream truncated = new MemoryStream();
        Assert.Equal(16, truncated.Write(head));
        Assert.Equal(0, truncated.Seek(0, SeekOrigin.Begin));

        CookedShaderPack loaded = new CookedShaderPack();
        Assert.False(loaded.Read(truncated).IsOk);
    }

    /// A wrong magic or version is refused: a pack from another build is not silently read as
    /// though its layout still matched.
    [Fact]
    public void AForeignPackIsRefused()
    {
        MemoryStream buffer = new MemoryStream();
        _ = buffer.Write(BitConverter.GetBytes(0xDEADBEEFu));
        _ = buffer.Write(BitConverter.GetBytes(2u));
        Assert.Equal(0, buffer.Seek(0, SeekOrigin.Begin));

        CookedShaderPack loaded = new CookedShaderPack();
        Assert.False(loaded.Read(buffer).IsOk);
    }

    /// Reading into a pack that already holds entries REPLACES them, so a reload does not
    /// leave the previous contents behind.
    [Fact]
    public void ReadingReplacesWhatWasThere()
    {
        byte[] blob = [3];
        CookedShaderPack source = new CookedShaderPack();
        source.Add("fresh", ShaderStage.Vertex, ShaderFlags.None, CookedShaderFormat.SpirV,
            blob);

        MemoryStream buffer = new MemoryStream();
        Assert.True(source.Write(buffer).IsOk);
        Assert.Equal(0, buffer.Seek(0, SeekOrigin.Begin));

        CookedShaderPack target = new CookedShaderPack();
        target.Add("stale", ShaderStage.Compute, ShaderFlags.Emissive,
            CookedShaderFormat.Dxil, blob);
        Assert.True(target.Read(buffer).IsOk);

        Assert.Equal(1, target.Count);
        Assert.True(target.Find("fresh", ShaderStage.Vertex, ShaderFlags.None,
            CookedShaderFormat.SpirV).IsOk);
        Assert.False(target.Find("stale", ShaderStage.Compute, ShaderFlags.Emissive,
            CookedShaderFormat.Dxil).IsOk, "the previous contents are gone");
    }

    /// An effect's table survives the round trip, a second effect of its name is refused, and
    /// a pack of the version before effect tables is refused: packs are cooked again.
    [Fact]
    public void EffectTablesSurviveTheRoundTrip()
    {
        CookedShaderPack pack = new CookedShaderPack();
        ShaderEffectBlock wind = new ShaderEffectBlock();
        ShaderProperties.ParseEffect(ShaderEffectCompileTests.WindEffect, 0, wind);
        Assert.True(pack.AddEffect(wind.Effect, out string error));
        Assert.False(pack.AddEffect(wind.Effect, out error));

        MemoryStream buffer = new MemoryStream();
        Assert.True(pack.Write(buffer).IsOk);
        Assert.Equal(0, buffer.Seek(0, SeekOrigin.Begin));
        CookedShaderPack loaded = new CookedShaderPack();
        Assert.True(loaded.Read(buffer).IsOk);

        Assert.Equal(1, loaded.Effects.Count);
        ShaderEffect? read = loaded.Effects.ForFlag(ShaderFlags.Wind);
        Assert.NotNull(read);
        Assert.Equal("Wind", read.Name);
        Assert.Equal(0u, read.GateIndex);
        Assert.Equal(16u, read.UniformSize);
        Assert.Equal(3, read.Properties.Count);

        ShaderProperty height = read.Properties[2];
        Assert.Equal("Height", height.Name);
        Assert.Equal(ShaderPropertyType.Float, height.Type);
        Assert.Equal(1.0f, height.Value.X);
        Assert.True(height.HasRange);
        Assert.True(float.Abs(height.RangeMin - 0.01f) < 1e-6f);
        Assert.Equal(100.0f, height.RangeMax);
        Assert.Equal(6u, height.Line);
        Assert.Equal(8u, height.Offset);
        Assert.Equal(4u, height.Size);
        Assert.True(read.Properties[1].HasRange, "Speed's [0, 20]");

        // A pack of the previous version (3, before effect tables) is refused.
        MemoryStream old = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(old);

        // "DSPK".
        writer.Write(0x4b505344u);
        writer.Write(3u);

        // Names, declared masks, entry points, entries.
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);

        Assert.Equal(0, old.Seek(0, SeekOrigin.Begin));
        CookedShaderPack refused = new CookedShaderPack();
        Assert.False(refused.Read(old).IsOk);
    }

    /// Each stage and flag bit stored with a blob naming the pair, then each found as itself. The
    /// key held the stage at bit 16, inside the flags' field, so flag bit 13 of one stage was the
    /// next stage's: the second Add replaced the first, and a lookup answered with another stage's
    /// variant and no error.
    [Fact]
    public void EveryStagesVariantOfEveryFlagBitIsItsOwnEntry()
    {
        ShaderStage[] stages = [ShaderStage.Vertex, ShaderStage.Fragment, ShaderStage.Compute];
        CookedShaderPack pack = new CookedShaderPack();
        for (int s = 0; s < stages.Length; s++)
        {
            for (int bit = 0; bit < 32; bit++)
            {
                pack.Add("probe", stages[s], (ShaderFlags)(1u << bit), CookedShaderFormat.SpirV,
                    [(byte)s, (byte)bit]);
            }
        }

        Assert.Equal(stages.Length * 32, pack.Count);
        for (int s = 0; s < stages.Length; s++)
        {
            for (int bit = 0; bit < 32; bit++)
            {
                Assert.True(pack.Find("probe", stages[s], (ShaderFlags)(1u << bit),
                    CookedShaderFormat.SpirV).TryGetValue(out ReadOnlyMemory<byte> found));
                byte[] expected = [(byte)s, (byte)bit];
                Assert.Equal(expected, found.ToArray());
            }
        }
    }
}
