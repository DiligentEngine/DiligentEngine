using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Imaging;
using Xunit;

namespace Diligent.Image.DDS.Tests;

/// The DDS container: both header forms parse, the payload layout of layers and levels is
/// addressed right, every block format decodes to the texels expected, the DX10 writer round
/// trips, and the refusals are the documented codes.
///
/// The blocks are hand built: a solid colour is one endpoint repeated with every index nought.
public class DdsTests
{
    private static void PutU32(List<byte> outBytes, uint value)
    {
        for (int i = 0; i < 4; i++)
        {
            outBytes.Add((byte)((value >> (8 * i)) & 0xFF));
        }
    }

    private static void PutU16(List<byte> outBytes, ushort value)
    {
        outBytes.Add((byte)(value & 0xFF));
        outBytes.Add((byte)(value >> 8));
    }

    private static uint FourCC(string code) =>
        (byte)code[0] | ((uint)(byte)code[1] << 8) | ((uint)(byte)code[2] << 16)
        | ((uint)(byte)code[3] << 24);

    /// A legacy header DDS, with no DX10 block: a FourCC or a bit mask pixel format.
    private static void LegacyHeader(List<byte> outBytes, uint width, uint height, uint mips,
        uint pfFlags, uint fourCC, uint bitCount, uint rMask, uint gMask, uint bMask, uint aMask,
        uint caps2 = 0)
    {
        PutU32(outBytes, 0x20534444);
        PutU32(outBytes, 124);
        PutU32(outBytes, 0x1 | 0x2 | 0x4 | 0x1000 | ((mips > 1) ? 0x20000u : 0u));
        PutU32(outBytes, height);
        PutU32(outBytes, width);

        // The pitch or linear size, which readers ignore, and the depth.
        PutU32(outBytes, 0);
        PutU32(outBytes, 0);
        PutU32(outBytes, mips);
        for (int i = 0; i < 11; i++)
        {
            PutU32(outBytes, 0);
        }

        PutU32(outBytes, 32);
        PutU32(outBytes, pfFlags);
        PutU32(outBytes, fourCC);
        PutU32(outBytes, bitCount);
        PutU32(outBytes, rMask);
        PutU32(outBytes, gMask);
        PutU32(outBytes, bMask);
        PutU32(outBytes, aMask);
        PutU32(outBytes, 0x1000);
        PutU32(outBytes, caps2);
        PutU32(outBytes, 0);
        PutU32(outBytes, 0);
        PutU32(outBytes, 0);
    }

    // ---- solid four by four blocks ----

    private static void Bc1Block(List<byte> outBytes, ushort rgb565)
    {
        PutU16(outBytes, rgb565);
        PutU16(outBytes, rgb565);

        // Every index nought, which is endpoint nought.
        PutU32(outBytes, 0);
    }

    private static void Bc4Block(List<byte> outBytes, byte value)
    {
        outBytes.Add(value);
        outBytes.Add(value);
        for (int i = 0; i < 6; i++)
        {
            outBytes.Add(0);
        }
    }

    private static void Bc3Block(List<byte> outBytes, byte alpha, ushort rgb565)
    {
        Bc4Block(outBytes, alpha);
        Bc1Block(outBytes, rgb565);
    }

    private static void Bc5Block(List<byte> outBytes, byte r, byte g)
    {
        Bc4Block(outBytes, r);
        Bc4Block(outBytes, g);
    }

    /// BC7 mode six, one subset, RGBA seven bits each with a per endpoint parity bit and four bit
    /// indices, written least significant bit first. Both endpoints the same colour with every
    /// index nought reproduces the seven bit value shifted up with the parity exactly.
    private static void Bc7SolidBlock(List<byte> outBytes, byte r, byte g, byte b, byte a)
    {
        byte[] bytes = new byte[16];
        int at = 0;

        // value holds at most 32 bits; a wider field (the 60 index bits) writes noughts past them
        // (a uint shifted by 32 or more is undefined).
        void Put(uint value, int bits)
        {
            for (int i = 0; i < bits; i++)
            {
                if ((i < 32) && (((value >> i) & 1) != 0))
                {
                    bytes[at / 8] |= (byte)(1 << (at % 8));
                }

                at++;
            }
        }

        // Mode six.
        Put(0b1000000, 7);
        byte[] channels = [r, g, b, a];
        foreach (byte c in channels)
        {
            Put((uint)c >> 1, 7);
            Put((uint)c >> 1, 7);
        }

        // The same parity in every channel, by construction: p0 then p1.
        Put((uint)r & 1, 1);
        Put((uint)r & 1, 1);

        // The anchor index, and the other fifteen.
        Put(0, 3);
        Put(0, 15 * 4);
        Assert.Equal(128, at);

        outBytes.AddRange(bytes);
    }

