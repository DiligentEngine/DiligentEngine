// Generated from SDL3's SDL_pixels.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * Pixel type.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_PixelType
{
    SDL_PIXELTYPE_UNKNOWN = 0,
    SDL_PIXELTYPE_INDEX1 = 1,
    SDL_PIXELTYPE_INDEX4 = 2,
    SDL_PIXELTYPE_INDEX8 = 3,
    SDL_PIXELTYPE_PACKED8 = 4,
    SDL_PIXELTYPE_PACKED16 = 5,
    SDL_PIXELTYPE_PACKED32 = 6,
    SDL_PIXELTYPE_ARRAYU8 = 7,
    SDL_PIXELTYPE_ARRAYU16 = 8,
    SDL_PIXELTYPE_ARRAYU32 = 9,
    SDL_PIXELTYPE_ARRAYF16 = 10,
    SDL_PIXELTYPE_ARRAYF32 = 11,
    SDL_PIXELTYPE_INDEX2 = 12,
}
/*
 * Bitmap pixel order, high bit -> low bit.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_BitmapOrder
{
    SDL_BITMAPORDER_NONE = 0,
    SDL_BITMAPORDER_4321 = 1,
    SDL_BITMAPORDER_1234 = 2,
}
/*
 * Packed component order, high bit -> low bit.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_PackedOrder
{
    SDL_PACKEDORDER_NONE = 0,
    SDL_PACKEDORDER_XRGB = 1,
    SDL_PACKEDORDER_RGBX = 2,
    SDL_PACKEDORDER_ARGB = 3,
    SDL_PACKEDORDER_RGBA = 4,
    SDL_PACKEDORDER_XBGR = 5,
    SDL_PACKEDORDER_BGRX = 6,
    SDL_PACKEDORDER_ABGR = 7,
    SDL_PACKEDORDER_BGRA = 8,
}
/*
 * Array component order, low byte -> high byte.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_ArrayOrder
{
    SDL_ARRAYORDER_NONE = 0,
    SDL_ARRAYORDER_RGB = 1,
    SDL_ARRAYORDER_RGBA = 2,
    SDL_ARRAYORDER_ARGB = 3,
    SDL_ARRAYORDER_BGR = 4,
    SDL_ARRAYORDER_BGRA = 5,
    SDL_ARRAYORDER_ABGR = 6,
}
/*
 * Packed component layout.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_PackedLayout
{
    SDL_PACKEDLAYOUT_NONE = 0,
    SDL_PACKEDLAYOUT_332 = 1,
    SDL_PACKEDLAYOUT_4444 = 2,
    SDL_PACKEDLAYOUT_1555 = 3,
    SDL_PACKEDLAYOUT_5551 = 4,
    SDL_PACKEDLAYOUT_565 = 5,
    SDL_PACKEDLAYOUT_8888 = 6,
    SDL_PACKEDLAYOUT_2101010 = 7,
    SDL_PACKEDLAYOUT_1010102 = 8,
}
/*
 * Pixel format.
 *
 * SDL's pixel formats have the following naming convention:
 *
 * - Names with a list of components and a single bit count, such as RGB24 and
 *   ABGR32, define a platform-independent encoding into bytes in the order
 *   specified. For example, in RGB24 data, each pixel is encoded in 3 bytes
 *   (red, green, blue) in that order, and in ABGR32 data, each pixel is
 *   encoded in 4 bytes (alpha, blue, green, red) in that order. Use these
 *   names if the property of a format that is important to you is the order
 *   of the bytes in memory or on disk.
 * - Names with a bit count per component, such as ARGB8888 and XRGB1555, are
 *   "packed" into an appropriately-sized integer in the platform's native
 *   endianness. For example, ARGB8888 is a sequence of 32-bit integers; in
 *   each integer, the most significant bits are alpha, and the least
 *   significant bits are blue. On a little-endian CPU such as x86, the least
 *   significant bits of each integer are arranged first in memory, but on a
 *   big-endian CPU such as s390x, the most significant bits are arranged
 *   first. Use these names if the property of a format that is important to
 *   you is the meaning of each bit position within a native-endianness
 *   integer.
 * - In indexed formats such as INDEX4LSB, each pixel is represented by
 *   encoding an index into the palette into the indicated number of bits,
 *   with multiple pixels packed into each byte if appropriate. In LSB
 *   formats, the first (leftmost) pixel is stored in the least-significant
 *   bits of the byte; in MSB formats, it's stored in the most-significant
 *   bits. INDEX8 does not need LSB/MSB variants, because each pixel exactly
 *   fills one byte.
 *
 * The 32-bit byte-array encodings such as RGBA32 are aliases for the
 * appropriate 8888 encoding for the current platform. For example, RGBA32 is
 * an alias for ABGR8888 on little-endian CPUs like x86, or an alias for
 * RGBA8888 on big-endian CPUs.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_PixelFormat
{
    SDL_PIXELFORMAT_UNKNOWN = 0,  /* 0 */
    SDL_PIXELFORMAT_INDEX1LSB = 286261504,  /* 0x11100100u */
    SDL_PIXELFORMAT_INDEX1MSB = 287310080,  /* 0x11200100u */
    SDL_PIXELFORMAT_INDEX2LSB = 470811136,  /* 0x1c100200u */
    SDL_PIXELFORMAT_INDEX2MSB = 471859712,  /* 0x1c200200u */
    SDL_PIXELFORMAT_INDEX4LSB = 303039488,  /* 0x12100400u */
    SDL_PIXELFORMAT_INDEX4MSB = 304088064,  /* 0x12200400u */
    SDL_PIXELFORMAT_INDEX8 = 318769153,  /* 0x13000801u */
    SDL_PIXELFORMAT_RGB332 = 336660481,  /* 0x14110801u */
    SDL_PIXELFORMAT_XRGB4444 = 353504258,  /* 0x15120c02u */
    SDL_PIXELFORMAT_XBGR4444 = 357698562,  /* 0x15520c02u */
    SDL_PIXELFORMAT_XRGB1555 = 353570562,  /* 0x15130f02u */
    SDL_PIXELFORMAT_XBGR1555 = 357764866,  /* 0x15530f02u */
    SDL_PIXELFORMAT_ARGB4444 = 355602434,  /* 0x15321002u */
    SDL_PIXELFORMAT_RGBA4444 = 356651010,  /* 0x15421002u */
    SDL_PIXELFORMAT_ABGR4444 = 359796738,  /* 0x15721002u */
    SDL_PIXELFORMAT_BGRA4444 = 360845314,  /* 0x15821002u */
    SDL_PIXELFORMAT_ARGB1555 = 355667970,  /* 0x15331002u */
    SDL_PIXELFORMAT_RGBA5551 = 356782082,  /* 0x15441002u */
    SDL_PIXELFORMAT_ABGR1555 = 359862274,  /* 0x15731002u */
    SDL_PIXELFORMAT_BGRA5551 = 360976386,  /* 0x15841002u */
    SDL_PIXELFORMAT_RGB565 = 353701890,  /* 0x15151002u */
    SDL_PIXELFORMAT_BGR565 = 357896194,  /* 0x15551002u */
    SDL_PIXELFORMAT_RGB24 = 386930691,  /* 0x17101803u */
    SDL_PIXELFORMAT_BGR24 = 390076419,  /* 0x17401803u */
    SDL_PIXELFORMAT_XRGB8888 = 370546692,  /* 0x16161804u */
    SDL_PIXELFORMAT_RGBX8888 = 371595268,  /* 0x16261804u */
    SDL_PIXELFORMAT_XBGR8888 = 374740996,  /* 0x16561804u */
    SDL_PIXELFORMAT_BGRX8888 = 375789572,  /* 0x16661804u */
    SDL_PIXELFORMAT_ARGB8888 = 372645892,  /* 0x16362004u */
    SDL_PIXELFORMAT_RGBA8888 = 373694468,  /* 0x16462004u */
    SDL_PIXELFORMAT_ABGR8888 = 376840196,  /* 0x16762004u */
    SDL_PIXELFORMAT_BGRA8888 = 377888772,  /* 0x16862004u */
    SDL_PIXELFORMAT_XRGB2101010 = 370614276,  /* 0x16172004u */
    SDL_PIXELFORMAT_XBGR2101010 = 374808580,  /* 0x16572004u */
    SDL_PIXELFORMAT_ARGB2101010 = 372711428,  /* 0x16372004u */
    SDL_PIXELFORMAT_ABGR2101010 = 376905732,  /* 0x16772004u */
    SDL_PIXELFORMAT_RGB48 = 403714054,  /* 0x18103006u */
    SDL_PIXELFORMAT_BGR48 = 406859782,  /* 0x18403006u */
    SDL_PIXELFORMAT_RGBA64 = 404766728,  /* 0x18204008u */
    SDL_PIXELFORMAT_ARGB64 = 405815304,  /* 0x18304008u */
    SDL_PIXELFORMAT_BGRA64 = 407912456,  /* 0x18504008u */
    SDL_PIXELFORMAT_ABGR64 = 408961032,  /* 0x18604008u */
    SDL_PIXELFORMAT_RGB48_FLOAT = 437268486,  /* 0x1a103006u */
    SDL_PIXELFORMAT_BGR48_FLOAT = 440414214,  /* 0x1a403006u */
    SDL_PIXELFORMAT_RGBA64_FLOAT = 438321160,  /* 0x1a204008u */
    SDL_PIXELFORMAT_ARGB64_FLOAT = 439369736,  /* 0x1a304008u */
    SDL_PIXELFORMAT_BGRA64_FLOAT = 441466888,  /* 0x1a504008u */
    SDL_PIXELFORMAT_ABGR64_FLOAT = 442515464,  /* 0x1a604008u */
    SDL_PIXELFORMAT_RGB96_FLOAT = 454057996,  /* 0x1b10600cu */
    SDL_PIXELFORMAT_BGR96_FLOAT = 457203724,  /* 0x1b40600cu */
    SDL_PIXELFORMAT_RGBA128_FLOAT = 455114768,  /* 0x1b208010u */
    SDL_PIXELFORMAT_ARGB128_FLOAT = 456163344,  /* 0x1b308010u */
    SDL_PIXELFORMAT_BGRA128_FLOAT = 458260496,  /* 0x1b508010u */
    SDL_PIXELFORMAT_ABGR128_FLOAT = 459309072,  /* 0x1b608010u */
    SDL_PIXELFORMAT_YV12 = 842094169,  /* 0x32315659u */
    SDL_PIXELFORMAT_IYUV = 1448433993,  /* 0x56555949u */
    SDL_PIXELFORMAT_YUY2 = 844715353,  /* 0x32595559u */
    SDL_PIXELFORMAT_UYVY = 1498831189,  /* 0x59565955u */
    SDL_PIXELFORMAT_YVYU = 1431918169,  /* 0x55595659u */
    SDL_PIXELFORMAT_NV12 = 842094158,  /* 0x3231564eu */
    SDL_PIXELFORMAT_NV21 = 825382478,  /* 0x3132564eu */
    SDL_PIXELFORMAT_P010 = 808530000,  /* 0x30313050u */
    SDL_PIXELFORMAT_EXTERNAL_OES = 542328143,  /* 0x2053454fu */
    SDL_PIXELFORMAT_MJPG = 1196444237,  /* 0x47504a4du */
    SDL_PIXELFORMAT_RGBA32 = 376840196,  /* SDL_PIXELFORMAT_ABGR8888 */
    SDL_PIXELFORMAT_ARGB32 = 377888772,  /* SDL_PIXELFORMAT_BGRA8888 */
    SDL_PIXELFORMAT_BGRA32 = 372645892,  /* SDL_PIXELFORMAT_ARGB8888 */
    SDL_PIXELFORMAT_ABGR32 = 373694468,  /* SDL_PIXELFORMAT_RGBA8888 */
    SDL_PIXELFORMAT_RGBX32 = 374740996,  /* SDL_PIXELFORMAT_XBGR8888 */
    SDL_PIXELFORMAT_XRGB32 = 375789572,  /* SDL_PIXELFORMAT_BGRX8888 */
    SDL_PIXELFORMAT_BGRX32 = 370546692,  /* SDL_PIXELFORMAT_XRGB8888 */
    SDL_PIXELFORMAT_XBGR32 = 371595268,  /* SDL_PIXELFORMAT_RGBX8888 */
}
/*
 * Colorspace color type.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_ColorType
{
    SDL_COLOR_TYPE_UNKNOWN = 0,  /* 0 */
    SDL_COLOR_TYPE_RGB = 1,  /* 1 */
    SDL_COLOR_TYPE_YCBCR = 2,  /* 2 */
}
/*
 * Colorspace color range, as described by
 * https://www.itu.int/rec/R-REC-BT.2100-2-201807-I/en
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_ColorRange
{
    SDL_COLOR_RANGE_UNKNOWN = 0,  /* 0 */
    SDL_COLOR_RANGE_LIMITED = 1,  /* 1 */
    SDL_COLOR_RANGE_FULL = 2,  /* 2 */
}
/*
 * Colorspace color primaries, as described by
 * https://www.itu.int/rec/T-REC-H.273-201612-S/en
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_ColorPrimaries
{
    SDL_COLOR_PRIMARIES_UNKNOWN = 0,  /* 0 */
    SDL_COLOR_PRIMARIES_BT709 = 1,  /* 1 */
    SDL_COLOR_PRIMARIES_UNSPECIFIED = 2,  /* 2 */
    SDL_COLOR_PRIMARIES_BT470M = 4,  /* 4 */
    SDL_COLOR_PRIMARIES_BT470BG = 5,  /* 5 */
    SDL_COLOR_PRIMARIES_BT601 = 6,  /* 6 */
    SDL_COLOR_PRIMARIES_SMPTE240 = 7,  /* 7 */
    SDL_COLOR_PRIMARIES_GENERIC_FILM = 8,  /* 8 */
    SDL_COLOR_PRIMARIES_BT2020 = 9,  /* 9 */
    SDL_COLOR_PRIMARIES_XYZ = 10,  /* 10 */
    SDL_COLOR_PRIMARIES_SMPTE431 = 11,  /* 11 */
    SDL_COLOR_PRIMARIES_SMPTE432 = 12,  /* 12 */
    SDL_COLOR_PRIMARIES_EBU3213 = 22,  /* 22 */
    SDL_COLOR_PRIMARIES_CUSTOM = 31,  /* 31 */
}
/*
 * Colorspace transfer characteristics.
 *
 * These are as described by https://www.itu.int/rec/T-REC-H.273-201612-S/en
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_TransferCharacteristics
{
    SDL_TRANSFER_CHARACTERISTICS_UNKNOWN = 0,  /* 0 */
    SDL_TRANSFER_CHARACTERISTICS_BT709 = 1,  /* 1 */
    SDL_TRANSFER_CHARACTERISTICS_UNSPECIFIED = 2,  /* 2 */
    SDL_TRANSFER_CHARACTERISTICS_GAMMA22 = 4,  /* 4 */
    SDL_TRANSFER_CHARACTERISTICS_GAMMA28 = 5,  /* 5 */
    SDL_TRANSFER_CHARACTERISTICS_BT601 = 6,  /* 6 */
    SDL_TRANSFER_CHARACTERISTICS_SMPTE240 = 7,  /* 7 */
    SDL_TRANSFER_CHARACTERISTICS_LINEAR = 8,  /* 8 */
    SDL_TRANSFER_CHARACTERISTICS_LOG100 = 9,  /* 9 */
    SDL_TRANSFER_CHARACTERISTICS_LOG100_SQRT10 = 10,  /* 10 */
    SDL_TRANSFER_CHARACTERISTICS_IEC61966 = 11,  /* 11 */
    SDL_TRANSFER_CHARACTERISTICS_BT1361 = 12,  /* 12 */
    SDL_TRANSFER_CHARACTERISTICS_SRGB = 13,  /* 13 */
    SDL_TRANSFER_CHARACTERISTICS_BT2020_10BIT = 14,  /* 14 */
    SDL_TRANSFER_CHARACTERISTICS_BT2020_12BIT = 15,  /* 15 */
    SDL_TRANSFER_CHARACTERISTICS_PQ = 16,  /* 16 */
    SDL_TRANSFER_CHARACTERISTICS_SMPTE428 = 17,  /* 17 */
    SDL_TRANSFER_CHARACTERISTICS_HLG = 18,  /* 18 */
    SDL_TRANSFER_CHARACTERISTICS_CUSTOM = 31,  /* 31 */
}
/*
 * Colorspace matrix coefficients.
 *
 * These are as described by https://www.itu.int/rec/T-REC-H.273-201612-S/en
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_MatrixCoefficients
{
    SDL_MATRIX_COEFFICIENTS_IDENTITY = 0,  /* 0 */
    SDL_MATRIX_COEFFICIENTS_BT709 = 1,  /* 1 */
    SDL_MATRIX_COEFFICIENTS_UNSPECIFIED = 2,  /* 2 */
    SDL_MATRIX_COEFFICIENTS_FCC = 4,  /* 4 */
    SDL_MATRIX_COEFFICIENTS_BT470BG = 5,  /* 5 */
    SDL_MATRIX_COEFFICIENTS_BT601 = 6,  /* 6 */
    SDL_MATRIX_COEFFICIENTS_SMPTE240 = 7,  /* 7 */
    SDL_MATRIX_COEFFICIENTS_YCGCO = 8,  /* 8 */
    SDL_MATRIX_COEFFICIENTS_BT2020_NCL = 9,  /* 9 */
    SDL_MATRIX_COEFFICIENTS_BT2020_CL = 10,  /* 10 */
    SDL_MATRIX_COEFFICIENTS_SMPTE2085 = 11,  /* 11 */
    SDL_MATRIX_COEFFICIENTS_CHROMA_DERIVED_NCL = 12,  /* 12 */
    SDL_MATRIX_COEFFICIENTS_CHROMA_DERIVED_CL = 13,  /* 13 */
    SDL_MATRIX_COEFFICIENTS_ICTCP = 14,  /* 14 */
    SDL_MATRIX_COEFFICIENTS_CUSTOM = 31,  /* 31 */
}
/*
 * Colorspace chroma sample location.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_ChromaLocation
{
    SDL_CHROMA_LOCATION_NONE = 0,  /* 0 */
    SDL_CHROMA_LOCATION_LEFT = 1,  /* 1 */
    SDL_CHROMA_LOCATION_CENTER = 2,  /* 2 */
    SDL_CHROMA_LOCATION_TOPLEFT = 3,  /* 3 */
}
/*
 * Colorspace definitions.
 *
 * Since similar colorspaces may vary in their details (matrix, transfer
 * function, etc.), this is not an exhaustive list, but rather a
 * representative sample of the kinds of colorspaces supported in SDL.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_ColorPrimaries
 * \sa SDL_ColorRange
 * \sa SDL_ColorType
 * \sa SDL_MatrixCoefficients
 * \sa SDL_TransferCharacteristics
 */
