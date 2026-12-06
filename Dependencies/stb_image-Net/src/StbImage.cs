using System;
using System.Runtime.InteropServices;

namespace StbImage;

/*
 * stb_image - v2.30 - public domain image loader - http://nothings.org/stb
 *                                 no warranty implied; use at your own risk
 *
 * The loader half of the stb_image native library. stb_image-Beef/stb_image_stub.c is the one
 * translation unit that defines STB_IMAGE_IMPLEMENTATION.
 *
 * The formats: JPEG baseline and progressive, PNG 1/2/4/8/16 bit per channel, TGA, BMP non-1bpp
 * and non-RLE, PSD (composited view, 8/16 bit), GIF (comp always reports 4 channels), HDR
 * (radiance rgbE), PIC, PNM (binary PPM and PGM).
 *
 * THE CONTRACT, in stb's own words, because the pointers say none of it:
 *
 *   The pixel data consists of *y scanlines of *x pixels, with each pixel consisting of N
 *   interleaved 8-bit components; the first pixel pointed to is TOP-LEFT-most in the image.
 *   There is no padding between image scanlines or between pixels, regardless of format. The
 *   number of components N is 'desired_channels' if desired_channels is non-zero, or
 *   *channels_in_file otherwise. If desired_channels is non-zero, *channels_in_file has the
 *   number of components that _would_ have been output otherwise. E.g. if you set
 *   desired_channels to 4, you will always get RGBA output, but you can check *channels_in_file
 *   to see if it's trivially opaque because e.g. there were only 3 channels in the source image.
 *
 *   An output image with N components has the following components interleaved in this order in
 *   each pixel:
 *
 *       N=#comp     components
 *         1           grey
 *         2           grey, alpha
 *         3           red, green, blue
 *         4           red, green, blue, alpha
 *
 *   If image loading fails for any reason, the return value will be NULL, and *x, *y,
 *   *channels_in_file will be unchanged. stbi_failure_reason() can be queried for an extremely
 *   brief, end-user unfriendly explanation of why the load failed.
 *
 *   Paletted PNG, BMP, GIF, and PIC images are automatically depalettized.
 *
 *   Note that stb_image pervasively uses ints in its public API for sizes, including sizes of
 *   memory buffers. This is now part of the API and thus hard to change without causing
 *   breakage.
 *
 * EVERY POINTER A LOADER RETURNS IS stb's, and stbi_image_free is the only way to give it back.
 * That holds for the 8, 16 and float loaders alike.
 *
 * The revision history, the contributor list and the licence stay in the vendored header
 * (../stb_image-Beef/stb_image/stb_image.h and its LICENSE) rather than being copied here.
 */

public static unsafe partial class Stbi
{
    internal const string LibraryName = "stb_image";

    /// Only STBI_default is only used for desired_channels.
    public enum ImageChannelFormat
    {
        STBI_default = 0,

        STBI_grey = 1,
        STBI_grey_alpha = 2,
        STBI_rgb = 3,
        STBI_rgb_alpha = 4,
    }

    // ---- 8 bits per channel ----

    [LibraryImport(LibraryName)]
    public static partial byte* stbi_load_from_memory(byte* buffer, int len, int* x, int* y,
        int* channels_in_file, int desired_channels);

    [LibraryImport(LibraryName)]
    public static partial byte* stbi_load_from_callbacks(stbi_io_callbacks* clbk, void* user,
        int* x, int* y, int* channels_in_file, int desired_channels);

    [LibraryImport(LibraryName)]
    public static partial byte* stbi_load(byte* filename, int* x, int* y, int* channels_in_file,
        int desired_channels);

    [LibraryImport(LibraryName)]
    public static partial byte* stbi_load_gif_from_memory(byte* buffer, int len, int** delays,
        int* x, int* y, int* z, int* comp, int req_comp);

    // ---- 16 bits per channel ----

    [LibraryImport(LibraryName)]
    public static partial ushort* stbi_load_16_from_memory(byte* buffer, int len, int* x, int* y,
        int* channels_in_file, int desired_channels);

    [LibraryImport(LibraryName)]
    public static partial ushort* stbi_load_16_from_callbacks(stbi_io_callbacks* clbk, void* user,
        int* x, int* y, int* channels_in_file, int desired_channels);

    [LibraryImport(LibraryName)]
    public static partial ushort* stbi_load_16(byte* filename, int* x, int* y,
        int* channels_in_file, int desired_channels);

    // ---- float per channel ----

    [LibraryImport(LibraryName)]
    public static partial float* stbi_loadf_from_memory(byte* buffer, int len, int* x, int* y,
        int* channels_in_file, int desired_channels);

    [LibraryImport(LibraryName)]
    public static partial float* stbi_loadf_from_callbacks(stbi_io_callbacks* clbk, void* user,
        int* x, int* y, int* channels_in_file, int desired_channels);

    [LibraryImport(LibraryName)]
    public static partial float* stbi_loadf(byte* filename, int* x, int* y, int* channels_in_file,
        int desired_channels);