    [Fact]
    public void IsDdsSniffsTheMagicRatherThanAnExtension()
    {
        byte[] png = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
        Assert.False(Dds.IsDds(png));

        byte[] dds = [(byte)'D', (byte)'D', (byte)'S', (byte)' '];
        Assert.True(Dds.IsDds(dds));
        Assert.False(Dds.IsDds(dds.AsSpan(0, 3)));
    }

    [Fact]
    public void ALegacyDxt1FileIsBc1WithNoColourSpaceFactAndDecodesSolidRed()
    {
        List<byte> file = [];
        LegacyHeader(file, 4, 4, 1, 0x4, FourCC("DXT1"), 0, 0, 0, 0, 0);

        // RGB565 pure red.
        Bc1Block(file, 0xF800);

        DdsImage dds = new DdsImage();
        Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);
        Assert.Equal(DdsFormat.BC1, dds.Format);
        Assert.False(dds.ColorSpaceKnown);
        Assert.Equal(4u, dds.Width);
        Assert.Equal(1u, dds.MipLevels);
        Assert.Equal(1u, dds.ArrayLayers);
        Assert.Equal(8, dds.Data.Count);

        Imaging.Image image = new Imaging.Image();
        Assert.True(DdsDecode.DecodeLevel(dds, 0, 0, image).IsOk);
        Assert.Equal(PixelFormat.RGBA8, image.Format);

        // A legacy colour format takes the authoring norm.
        Assert.Equal(ImageColorSpace.Srgb, image.ColorSpace);

