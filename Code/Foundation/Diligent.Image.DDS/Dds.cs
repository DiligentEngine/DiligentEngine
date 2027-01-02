namespace Diligent.Image.DDS;

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using FileMode = Diligent.Core.IO.FileMode;
using FileStream = Diligent.Core.IO.FileStream;

/// The DDS container: the format GPU ready textures ship in, block compressed or not, with a full
/// mip chain, two dimensional or cubemap or array, under either the legacy FourCC header or the
/// DX10 extension header that NAMES the DXGI format and so the colour space.
///
/// This reads the container as it stands, keeping the payload bytes, decodes any level to an
/// Image, and writes the DX10 form.
///
/// The POLICY lives elsewhere: the texture pipeline decides whether a payload passes through to
/// the cooked texture untouched or is decoded and re-encoded, and the image loaders sniff the
/// magic so every image consumer reads a DDS as its level nought.
public static class Dds
{
    /// Magic plus the header plus the DX10 extension: the most bytes any header can take.
    public const int DdsHeaderBytes = 4 + HeaderSize + Dx10HeaderSize;

    /// "DDS ".
    private const uint Magic = 0x20534444;
    private const int HeaderSize = 124;
    private const int PixelFormatSize = 32;
    private const int Dx10HeaderSize = 20;

    /// D3D11 and later, and every Vulkan device the engine targets.
    private const uint MaxArrayLayers = 2048;
    private const int FileHeaderBytes = 4 + HeaderSize;

    // DDS_HEADER.dwFlags
    private const uint FlagCaps = 0x1;
    private const uint FlagHeight = 0x2;
    private const uint FlagWidth = 0x4;
    private const uint FlagPitch = 0x8;
    private const uint FlagPixelFormat = 0x1000;
    private const uint FlagMipMapCount = 0x20000;
    private const uint FlagLinearSize = 0x80000;

    // DDS_PIXELFORMAT.dwFlags
    private const uint PfAlphaPixels = 0x1;
    private const uint PfFourCC = 0x4;
    private const uint PfRgb = 0x40;
    private const uint PfLuminance = 0x20000;

    // dwCaps and dwCaps2
    private const uint CapsComplex = 0x8;
    private const uint CapsTexture = 0x1000;
    private const uint CapsMipMap = 0x400000;
    private const uint Caps2Cubemap = 0x200;
    private const uint Caps2CubemapAllFaces = 0xFE00;
    private const uint Caps2Volume = 0x200000;

    // The DX10 header
    private const uint DimensionTexture2D = 3;
    private const uint DimensionTexture3D = 4;
    private const uint MiscTextureCube = 0x4;

    // The DXGI format values the reader understands.
    private const uint DxgiR32G32B32A32Float = 2;
    private const uint DxgiR16G16B16A16Float = 10;
    private const uint DxgiR8G8B8A8Unorm = 28;
    private const uint DxgiR8G8B8A8UnormSrgb = 29;
    private const uint DxgiR8G8Unorm = 49;
    private const uint DxgiR8Unorm = 61;
    private const uint DxgiBc1Unorm = 71;
    private const uint DxgiBc1UnormSrgb = 72;
    private const uint DxgiBc2Unorm = 74;
    private const uint DxgiBc2UnormSrgb = 75;
    private const uint DxgiBc3Unorm = 77;
    private const uint DxgiBc3UnormSrgb = 78;
    private const uint DxgiBc4Unorm = 80;
    private const uint DxgiBc4Snorm = 81;
    private const uint DxgiBc5Unorm = 83;
    private const uint DxgiBc5Snorm = 84;
    private const uint DxgiB8G8R8A8Unorm = 87;
    private const uint DxgiB8G8R8A8UnormSrgb = 91;
    private const uint DxgiBc6HUf16 = 95;
    private const uint DxgiBc6HSf16 = 96;
    private const uint DxgiBc7Unorm = 98;
    private const uint DxgiBc7UnormSrgb = 99;

