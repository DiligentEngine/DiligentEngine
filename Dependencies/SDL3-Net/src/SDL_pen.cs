// Generated from SDL3's SDL_pen.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * Pen axis indices.
 *
 * These are the valid values for the `axis` field in SDL_PenAxisEvent. All
 * axes are either normalised to 0..1 or report a (positive or negative) angle
 * in degrees, with 0.0 representing the centre. Not all pens/backends support
 * all axes: unsupported axes are always zero.
 *
 * To convert angles for tilt and rotation into vector representation, use
 * SDL_sinf on the XTILT, YTILT, or ROTATION component, for example:
 *
 * `SDL_sinf(xtilt * SDL_PI_F / 180.0)`.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_PenAxis
{
    SDL_PEN_AXIS_PRESSURE = 0,
    SDL_PEN_AXIS_XTILT = 1,
    SDL_PEN_AXIS_YTILT = 2,
    SDL_PEN_AXIS_DISTANCE = 3,
    SDL_PEN_AXIS_ROTATION = 4,
    SDL_PEN_AXIS_SLIDER = 5,
    SDL_PEN_AXIS_TANGENTIAL_PRESSURE = 6,
    SDL_PEN_AXIS_COUNT = 7,
}
/*
 * An enum that describes the type of a pen device.
 *
 * A "direct" device is a pen that touches a graphic display (like an Apple
 * Pencil on an iPad's screen). "Indirect" devices touch an external tablet
 * surface that is connected to the machine but is not a display (like a
 * lower-end Wacom tablet connected over USB).
 *
 * Apps may use this information to decide if they should draw a cursor; if
 * the pen is touching the screen directly, a cursor doesn't make sense and
 * can be in the way, but becomes necessary for indirect devices to know where
 * on the display they are interacting.
 *
 * \since This enum is available since SDL 3.4.0.
 */
public enum SDL_PenDeviceType
{
    SDL_PEN_DEVICE_TYPE_INVALID = -1,  /* -1 */
    SDL_PEN_DEVICE_TYPE_UNKNOWN = 0,
    SDL_PEN_DEVICE_TYPE_DIRECT = 1,
    SDL_PEN_DEVICE_TYPE_INDIRECT = 2,
}

public static unsafe partial class SDL
{
    public const uint SDL_PEN_INPUT_DOWN = 1;  /* (1u << 0) */

    public const uint SDL_PEN_INPUT_BUTTON_1 = 2;  /* (1u << 1) */

    public const uint SDL_PEN_INPUT_BUTTON_2 = 4;  /* (1u << 2) */

    public const uint SDL_PEN_INPUT_BUTTON_3 = 8;  /* (1u << 3) */

    public const uint SDL_PEN_INPUT_BUTTON_4 = 16;  /* (1u << 4) */

    public const uint SDL_PEN_INPUT_BUTTON_5 = 32;  /* (1u << 5) */

    public const uint SDL_PEN_INPUT_ERASER_TIP = 1073741824;  /* (1u << 30) */

    public const uint SDL_PEN_INPUT_IN_PROXIMITY = 2147483648;  /* (1u << 31) */

    /*
     * Get the device type of the given pen.
     *
     * Many platforms do not supply this information, so an app must always be
     * prepared to get an SDL_PEN_DEVICE_TYPE_UNKNOWN result.
     *
     * \param instance_id the pen instance ID.
     * \returns the device type of the given pen, or SDL_PEN_DEVICE_TYPE_INVALID
     *          on failure; call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.4.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PenDeviceType SDL_GetPenDeviceType(SDL_PenID instance_id);
}
