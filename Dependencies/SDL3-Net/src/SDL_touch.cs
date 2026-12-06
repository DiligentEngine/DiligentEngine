// Generated from SDL3's SDL_touch.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * An enum that describes the type of a touch device.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_TouchDeviceType
{
    SDL_TOUCH_DEVICE_INVALID = -1,  /* -1 */
    SDL_TOUCH_DEVICE_DIRECT = 0,
    SDL_TOUCH_DEVICE_INDIRECT_ABSOLUTE = 1,
    SDL_TOUCH_DEVICE_INDIRECT_RELATIVE = 2,
}
/*
 * Data about a single finger in a multitouch event.
 *
 * Each touch event is a collection of fingers that are simultaneously in
 * contact with the touch device (so a "touch" can be a "multitouch," in
 * reality), and this struct reports details of the specific fingers.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GetTouchFingers
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_Finger
{
    public SDL_FingerID id;
    public float x;
    public float y;
    public float pressure;
}

public static unsafe partial class SDL
{
    /*
     * Get a list of registered touch devices.
     *
     * On some platforms SDL first sees the touch device if it was actually used.
     * Therefore the returned list might be empty, although devices are available.
     * After using all devices at least once the number will be correct.
     *
     * \param count a pointer filled in with the number of devices returned, may
     *              be NULL.
     * \returns a 0 terminated array of touch device IDs or NULL on failure; call
     *          SDL_GetError() for more information. This should be freed with
     *          SDL_free() when it is no longer needed.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TouchID* SDL_GetTouchDevices(int* count);

    /*
     * Get the touch device name as reported from the driver.
     *
     * \param touchID the touch device instance ID.
     * \returns touch device name, or NULL on failure; call SDL_GetError() for
     *          more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetTouchDeviceName(SDL_TouchID touchID);

    /*
     * Get the type of the given touch device.
     *
     * \param touchID the ID of a touch device.
     * \returns touch device type.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TouchDeviceType SDL_GetTouchDeviceType(SDL_TouchID touchID);

    /*
     * Get a list of active fingers for a given touch device.
     *
     * \param touchID the ID of a touch device.
     * \param count a pointer filled in with the number of fingers returned, can
     *              be NULL.
     * \returns a NULL terminated array of SDL_Finger pointers or NULL on failure;
     *          call SDL_GetError() for more information. This is a single
     *          allocation that should be freed with SDL_free() when it is no
     *          longer needed.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Finger** SDL_GetTouchFingers(SDL_TouchID touchID, int* count);
}