    [LibraryImport(LibraryName)]
    public static partial void stbi_hdr_to_ldr_gamma(float gamma);

    [LibraryImport(LibraryName)]
    public static partial void stbi_hdr_to_ldr_scale(float scale);

    [LibraryImport(LibraryName)]
    public static partial void stbi_ldr_to_hdr_gamma(float gamma);

    [LibraryImport(LibraryName)]
    public static partial void stbi_ldr_to_hdr_scale(float scale);

    [LibraryImport(LibraryName)]
    public static partial int stbi_is_hdr_from_callbacks(stbi_io_callbacks* clbk, void* user);

    [LibraryImport(LibraryName)]
    public static partial int stbi_is_hdr_from_memory(byte* buffer, int len);

    [LibraryImport(LibraryName)]
    public static partial int stbi_is_hdr(byte* filename);

    // ---- what went wrong, and giving the pixels back ----

    /// An extremely brief, end-user unfriendly explanation of why the last load failed. stb owns
    /// the string; it is NOT freed.
    [LibraryImport(LibraryName)]
    public static partial byte* stbi_failure_reason();

    [LibraryImport(LibraryName)]
    public static partial void stbi_image_free(void* retval_from_stbi_load);

    // ---- the size and channel count without a decode ----

    [LibraryImport(LibraryName)]
    public static partial int stbi_info_from_memory(byte* buffer, int len, int* x, int* y,
        int* comp);

    [LibraryImport(LibraryName)]
    public static partial int stbi_info_from_callbacks(stbi_io_callbacks* clbk, void* user, int* x,
        int* y, int* comp);

    [LibraryImport(LibraryName)]
    public static partial int stbi_is_16_bit_from_memory(byte* buffer, int len);

    [LibraryImport(LibraryName)]
    public static partial int stbi_is_16_bit_from_callbacks(stbi_io_callbacks* clbk, void* user);

    [LibraryImport(LibraryName)]
    public static partial int stbi_info(byte* filename, int* x, int* y, int* comp);

    [LibraryImport(LibraryName)]
    public static partial int stbi_is_16_bit(byte* filename);

    // ---- how a load behaves, globally and per thread ----

    [LibraryImport(LibraryName)]
    public static partial void stbi_set_unpremultiply_on_load(
        int flag_true_if_should_unpremultiply);

    [LibraryImport(LibraryName)]
    public static partial void stbi_convert_iphone_png_to_rgb(int flag_true_if_should_convert);

    [LibraryImport(LibraryName)]
    public static partial void stbi_set_flip_vertically_on_load(int flag_true_if_should_flip);

    /// As above, but only for images loaded on the thread that calls it.
    [LibraryImport(LibraryName)]
    public static partial void stbi_set_unpremultiply_on_load_thread(
        int flag_true_if_should_unpremultiply);

    [LibraryImport(LibraryName)]
    public static partial void stbi_convert_iphone_png_to_rgb_thread(
        int flag_true_if_should_convert);

    [LibraryImport(LibraryName)]
    public static partial void stbi_set_flip_vertically_on_load_thread(
        int flag_true_if_should_flip);

    // ---- stb's own zlib, which its PNG decoder uses ----

    [LibraryImport(LibraryName)]
    public static partial byte* stbi_zlib_decode_malloc_guesssize(byte* buffer, int len,
        int initial_size, int* outlen);

    [LibraryImport(LibraryName)]
    public static partial byte* stbi_zlib_decode_malloc_guesssize_headerflag(byte* buffer, int len,
        int initial_size, int* outlen, int parse_header);

    [LibraryImport(LibraryName)]
    public static partial byte* stbi_zlib_decode_malloc(byte* buffer, int len, int* outlen);

    [LibraryImport(LibraryName)]
    public static partial int stbi_zlib_decode_buffer(byte* obuffer, int olen, byte* ibuffer,
        int ilen);

    [LibraryImport(LibraryName)]
    public static partial byte* stbi_zlib_decode_noheader_malloc(byte* buffer, int len,
        int* outlen);

    [LibraryImport(LibraryName)]
    public static partial int stbi_zlib_decode_noheader_buffer(byte* obuffer, int olen,
        byte* ibuffer, int ilen);

    /// I/O callbacks, to read from an archive or anything else that is not a file.
    ///
    /// The three a caller must define are read (reads some bytes), skip (skips some bytes, or
    /// ungets the last -n when negative) and eof (non-zero at the end of the stream). stb reads
    /// through a small internal buffer to keep the call count down.
    [StructLayout(LayoutKind.Sequential)]
    public struct stbi_io_callbacks
    {
        /// Fills data with size bytes; returns the number of bytes actually read.
        public delegate* unmanaged<void*, byte*, int, int> read;

        /// Skips the next n bytes, or ungets the last -n when negative.
        public delegate* unmanaged<void*, int, void> skip;

        /// Non-zero at the end of the file or data.
        public delegate* unmanaged<void*, int> eof;
    }
}
