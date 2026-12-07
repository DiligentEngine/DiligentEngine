using System.Runtime.InteropServices;

namespace Bc7Enc;

/*
 * bc7enc - fast BC1 to BC7 texture encoders, and the decoders that check them.
 *
 * Source: https://github.com/richgel999/bc7enc_rdo
 * License: see bc7enc/LICENSE. Attribution is requested but not required.
 *
 * bc7enc.h declares C functions but hands them a struct with member functions, and rgbcx and
 * bc7decomp are C++ namespaces with defaulted arguments. None of that crosses a C ABI, so
 * bc7enc-c/ re-declares the surface a cook needs with plain arguments and this binds that.
 *
 * SCOPE: the encoder and decoder core only. No ISPC path, no rate distortion optimisation, no
 * command line tool, no lodepng, and none of the committed binaries. Encoding is a cook time
 * job, never a frame time one, so the scalar path is the whole story.
 */
public static unsafe partial class Bc7EncNative
{
    private const string LibraryName = "bc7enc-c";

    /// One time global table init for BOTH encoders, idempotent, and required before any
    /// encode below. BC1 uses the ideal approximation rather than a vendor specific one.
    [LibraryImport(LibraryName)]
    public static partial void bc7encc_init();

    /// The highest level the BC1 and BC3 encoders accept, for a caller mapping its own quality
    /// scale onto them. Read from the library rather than restated here.
    [LibraryImport(LibraryName)]
    public static partial uint bc7encc_rgbcx_max_level();

    // ---- encode: one 4x4 block of tightly packed RGBA8, being 64 bytes in ----------------

    /// 8 bytes out. Alpha is ignored.
    [LibraryImport(LibraryName)]
    public static partial void bc7encc_encode_bc1(uint level, void* dst, byte* pixels,
        int allowThreeColor, int useTransparentTexelsForBlack);

    /// 16 bytes out: a BC1 colour block and a BC4 alpha block.
    [LibraryImport(LibraryName)]
    public static partial void bc7encc_encode_bc3(uint level, void* dst, byte* pixels);

    /// 8 bytes out, one channel.
    [LibraryImport(LibraryName)]
    public static partial void bc7encc_encode_bc4(void* dst, byte* pixels, uint stride);

    /// 16 bytes out, two channels.
    [LibraryImport(LibraryName)]
    public static partial void bc7encc_encode_bc5(void* dst, byte* pixels, uint chan0,
        uint chan1, uint stride);

    /// 16 bytes out. The uber level is 0 to 4, higher being slower and better.
    [LibraryImport(LibraryName)]
    public static partial void bc7encc_encode_bc7(void* dst, byte* pixels, uint uberLevel);

    // ---- decode: one block back to 64 bytes of RGBA8 -------------------------------------

    /// ONE when the block used the three colour punchthrough alpha mode, which is how a caller
    /// learns the block carried transparency; zero is the ordinary four colour block.
    ///
    /// The Beef binding's comment had this BACKWARDS ("zero when the block used the three colour
    /// mode"). rgbcx.h says "Returns true if the block uses 3 color punchthrough alpha mode" and
    /// bc7enc-c passes that straight through, so a caller following the old comment would read
    /// transparency exactly when there was none. Checked by encoding with the three colour mode
    /// forbidden, which gives zero.
    [LibraryImport(LibraryName)]
    public static partial int bc7encc_unpack_bc1(void* block, void* pixels, int setAlpha);

    /// One when the colour half used the three colour mode, as `bc7encc_unpack_bc1`.
    [LibraryImport(LibraryName)]
    public static partial int bc7encc_unpack_bc3(void* block, void* pixels);

    [LibraryImport(LibraryName)]
    public static partial void bc7encc_unpack_bc4(void* block, byte* pixels, uint stride);

    [LibraryImport(LibraryName)]
    public static partial void bc7encc_unpack_bc5(void* block, void* pixels, uint chan0,
        uint chan1, uint stride);

    /// Zero on a reserved or invalid mode.
    [LibraryImport(LibraryName)]
    public static partial int bc7encc_unpack_bc7(void* block, void* pixels);
}