    /// True when the bytes start with the DDS magic.
    public static bool IsDds(ReadOnlySpan<byte> bytes) =>
        (bytes.Length >= 4) && (ReadU32(bytes) == Magic);

    /// True when the file starts with the DDS magic, read as a FOUR BYTE probe rather than a read
    /// of the file: how a loader tells a GPU ready container from an image to decode.
    public static bool IsDdsFile(string path)
    {
        FileStream stream = new FileStream(path, FileMode.Read);
        try
        {
            if (!stream.IsValid)
            {
                return false;
            }

            Span<byte> magic = stackalloc byte[4];
            return (stream.Read(magic) == 4) && IsDds(magic);
        }
        finally
        {
            stream.Dispose();
        }
    }

    /// Parses ONLY the header, legacy or DX10, from the first bytes of a file.
    ///
    /// DdsHeaderBytes is always enough; a legacy header needs 128. The same refusals as LoadDds,
    /// and nothing about the payload is checked.
    public static Result ParseDdsHeader(ReadOnlySpan<byte> bytes, DdsHeader outHeader) =>
        ParseHeader(bytes, outHeader, out _);

    /// ParseDdsHeader over the first DdsHeaderBytes of a file: a HEADER read, never a file read.
    ///
    /// What an importer needs to decide a texture's usage, a BC5 is a normal map and a BC4 a mask,
    /// and its colour space. Reading those used to mean reading the whole file.
    public static Result ReadDdsHeader(string path, DdsHeader outHeader)
    {
        FileStream stream = new FileStream(path, FileMode.Read);
        try
        {
            if (!stream.IsValid)
            {
                return ErrorCode.NotFound;
            }

            Span<byte> buffer = stackalloc byte[DdsHeaderBytes];
            int read = stream.Read(buffer);

            // A legacy header stops at 128, so a short read is only fatal below that.
            if (read < FileHeaderBytes)
            {
                return ErrorCode.InvalidArgument;
            }

            return ParseDdsHeader(buffer[..read], outHeader);
        }
        finally
        {
            stream.Dispose();
        }
    }

    /// Parses a DDS, under either header form, copying the payload.
    ///
    /// A volume, or a format outside the table, is not supported; a truncated payload is an
    /// invalid argument.
    public static Result LoadDds(ReadOnlySpan<byte> bytes, DdsImage outImage)
    {
        ArgumentNullException.ThrowIfNull(outImage);

        DdsHeader header = new DdsHeader();
        if (ParseHeader(bytes, header, out int payloadStart).TryGetError(out ErrorCode error))
        {
            return error;
        }

        outImage.Data.Clear();
        outImage.Width = header.Width;
        outImage.Height = header.Height;
        outImage.MipLevels = header.MipLevels;
        outImage.Format = header.Format;
        outImage.ColorSpaceKnown = header.ColorSpaceKnown;
        outImage.Cubemap = header.Cubemap;
        outImage.ArrayLayers = header.ArrayLayers;

        int payload = outImage.LayerSize() * (int)outImage.ArrayLayers;
        if (bytes.Length < (payloadStart + payload))
        {
            // Truncated.
            return ErrorCode.InvalidArgument;
        }

        Resize(outImage.Data, payload);
        if (payload > 0)
        {
            bytes.Slice(payloadStart, payload).CopyTo(CollectionsMarshal.AsSpan(outImage.Data));
        }

        return Result.Ok;
    }

