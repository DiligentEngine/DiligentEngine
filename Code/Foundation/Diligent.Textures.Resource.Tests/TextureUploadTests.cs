using System.Collections.Generic;
using Diligent.RHI;
using Xunit;

namespace Diligent.Textures.Resource.Tests;

/// Working out what a cooked payload holds and where each piece goes.
///
/// This is the arithmetic that decides how far into a buffer to read, so it gets its own tests
/// rather than being reachable only through a device.
public class TextureUploadTests
{
    [Fact]
    public void ASingleLevelIsOneWrite()
    {
        TextureResource record = Record(4, 2);
        List<TextureUploadWrite> writes = [];
        TextureUpload.EnumerateWrites(record, 4 * 2 * 4, writes);

        Assert.Single(writes);
        Assert.Equal(0, writes[0].Offset);
        Assert.Equal(32, writes[0].ByteCount);
        Assert.Equal(0u, writes[0].MipLevel);
        Assert.Equal(0u, writes[0].ArrayLayer);
        Assert.Equal(4u, writes[0].Extent.Width);
        Assert.Equal(2u, writes[0].Extent.Height);
        Assert.Equal(1u, writes[0].Extent.Depth);
        Assert.Equal(16u, writes[0].Layout.BytesPerRow);
        Assert.Equal(2u, writes[0].Layout.RowsPerImage);
    }

    /// The chain is concatenated largest first, and each level starts where the previous one
    /// ended.
    [Fact]
    public void AChainWalksTheConcatenatedLevels()
    {
        TextureResource record = Record(8, 8, 4);
        List<TextureUploadWrite> writes = [];
        TextureUpload.EnumerateWrites(record, 256 + 64 + 16 + 4, writes);

        Assert.Equal(4, writes.Count);
        Assert.Equal(0, writes[0].Offset);
        Assert.Equal(256, writes[0].ByteCount);
        Assert.Equal(256, writes[1].Offset);
        Assert.Equal(64, writes[1].ByteCount);
        Assert.Equal(320, writes[2].Offset);
        Assert.Equal(16, writes[2].ByteCount);
        Assert.Equal(336, writes[3].Offset);
        Assert.Equal(4, writes[3].ByteCount);

        for (uint level = 0; level < 4; level++)
        {
            Assert.Equal(level, writes[(int)level].MipLevel);
        }

        Assert.Equal(1u, writes[3].Extent.Width);
        Assert.Equal(1u, writes[3].Extent.Height);
    }

    /// A payload holding only level zero uploads only that. Uploading what exists beats refusing,
    /// which gives a black texture with no clue why.
    [Fact]
    public void ATruncatedPayloadUploadsTheLevelsItHas()
    {
        TextureResource record = Record(8, 8, 4);

        List<TextureUploadWrite> onlyLevelZero = [];
        TextureUpload.EnumerateWrites(record, 256, onlyLevelZero);
        Assert.Single(onlyLevelZero);

        // A payload that stops PART WAY through a level stops before it, never inside it: half of
        // level one is not level one.
        List<TextureUploadWrite> partial = [];
        TextureUpload.EnumerateWrites(record, 256 + 30, partial);
        Assert.Single(partial);

        List<TextureUploadWrite> twoLevels = [];
        TextureUpload.EnumerateWrites(record, 256 + 64, twoLevels);
        Assert.Equal(2, twoLevels.Count);
    }

    /// Never read past the end. That is the whole reason the byte count is consulted.
    [Fact]
    public void EveryWriteStaysInsideThePayload()
    {
        TextureResource record = Record(16, 16, 5);
        const int payloadBytes = 1000;
        List<TextureUploadWrite> writes = [];
        TextureUpload.EnumerateWrites(record, payloadBytes, writes);

        foreach (TextureUploadWrite write in writes)
        {
            Assert.True((write.Offset + write.ByteCount) <= payloadBytes);
        }
    }

    [Fact]
    public void AnEmptyOrDegeneratePayloadYieldsNothing()
    {
        TextureResource record = Record(4, 4);

        List<TextureUploadWrite> empty = [];
        TextureUpload.EnumerateWrites(record, 0, empty);
        Assert.Empty(empty);

        // Not even level zero fits.
        List<TextureUploadWrite> tooSmall = [];
        TextureUpload.EnumerateWrites(record, 4, tooSmall);
        Assert.Empty(tooSmall);

        TextureResource zeroSized = Record(0, 4);
        List<TextureUploadWrite> none = [];
        TextureUpload.EnumerateWrites(zeroSized, 1024, none);
        Assert.Empty(none);
    }

    /// A non square texture floors each dimension separately, so the short side stops at one while
    /// the long side keeps halving.
    [Fact]
    public void ANonSquareChainFloorsEachDimension()
    {
        TextureResource record = Record(8, 2, 4);
        List<TextureUploadWrite> writes = [];
        TextureUpload.EnumerateWrites(record, 1024, writes);

        Assert.Equal(4, writes.Count);
        Assert.Equal(8u, writes[0].Extent.Width);
        Assert.Equal(2u, writes[0].Extent.Height);
        Assert.Equal(4u, writes[1].Extent.Width);
        Assert.Equal(1u, writes[1].Extent.Height);
        Assert.Equal(2u, writes[2].Extent.Width);
        Assert.Equal(1u, writes[2].Extent.Height);
        Assert.Equal(1u, writes[3].Extent.Width);
        Assert.Equal(1u, writes[3].Extent.Height);
    }

