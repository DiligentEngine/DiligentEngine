using System;
using System.Runtime.InteropServices;

namespace StbImage;

/*
 * stb_image_write - v1.16 - public domain image writer - http://nothings.org/stb
 *
 * The writer half of the stb_image native library.
 *
 * Each writer takes the pixel data as `comp` interleaved 8-bit channels per pixel, `w * h` of
 * them, with row 0 at the TOP. stride_bytes is the distance between rows, or 0 to mean tightly
 * packed. Returns non-zero on success.
 */
public static unsafe partial class Stbi
{
    /// Writes through a callback instead of to a path, for an archive or a memory buffer.
    public delegate void stbi_write_func(void* context, void* data, int size);

    /// stride_in_bytes is the distance between rows; 0 means tightly packed.
    [LibraryImport(LibraryName)]
    public static partial int stbi_write_png(byte* filename, int w, int h, int comp, void* data,
        int stride_in_bytes);

    [LibraryImport(LibraryName)]
    public static partial int stbi_write_bmp(byte* filename, int w, int h, int comp, void* data);

    [LibraryImport(LibraryName)]
    public static partial int stbi_write_tga(byte* filename, int w, int h, int comp, void* data);

    /// data is float, not bytes: HDR stores linear radiance.
    [LibraryImport(LibraryName)]
    public static partial int stbi_write_hdr(byte* filename, int w, int h, int comp, float* data);

    /// quality runs 1 to 100; higher is better and larger.
    [LibraryImport(LibraryName)]
    public static partial int stbi_write_jpg(byte* filename, int w, int h, int comp, void* data,
        int quality);

    [LibraryImport(LibraryName)]
    public static partial int stbi_write_png_to_func(
        delegate* unmanaged<void*, void*, int, void> func, void* context, int w, int h, int comp,
        void* data, int stride_in_bytes);

    [LibraryImport(LibraryName)]
    public static partial int stbi_write_bmp_to_func(
        delegate* unmanaged<void*, void*, int, void> func, void* context, int w, int h, int comp,
        void* data);

    [LibraryImport(LibraryName)]
    public static partial int stbi_write_tga_to_func(
        delegate* unmanaged<void*, void*, int, void> func, void* context, int w, int h, int comp,
        void* data);

    [LibraryImport(LibraryName)]
    public static partial int stbi_write_hdr_to_func(
        delegate* unmanaged<void*, void*, int, void> func, void* context, int w, int h, int comp,
        float* data);

    [LibraryImport(LibraryName)]
    public static partial int stbi_write_jpg_to_func(
        delegate* unmanaged<void*, void*, int, void> func, void* context, int w, int h, int comp,
        void* data, int quality);

    /// Non-zero writes images bottom-up, which is the origin OpenGL reads textures from. Applies
    /// to every subsequent write until it is set back.
    [LibraryImport(LibraryName)]
    public static partial void stbi_flip_vertically_on_write(int flip);

    /*
     * The three knobs below are stb GLOBAL VARIABLES, not functions.
     *
     * The Beef declared them `[CLink] public static extern int32 stbi_write_png_compression_level`
     * and read them as fields. C# has no counterpart: LibraryImport binds functions, and an
     * `extern` field is not a thing. So each one resolves its export once and is reached through
     * a pointer, which is exactly what the Beef's declaration compiled to.
     *
     * MEASURED, because an unexported data symbol would give a null pointer and a crash on first
     * use rather than a load error: all three are exported from the built stb_image, and each
     * reads back as stb's documented default (8, -1 and 1) before anything writes to it. A case
     * pins that, so a build that stops exporting them fails here instead of in a cooker.
     *
     * They are process-wide and not thread local, as stb has them.
     */

    /// Deflate level for PNG, default 8.
    public static int stbi_write_png_compression_level
    {
        get => *PngCompressionLevel;
        set => *PngCompressionLevel = value;
    }

    /// Forces one PNG row filter rather than choosing per row, or -1 to choose. Default -1.
    public static int stbi_write_force_png_filter
    {
        get => *ForcePngFilter;
        set => *ForcePngFilter = value;
    }

    /// Non-zero run length encodes TGA, default 1.
    public static int stbi_write_tga_with_rle
    {
        get => *TgaWithRle;
        set => *TgaWithRle = value;
    }

    private static int* PngCompressionLevel =>
        (int*)s_pngCompressionLevel.Value;

    private static int* ForcePngFilter => (int*)s_forcePngFilter.Value;

    private static int* TgaWithRle => (int*)s_tgaWithRle.Value;

    private static readonly Lazy<nint> s_pngCompressionLevel =
        new Lazy<nint>(() => Export("stbi_write_png_compression_level"));

    private static readonly Lazy<nint> s_forcePngFilter =
        new Lazy<nint>(() => Export("stbi_write_force_png_filter"));

    private static readonly Lazy<nint> s_tgaWithRle =
        new Lazy<nint>(() => Export("stbi_write_tga_with_rle"));

    /// The address of one of stb's global variables, found the same way a LibraryImport finds a
    /// function: through this assembly, so a NativeLibrary resolver or a runtimeconfig probing
    /// path applies to it too.
    private static nint Export(string name)
    {
        nint library = NativeLibrary.Load(LibraryName, typeof(Stbi).Assembly, null);
        return NativeLibrary.GetExport(library, name);
    }
}