    /// Writes the image with a DX10 header, always: the form that names the format.
    public static Result WriteDds(DdsImage dds, List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(dds);
        ArgumentNullException.ThrowIfNull(outBytes);

        if ((dds.Format == DdsFormat.Unknown) || (dds.Width == 0) || (dds.Height == 0)
            || (dds.ArrayLayers == 0) || (dds.Cubemap && ((dds.ArrayLayers % 6) != 0)))
        {
            return ErrorCode.InvalidArgument;
        }

        int payload = dds.LayerSize() * (int)dds.ArrayLayers;
        if (dds.Data.Count < payload)
        {
            return ErrorCode.InvalidArgument;
        }

        outBytes.Clear();
        outBytes.EnsureCapacity(FileHeaderBytes + Dx10HeaderSize + payload);
        WriteU32(outBytes, Magic);

        uint flags = FlagCaps | FlagHeight | FlagWidth | FlagPixelFormat;
        flags |= DdsFormats.IsBlockCompressed(dds.Format) ? FlagLinearSize : FlagPitch;
        if (dds.MipLevels > 1)
        {
            flags |= FlagMipMapCount;
        }

        WriteU32(outBytes, HeaderSize);
        WriteU32(outBytes, flags);
        WriteU32(outBytes, dds.Height);
        WriteU32(outBytes, dds.Width);

        // The level nought bytes for a compressed format, the row pitch otherwise.
        WriteU32(outBytes, DdsFormats.IsBlockCompressed(dds.Format)
            ? (uint)dds.LevelSize(0)
            : dds.Width * DdsFormats.BytesPerPixel(dds.Format));

        // Depth.
        WriteU32(outBytes, 1);
        WriteU32(outBytes, dds.MipLevels);
        for (int i = 0; i < 11; i++)
        {
            // reserved1
            WriteU32(outBytes, 0);
        }

        // DDS_PIXELFORMAT, carrying the FourCC "DX10".
        WriteU32(outBytes, PixelFormatSize);
        WriteU32(outBytes, PfFourCC);
        WriteU32(outBytes, FourCC('D', 'X', '1', '0'));
        for (int i = 0; i < 5; i++)
        {
            WriteU32(outBytes, 0);
        }

        uint caps = CapsTexture;
        if (dds.MipLevels > 1)
        {
            caps |= CapsMipMap | CapsComplex;
        }

        if (dds.Cubemap)
        {
            caps |= CapsComplex;
        }

        WriteU32(outBytes, caps);
        WriteU32(outBytes, dds.Cubemap ? (Caps2Cubemap | Caps2CubemapAllFaces) : 0);

        // caps3, caps4 and reserved2.
        WriteU32(outBytes, 0);
        WriteU32(outBytes, 0);
        WriteU32(outBytes, 0);

        // DDS_HEADER_DXT10.
        WriteU32(outBytes, ToDxgi(dds.Format));
        WriteU32(outBytes, DimensionTexture2D);
        WriteU32(outBytes, dds.Cubemap ? MiscTextureCube : 0);
        WriteU32(outBytes, dds.Cubemap ? (dds.ArrayLayers / 6) : dds.ArrayLayers);

        // miscFlags2: the alpha mode is unknown.
        WriteU32(outBytes, 0);

        int at = outBytes.Count;
        Resize(outBytes, at + payload);
        if (payload > 0)
        {
            CollectionsMarshal.AsSpan(dds.Data)[..payload]
                .CopyTo(CollectionsMarshal.AsSpan(outBytes)[at..]);
        }

        return Result.Ok;
    }

    /// Level nought of layer nought as an Image, which is what a generic image loader hands back
    /// for a DDS.
    public static Result LoadDdsAsImage(ReadOnlySpan<byte> bytes, Diligent.Image.Image outImage)
    {
        DdsImage dds = new DdsImage();
        if (LoadDds(bytes, dds).TryGetError(out ErrorCode error))
        {
            return error;
        }

        return DdsDecode.DecodeLevel(dds, 0, 0, outImage);
    }

    /// The four characters as the number a DDS stores them as, FIRST character in the LOW byte.
    private static uint FourCC(char a, char b, char c, char d) =>
        (byte)a | ((uint)(byte)b << 8) | ((uint)(byte)c << 16) | ((uint)(byte)d << 24);