    /// A cube is six faces at mip zero, one layer write each, in the order the cook packed them.
    [Fact]
    public void ACubeIsSixLayerWrites()
    {
        TextureResource record = Record(4, 4, 1, TextureFormat.RGBA8Unorm, TextureShape.Cubemap);
        const int faceBytes = 4 * 4 * 4;

        List<TextureUploadWrite> writes = [];
        TextureUpload.EnumerateWrites(record, faceBytes * 6, writes);

        Assert.Equal(6, writes.Count);
        for (uint face = 0; face < 6; face++)
        {
            Assert.Equal(face, writes[(int)face].ArrayLayer);
            Assert.Equal(0u, writes[(int)face].MipLevel);
            Assert.Equal((int)face * faceBytes, writes[(int)face].Offset);
            Assert.Equal(faceBytes, writes[(int)face].ByteCount);
        }
    }

    /// A cube whose payload is short of six faces uploads the faces it has, rather than walking
    /// off the end of the buffer.
    [Fact]
    public void AShortCubePayloadStopsAtTheLastWholeFace()
    {
        TextureResource record = Record(4, 4, 1, TextureFormat.RGBA8Unorm, TextureShape.Cubemap);
        const int faceBytes = 4 * 4 * 4;

        List<TextureUploadWrite> writes = [];
        TextureUpload.EnumerateWrites(record, (faceBytes * 3) + 10, writes);
        Assert.Equal(3, writes.Count);
    }

    /// A compressed level is measured by its BLOCK footprint, and the row stride is a block row:
    /// measuring one per texel would read four times too much.
    [Fact]
    public void ACompressedChainIsMeasuredByBlock()
    {
        TextureResource record = Record(8, 8, 3, TextureFormat.BC7RGBAUnorm);
        List<TextureUploadWrite> writes = [];
        TextureUpload.EnumerateWrites(record, 1024, writes);

        Assert.Equal(3, writes.Count);

        // 8x8 is two by two blocks of sixteen bytes; 4x4 is one; 2x2 still pays for one.
        Assert.Equal(0, writes[0].Offset);
        Assert.Equal(64, writes[0].ByteCount);
        Assert.Equal(64, writes[1].Offset);
        Assert.Equal(16, writes[1].ByteCount);
        Assert.Equal(80, writes[2].Offset);
        Assert.Equal(16, writes[2].ByteCount);

        // Two blocks across, and two block rows rather than eight texel rows.
        Assert.Equal(32u, writes[0].Layout.BytesPerRow);
        Assert.Equal(2u, writes[0].Layout.RowsPerImage);

        // A 2x2 level is one partial block row.
        Assert.Equal(1u, writes[2].Layout.RowsPerImage);

        // The extent stays in TEXELS: it describes the region, not the storage.
        Assert.Equal(2u, writes[2].Extent.Width);
        Assert.Equal(2u, writes[2].Extent.Height);
    }

    /// BC1 packs the same footprint into half the bytes, so the offsets differ from BC7's.
    [Fact]
    public void ABc1ChainUsesEightByteBlocks()
    {
        TextureResource record = Record(8, 8, 2, TextureFormat.BC1RGBAUnorm);
        List<TextureUploadWrite> writes = [];
        TextureUpload.EnumerateWrites(record, 1024, writes);

        Assert.Equal(2, writes.Count);
        Assert.Equal(0, writes[0].Offset);
        Assert.Equal(32, writes[0].ByteCount);
        Assert.Equal(32, writes[1].Offset);
        Assert.Equal(8, writes[1].ByteCount);
        Assert.Equal(16u, writes[0].Layout.BytesPerRow);
    }

    /// A compressed CUBE sizes its faces by block too. Measuring a cube face per texel gives zero
    /// bytes per pixel for a BC format and so six empty writes: the faces silently never upload.
    [Fact]
    public void ACompressedCubeSizesItsFacesByBlock()
    {
        TextureResource record = Record(8, 8, 1, TextureFormat.BC7RGBAUnorm, TextureShape.Cubemap);
        List<TextureUploadWrite> writes = [];
        TextureUpload.EnumerateWrites(record, 64 * 6, writes);

        Assert.Equal(6, writes.Count);
        for (uint face = 0; face < 6; face++)
        {
            // One whole compressed face.
            Assert.Equal(64, writes[(int)face].ByteCount);
            Assert.Equal((int)face * 64, writes[(int)face].Offset);
            Assert.Equal(face, writes[(int)face].ArrayLayer);
            Assert.Equal(32u, writes[(int)face].Layout.BytesPerRow);
            Assert.Equal(2u, writes[(int)face].Layout.RowsPerImage);
        }
    }

    private static TextureResource Record(uint width, uint height, uint mips = 1,
        TextureFormat format = TextureFormat.RGBA8Unorm,
        TextureShape shape = TextureShape.Texture2D) =>
        new TextureResource
        {
            Width = width,
            Height = height,
            MipLevels = mips,
            Format = format,
            Shape = shape,
        };
}