public enum SDL_Colorspace
{
    SDL_COLORSPACE_UNKNOWN = 0,  /* 0 */
    SDL_COLORSPACE_SRGB = 301991328,  /* 0x120005a0u */
    SDL_COLORSPACE_SRGB_LINEAR = 301991168,  /* 0x12000500u */
    SDL_COLORSPACE_HDR10 = 301999616,  /* 0x12002600u */
    SDL_COLORSPACE_JPEG = 570426566,  /* 0x220004c6u */
    SDL_COLORSPACE_BT601_LIMITED = 554703046,  /* 0x211018c6u */
    SDL_COLORSPACE_BT601_FULL = 571480262,  /* 0x221018c6u */
    SDL_COLORSPACE_BT709_LIMITED = 554697761,  /* 0x21100421u */
    SDL_COLORSPACE_BT709_FULL = 571474977,  /* 0x22100421u */
    SDL_COLORSPACE_BT2020_LIMITED = 554706441,  /* 0x21102609u */
    SDL_COLORSPACE_BT2020_FULL = 571483657,  /* 0x22102609u */
    SDL_COLORSPACE_RGB_DEFAULT = 301991328,  /* SDL_COLORSPACE_SRGB */
    SDL_COLORSPACE_YUV_DEFAULT = 554703046,  /* SDL_COLORSPACE_BT601_LIMITED */
}
/*
 * A structure that represents a color as RGBA components.
 *
 * The bits of this structure can be directly reinterpreted as an
 * integer-packed color which uses the SDL_PIXELFORMAT_RGBA32 format
 * (SDL_PIXELFORMAT_ABGR8888 on little-endian systems and
 * SDL_PIXELFORMAT_RGBA8888 on big-endian systems).
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_Color
{
    public byte r;
    public byte g;
    public byte b;
    public byte a;
}
/*
 * The bits of this structure can be directly reinterpreted as a float-packed
 * color which uses the SDL_PIXELFORMAT_RGBA128_FLOAT format
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_FColor
{
    public float r;
    public float g;
    public float b;
    public float a;
}
/*
 * A set of indexed colors representing a palette.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_SetPaletteColors
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_Palette
{
    public int ncolors;
    public SDL_Color* colors;
    public uint version;
    public int refcount;
}
/*
 * Details about the format of a pixel.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_PixelFormatDetails
{
    public SDL_PixelFormat format;
    public byte bits_per_pixel;
    public byte bytes_per_pixel;
    public fixed byte padding[2];
    public uint Rmask;
    public uint Gmask;
    public uint Bmask;
    public uint Amask;
    public byte Rbits;
    public byte Gbits;
    public byte Bbits;
    public byte Abits;
    public byte Rshift;
    public byte Gshift;
    public byte Bshift;
    public byte Ashift;
}

public static unsafe partial class SDL
{
    public const int SDL_ALPHA_OPAQUE = 255;  /* 255 */

    public const int SDL_ALPHA_TRANSPARENT = 0;  /* 0 */

    /*
     * Get the human readable name of a pixel format.
     *
     * \param format the pixel format to query.
     * \returns the human readable name of the specified pixel format or
     *          "SDL_PIXELFORMAT_UNKNOWN" if the format isn't recognized.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetPixelFormatName(SDL_PixelFormat format);

    /*
     * Convert one of the enumerated pixel formats to a bpp value and RGBA masks.
     *
     * \param format one of the SDL_PixelFormat values.
     * \param bpp a bits per pixel value; usually 15, 16, or 32.
     * \param Rmask a pointer filled in with the red mask for the format.
     * \param Gmask a pointer filled in with the green mask for the format.
     * \param Bmask a pointer filled in with the blue mask for the format.
     * \param Amask a pointer filled in with the alpha mask for the format.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPixelFormatForMasks
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetMasksForPixelFormat(SDL_PixelFormat format, int* bpp, uint* Rmask, uint* Gmask, uint* Bmask, uint* Amask);

    /*
     * Convert a bpp value and RGBA masks to an enumerated pixel format.
     *
     * This will return `SDL_PIXELFORMAT_UNKNOWN` if the conversion wasn't
     * possible.
     *
     * \param bpp a bits per pixel value; usually 15, 16, or 32.
     * \param Rmask the red mask for the format.
     * \param Gmask the green mask for the format.
     * \param Bmask the blue mask for the format.
     * \param Amask the alpha mask for the format.
     * \returns the SDL_PixelFormat value corresponding to the format masks, or
     *          SDL_PIXELFORMAT_UNKNOWN if there isn't a match.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetMasksForPixelFormat
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PixelFormat SDL_GetPixelFormatForMasks(int bpp, uint Rmask, uint Gmask, uint Bmask, uint Amask);

    /*
     * Create an SDL_PixelFormatDetails structure corresponding to a pixel format.
     *
     * Returned structure may come from a shared global cache (i.e. not newly
     * allocated), and hence should not be modified, especially the palette. Weird
     * errors such as `Blit combination not supported` may occur.
     *
     * \param format one of the SDL_PixelFormat values.
     * \returns a pointer to a SDL_PixelFormatDetails structure or NULL on
     *          failure; call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PixelFormatDetails* SDL_GetPixelFormatDetails(SDL_PixelFormat format);

    /*
     * Create a palette structure with the specified number of color entries.
     *
     * The palette entries are initialized to white.
     *
     * \param ncolors represents the number of color entries in the color palette.
     * \returns a new SDL_Palette structure on success or NULL on failure (e.g. if
     *          there wasn't enough memory); call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_DestroyPalette
     * \sa SDL_SetPaletteColors
     * \sa SDL_SetSurfacePalette
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Palette* SDL_CreatePalette(int ncolors);

    /*
     * Set a range of colors in a palette.
     *
     * \param palette the SDL_Palette structure to modify.
     * \param colors an array of SDL_Color structures to copy into the palette.
     * \param firstcolor the index of the first palette entry to modify.
     * \param ncolors the number of entries to modify.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread, as long as
     *               the palette is not modified or destroyed in another thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetPaletteColors(SDL_Palette* palette, SDL_Color* colors, int firstcolor, int ncolors);

    /*
     * Free a palette created with SDL_CreatePalette().
     *
     * \param palette the SDL_Palette structure to be freed.
     *
     * \threadsafety It is safe to call this function from any thread, as long as
     *               the palette is not modified or destroyed in another thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreatePalette
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DestroyPalette(SDL_Palette* palette);

    /*
     * Map an RGB triple to an opaque pixel value for a given pixel format.
     *
     * This function maps the RGB color value to the specified pixel format and
     * returns the pixel value best approximating the given RGB color value for
     * the given pixel format.
     *
     * If the format has a palette (8-bit) the index of the closest matching color
     * in the palette will be returned.
     *
     * If the specified pixel format has an alpha component it will be returned as
     * all 1 bits (fully opaque).
     *
     * If the pixel format bpp (color depth) is less than 32-bpp then the unused
     * upper bits of the return value can safely be ignored (e.g., with a 16-bpp
     * format the return value can be assigned to a Uint16, and similarly a Uint8
     * for an 8-bpp format).
     *
     * \param format a pointer to SDL_PixelFormatDetails describing the pixel
     *               format.
     * \param palette an optional palette for indexed formats, may be NULL.
     * \param r the red component of the pixel in the range 0-255.
     * \param g the green component of the pixel in the range 0-255.
     * \param b the blue component of the pixel in the range 0-255.
     * \returns a pixel value.
     *
     * \threadsafety It is safe to call this function from any thread, as long as
     *               the palette is not modified.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPixelFormatDetails
     * \sa SDL_GetRGB
     * \sa SDL_MapRGBA
     * \sa SDL_MapSurfaceRGB
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial uint SDL_MapRGB(SDL_PixelFormatDetails* format, SDL_Palette* palette, byte r, byte g, byte b);

    /*
     * Map an RGBA quadruple to a pixel value for a given pixel format.
     *
     * This function maps the RGBA color value to the specified pixel format and
     * returns the pixel value best approximating the given RGBA color value for
     * the given pixel format.
     *
     * If the specified pixel format has no alpha component the alpha value will
     * be ignored (as it will be in formats with a palette).
     *
     * If the format has a palette (8-bit) the index of the closest matching color
     * in the palette will be returned.
     *
     * If the pixel format bpp (color depth) is less than 32-bpp then the unused
     * upper bits of the return value can safely be ignored (e.g., with a 16-bpp
     * format the return value can be assigned to a Uint16, and similarly a Uint8
     * for an 8-bpp format).
     *
     * \param format a pointer to SDL_PixelFormatDetails describing the pixel
     *               format.
     * \param palette an optional palette for indexed formats, may be NULL.
     * \param r the red component of the pixel in the range 0-255.
     * \param g the green component of the pixel in the range 0-255.
     * \param b the blue component of the pixel in the range 0-255.
     * \param a the alpha component of the pixel in the range 0-255.
     * \returns a pixel value.
     *
     * \threadsafety It is safe to call this function from any thread, as long as
     *               the palette is not modified.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPixelFormatDetails
     * \sa SDL_GetRGBA
     * \sa SDL_MapRGB
     * \sa SDL_MapSurfaceRGBA
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial uint SDL_MapRGBA(SDL_PixelFormatDetails* format, SDL_Palette* palette, byte r, byte g, byte b, byte a);

    /*
     * Get RGB values from a pixel in the specified format.
     *
     * This function uses the entire 8-bit [0..255] range when converting color
     * components from pixel formats with less than 8-bits per RGB component
     * (e.g., a completely white pixel in 16-bit RGB565 format would return [0xff,
     * 0xff, 0xff] not [0xf8, 0xfc, 0xf8]).
     *
     * \param pixelvalue a pixel value.
     * \param format a pointer to SDL_PixelFormatDetails describing the pixel
     *               format.
     * \param palette an optional palette for indexed formats, may be NULL.
     * \param r a pointer filled in with the red component, may be NULL.
     * \param g a pointer filled in with the green component, may be NULL.
     * \param b a pointer filled in with the blue component, may be NULL.
     *
     * \threadsafety It is safe to call this function from any thread, as long as
     *               the palette is not modified.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPixelFormatDetails
     * \sa SDL_GetRGBA
     * \sa SDL_MapRGB
     * \sa SDL_MapRGBA
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_GetRGB(uint pixelvalue, SDL_PixelFormatDetails* format, SDL_Palette* palette, byte* r, byte* g, byte* b);

    /*
     * Get RGBA values from a pixel in the specified format.
     *
     * This function uses the entire 8-bit [0..255] range when converting color
     * components from pixel formats with less than 8-bits per RGB component
     * (e.g., a completely white pixel in 16-bit RGB565 format would return [0xff,
     * 0xff, 0xff] not [0xf8, 0xfc, 0xf8]).
     *
     * If the surface has no alpha component, the alpha will be returned as 0xff
     * (100% opaque).
     *
     * \param pixelvalue a pixel value.
     * \param format a pointer to SDL_PixelFormatDetails describing the pixel
     *               format.
     * \param palette an optional palette for indexed formats, may be NULL.
     * \param r a pointer filled in with the red component, may be NULL.
     * \param g a pointer filled in with the green component, may be NULL.
     * \param b a pointer filled in with the blue component, may be NULL.
     * \param a a pointer filled in with the alpha component, may be NULL.
     *
     * \threadsafety It is safe to call this function from any thread, as long as
     *               the palette is not modified.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPixelFormatDetails
     * \sa SDL_GetRGB
     * \sa SDL_MapRGB
     * \sa SDL_MapRGBA
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_GetRGBA(uint pixelvalue, SDL_PixelFormatDetails* format, SDL_Palette* palette, byte* r, byte* g, byte* b, byte* a);
}