    private static DdsFormat FromDxgi(uint dxgi)
    {
        switch (dxgi)
        {
            case DxgiR32G32B32A32Float: return DdsFormat.RGBA32F;
            case DxgiR16G16B16A16Float: return DdsFormat.RGBA16F;
            case DxgiR8G8B8A8Unorm: return DdsFormat.RGBA8;
            case DxgiR8G8B8A8UnormSrgb: return DdsFormat.RGBA8Srgb;
            case DxgiR8G8Unorm: return DdsFormat.RG8;
            case DxgiR8Unorm: return DdsFormat.R8;
            case DxgiBc1Unorm: return DdsFormat.BC1;
            case DxgiBc1UnormSrgb: return DdsFormat.BC1Srgb;
            case DxgiBc2Unorm: return DdsFormat.BC2;
            case DxgiBc2UnormSrgb: return DdsFormat.BC2Srgb;
            case DxgiBc3Unorm: return DdsFormat.BC3;
            case DxgiBc3UnormSrgb: return DdsFormat.BC3Srgb;
            case DxgiBc4Unorm: return DdsFormat.BC4;
            case DxgiBc4Snorm: return DdsFormat.BC4Snorm;
            case DxgiBc5Unorm: return DdsFormat.BC5;
            case DxgiBc5Snorm: return DdsFormat.BC5Snorm;
            case DxgiB8G8R8A8Unorm: return DdsFormat.BGRA8;
            case DxgiB8G8R8A8UnormSrgb: return DdsFormat.BGRA8Srgb;
            case DxgiBc6HUf16: return DdsFormat.BC6HUf;
            case DxgiBc6HSf16: return DdsFormat.BC6HSf;
            case DxgiBc7Unorm: return DdsFormat.BC7;
            case DxgiBc7UnormSrgb: return DdsFormat.BC7Srgb;
            default: return DdsFormat.Unknown;
        }
    }

    private static uint ToDxgi(DdsFormat format)
    {
        switch (format)
        {
            case DdsFormat.RGBA32F: return DxgiR32G32B32A32Float;
            case DdsFormat.RGBA16F: return DxgiR16G16B16A16Float;
            case DdsFormat.RGBA8: return DxgiR8G8B8A8Unorm;
            case DdsFormat.RGBA8Srgb: return DxgiR8G8B8A8UnormSrgb;
            case DdsFormat.RG8: return DxgiR8G8Unorm;
            case DdsFormat.R8: return DxgiR8Unorm;
            case DdsFormat.BC1: return DxgiBc1Unorm;
            case DdsFormat.BC1Srgb: return DxgiBc1UnormSrgb;
            case DdsFormat.BC2: return DxgiBc2Unorm;
            case DdsFormat.BC2Srgb: return DxgiBc2UnormSrgb;
            case DdsFormat.BC3: return DxgiBc3Unorm;
            case DdsFormat.BC3Srgb: return DxgiBc3UnormSrgb;
            case DdsFormat.BC4: return DxgiBc4Unorm;
            case DdsFormat.BC4Snorm: return DxgiBc4Snorm;
            case DdsFormat.BC5: return DxgiBc5Unorm;
            case DdsFormat.BC5Snorm: return DxgiBc5Snorm;
            case DdsFormat.BGRA8: return DxgiB8G8R8A8Unorm;
            case DdsFormat.BGRA8Srgb: return DxgiB8G8R8A8UnormSrgb;
            case DdsFormat.BC6HUf: return DxgiBc6HUf16;
            case DdsFormat.BC6HSf: return DxgiBc6HSf16;
            case DdsFormat.BC7: return DxgiBc7Unorm;
            case DdsFormat.BC7Srgb: return DxgiBc7UnormSrgb;
            default: return 0;
        }
    }

