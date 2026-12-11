using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core.Serialization;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Textures.Pipeline.Tests;

/// An alpha tested texture's mipmaps keep its cutoff's coverage, and the asset keeps the settings
/// that ask for it.
public sealed class TextureAlphaCoverageTests
{
    [Fact]
    public void AnAlphaTestedTexturesMipmapsKeepItsCutoffsCoverage()
    {
        // The box chain averages each stroke with the clear texels round it below the cutoff: past a
        // few levels almost nothing passes, which is foliage vanishing with distance.
        const uint Size = 256;

        // 0.45 of 255.
        const uint Cut = 115;
        List<byte> plain = [];
        uint levels = FoliageChain(Size, plain);
        List<float> before = [];
        CoverageByLevel(plain, Size, levels, Cut, before);
        float target = before[0];
        Assert.True((target > 0.1f) && (target < 0.4f),
            target.ToString(CultureInfo.InvariantCulture));
        Assert.True(before[4] < target * 0.5f, "16x16: most of it gone");

        // Preserved: every level down to 8x8 keeps level nought's share, within what its texel count
        // allows.
        List<byte> kept = [];
        _ = FoliageChain(Size, kept);
        TextureMipChain.PreserveAlphaCoverage(kept, Size, Size, levels, Cut / 255.0f);
        List<float> after = [];
        CoverageByLevel(kept, Size, levels, Cut, after);
        Assert.Equal(target, after[0]);
        uint w = Size;
        for (uint level = 0; (level < levels) && (w >= 8); level++, w /= 2)
        {
            Assert.True(Abs(after[(int)level] - target) < 0.05f + (2.0f / w),
                $"level {level} ({w}x{w}): {after[(int)level]} against {target}");
        }

        // Through the chain's own entry, the same, down to the 4x4 level where its chain stops.
        List<byte> appended = [];
        appended.AddRange(CollectionsMarshal.AsSpan(kept)[..((int)Size * (int)Size * 4)]);
        Assert.Equal(levels - 2,
            TextureMipChain.Append(appended, Size, Size, false, Cut / 255.0f));
        Assert.Equal(kept.Count - (((2 * 2) + (1 * 1)) * 4), appended.Count);
        Assert.True(CollectionsMarshal.AsSpan(appended)
            .SequenceEqual(CollectionsMarshal.AsSpan(kept)[..appended.Count]),
            "Append keeps the coverage too");

        // Opaque everywhere: nothing to keep, the chain is left as it is.
        List<byte> solid = [];
        for (int i = 0; i < (16 * 4) + (4 * 4) + 4; i++)
        {
            solid.Add(255);
        }

        List<byte> solidBefore = [.. solid];
        TextureMipChain.PreserveAlphaCoverage(solid, 4, 4, 3, 0.5f);
        Assert.True(CollectionsMarshal.AsSpan(solid)
            .SequenceEqual(CollectionsMarshal.AsSpan(solidBefore)));
    }

    /// Leaves on a near-white background (a leaf atlas is mostly clear, and near white there). A
    /// plain average drags every smaller level toward the background, so distant leaves turn pale;
    /// weighted by alpha, each level is the leaves' own green, and no clear texel at any level keeps
    /// the background to fringe an edge with. Without a cutoff the plain average stays.
    [Fact]
    public void AnAlphaTestedTexturesMipmapsKeepItsVisibleTexelsColor()
    {
        const uint Size = 64;
        List<byte> tested = [];
        List<byte> plain = [];
        foreach (List<byte> pixels in new[] { tested, plain })
        {
            CollectionsMarshal.SetCount(pixels, (int)Size * (int)Size * 4);
            Span<byte> span = CollectionsMarshal.AsSpan(pixels);
            for (uint y = 0; y < Size; y++)
            {
                for (uint x = 0; x < Size; x++)
                {
                    // About a third, in strokes.
                    bool leaf = (((x / 3) + (y / 5)) % 3) == 0;
                    int at = (int)(((y * Size) + x) * 4);
                    span[at] = leaf ? (byte)60 : (byte)236;
                    span[at + 1] = leaf ? (byte)150 : (byte)222;
                    span[at + 2] = leaf ? (byte)40 : (byte)215;
                    span[at + 3] = leaf ? (byte)255 : (byte)0;
                }
            }
        }

        uint levels = TextureMipChain.Append(tested, Size, Size, true, 0.45f);

        // 64 down to 4x4: an alpha-tested chain stops there.
        Assert.Equal(5u, levels);

        // The 4x4 level's last texel.
        int last = tested.Count - 4;
        Assert.True(Abs(tested[last] - 60) <= 2,
            tested[last].ToString(CultureInfo.InvariantCulture));
        Assert.True(Abs(tested[last + 1] - 150) <= 2,
            tested[last + 1].ToString(CultureInfo.InvariantCulture));
        Assert.True(Abs(tested[last + 2] - 40) <= 2,
            tested[last + 2].ToString(CultureInfo.InvariantCulture));
        int clear = 0;
        for (int i = 0; i < tested.Count; i += 4)
        {
            if (tested[i + 3] == 0)
            {
                clear++;
                Assert.True(tested[i] < 120, $"texel {i / 4}: {tested[i]}");
            }
        }

        Assert.True(clear > 0);

        // Without a cutoff, the full chain too.
        Assert.Equal(7u, TextureMipChain.Append(plain, Size, Size, true, 0.0f));
        Assert.True(plain[plain.Count - 4] > 150);
    }