        Color32 p = image.GetPixel(3, 3);
        Assert.Equal(255, p.R);
        Assert.Equal(0, p.G);
        Assert.Equal(0, p.B);
        Assert.Equal(255, p.A);
    }

    [Fact]
    public void TheLegacyFourCCTableCoversTheDxtAndBcSpellings()
    {
        string[] codes = ["DXT3", "DXT5", "ATI1", "BC4U", "BC4S", "ATI2", "BC5U", "BC5S"];
        DdsFormat[] formats =
        [
            DdsFormat.BC2, DdsFormat.BC3, DdsFormat.BC4, DdsFormat.BC4, DdsFormat.BC4Snorm,
            DdsFormat.BC5, DdsFormat.BC5, DdsFormat.BC5Snorm,
        ];

        for (int i = 0; i < 8; i++)
        {
            List<byte> file = [];
            LegacyHeader(file, 4, 4, 1, 0x4, FourCC(codes[i]), 0, 0, 0, 0, 0);

            // One zeroed block, which is enough bytes for either block size.
            for (int b = 0; b < 16; b++)
            {
                file.Add(0);
            }

            DdsImage dds = new DdsImage();
            Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);
            Assert.Equal(formats[i], dds.Format);
        }
    }

    [Fact]
    public void Bc3CarriesAlphaBc4ReplicatesAndBc5GetsAReconstructedZ()
    {
        {
            List<byte> file = [];
            LegacyHeader(file, 4, 4, 1, 0x4, FourCC("DXT5"), 0, 0, 0, 0, 0);

            // Half alpha over pure green.
            Bc3Block(file, 128, 0x07E0);

            DdsImage dds = new DdsImage();
            Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);
            Imaging.Image image = new Imaging.Image();
            Assert.True(DdsDecode.DecodeLevel(dds, 0, 0, image).IsOk);
            Color32 p = image.GetPixel(0, 0);
            Assert.Equal(255, p.G);
            Assert.Equal(0, p.R);
            Assert.Equal(128, p.A);
        }

        {
            List<byte> file = [];
            LegacyHeader(file, 4, 4, 1, 0x4, FourCC("ATI1"), 0, 0, 0, 0, 0);
            Bc4Block(file, 77);

            DdsImage dds = new DdsImage();
            Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);
            Imaging.Image image = new Imaging.Image();
            Assert.True(DdsDecode.DecodeLevel(dds, 0, 0, image).IsOk);

            // A data format.
            Assert.Equal(ImageColorSpace.Linear, image.ColorSpace);
            Color32 p = image.GetPixel(2, 1);
            Assert.Equal(77, p.R);
            Assert.Equal(77, p.G);
            Assert.Equal(77, p.B);
            Assert.Equal(255, p.A);
        }

        {
            List<byte> file = [];
            LegacyHeader(file, 4, 4, 1, 0x4, FourCC("ATI2"), 0, 0, 0, 0, 0);

            // A flat normal's XY.
            Bc5Block(file, 128, 128);

            DdsImage dds = new DdsImage();
            Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);
            Imaging.Image image = new Imaging.Image();
            Assert.True(DdsDecode.DecodeLevel(dds, 0, 0, image).IsOk);
            Color32 p = image.GetPixel(1, 1);
            Assert.Equal(128, p.R);
            Assert.Equal(128, p.G);

            // Z is the square root of one less x squared less y squared, so about one: a whole
            // flat normal.
            Assert.True(p.B >= 254);
            Assert.Equal(255, p.A);
        }
    }

    [Fact]
    public void ADx10Bc7SrgbFileWithAMipChainRoundTripsAndDecodesEveryLevel()
    {
        DdsImage source = new DdsImage
        {
            Width = 8,
            Height = 8,

            // Eight, four, two, one.
            MipLevels = 4,
            Format = DdsFormat.BC7Srgb,
            ColorSpaceKnown = true,
        };

        for (uint level = 0; level < 4; level++)
        {
            int blocks = (level == 0) ? 4 : 1;
            for (int b = 0; b < blocks; b++)
            {
                Bc7SolidBlock(source.Data, 201, 101, 51, 255);
            }
        }

        Assert.Equal(source.LayerSize(), source.Data.Count);
        Assert.Equal(64 + 16 + 16 + 16, source.LayerSize());
        Assert.Equal(80, source.LevelOffset(0, 2));
        Assert.Equal(1u, source.LevelWidth(3));

        List<byte> file = [];
        Assert.True(Dds.WriteDds(source, file).IsOk);
        Assert.Equal(4 + 124 + 20 + source.LayerSize(), file.Count);

        DdsImage dds = new DdsImage();
        Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);
        Assert.Equal(DdsFormat.BC7Srgb, dds.Format);
        Assert.True(dds.ColorSpaceKnown);
        Assert.Equal(4u, dds.MipLevels);
        Assert.Equal(8u, dds.Width);
        Assert.Equal(source.Data, dds.Data);

        for (uint level = 0; level < 4; level++)
        {
            Imaging.Image image = new Imaging.Image();
            Assert.True(DdsDecode.DecodeLevel(dds, 0, level, image).IsOk);
            Assert.Equal(dds.LevelWidth(level), image.Width);
            Assert.Equal(ImageColorSpace.Srgb, image.ColorSpace);
            Color32 p = image.GetPixel(image.Width - 1, image.Height - 1);
            Assert.Equal(201, p.R);
            Assert.Equal(101, p.G);
            Assert.Equal(51, p.B);
            Assert.Equal(255, p.A);
        }

        // A DX10 header naming the NON sRGB twin is a linear fact rather than a guess.
        source.Format = DdsFormat.BC7;
        Assert.True(Dds.WriteDds(source, file).IsOk);
        Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);
        Imaging.Image linear = new Imaging.Image();
        Assert.True(DdsDecode.DecodeLevel(dds, 0, 0, linear).IsOk);
        Assert.Equal(ImageColorSpace.Linear, linear.ColorSpace);

        Assert.Equal(DdsFormat.BC7Srgb, DdsFormats.WithSrgb(DdsFormat.BC7, true));

        // No twin.
        Assert.Equal(DdsFormat.BC5, DdsFormats.WithSrgb(DdsFormat.BC5, true));
    }

    [Fact]
    public void UncompressedLegacyA8R8G8B8IsBgraInMemoryAndSwizzles()
    {
        List<byte> file = [];
        LegacyHeader(file, 2, 1, 1, 0x40 | 0x1, 0, 32, 0x00FF0000, 0x0000FF00, 0x000000FF,
            0xFF000000);

        // B, G, R then A per texel.
        byte[] texels = [10, 20, 30, 40, 50, 60, 70, 80];
        file.AddRange(texels);

        DdsImage dds = new DdsImage();
        Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);
        Assert.Equal(DdsFormat.BGRA8, dds.Format);

        Imaging.Image image = new Imaging.Image();
        Assert.True(DdsDecode.DecodeLevel(dds, 0, 0, image).IsOk);
        Color32 p = image.GetPixel(1, 0);
        Assert.Equal(70, p.R);
        Assert.Equal(60, p.G);
        Assert.Equal(50, p.B);
        Assert.Equal(80, p.A);
    }

    [Fact]
    public void Rgba16FDecodesToRgba32FWithTheHalvesConverted()
    {
        DdsImage source = new DdsImage
        {
            Width = 1,
            Height = 1,
            Format = DdsFormat.RGBA16F,
            ColorSpaceKnown = true,
        };

        // One, a half, nought, minus two.
        ushort[] halves = [0x3C00, 0x3800, 0x0000, 0xC000];
        foreach (ushort h in halves)
        {
            PutU16(source.Data, h);
        }

        List<byte> file = [];
        Assert.True(Dds.WriteDds(source, file).IsOk);
        DdsImage dds = new DdsImage();
        Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);

        Imaging.Image image = new Imaging.Image();
        Assert.True(DdsDecode.DecodeLevel(dds, 0, 0, image).IsOk);
        Assert.Equal(PixelFormat.RGBA32F, image.Format);
        Assert.Equal(ImageColorSpace.Linear, image.ColorSpace);

        ReadOnlySpan<float> f = MemoryMarshal.Cast<byte, float>(image.PixelData);
        Assert.True(float.Abs(f[0] - 1.0f) < 0.001f);
        Assert.True(float.Abs(f[1] - 0.5f) < 0.001f);
        Assert.True(float.Abs(f[2]) < 0.001f);
        Assert.True(float.Abs(f[3] + 2.0f) < 0.001f);
    }

    [Fact]
    public void ADx10CubemapIsSixLayersAddressedLayerMajor()
    {
        DdsImage source = new DdsImage
        {
            Width = 4,
            Height = 4,
            Format = DdsFormat.BC1,
            Cubemap = true,
            ArrayLayers = 6,
            ColorSpaceKnown = true,
        };

        ushort[] faceColours = [0xF800, 0x07E0, 0x001F, 0xFFFF, 0x0000, 0xF81F];
        foreach (ushort c in faceColours)
        {
            Bc1Block(source.Data, c);
        }

        List<byte> file = [];
        Assert.True(Dds.WriteDds(source, file).IsOk);
        DdsImage dds = new DdsImage();
        Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);
        Assert.True(dds.Cubemap);
        Assert.Equal(6u, dds.ArrayLayers);
        Assert.Equal(24, dds.LevelOffset(3, 0));

        // The third face, pure blue.
        Imaging.Image face = new Imaging.Image();
        Assert.True(DdsDecode.DecodeLevel(dds, 2, 0, face).IsOk);
        Color32 p = face.GetPixel(0, 0);
        Assert.Equal(255, p.B);
        Assert.Equal(0, p.R);

        Assert.True(DdsDecode.DecodeLevel(dds, 6, 0, face).TryGetError(out ErrorCode layer));
        Assert.Equal(ErrorCode.OutOfRange, layer);
        Assert.True(DdsDecode.DecodeLevel(dds, 0, 1, face).TryGetError(out ErrorCode level));
        Assert.Equal(ErrorCode.OutOfRange, level);
    }

    [Fact]
    public void TheRefusalsAreTheDocumentedCodes()
    {
        // A truncated payload.
        {
            List<byte> file = [];
            LegacyHeader(file, 8, 8, 1, 0x4, FourCC("DXT1"), 0, 0, 0, 0, 0);

            // One block where four are due.
            Bc1Block(file, 0xF800);
            DdsImage dds = new DdsImage();
            Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds)
                .TryGetError(out ErrorCode code));
            Assert.Equal(ErrorCode.InvalidArgument, code);
        }

        // A volume.
        {
            List<byte> file = [];
            LegacyHeader(file, 4, 4, 1, 0x4, FourCC("DXT1"), 0, 0, 0, 0, 0, 0x200000);
            Bc1Block(file, 0xF800);
            DdsImage dds = new DdsImage();
            Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds)
                .TryGetError(out ErrorCode code));
            Assert.Equal(ErrorCode.NotSupported, code);
        }

        // A format outside the table.
        {
            List<byte> file = [];
            LegacyHeader(file, 4, 4, 1, 0x4, FourCC("UYVY"), 0, 0, 0, 0, 0);
            for (int i = 0; i < 64; i++)
            {
                file.Add(0);
            }

            DdsImage dds = new DdsImage();
            Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds)
                .TryGetError(out ErrorCode code));
            Assert.Equal(ErrorCode.NotSupported, code);
        }

        // A partial cubemap, which has no fixed layout.
        {
            List<byte> file = [];
            LegacyHeader(file, 4, 4, 1, 0x4, FourCC("DXT1"), 0, 0, 0, 0, 0, 0x200 | 0x400);
            Bc1Block(file, 0xF800);
            DdsImage dds = new DdsImage();
            Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds)
                .TryGetError(out ErrorCode code));
            Assert.Equal(ErrorCode.NotSupported, code);
        }

        // And something that is not a DDS at all.
        {
            byte[] junk = [(byte)'D', (byte)'D', (byte)'S'];
            DdsImage dds = new DdsImage();
            Assert.True(Dds.LoadDds(junk, dds).TryGetError(out ErrorCode code));
            Assert.Equal(ErrorCode.InvalidArgument, code);
        }
    }

    [Fact]
    public void LoadDdsAsImageIsLevelNoughtOfLayerNought()
    {
        List<byte> file = [];
        LegacyHeader(file, 4, 4, 3, 0x4, FourCC("DXT1"), 0, 0, 0, 0, 0);

        // Level nought is blue, then levels one and two.
        Bc1Block(file, 0x001F);
        Bc1Block(file, 0xF800);
        Bc1Block(file, 0xF800);

        Imaging.Image image = new Imaging.Image();
        Assert.True(Dds.LoadDdsAsImage(CollectionsMarshal.AsSpan(file), image).IsOk);
        Assert.Equal(4u, image.Width);
        Assert.Equal(255, image.GetPixel(0, 0).B);
    }

    /// The SIGNED block formats go through bcdec's float entry points, which exist only because
    /// bcdec-c is built with BCDEC_BC4BC5_PRECISE.
    ///
    /// A signed endpoint is the byte read as a signed char over 127, so minus 127 is the bottom of
    /// the range, nought its middle and 127 its top; mapped back through the signed range those
    /// are nought, 128 and 255. Decoded as UNSIGNED instead, 0x81 would read as 129 over 255,
    /// which is the failure this pins.
    [Fact]
    public void ASignedBlockDecodesThroughTheSignedRange()
    {
        // One, nought, minus one.
        byte[] endpoints = [127, 0, 0x81];
        byte[] expected = [255, 128, 0];

        for (int i = 0; i < 3; i++)
        {
            List<byte> file = [];
            LegacyHeader(file, 4, 4, 1, 0x4, FourCC("BC4S"), 0, 0, 0, 0, 0);
            Bc4Block(file, endpoints[i]);

            DdsImage dds = new DdsImage();
            Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);
            Assert.Equal(DdsFormat.BC4Snorm, dds.Format);

            Imaging.Image image = new Imaging.Image();
            Assert.True(DdsDecode.DecodeLevel(dds, 0, 0, image).IsOk);
            Color32 p = image.GetPixel(2, 2);
            Assert.True(p.R == expected[i], string.Create(CultureInfo.InvariantCulture,
                $"endpoint {endpoints[i]} decoded to {p.R}"));
            Assert.Equal(expected[i], p.G);
            Assert.Equal(255, p.A);
        }

        // And a signed flat normal, whose XY are both nought, reconstructs a Z of about one.
        {
            List<byte> file = [];
            LegacyHeader(file, 4, 4, 1, 0x4, FourCC("BC5S"), 0, 0, 0, 0, 0);
            Bc5Block(file, 0, 0);

            DdsImage dds = new DdsImage();
            Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds).IsOk);
            Assert.Equal(DdsFormat.BC5Snorm, dds.Format);

            Imaging.Image image = new Imaging.Image();
            Assert.True(DdsDecode.DecodeLevel(dds, 0, 0, image).IsOk);
            Color32 p = image.GetPixel(1, 3);
            Assert.Equal(128, p.R);
            Assert.Equal(128, p.G);
            Assert.True(p.B >= 254);
        }
    }

    /// A header claiming more mips than its image has levels is refused at once: 0xFFFFFFFF levels
    /// walked the size loop that many times and shifted the width past its bits.
    [Fact]
    public void AHeaderClaimingMoreMipsThanItsImageHasLevelsIsRefused()
    {
        List<byte> file = [];
        LegacyHeader(file, 1, 1, 0xFFFFFFFF, 0x4, FourCC("DXT1"), 0, 0, 0, 0, 0);
        Bc1Block(file, 0xF800);
        DdsImage dds = new DdsImage();
        Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(file), dds)
            .TryGetError(out ErrorCode code));
        Assert.Equal(ErrorCode.InvalidArgument, code);

        // One more level than an 8x4 image has (8, 4, 2, 1: four), with the bytes a fifth would
        // take (BC1: 2 blocks, then 1 for each smaller level), so only the count can refuse it.
        List<byte> five = [];
        LegacyHeader(five, 8, 4, 5, 0x4, FourCC("DXT1"), 0, 0, 0, 0, 0);
        for (int block = 0; block < 6; block++)
        {
            Bc1Block(five, 0xF800);
        }

        Assert.True(Dds.LoadDds(CollectionsMarshal.AsSpan(five), dds)
            .TryGetError(out ErrorCode fiveCode));
        Assert.Equal(ErrorCode.InvalidArgument, fiveCode);
    }

    /// The header only path, which the Beef left uncovered: ReadDdsHeader and IsDdsFile read the
    /// first bytes of a file rather than the file, which is the whole reason they exist.
    ///
    /// A legacy header stops at 128 bytes, so this also pins that a file SHORTER than
    /// DdsHeaderBytes still parses.
    [Fact]
    public void TheHeaderOnlyPathReadsAFilesFirstBytesRatherThanTheFile()
    {
        List<byte> file = [];
        LegacyHeader(file, 8, 8, 4, 0x4, FourCC("ATI2"), 0, 0, 0, 0, 0);
        for (int block = 0; block < 2 + 1 + 1 + 1; block++)
        {
            Bc5Block(file, 128, 128);
        }

        string path = "scratch_header_only.dds";
        try
        {
            Assert.True(FileSystem.WriteFile(path, CollectionsMarshal.AsSpan(file)).IsOk);
            Assert.True(Dds.IsDdsFile(path));

            DdsHeader header = new DdsHeader();
            Assert.True(Dds.ReadDdsHeader(path, header).IsOk);
            Assert.Equal(DdsFormat.BC5, header.Format);
            Assert.Equal(8u, header.Width);
            Assert.Equal(4u, header.MipLevels);
            Assert.False(header.ColorSpaceKnown);
            Assert.False(header.Cubemap);
            Assert.Equal(1u, header.ArrayLayers);

            // A BC5 is a normal map and the file says nothing about colour space, which is the
            // pair of facts an importer wanted the bytes for.
            Assert.True(DdsFormats.IsBlockCompressed(header.Format));
            Assert.False(DdsFormats.IsSrgb(header.Format));
        }
        finally
        {
            _ = FileSystem.DeleteFile(path);
        }

        Assert.False(Dds.IsDdsFile("scratch_no_such_file.dds"));
        Assert.True(Dds.ReadDdsHeader("scratch_no_such_file.dds", new DdsHeader())
            .TryGetError(out ErrorCode missing));
        Assert.Equal(ErrorCode.NotFound, missing);

        // Shorter than the magic plus a header: refused rather than read past.
        string stub = "scratch_stub.dds";
        try
        {
            Assert.True(FileSystem.WriteFile(stub, CollectionsMarshal.AsSpan(file)[..64]).IsOk);
            Assert.True(Dds.IsDdsFile(stub));
            Assert.True(Dds.ReadDdsHeader(stub, new DdsHeader())
                .TryGetError(out ErrorCode shortCode));
            Assert.Equal(ErrorCode.InvalidArgument, shortCode);
        }
        finally
        {
            _ = FileSystem.DeleteFile(stub);
        }
    }
}