    /// The legacy pixel format block: a FourCC, or the bit masks describing one uncompressed
    /// texel. Only the layouts the engine reads map; anything else is unknown.
    private static DdsFormat FromLegacy(uint pfFlags, uint fourCC, uint bitCount, uint rMask,
        uint gMask, uint bMask, uint aMask)
    {
        if ((pfFlags & PfFourCC) != 0)
        {
            if (fourCC == FourCC('D', 'X', 'T', '1'))
            {
                return DdsFormat.BC1;
            }

            if ((fourCC == FourCC('D', 'X', 'T', '2')) || (fourCC == FourCC('D', 'X', 'T', '3')))
            {
                return DdsFormat.BC2;
            }

            if ((fourCC == FourCC('D', 'X', 'T', '4')) || (fourCC == FourCC('D', 'X', 'T', '5')))
            {
                return DdsFormat.BC3;
            }

            if ((fourCC == FourCC('A', 'T', 'I', '1')) || (fourCC == FourCC('B', 'C', '4', 'U')))
            {
                return DdsFormat.BC4;
            }

            if (fourCC == FourCC('B', 'C', '4', 'S'))
            {
                return DdsFormat.BC4Snorm;
            }

            if ((fourCC == FourCC('A', 'T', 'I', '2')) || (fourCC == FourCC('B', 'C', '5', 'U')))
            {
                return DdsFormat.BC5;
            }

            if (fourCC == FourCC('B', 'C', '5', 'S'))
            {
                return DdsFormat.BC5Snorm;
            }

            // D3DFMT_A16B16G16R16F.
            if (fourCC == 113)
            {
                return DdsFormat.RGBA16F;
            }

            // D3DFMT_A32B32G32R32F.
            if (fourCC == 116)
            {
                return DdsFormat.RGBA32F;
            }

            return DdsFormat.Unknown;
        }

        if (((pfFlags & PfRgb) != 0) && (bitCount == 32))
        {
            bool alpha = ((pfFlags & PfAlphaPixels) != 0) && (aMask == 0xFF000000);
            if ((rMask == 0x000000FF) && (gMask == 0x0000FF00) && (bMask == 0x00FF0000)
                && (alpha || (aMask == 0)))
            {
                return DdsFormat.RGBA8;
            }

            // A8R8G8B8 and X8R8G8B8 are BGRA in memory.
            if ((rMask == 0x00FF0000) && (gMask == 0x0000FF00) && (bMask == 0x000000FF)
                && (alpha || (aMask == 0)))
            {
                return DdsFormat.BGRA8;
            }

            return DdsFormat.Unknown;
        }

        if (((pfFlags & PfLuminance) != 0) && (bitCount == 8) && (rMask == 0xFF))
        {
            return DdsFormat.R8;
        }

        if (((pfFlags & PfRgb) != 0) && (bitCount == 16) && (rMask == 0x00FF)
            && (gMask == 0xFF00))
        {
            return DdsFormat.RG8;
        }

        return DdsFormat.Unknown;
    }

    private static uint ReadU32(ReadOnlySpan<byte> at) =>
        at[0] | ((uint)at[1] << 8) | ((uint)at[2] << 16) | ((uint)at[3] << 24);

    private static void WriteU32(List<byte> outBytes, uint value)
    {
        outBytes.Add((byte)(value & 0xFF));
        outBytes.Add((byte)((value >> 8) & 0xFF));
        outBytes.Add((byte)((value >> 16) & 0xFF));
        outBytes.Add((byte)((value >> 24) & 0xFF));
    }

    /// The Beef's List.Resize: grow with zeroes, or shrink.
    private static void Resize(List<byte> list, int count)
    {
        while (list.Count < count)
        {
            list.Add(0);
        }

        if (list.Count > count)
        {
            list.RemoveRange(count, list.Count - count);
        }
    }