    /// Below 4x4 a level cannot hold a cutoff's coverage: at 1x1 the whole texture is one alpha, so a
    /// distant card wholly passes or wholly fails. The chain stops at four texels across its short
    /// side, and its last level still holds level nought's coverage.
    [Fact]
    public void AnAlphaTestedTexturesChainStopsWhereItStillHoldsItsCoverage()
    {
        const uint Size = 256;
        const uint Cut = 115;
        List<byte> full = [];
        Assert.Equal(9u, FoliageChain(Size, full));
        List<byte> chain = [];

        // Level nought alone.
        chain.AddRange(CollectionsMarshal.AsSpan(full)[..((int)Size * (int)Size * 4)]);
        uint levels = TextureMipChain.Append(chain, Size, Size, true, Cut / 255.0f);

        // 256 .. 4.
        Assert.Equal(7u, levels);
        Assert.Equal(((256 * 256) + (128 * 128) + (64 * 64) + (32 * 32) + (16 * 16) + (8 * 8)
            + (4 * 4)) * 4, chain.Count);
        List<float> shares = [];
        CoverageByLevel(chain, Size, levels, Cut, shares);
        Assert.True(Abs(shares[(int)levels - 1] - shares[0]) < 0.1f,
            $"{shares[(int)levels - 1]} vs {shares[0]}");

        // A wide texture stops on its short side: 64x16 keeps 64x16, 32x8 and 16x4.
        List<byte> wide = [];
        CollectionsMarshal.SetCount(wide, 64 * 16 * 4);
        Span<byte> wideSpan = CollectionsMarshal.AsSpan(wide);
        for (int i = 0; i < wide.Count; i++)
        {
            wideSpan[i] = ((i % 4) == 3)
                ? ((((i / 4) % 3) == 0) ? (byte)255 : (byte)0)
                : (byte)100;
        }

        Assert.Equal(3u, TextureMipChain.Append(wide, 64, 16, true, 0.5f));
    }

    /// The settings round-trip through text, and a texture saved before them reads with its coverage
    /// off: a project's textures must not stop loading for a new field.
    [Fact]
    public void AnAssetKeepsItsAlphaCoverageSettings()
    {
        TexturePipeline.RegisterAll();
        Assert.False(new TextureAsset().PreserveAlphaCoverage, "off by default");
        TextureAsset asset = new TextureAsset
        {
            PreserveAlphaCoverage = true,
            AlphaCoverageReference = 0.45f,
        };
        asset.FileName.Set("leaves.png");
        Assert.True(Abs(asset.CoverageReference - 0.45f) < 0.0001f);
        string text;
        {
            XmlSerializer writer = new XmlSerializer();
            ((ISerializable)asset).Serialize(writer);
            text = writer.GetOutput();
        }

        {
            XmlDocument document = new XmlDocument();
            Assert.True(document.Parse(text).IsOk(), text);
            XmlSerializer reader = new XmlSerializer(document);
            TextureAsset back = new TextureAsset();
            ((ISerializable)back).Serialize(reader);
            Assert.True(reader.IsOk);
            Assert.True(back.PreserveAlphaCoverage, text);
            Assert.True(Abs(back.AlphaCoverageReference - 0.45f) < 0.0001f);
            Assert.Equal("leaves.png", back.FileName.Value);
        }

        // Saved before them: the appended keys, last in the asset's object, cut off.
        int cut = text.IndexOf("name=\"preserveAlphaCoverage\"", StringComparison.Ordinal);
        Assert.True(cut > 0, text);
        string older = text[..text.LastIndexOf('<', cut)] + "</object></root>";
        XmlDocument olderDocument = new XmlDocument();
        Assert.True(olderDocument.Parse(older).IsOk(), older);
        XmlSerializer olderReader = new XmlSerializer(olderDocument);
        TextureAsset olderBack = new TextureAsset();
        ((ISerializable)olderBack).Serialize(olderReader);
        Assert.True(olderReader.IsOk);
        Assert.False(olderBack.PreserveAlphaCoverage);
        Assert.Equal(0.0f, olderBack.CoverageReference);
        Assert.Equal("leaves.png", olderBack.FileName.Value);
    }

    /// A level nought RGBA8 image of thin opaque strokes (foliage like: a cutoff's worth of texels,
    /// the rest clear), at a density that varies across it, and its box chain as the cook builds it.
    private static uint FoliageChain(uint size, List<byte> outPixels)
    {
        CollectionsMarshal.SetCount(outPixels, (int)size * (int)size * 4);
        Span<byte> span = CollectionsMarshal.AsSpan(outPixels);
        uint seed = 12345;
        for (uint y = 0; y < size; y++)
        {
            for (uint x = 0; x < size; x++)
            {
                unchecked
                {
                    seed = (seed * 1664525u) + 1013904223u;
                }

                // Denser toward the left: about 45% of texels there, 5% at the right.
                float density = 0.45f - (0.40f * x / size);
                bool leaf = ((seed >> 8) / 16777216.0f) < density;
                int at = (int)(((y * size) + x) * 4);
                span[at] = 40;
                span[at + 1] = 160;
                span[at + 2] = 40;
                span[at + 3] = leaf ? (byte)255 : (byte)0;
            }
        }

        return TextureMipChain.Append(outPixels, size, size, false);
    }

    /// The share of each level's texels at or above `cut` (0..255), level nought first.
    private static void CoverageByLevel(List<byte> pixels, uint size, uint levels, uint cut,
        List<float> outShares)
    {
        int offset = 0;
        uint w = size;
        for (uint level = 0; level < levels; level++)
        {
            int count = (int)w * (int)w;
            int passing = 0;
            for (int i = 0; i < count; i++)
            {
                passing += (pixels[offset + (i * 4) + 3] >= cut) ? 1 : 0;
            }

            outShares.Add((float)passing / count);
            offset += count * 4;
            w = (w > 1) ? w / 2 : 1;
        }
    }
}
