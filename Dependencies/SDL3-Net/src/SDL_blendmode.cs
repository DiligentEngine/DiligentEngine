// Generated from SDL3's SDL_blendmode.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * The blend operation used when combining source and destination pixel
 * components.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_BlendOperation
{
    SDL_BLENDOPERATION_ADD = 1,  /* 0x1 */
    SDL_BLENDOPERATION_SUBTRACT = 2,  /* 0x2 */
    SDL_BLENDOPERATION_REV_SUBTRACT = 3,  /* 0x3 */
    SDL_BLENDOPERATION_MINIMUM = 4,  /* 0x4 */
    SDL_BLENDOPERATION_MAXIMUM = 5,  /* 0x5 */
}
/*
 * The normalized factor used to multiply pixel components.
 *
 * The blend factors are multiplied with the pixels from a drawing operation
 * (src) and the pixels from the render target (dst) before the blend
 * operation. The comma-separated factors listed above are always applied in
 * the component order red, green, blue, and alpha.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_BlendFactor
{
    SDL_BLENDFACTOR_ZERO = 1,  /* 0x1 */
    SDL_BLENDFACTOR_ONE = 2,  /* 0x2 */
    SDL_BLENDFACTOR_SRC_COLOR = 3,  /* 0x3 */
    SDL_BLENDFACTOR_ONE_MINUS_SRC_COLOR = 4,  /* 0x4 */
    SDL_BLENDFACTOR_SRC_ALPHA = 5,  /* 0x5 */
    SDL_BLENDFACTOR_ONE_MINUS_SRC_ALPHA = 6,  /* 0x6 */
    SDL_BLENDFACTOR_DST_COLOR = 7,  /* 0x7 */
    SDL_BLENDFACTOR_ONE_MINUS_DST_COLOR = 8,  /* 0x8 */
    SDL_BLENDFACTOR_DST_ALPHA = 9,  /* 0x9 */
    SDL_BLENDFACTOR_ONE_MINUS_DST_ALPHA = 10,  /* 0xA */
}

public static unsafe partial class SDL
{
    public const uint SDL_BLENDMODE_NONE = 0x0;  /* 0x00000000u */

    public const uint SDL_BLENDMODE_BLEND = 0x1;  /* 0x00000001u */

    public const uint SDL_BLENDMODE_BLEND_PREMULTIPLIED = 0x10;  /* 0x00000010u */

    public const uint SDL_BLENDMODE_ADD = 0x2;  /* 0x00000002u */

    public const uint SDL_BLENDMODE_ADD_PREMULTIPLIED = 0x20;  /* 0x00000020u */

    public const uint SDL_BLENDMODE_MOD = 0x4;  /* 0x00000004u */

    public const uint SDL_BLENDMODE_MUL = 0x8;  /* 0x00000008u */

    public const uint SDL_BLENDMODE_INVALID = 0x7fffffff;  /* 0x7FFFFFFFu */

    /*
     * Compose a custom blend mode for renderers.
     *
     * The functions SDL_SetRenderDrawBlendMode and SDL_SetTextureBlendMode accept
     * the SDL_BlendMode returned by this function if the renderer supports it.
     *
     * A blend mode controls how the pixels from a drawing operation (source) get
     * combined with the pixels from the render target (destination). First, the
     * components of the source and destination pixels get multiplied with their
     * blend factors. Then, the blend operation takes the two products and
     * calculates the result that will get stored in the render target.
     *
     * Expressed in pseudocode, it would look like this:
     *
     * ```c
     * dstRGB = colorOperation(srcRGB * srcColorFactor, dstRGB * dstColorFactor);
     * dstA = alphaOperation(srcA * srcAlphaFactor, dstA * dstAlphaFactor);
     * ```
     *
     * Where the functions `colorOperation(src, dst)` and `alphaOperation(src,
     * dst)` can return one of the following:
     *
     * - `src + dst`
     * - `src - dst`
     * - `dst - src`
     * - `min(src, dst)`
     * - `max(src, dst)`
     *
     * The red, green, and blue components are always multiplied with the first,
     * second, and third components of the SDL_BlendFactor, respectively. The
     * fourth component is not used.
     *
     * The alpha component is always multiplied with the fourth component of the
     * SDL_BlendFactor. The other components are not used in the alpha
     * calculation.
     *
     * Support for these blend modes varies for each renderer. To check if a
     * specific SDL_BlendMode is supported, create a renderer and pass it to
     * either SDL_SetRenderDrawBlendMode or SDL_SetTextureBlendMode. They will
     * return with an error if the blend mode is not supported.
     *
     * This list describes the support of custom blend modes for each renderer.
     * All renderers support the four blend modes listed in the SDL_BlendMode
     * enumeration.
     *
     * - **direct3d**: Supports all operations with all factors. However, some
     *   factors produce unexpected results with `SDL_BLENDOPERATION_MINIMUM` and
     *   `SDL_BLENDOPERATION_MAXIMUM`.
     * - **direct3d11**: Same as Direct3D 9.
     * - **opengl**: Supports the `SDL_BLENDOPERATION_ADD` operation with all
     *   factors. OpenGL versions 1.1, 1.2, and 1.3 do not work correctly here.
     * - **opengles2**: Supports the `SDL_BLENDOPERATION_ADD`,
     *   `SDL_BLENDOPERATION_SUBTRACT`, `SDL_BLENDOPERATION_REV_SUBTRACT`
     *   operations with all factors.
     * - **psp**: No custom blend mode support.
     * - **software**: No custom blend mode support.
     *
     * Some renderers do not provide an alpha component for the default render
     * target. The `SDL_BLENDFACTOR_DST_ALPHA` and
     * `SDL_BLENDFACTOR_ONE_MINUS_DST_ALPHA` factors do not have an effect in this
     * case.
     *
     * \param srcColorFactor the SDL_BlendFactor applied to the red, green, and
     *                       blue components of the source pixels.
     * \param dstColorFactor the SDL_BlendFactor applied to the red, green, and
     *                       blue components of the destination pixels.
     * \param colorOperation the SDL_BlendOperation used to combine the red,
     *                       green, and blue components of the source and
     *                       destination pixels.
     * \param srcAlphaFactor the SDL_BlendFactor applied to the alpha component of
     *                       the source pixels.
     * \param dstAlphaFactor the SDL_BlendFactor applied to the alpha component of
     *                       the destination pixels.
     * \param alphaOperation the SDL_BlendOperation used to combine the alpha
     *                       component of the source and destination pixels.
     * \returns an SDL_BlendMode that represents the chosen factors and
     *          operations.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetRenderDrawBlendMode
     * \sa SDL_GetRenderDrawBlendMode
     * \sa SDL_SetTextureBlendMode
     * \sa SDL_GetTextureBlendMode
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_BlendMode SDL_ComposeCustomBlendMode(SDL_BlendFactor srcColorFactor, SDL_BlendFactor dstColorFactor, SDL_BlendOperation colorOperation, SDL_BlendFactor srcAlphaFactor, SDL_BlendFactor dstAlphaFactor, SDL_BlendOperation alphaOperation);
}
