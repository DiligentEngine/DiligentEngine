using System.Runtime.InteropServices;

namespace Zstd;

/*
 * Zstandard - lossless compression.
 *
 * Source: https://github.com/facebook/zstd (release v1.6.0, https://facebook.github.io/zstd/)
 * License: BSD, chosen of BSD OR GPL-2.0 (see zstd/LICENSE).
 *
 * Only the one-shot calls over reusable contexts: a pak compresses and decompresses its entries in
 * independent blocks, each whole in memory, so the streaming API has no caller. size_t is nuint
 * throughout, as it is pointer sized on every target. The surface grows with what the engine needs.
 */
public static unsafe partial class Zstd
{
    public const uint ZSTD_VERSION_NUMBER = 10600;

    /// The level ZSTD_compressCCtx takes for "zstd's default" (3), and the range it takes.
    public const int ZSTD_CLEVEL_DEFAULT = 3;

    private const string LibraryName = "zstd-c";

    /// The library's version as a number, major * 10000 + minor * 100 + release.
    [LibraryImport(LibraryName)]
    public static partial uint ZSTD_versionNumber();

    /// The most a compression of `srcSize` bytes can take: size the destination to it and
    /// compression cannot run out of room.
    [LibraryImport(LibraryName)]
    public static partial nuint ZSTD_compressBound(nuint srcSize);

    /// Whether a size_t a call returned is an error code rather than a size.
    [LibraryImport(LibraryName)]
    public static partial uint ZSTD_isError(nuint code);

    /// An error code's message. Static storage.
    [LibraryImport(LibraryName)]
    public static partial byte* ZSTD_getErrorName(nuint code);

    [LibraryImport(LibraryName)]
    public static partial int ZSTD_minCLevel();

    [LibraryImport(LibraryName)]
    public static partial int ZSTD_maxCLevel();

    /// A compression context: its tables are kept between calls, so one context compressing many
    /// blocks allocates once.
    [LibraryImport(LibraryName)]
    public static partial void* ZSTD_createCCtx();

    [LibraryImport(LibraryName)]
    public static partial nuint ZSTD_freeCCtx(void* cctx);

    /// `src` into one frame in `dst`, at `compressionLevel`. The frame's size, or an error code.
    [LibraryImport(LibraryName)]
    public static partial nuint ZSTD_compressCCtx(void* cctx, void* dst, nuint dstCapacity,
        void* src, nuint srcSize, int compressionLevel);

    /// A decompression context, kept between calls as the compression context is.
    [LibraryImport(LibraryName)]
    public static partial void* ZSTD_createDCtx();

    [LibraryImport(LibraryName)]
    public static partial nuint ZSTD_freeDCtx(void* dctx);

    /// The frames in `src` into `dst`. The bytes written, or an error code: a frame that would
    /// write past `dstCapacity` is an error, not a truncation.
    [LibraryImport(LibraryName)]
    public static partial nuint ZSTD_decompressDCtx(void* dctx, void* dst, nuint dstCapacity,
        void* src, nuint srcSize);
}