    /// The header parse LoadDds and ParseDdsHeader share: the facts, and where the payload
    /// starts.
    private static Result ParseHeader(ReadOnlySpan<byte> bytes, DdsHeader outHeader,
        out int payloadStart)
    {
        ArgumentNullException.ThrowIfNull(outHeader);

        payloadStart = 0;
        if ((bytes.Length < FileHeaderBytes) || !IsDds(bytes))
        {
            return ErrorCode.InvalidArgument;
        }

        ReadOnlySpan<byte> h = bytes[4..];
        if ((ReadU32(h) != HeaderSize) || (ReadU32(h[72..]) != PixelFormatSize))
        {
            return ErrorCode.InvalidArgument;
        }

        uint flags = ReadU32(h[4..]);
        uint height = ReadU32(h[8..]);
        uint width = ReadU32(h[12..]);
        uint mipCount = ReadU32(h[24..]);
        uint pfFlags = ReadU32(h[76..]);
        uint fourCC = ReadU32(h[80..]);
        uint bitCount = ReadU32(h[84..]);
        uint rMask = ReadU32(h[88..]);
        uint gMask = ReadU32(h[92..]);
        uint bMask = ReadU32(h[96..]);
        uint aMask = ReadU32(h[100..]);
        uint caps2 = ReadU32(h[108..]);

        outHeader.Width = width;
        outHeader.Height = height;
        outHeader.MipLevels = (((flags & FlagMipMapCount) != 0) && (mipCount > 0)) ? mipCount : 1;

        int start = FileHeaderBytes;
        bool cube = (caps2 & Caps2Cubemap) != 0;
        bool volume = (caps2 & Caps2Volume) != 0;
        uint arraySize = 1;

        if (((pfFlags & PfFourCC) != 0) && (fourCC == FourCC('D', 'X', '1', '0')))
        {
            if (bytes.Length < (FileHeaderBytes + Dx10HeaderSize))
            {
                return ErrorCode.InvalidArgument;
            }

            ReadOnlySpan<byte> x = bytes[FileHeaderBytes..];
            uint dxgi = ReadU32(x);
            uint dimension = ReadU32(x[4..]);
            uint misc = ReadU32(x[8..]);
            arraySize = ReadU32(x[12..]);
            outHeader.Format = FromDxgi(dxgi);
            outHeader.ColorSpaceKnown = true;
            cube = cube || ((misc & MiscTextureCube) != 0);
            volume = volume || (dimension == DimensionTexture3D);

            // Nothing in the engine wants a one dimensional texture.
            if ((dimension != DimensionTexture2D) && (dimension != DimensionTexture3D))
            {
                return ErrorCode.NotSupported;
            }

            start += Dx10HeaderSize;
        }
        else
        {
            outHeader.Format = FromLegacy(pfFlags, fourCC, bitCount, rMask, gMask, bMask, aMask);
            outHeader.ColorSpaceKnown = false;
        }

        if (volume)
        {
            return ErrorCode.NotSupported;
        }

        if ((outHeader.Format == DdsFormat.Unknown) || (width == 0) || (height == 0)
            || (arraySize == 0))
        {
            return ErrorCode.NotSupported;
        }

        // A partial cubemap has no fixed layout.
        if (cube && ((caps2 & Caps2Cubemap) != 0)
            && ((caps2 & Caps2CubemapAllFaces) != Caps2CubemapAllFaces))
        {
            return ErrorCode.NotSupported;
        }

        // The header's counts are a file's word: a mip chain longer than the image has levels
        // (whose size shifts past the width's bits), or more layers than a GPU takes (whose count
        // times six wraps), is not a texture to read.
        uint levels = 1;
        for (uint side = uint.Max(width, height); side > 1; side >>= 1)
        {
            levels++;
        }

        if ((outHeader.MipLevels > levels) || (arraySize > MaxArrayLayers))
        {
            return ErrorCode.InvalidArgument;
        }

        outHeader.Cubemap = cube;
        outHeader.ArrayLayers = cube ? (arraySize * 6) : arraySize;
        payloadStart = start;
        return Result.Ok;
    }
}
