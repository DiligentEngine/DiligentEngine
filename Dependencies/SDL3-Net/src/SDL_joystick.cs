// Generated from SDL3's SDL_joystick.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * The joystick structure used to identify an SDL joystick.
 *
 * This is opaque data.
 *
 * \since This struct is available since SDL 3.2.0.
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_Joystick : System.IEquatable<SDL_Joystick>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_Joystick other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_Joystick other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_Joystick a, SDL_Joystick b) => a.Equals(b);
    public static bool operator !=(SDL_Joystick a, SDL_Joystick b) => !a.Equals(b);
}
/*
 * An enum of some common joystick types.
 *
 * In some cases, SDL can identify a low-level joystick as being a certain
 * type of device, and will report it through SDL_GetJoystickType (or
 * SDL_GetJoystickTypeForID).
 *
 * This is by no means a complete list of everything that can be plugged into
 * a computer.
 *
 * You may refer to
 * [XInput Controller Types](https://learn.microsoft.com/en-us/windows/win32/xinput/xinput-and-controller-subtypes)
 * table for a general understanding of each joystick type.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_JoystickType
{
    SDL_JOYSTICK_TYPE_UNKNOWN = 0,
    SDL_JOYSTICK_TYPE_GAMEPAD = 1,
    SDL_JOYSTICK_TYPE_WHEEL = 2,
    SDL_JOYSTICK_TYPE_ARCADE_STICK = 3,
    SDL_JOYSTICK_TYPE_FLIGHT_STICK = 4,
    SDL_JOYSTICK_TYPE_DANCE_PAD = 5,
    SDL_JOYSTICK_TYPE_GUITAR = 6,
    SDL_JOYSTICK_TYPE_DRUM_KIT = 7,
    SDL_JOYSTICK_TYPE_ARCADE_PAD = 8,
    SDL_JOYSTICK_TYPE_THROTTLE = 9,
    SDL_JOYSTICK_TYPE_COUNT = 10,
}
/*
 * Possible connection states for a joystick device.
 *
 * This is used by SDL_GetJoystickConnectionState to report how a device is
 * connected to the system.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_JoystickConnectionState
{
    SDL_JOYSTICK_CONNECTION_INVALID = -1,  /* -1 */
    SDL_JOYSTICK_CONNECTION_UNKNOWN = 0,
    SDL_JOYSTICK_CONNECTION_WIRED = 1,
    SDL_JOYSTICK_CONNECTION_WIRELESS = 2,
}
/*
 * The structure that describes a virtual joystick touchpad.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_VirtualJoystickDesc
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_VirtualJoystickTouchpadDesc
{
    public ushort nfingers;
    public fixed ushort padding[3];
}
/*
 * The structure that describes a virtual joystick sensor.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_VirtualJoystickDesc
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_VirtualJoystickSensorDesc
{
    public SDL_SensorType type;
    public float rate;
}
/*
 * The structure that describes a virtual joystick.
 *
 * This structure should be initialized using SDL_INIT_INTERFACE(). All
 * elements of this structure are optional.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_AttachVirtualJoystick
 * \sa SDL_INIT_INTERFACE
 * \sa SDL_VirtualJoystickSensorDesc
 * \sa SDL_VirtualJoystickTouchpadDesc
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_VirtualJoystickDesc
{
    public uint version;
    public ushort type;
    public ushort padding;
    public ushort vendor_id;
    public ushort product_id;
    public ushort naxes;
    public ushort nbuttons;
    public ushort nballs;
    public ushort nhats;
    public ushort ntouchpads;
    public ushort nsensors;
    public fixed ushort padding2[2];
    public uint button_mask;
    public uint axis_mask;
    public byte* name;
    public SDL_VirtualJoystickTouchpadDesc* touchpads;
    public SDL_VirtualJoystickSensorDesc* sensors;
    public void* userdata;
    public delegate* unmanaged[Cdecl]<void*, void> Update;
    public delegate* unmanaged[Cdecl]<void*, int, void> SetPlayerIndex;
    public delegate* unmanaged[Cdecl]<void*, ushort, ushort, byte> Rumble;
    public delegate* unmanaged[Cdecl]<void*, ushort, ushort, byte> RumbleTriggers;
    public delegate* unmanaged[Cdecl]<void*, byte, byte, byte, byte> SetLED;
    public delegate* unmanaged[Cdecl]<void*, void*, int, byte> SendEffect;
    public delegate* unmanaged[Cdecl]<void*, byte, byte> SetSensorsEnabled;
    public delegate* unmanaged[Cdecl]<void*, void> Cleanup;
}

public static unsafe partial class SDL
{
    public const string SDL_PROP_JOYSTICK_CAP_MONO_LED_BOOLEAN = "SDL.joystick.cap.mono_led";

    public const string SDL_PROP_JOYSTICK_CAP_RGB_LED_BOOLEAN = "SDL.joystick.cap.rgb_led";

    public const string SDL_PROP_JOYSTICK_CAP_PLAYER_LED_BOOLEAN = "SDL.joystick.cap.player_led";

    public const string SDL_PROP_JOYSTICK_CAP_RUMBLE_BOOLEAN = "SDL.joystick.cap.rumble";

    public const string SDL_PROP_JOYSTICK_CAP_TRIGGER_RUMBLE_BOOLEAN = "SDL.joystick.cap.trigger_rumble";

    public const int SDL_JOYSTICK_AXIS_MAX = 32767;  /* 32767 */

    public const int SDL_JOYSTICK_AXIS_MIN = -32768;  /* -32768 */

    public const uint SDL_HAT_CENTERED = 0x0;  /* 0x00u */

    public const uint SDL_HAT_UP = 0x1;  /* 0x01u */

    public const uint SDL_HAT_RIGHT = 0x2;  /* 0x02u */

    public const uint SDL_HAT_DOWN = 0x4;  /* 0x04u */

    public const uint SDL_HAT_LEFT = 0x8;  /* 0x08u */

    public const int SDL_HAT_RIGHTUP = 3;  /* (SDL_HAT_RIGHT|SDL_HAT_UP) */

    public const int SDL_HAT_RIGHTDOWN = 6;  /* (SDL_HAT_RIGHT|SDL_HAT_DOWN) */

    public const int SDL_HAT_LEFTUP = 9;  /* (SDL_HAT_LEFT|SDL_HAT_UP) */

    public const int SDL_HAT_LEFTDOWN = 12;  /* (SDL_HAT_LEFT|SDL_HAT_DOWN) */

    /*
     * Locking for atomic access to the joystick API.
     *
     * The SDL joystick functions are thread-safe, however you can lock the
     * joysticks while processing to guarantee that the joystick list won't change
     * and joystick and gamepad events will not be delivered.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_LockJoysticks();

    /*
     * Unlocking for atomic access to the joystick API.
     *
     * \threadsafety This should be called from the same thread that called
     *               SDL_LockJoysticks().
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_UnlockJoysticks();

    /*
     * Return whether a joystick is currently connected.
     *
     * \returns true if a joystick is connected, false otherwise.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoysticks
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasJoystick();

    /*
     * Get a list of currently connected joysticks.
     *
     * \param count a pointer filled in with the number of joysticks returned, may
     *              be NULL.
     * \returns a 0 terminated array of joystick instance IDs or NULL on failure;
     *          call SDL_GetError() for more information. This should be freed
     *          with SDL_free() when it is no longer needed.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasJoystick
     * \sa SDL_OpenJoystick
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_JoystickID* SDL_GetJoysticks(int* count);

    /*
     * Get the implementation dependent name of a joystick.
     *
     * This can be called before any joysticks are opened.
     *
     * \param instance_id the joystick instance ID.
     * \returns the name of the selected joystick. If no name can be found, this
     *          function returns NULL; call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickName
     * \sa SDL_GetJoysticks
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetJoystickNameForID(SDL_JoystickID instance_id);

    /*
     * Get the implementation dependent path of a joystick.
     *
     * This can be called before any joysticks are opened.
     *
     * \param instance_id the joystick instance ID.
     * \returns the path of the selected joystick. If no path can be found, this
     *          function returns NULL; call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickPath
     * \sa SDL_GetJoysticks
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetJoystickPathForID(SDL_JoystickID instance_id);

    /*
     * Get the player index of a joystick.
     *
     * This can be called before any joysticks are opened.
     *
     * \param instance_id the joystick instance ID.
     * \returns the player index of a joystick, or -1 if it's not available.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickPlayerIndex
     * \sa SDL_GetJoysticks
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetJoystickPlayerIndexForID(SDL_JoystickID instance_id);

    /*
     * Get the implementation-dependent GUID of a joystick.
     *
     * This can be called before any joysticks are opened.
     *
     * \param instance_id the joystick instance ID.
     * \returns the GUID of the selected joystick. If called with an invalid
     *          instance_id, this function returns a zero GUID.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickGUID
     * \sa SDL_GUIDToString
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GUID SDL_GetJoystickGUIDForID(SDL_JoystickID instance_id);

    /*
     * Get the USB vendor ID of a joystick, if available.
     *
     * This can be called before any joysticks are opened. If the vendor ID isn't
     * available this function returns 0.
     *
     * \param instance_id the joystick instance ID.
     * \returns the USB vendor ID of the selected joystick. If called with an
     *          invalid instance_id, this function returns 0.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickVendor
     * \sa SDL_GetJoysticks
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ushort SDL_GetJoystickVendorForID(SDL_JoystickID instance_id);

    /*
     * Get the USB product ID of a joystick, if available.
     *
     * This can be called before any joysticks are opened. If the product ID isn't
     * available this function returns 0.
     *
     * \param instance_id the joystick instance ID.
     * \returns the USB product ID of the selected joystick. If called with an
     *          invalid instance_id, this function returns 0.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickProduct
     * \sa SDL_GetJoysticks
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ushort SDL_GetJoystickProductForID(SDL_JoystickID instance_id);

    /*
     * Get the product version of a joystick, if available.
     *
     * This can be called before any joysticks are opened. If the product version
     * isn't available this function returns 0.
     *
     * \param instance_id the joystick instance ID.
     * \returns the product version of the selected joystick. If called with an
     *          invalid instance_id, this function returns 0.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickProductVersion
     * \sa SDL_GetJoysticks
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ushort SDL_GetJoystickProductVersionForID(SDL_JoystickID instance_id);

    /*
     * Get the type of a joystick, if available.
     *
     * This can be called before any joysticks are opened.
     *
     * \param instance_id the joystick instance ID.
     * \returns the SDL_JoystickType of the selected joystick. If called with an
     *          invalid instance_id, this function returns
     *          `SDL_JOYSTICK_TYPE_UNKNOWN`.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickType
     * \sa SDL_GetJoysticks
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_JoystickType SDL_GetJoystickTypeForID(SDL_JoystickID instance_id);

    /*
     * Open a joystick for use.
     *
     * The joystick subsystem must be initialized before a joystick can be opened
     * for use.
     *
     * \param instance_id the joystick instance ID.
     * \returns a joystick identifier or NULL on failure; call SDL_GetError() for
     *          more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CloseJoystick
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Joystick SDL_OpenJoystick(SDL_JoystickID instance_id);

    /*
     * Get the SDL_Joystick associated with an instance ID, if it has been opened.
     *
     * \param instance_id the instance ID to get the SDL_Joystick for.
     * \returns an SDL_Joystick on success or NULL on failure or if it hasn't been
     *          opened yet; call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Joystick SDL_GetJoystickFromID(SDL_JoystickID instance_id);

    /*
     * Get the SDL_Joystick associated with a player index.
     *
     * \param player_index the player index to get the SDL_Joystick for.
     * \returns an SDL_Joystick on success or NULL on failure; call SDL_GetError()
     *          for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickPlayerIndex
     * \sa SDL_SetJoystickPlayerIndex
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Joystick SDL_GetJoystickFromPlayerIndex(int player_index);

    /*
     * Attach a new virtual joystick.
     *
     * Apps can create virtual joysticks, that exist without hardware directly
     * backing them, and have program-supplied inputs. Once attached, a virtual
     * joystick looks like any other joystick that SDL can access. These can be
     * used to make other things look like joysticks, or provide pre-recorded
     * input, etc.
     *
     * Once attached, the app can send joystick inputs to the new virtual joystick
     * using SDL_SetJoystickVirtualAxis(), etc.
     *
     * When no longer needed, the virtual joystick can be removed by calling
     * SDL_DetachVirtualJoystick().
     *
     * \param desc joystick description, initialized using SDL_INIT_INTERFACE().
     * \returns the joystick instance ID, or 0 on failure; call SDL_GetError() for
     *          more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_DetachVirtualJoystick
     * \sa SDL_SetJoystickVirtualAxis
     * \sa SDL_SetJoystickVirtualButton
     * \sa SDL_SetJoystickVirtualBall
     * \sa SDL_SetJoystickVirtualHat
     * \sa SDL_SetJoystickVirtualTouchpad
     * \sa SDL_SetJoystickVirtualSensorData
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_JoystickID SDL_AttachVirtualJoystick(SDL_VirtualJoystickDesc* desc);

    /*
     * Detach a virtual joystick.
     *
     * \param instance_id the joystick instance ID, previously returned from
     *                    SDL_AttachVirtualJoystick().
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AttachVirtualJoystick
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_DetachVirtualJoystick(SDL_JoystickID instance_id);

    /*
     * Query whether or not a joystick is virtual.
     *
     * \param instance_id the joystick instance ID.
     * \returns true if the joystick is virtual, false otherwise.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_IsJoystickVirtual(SDL_JoystickID instance_id);

    /*
     * Set the state of an axis on an opened virtual joystick.
     *
     * Please note that values set here will not be applied until the next call to
     * SDL_UpdateJoysticks, which can either be called directly, or can be called
     * indirectly through various other SDL APIs, including, but not limited to
     * the following: SDL_PollEvent, SDL_PumpEvents, SDL_WaitEventTimeout,
     * SDL_WaitEvent.
     *
     * Note that when sending trigger axes, you should scale the value to the full
     * range of Sint16. For example, a trigger at rest would have the value of
     * `SDL_JOYSTICK_AXIS_MIN`.
     *
     * \param joystick the virtual joystick on which to set state.
     * \param axis the index of the axis on the virtual joystick to update.
     * \param value the new value for the specified axis.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetJoystickVirtualButton
     * \sa SDL_SetJoystickVirtualBall
     * \sa SDL_SetJoystickVirtualHat
     * \sa SDL_SetJoystickVirtualTouchpad
     * \sa SDL_SetJoystickVirtualSensorData
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetJoystickVirtualAxis(SDL_Joystick joystick, int axis, short value);

    /*
     * Generate ball motion on an opened virtual joystick.
     *
     * Please note that values set here will not be applied until the next call to
     * SDL_UpdateJoysticks, which can either be called directly, or can be called
     * indirectly through various other SDL APIs, including, but not limited to
     * the following: SDL_PollEvent, SDL_PumpEvents, SDL_WaitEventTimeout,
     * SDL_WaitEvent.
     *
     * \param joystick the virtual joystick on which to set state.
     * \param ball the index of the ball on the virtual joystick to update.
     * \param xrel the relative motion on the X axis.
     * \param yrel the relative motion on the Y axis.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetJoystickVirtualAxis
     * \sa SDL_SetJoystickVirtualButton
     * \sa SDL_SetJoystickVirtualHat
     * \sa SDL_SetJoystickVirtualTouchpad
     * \sa SDL_SetJoystickVirtualSensorData
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetJoystickVirtualBall(SDL_Joystick joystick, int ball, short xrel, short yrel);

    /*
     * Set the state of a button on an opened virtual joystick.
     *
     * Please note that values set here will not be applied until the next call to
     * SDL_UpdateJoysticks, which can either be called directly, or can be called
     * indirectly through various other SDL APIs, including, but not limited to
     * the following: SDL_PollEvent, SDL_PumpEvents, SDL_WaitEventTimeout,
     * SDL_WaitEvent.
     *
     * \param joystick the virtual joystick on which to set state.
     * \param button the index of the button on the virtual joystick to update.
     * \param down true if the button is pressed, false otherwise.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetJoystickVirtualAxis
     * \sa SDL_SetJoystickVirtualBall
     * \sa SDL_SetJoystickVirtualHat
     * \sa SDL_SetJoystickVirtualTouchpad
     * \sa SDL_SetJoystickVirtualSensorData
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetJoystickVirtualButton(SDL_Joystick joystick, int button, [MarshalAs(UnmanagedType.U1)] bool down);

    /*
     * Set the state of a hat on an opened virtual joystick.
     *
     * Please note that values set here will not be applied until the next call to
     * SDL_UpdateJoysticks, which can either be called directly, or can be called
     * indirectly through various other SDL APIs, including, but not limited to
     * the following: SDL_PollEvent, SDL_PumpEvents, SDL_WaitEventTimeout,
     * SDL_WaitEvent.
     *
     * \param joystick the virtual joystick on which to set state.
     * \param hat the index of the hat on the virtual joystick to update.
     * \param value the new value for the specified hat.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetJoystickVirtualAxis
     * \sa SDL_SetJoystickVirtualButton
     * \sa SDL_SetJoystickVirtualBall
     * \sa SDL_SetJoystickVirtualTouchpad
     * \sa SDL_SetJoystickVirtualSensorData
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetJoystickVirtualHat(SDL_Joystick joystick, int hat, byte value);

    /*
     * Set touchpad finger state on an opened virtual joystick.
     *
     * Please note that values set here will not be applied until the next call to
     * SDL_UpdateJoysticks, which can either be called directly, or can be called
     * indirectly through various other SDL APIs, including, but not limited to
     * the following: SDL_PollEvent, SDL_PumpEvents, SDL_WaitEventTimeout,
     * SDL_WaitEvent.
     *
     * \param joystick the virtual joystick on which to set state.
     * \param touchpad the index of the touchpad on the virtual joystick to
     *                 update.
     * \param finger the index of the finger on the touchpad to set.
     * \param down true if the finger is pressed, false if the finger is released.
     * \param x the x coordinate of the finger on the touchpad, normalized 0 to 1,
     *          with the origin in the upper left.
     * \param y the y coordinate of the finger on the touchpad, normalized 0 to 1,
     *          with the origin in the upper left.
     * \param pressure the pressure of the finger.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetJoystickVirtualAxis
     * \sa SDL_SetJoystickVirtualButton
     * \sa SDL_SetJoystickVirtualBall
     * \sa SDL_SetJoystickVirtualHat
     * \sa SDL_SetJoystickVirtualSensorData
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetJoystickVirtualTouchpad(SDL_Joystick joystick, int touchpad, int finger, [MarshalAs(UnmanagedType.U1)] bool down, float x, float y, float pressure);

    /*
     * Send a sensor update for an opened virtual joystick.
     *
     * Please note that values set here will not be applied until the next call to
     * SDL_UpdateJoysticks, which can either be called directly, or can be called
     * indirectly through various other SDL APIs, including, but not limited to
     * the following: SDL_PollEvent, SDL_PumpEvents, SDL_WaitEventTimeout,
     * SDL_WaitEvent.
     *
     * \param joystick the virtual joystick on which to set state.
     * \param type the type of the sensor on the virtual joystick to update.
     * \param sensor_timestamp a 64-bit timestamp in nanoseconds associated with
     *                         the sensor reading.
     * \param data the data associated with the sensor reading.
     * \param num_values the number of values pointed to by `data`.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetJoystickVirtualAxis
     * \sa SDL_SetJoystickVirtualButton
     * \sa SDL_SetJoystickVirtualBall
     * \sa SDL_SetJoystickVirtualHat
     * \sa SDL_SetJoystickVirtualTouchpad
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SendJoystickVirtualSensorData(SDL_Joystick joystick, SDL_SensorType type, ulong sensor_timestamp, float* data, int num_values);

    /*
     * Get the properties associated with a joystick.
     *
     * The following read-only properties are provided by SDL:
     *
     * - `SDL_PROP_JOYSTICK_CAP_MONO_LED_BOOLEAN`: true if this joystick has an
     *   LED that has adjustable brightness
     * - `SDL_PROP_JOYSTICK_CAP_RGB_LED_BOOLEAN`: true if this joystick has an LED
     *   that has adjustable color
     * - `SDL_PROP_JOYSTICK_CAP_PLAYER_LED_BOOLEAN`: true if this joystick has a
     *   player LED
     * - `SDL_PROP_JOYSTICK_CAP_RUMBLE_BOOLEAN`: true if this joystick has
     *   left/right rumble
     * - `SDL_PROP_JOYSTICK_CAP_TRIGGER_RUMBLE_BOOLEAN`: true if this joystick has
     *   simple trigger rumble
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \returns a valid property ID on success or 0 on failure; call
     *          SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PropertiesID SDL_GetJoystickProperties(SDL_Joystick joystick);

    /*
     * Get the implementation dependent name of a joystick.
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \returns the name of the selected joystick. If no name can be found, this
     *          function returns NULL; call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickNameForID
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetJoystickName(SDL_Joystick joystick);

    /*
     * Get the implementation dependent path of a joystick.
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \returns the path of the selected joystick. If no path can be found, this
     *          function returns NULL; call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickPathForID
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetJoystickPath(SDL_Joystick joystick);

    /*
     * Get the player index of an opened joystick.
     *
     * For XInput controllers this returns the XInput user index. Many joysticks
     * will not be able to supply this information.
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \returns the player index, or -1 if it's not available.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetJoystickPlayerIndex
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetJoystickPlayerIndex(SDL_Joystick joystick);

    /*
     * Set the player index of an opened joystick.
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \param player_index player index to assign to this joystick, or -1 to clear
     *                     the player index and turn off player LEDs.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickPlayerIndex
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetJoystickPlayerIndex(SDL_Joystick joystick, int player_index);

    /*
     * Get the implementation-dependent GUID for the joystick.
     *
     * This function requires an open joystick.
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \returns the GUID of the given joystick. If called on an invalid index,
     *          this function returns a zero GUID; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickGUIDForID
     * \sa SDL_GUIDToString
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_GUID SDL_GetJoystickGUID(SDL_Joystick joystick);

    /*
     * Get the USB vendor ID of an opened joystick, if available.
     *
     * If the vendor ID isn't available this function returns 0.
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \returns the USB vendor ID of the selected joystick, or 0 if unavailable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickVendorForID
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ushort SDL_GetJoystickVendor(SDL_Joystick joystick);

    /*
     * Get the USB product ID of an opened joystick, if available.
     *
     * If the product ID isn't available this function returns 0.
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \returns the USB product ID of the selected joystick, or 0 if unavailable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickProductForID
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ushort SDL_GetJoystickProduct(SDL_Joystick joystick);

    /*
     * Get the product version of an opened joystick, if available.
     *
     * If the product version isn't available this function returns 0.
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \returns the product version of the selected joystick, or 0 if unavailable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickProductVersionForID
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ushort SDL_GetJoystickProductVersion(SDL_Joystick joystick);

    /*
     * Get the firmware version of an opened joystick, if available.
     *
     * If the firmware version isn't available this function returns 0.
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \returns the firmware version of the selected joystick, or 0 if
     *          unavailable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ushort SDL_GetJoystickFirmwareVersion(SDL_Joystick joystick);

    /*
     * Get the serial number of an opened joystick, if available.
     *
     * Returns the serial number of the joystick, or NULL if it is not available.
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \returns the serial number of the selected joystick, or NULL if
     *          unavailable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetJoystickSerial(SDL_Joystick joystick);

    /*
     * Get the type of an opened joystick.
     *
     * \param joystick the SDL_Joystick obtained from SDL_OpenJoystick().
     * \returns the SDL_JoystickType of the selected joystick.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickTypeForID
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_JoystickType SDL_GetJoystickType(SDL_Joystick joystick);

    /*
     * Get the device information encoded in a SDL_GUID structure.
     *
     * \param guid the SDL_GUID you wish to get info about.
     * \param vendor a pointer filled in with the device VID, or 0 if not
     *               available.
     * \param product a pointer filled in with the device PID, or 0 if not
     *                available.
     * \param version a pointer filled in with the device version, or 0 if not
     *                available.
     * \param crc16 a pointer filled in with a CRC used to distinguish different
     *              products with the same VID/PID, or 0 if not available.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickGUIDForID
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_GetJoystickGUIDInfo(SDL_GUID guid, ushort* vendor, ushort* product, ushort* version, ushort* crc16);

    /*
     * Get the status of a specified joystick.
     *
     * \param joystick the joystick to query.
     * \returns true if the joystick has been opened, false if it has not; call
     *          SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_JoystickConnected(SDL_Joystick joystick);

    /*
     * Get the instance ID of an opened joystick.
     *
     * \param joystick an SDL_Joystick structure containing joystick information.
     * \returns the instance ID of the specified joystick on success or 0 on
     *          failure; call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_JoystickID SDL_GetJoystickID(SDL_Joystick joystick);

    /*
     * Get the number of general axis controls on a joystick.
     *
     * Often, the directional pad on a game controller will either look like 4
     * separate buttons or a POV hat, and not axes, but all of this is up to the
     * device and platform.
     *
     * \param joystick an SDL_Joystick structure containing joystick information.
     * \returns the number of axis controls/number of axes on success or -1 on
     *          failure; call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickAxis
     * \sa SDL_GetNumJoystickBalls
     * \sa SDL_GetNumJoystickButtons
     * \sa SDL_GetNumJoystickHats
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetNumJoystickAxes(SDL_Joystick joystick);

    /*
     * Get the number of trackballs on a joystick.
     *
     * Joystick trackballs have only relative motion events associated with them
     * and their state cannot be polled.
     *
     * Most joysticks do not have trackballs.
     *
     * \param joystick an SDL_Joystick structure containing joystick information.
     * \returns the number of trackballs on success or -1 on failure; call
     *          SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickBall
     * \sa SDL_GetNumJoystickAxes
     * \sa SDL_GetNumJoystickButtons
     * \sa SDL_GetNumJoystickHats
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetNumJoystickBalls(SDL_Joystick joystick);

    /*
     * Get the number of POV hats on a joystick.
     *
     * \param joystick an SDL_Joystick structure containing joystick information.
     * \returns the number of POV hats on success or -1 on failure; call
     *          SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickHat
     * \sa SDL_GetNumJoystickAxes
     * \sa SDL_GetNumJoystickBalls
     * \sa SDL_GetNumJoystickButtons
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetNumJoystickHats(SDL_Joystick joystick);

    /*
     * Get the number of buttons on a joystick.
     *
     * \param joystick an SDL_Joystick structure containing joystick information.
     * \returns the number of buttons on success or -1 on failure; call
     *          SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetJoystickButton
     * \sa SDL_GetNumJoystickAxes
     * \sa SDL_GetNumJoystickBalls
     * \sa SDL_GetNumJoystickHats
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetNumJoystickButtons(SDL_Joystick joystick);

    /*
     * Set the state of joystick event processing.
     *
     * If joystick events are disabled, you must call SDL_UpdateJoysticks()
     * yourself and check the state of the joystick when you want joystick
     * information.
     *
     * \param enabled whether to process joystick events or not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_JoystickEventsEnabled
     * \sa SDL_UpdateJoysticks
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetJoystickEventsEnabled([MarshalAs(UnmanagedType.U1)] bool enabled);

    /*
     * Query the state of joystick event processing.
     *
     * If joystick events are disabled, you must call SDL_UpdateJoysticks()
     * yourself and check the state of the joystick when you want joystick
     * information.
     *
     * \returns true if joystick events are being processed, false otherwise.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetJoystickEventsEnabled
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_JoystickEventsEnabled();

    /*
     * Update the current state of the open joysticks.
     *
     * This is called automatically by the event loop if any joystick events are
     * enabled.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_UpdateJoysticks();

    /*
     * Get the current state of an axis control on a joystick.
     *
     * SDL makes no promises about what part of the joystick any given axis refers
     * to. Your game should have some sort of configuration UI to let users
     * specify what each axis should be bound to. Alternately, SDL's higher-level
     * Game Controller API makes a great effort to apply order to this lower-level
     * interface, so you know that a specific axis is the "left thumb stick," etc.
     *
     * The value returned by SDL_GetJoystickAxis() is a signed integer (-32768 to
     * 32767) representing the current position of the axis. It may be necessary
     * to impose certain tolerances on these values to account for jitter.
     *
     * \param joystick an SDL_Joystick structure containing joystick information.
     * \param axis the axis to query; the axis indices start at index 0.
     * \returns a 16-bit signed integer representing the current position of the
     *          axis or 0 on failure; call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetNumJoystickAxes
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial short SDL_GetJoystickAxis(SDL_Joystick joystick, int axis);

    /*
     * Get the initial state of an axis control on a joystick.
     *
     * The state is a value ranging from -32768 to 32767.
     *
     * The axis indices start at index 0.
     *
     * \param joystick an SDL_Joystick structure containing joystick information.
     * \param axis the axis to query; the axis indices start at index 0.
     * \param state upon return, the initial value is supplied here.
     * \returns true if this axis has any initial value, or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetJoystickAxisInitialState(SDL_Joystick joystick, int axis, short* state);

    /*
     * Get the ball axis change since the last poll.
     *
     * Trackballs can only return relative motion since the last call to
     * SDL_GetJoystickBall(), these motion deltas are placed into `dx` and `dy`.
     *
     * Most joysticks do not have trackballs.
     *
     * \param joystick the SDL_Joystick to query.
     * \param ball the ball index to query; ball indices start at index 0.
     * \param dx stores the difference in the x axis position since the last poll.
     * \param dy stores the difference in the y axis position since the last poll.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetNumJoystickBalls
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetJoystickBall(SDL_Joystick joystick, int ball, int* dx, int* dy);

    /*
     * Get the current state of a POV hat on a joystick.
     *
     * The returned value will be one of the `SDL_HAT_*` values.
     *
     * \param joystick an SDL_Joystick structure containing joystick information.
     * \param hat the hat index to get the state from; indices start at index 0.
     * \returns the current hat position.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetNumJoystickHats
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte SDL_GetJoystickHat(SDL_Joystick joystick, int hat);

    /*
     * Get the current state of a button on a joystick.
     *
     * \param joystick an SDL_Joystick structure containing joystick information.
     * \param button the button index to get the state from; indices start at
     *               index 0.
     * \returns true if the button is pressed, false otherwise.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetNumJoystickButtons
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetJoystickButton(SDL_Joystick joystick, int button);

    /*
     * Start a rumble effect.
     *
     * Each call to this function cancels any previous rumble effect, and calling
     * it with 0 intensity stops any rumbling.
     *
     * This function requires you to process SDL events or call
     * SDL_UpdateJoysticks() to update rumble state.
     *
     * \param joystick the joystick to vibrate.
     * \param low_frequency_rumble the intensity of the low frequency (left)
     *                             rumble motor, from 0 to 0xFFFF.
     * \param high_frequency_rumble the intensity of the high frequency (right)
     *                              rumble motor, from 0 to 0xFFFF.
     * \param duration_ms the duration of the rumble effect, in milliseconds.
     * \returns true, or false if rumble isn't supported on this joystick.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RumbleJoystick(SDL_Joystick joystick, ushort low_frequency_rumble, ushort high_frequency_rumble, uint duration_ms);

    /*
     * Start a rumble effect in the joystick's triggers.
     *
     * Each call to this function cancels any previous trigger rumble effect, and
     * calling it with 0 intensity stops any rumbling.
     *
     * Note that this is rumbling of the _triggers_ and not the game controller as
     * a whole. This is currently only supported on Xbox One controllers. If you
     * want the (more common) whole-controller rumble, use SDL_RumbleJoystick()
     * instead.
     *
     * This function requires you to process SDL events or call
     * SDL_UpdateJoysticks() to update rumble state.
     *
     * \param joystick the joystick to vibrate.
     * \param left_rumble the intensity of the left trigger rumble motor, from 0
     *                    to 0xFFFF.
     * \param right_rumble the intensity of the right trigger rumble motor, from 0
     *                     to 0xFFFF.
     * \param duration_ms the duration of the rumble effect, in milliseconds.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_RumbleJoystick
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RumbleJoystickTriggers(SDL_Joystick joystick, ushort left_rumble, ushort right_rumble, uint duration_ms);

    /*
     * Update a joystick's LED color.
     *
     * An example of a joystick LED is the light on the back of a PlayStation 4's
     * DualShock 4 controller.
     *
     * For joysticks with a single color LED, the maximum of the RGB values will
     * be used as the LED brightness.
     *
     * \param joystick the joystick to update.
     * \param red the intensity of the red LED.
     * \param green the intensity of the green LED.
     * \param blue the intensity of the blue LED.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetJoystickLED(SDL_Joystick joystick, byte red, byte green, byte blue);

    /*
     * Send a joystick specific effect packet.
     *
     * \param joystick the joystick to affect.
     * \param data the data to send to the joystick.
     * \param size the size of the data to send to the joystick.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SendJoystickEffect(SDL_Joystick joystick, void* data, int size);

    /*
     * Close a joystick previously opened with SDL_OpenJoystick().
     *
     * \param joystick the joystick device to close.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_OpenJoystick
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_CloseJoystick(SDL_Joystick joystick);

    /*
     * Get the connection state of a joystick.
     *
     * \param joystick the joystick to query.
     * \returns the connection state on success or
     *          `SDL_JOYSTICK_CONNECTION_INVALID` on failure; call SDL_GetError()
     *          for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_JoystickConnectionState SDL_GetJoystickConnectionState(SDL_Joystick joystick);

    /*
     * Get the battery state of a joystick.
     *
     * You should never take a battery status as absolute truth. Batteries
     * (especially failing batteries) are delicate hardware, and the values
     * reported here are best estimates based on what that hardware reports. It's
     * not uncommon for older batteries to lose stored power much faster than it
     * reports, or completely drain when reporting it has 20 percent left, etc.
     *
     * \param joystick the joystick to query.
     * \param percent a pointer filled in with the percentage of battery life
     *                left, between 0 and 100, or NULL to ignore. This will be
     *                filled in with -1 we can't determine a value or there is no
     *                battery.
     * \returns the current battery state or `SDL_POWERSTATE_ERROR` on failure;
     *          call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PowerState SDL_GetJoystickPowerInfo(SDL_Joystick joystick, int* percent);
}
