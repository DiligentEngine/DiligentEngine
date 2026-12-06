// Generated from SDL3's SDL_haptic.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * The haptic structure used to identify an SDL haptic.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_OpenHaptic
 * \sa SDL_OpenHapticFromJoystick
 * \sa SDL_CloseHaptic
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_Haptic : System.IEquatable<SDL_Haptic>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_Haptic other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_Haptic other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_Haptic a, SDL_Haptic b) => a.Equals(b);
    public static bool operator !=(SDL_Haptic a, SDL_Haptic b) => !a.Equals(b);
}
/*
 * Structure that represents a haptic direction.
 *
 * This is the direction where the force comes from, instead of the direction
 * in which the force is exerted.
 *
 * Directions can be specified by:
 *
 * - SDL_HAPTIC_POLAR : Specified by polar coordinates.
 * - SDL_HAPTIC_CARTESIAN : Specified by cartesian coordinates.
 * - SDL_HAPTIC_SPHERICAL : Specified by spherical coordinates.
 *
 * Cardinal directions of the haptic device are relative to the positioning of
 * the device. North is considered to be away from the user.
 *
 * The following diagram represents the cardinal directions:
 *
 * ```
 *                .--.
 *                |__| .-------.
 *                |=.| |.-----.|
 *                |--| ||     ||
 *                |  | |'-----'|
 *                |__|~')_____('
 *                  [ COMPUTER ]
 *
 *
 *                    North (0,-1)
 *                        ^
 *                        |
 *                        |
 *  (-1,0)  West <----[ HAPTIC ]----> East (1,0)
 *                        |
 *                        |
 *                        v
 *                     South (0,1)
 *
 *
 *                     [ USER ]
 *                       \|||/
 *                       (o o)
 *                 ---ooO-(_)-Ooo---
 * ```
 *
 * If type is SDL_HAPTIC_POLAR, direction is encoded by hundredths of a degree
 * starting north and turning clockwise. SDL_HAPTIC_POLAR only uses the first
 * `dir` parameter. The cardinal directions would be:
 *
 * - North: 0 (0 degrees)
 * - East: 9000 (90 degrees)
 * - South: 18000 (180 degrees)
 * - West: 27000 (270 degrees)
 *
 * If type is SDL_HAPTIC_CARTESIAN, direction is encoded by three positions (X
 * axis, Y axis and Z axis (with 3 axes)). SDL_HAPTIC_CARTESIAN uses the first
 * three `dir` parameters. The cardinal directions would be:
 *
 * - North: 0,-1, 0
 * - East: 1, 0, 0
 * - South: 0, 1, 0
 * - West: -1, 0, 0
 *
 * The Z axis represents the height of the effect if supported, otherwise it's
 * unused. In cartesian encoding (1, 2) would be the same as (2, 4), you can
 * use any multiple you want, only the direction matters.
 *
 * If type is SDL_HAPTIC_SPHERICAL, direction is encoded by two rotations. The
 * first two `dir` parameters are used. The `dir` parameters are as follows
 * (all values are in hundredths of degrees):
 *
 * - Degrees from (1, 0) rotated towards (0, 1).
 * - Degrees towards (0, 0, 1) (device needs at least 3 axes).
 *
 * Example of force coming from the south with all encodings (force coming
 * from the south means the user will have to pull the stick to counteract):
 *
 * ```c
 *  SDL_HapticDirection direction;
 *
 *  // Cartesian directions
 *  direction.type = SDL_HAPTIC_CARTESIAN; // Using cartesian direction encoding.
 *  direction.dir[0] = 0; // X position
 *  direction.dir[1] = 1; // Y position
 *  // Assuming the device has 2 axes, we don't need to specify third parameter.
 *
 *  // Polar directions
 *  direction.type = SDL_HAPTIC_POLAR; // We'll be using polar direction encoding.
 *  direction.dir[0] = 18000; // Polar only uses first parameter
 *
 *  // Spherical coordinates
 *  direction.type = SDL_HAPTIC_SPHERICAL; // Spherical encoding
 *  direction.dir[0] = 9000; // Since we only have two axes we don't need more parameters.
 * ```
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_HAPTIC_POLAR
 * \sa SDL_HAPTIC_CARTESIAN
 * \sa SDL_HAPTIC_SPHERICAL
 * \sa SDL_HAPTIC_STEERING_AXIS
 * \sa SDL_HapticEffect
 * \sa SDL_GetNumHapticAxes
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_HapticDirection
{
    public SDL_HapticDirectionType type;
    public fixed int dir[3];
}
/*
 * A structure containing a template for a Constant effect.
 *
 * This struct is exclusively for the SDL_HAPTIC_CONSTANT effect.
 *
 * A constant effect applies a constant force in the specified direction to
 * the joystick.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_HAPTIC_CONSTANT
 * \sa SDL_HapticEffect
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_HapticConstant
{
    public SDL_HapticEffectType type;
    public SDL_HapticDirection direction;
    public uint length;
    public ushort delay;
    public ushort button;
    public ushort interval;
    public short level;
    public ushort attack_length;
    public ushort attack_level;
    public ushort fade_length;
    public ushort fade_level;
}
/*
 * A structure containing a template for a Periodic effect.
 *
 * The struct handles the following effects:
 *
 * - SDL_HAPTIC_SINE
 * - SDL_HAPTIC_SQUARE
 * - SDL_HAPTIC_TRIANGLE
 * - SDL_HAPTIC_SAWTOOTHUP
 * - SDL_HAPTIC_SAWTOOTHDOWN
 *
 * A periodic effect consists in a wave-shaped effect that repeats itself over
 * time. The type determines the shape of the wave and the parameters
 * determine the dimensions of the wave.
 *
 * Phase is given by hundredth of a degree meaning that giving the phase a
 * value of 9000 will displace it 25% of its period. Here are sample values:
 *
 * - 0: No phase displacement.
 * - 9000: Displaced 25% of its period.
 * - 18000: Displaced 50% of its period.
 * - 27000: Displaced 75% of its period.
 * - 36000: Displaced 100% of its period, same as 0, but 0 is preferred.
 *
 * Examples:
 *
 * ```
 *   SDL_HAPTIC_SINE
 *     __      __      __      __
 *    /  \    /  \    /  \    /
 *   /    \__/    \__/    \__/
 *
 *   SDL_HAPTIC_SQUARE
 *    __    __    __    __    __
 *   |  |  |  |  |  |  |  |  |  |
 *   |  |__|  |__|  |__|  |__|  |
 *
 *   SDL_HAPTIC_TRIANGLE
 *     /\    /\    /\    /\    /\
 *    /  \  /  \  /  \  /  \  /
 *   /    \/    \/    \/    \/
 *
 *   SDL_HAPTIC_SAWTOOTHUP
 *     /|  /|  /|  /|  /|  /|  /|
 *    / | / | / | / | / | / | / |
 *   /  |/  |/  |/  |/  |/  |/  |
 *
 *   SDL_HAPTIC_SAWTOOTHDOWN
 *   \  |\  |\  |\  |\  |\  |\  |
 *    \ | \ | \ | \ | \ | \ | \ |
 *     \|  \|  \|  \|  \|  \|  \|
 * ```
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_HAPTIC_SINE
 * \sa SDL_HAPTIC_SQUARE
 * \sa SDL_HAPTIC_TRIANGLE
 * \sa SDL_HAPTIC_SAWTOOTHUP
 * \sa SDL_HAPTIC_SAWTOOTHDOWN
 * \sa SDL_HapticEffect
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_HapticPeriodic
{
    public SDL_HapticEffectType type;
    public SDL_HapticDirection direction;
    public uint length;
    public ushort delay;
    public ushort button;
    public ushort interval;
    public ushort period;
    public short magnitude;
    public short offset;
    public ushort phase;
    public ushort attack_length;
    public ushort attack_level;
    public ushort fade_length;
    public ushort fade_level;
}
/*
 * A structure containing a template for a Condition effect.
 *
 * The struct handles the following effects:
 *
 * - SDL_HAPTIC_SPRING: Effect based on axes position.
 * - SDL_HAPTIC_DAMPER: Effect based on axes velocity.
 * - SDL_HAPTIC_INERTIA: Effect based on axes acceleration.
 * - SDL_HAPTIC_FRICTION: Effect based on axes movement.
 *
 * Direction is handled by condition internals instead of a direction member.
 * The condition effect specific members have three parameters. The first
 * refers to the X axis, the second refers to the Y axis and the third refers
 * to the Z axis. The right terms refer to the positive side of the axis and
 * the left terms refer to the negative side of the axis. Please refer to the
 * SDL_HapticDirection diagram for which side is positive and which is
 * negative.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_HapticDirection
 * \sa SDL_HAPTIC_SPRING
 * \sa SDL_HAPTIC_DAMPER
 * \sa SDL_HAPTIC_INERTIA
 * \sa SDL_HAPTIC_FRICTION
 * \sa SDL_HapticEffect
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_HapticCondition
{
    public SDL_HapticEffectType type;
    public SDL_HapticDirection direction;
    public uint length;
    public ushort delay;
    public ushort button;
    public ushort interval;
    public fixed ushort right_sat[3];
    public fixed ushort left_sat[3];
    public fixed short right_coeff[3];
    public fixed short left_coeff[3];
    public fixed ushort deadband[3];
    public fixed short center[3];
}
/*
 * A structure containing a template for a Ramp effect.
 *
 * This struct is exclusively for the SDL_HAPTIC_RAMP effect.
 *
 * The ramp effect starts at start strength and ends at end strength. It
 * augments in linear fashion. If you use attack and fade with a ramp the
 * effects get added to the ramp effect making the effect become quadratic
 * instead of linear.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_HAPTIC_RAMP
 * \sa SDL_HapticEffect
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_HapticRamp
{
    public SDL_HapticEffectType type;
    public SDL_HapticDirection direction;
    public uint length;
    public ushort delay;
    public ushort button;
    public ushort interval;
    public short start;
    public short end;
    public ushort attack_length;
    public ushort attack_level;
    public ushort fade_length;
    public ushort fade_level;
}
/*
 * A structure containing a template for a Left/Right effect.
 *
 * This struct is exclusively for the SDL_HAPTIC_LEFTRIGHT effect.
 *
 * The Left/Right effect is used to explicitly control the large and small
 * motors, commonly found in modern game controllers. The small (right) motor
 * is high frequency, and the large (left) motor is low frequency.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_HAPTIC_LEFTRIGHT
 * \sa SDL_HapticEffect
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_HapticLeftRight
{
    public SDL_HapticEffectType type;
    public uint length;
    public ushort large_magnitude;
    public ushort small_magnitude;
}
/*
 * A structure containing a template for the SDL_HAPTIC_CUSTOM effect.
 *
 * This struct is exclusively for the SDL_HAPTIC_CUSTOM effect.
 *
 * A custom force feedback effect is much like a periodic effect, where the
 * application can define its exact shape. You will have to allocate the data
 * yourself. Data should consist of channels * samples Uint16 samples.
 *
 * If channels is one, the effect is rotated using the defined direction.
 * Otherwise it uses the samples in data for the different axes.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_HAPTIC_CUSTOM
 * \sa SDL_HapticEffect
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_HapticCustom
{
    public SDL_HapticEffectType type;
    public SDL_HapticDirection direction;
    public uint length;
    public ushort delay;
    public ushort button;
    public ushort interval;
    public byte channels;
    public ushort period;
    public ushort samples;
    public ushort* data;
    public ushort attack_length;
    public ushort attack_level;
    public ushort fade_length;
    public ushort fade_level;
}
/*
 * The generic template for any haptic effect.
 *
 * All values max at 32767 (0x7FFF). Signed values also can be negative. Time
 * values unless specified otherwise are in milliseconds.
 *
 * You can also pass SDL_HAPTIC_INFINITY to length instead of a 0-32767 value.
 * Neither delay, interval, attack_length nor fade_length support
 * SDL_HAPTIC_INFINITY. Fade will also not be used since effect never ends.
 *
 * Additionally, the SDL_HAPTIC_RAMP effect does not support a duration of
 * SDL_HAPTIC_INFINITY.
 *
 * Button triggers may not be supported on all devices, it is advised to not
 * use them if possible. Buttons start at index 1 instead of index 0 like the
 * joystick.
 *
 * If both attack_length and fade_level are 0, the envelope is not used,
 * otherwise both values are used.
 *
 * Common parts:
 *
 * ```c
 *  // Replay - All effects have this
 *  Uint32 length;        // Duration of effect (ms).
 *  Uint16 delay;         // Delay before starting effect.
 *
 *  // Trigger - All effects have this
 *  Uint16 button;        // Button that triggers effect.
 *  Uint16 interval;      // How soon before effect can be triggered again.
 *
 *  // Envelope - All effects except condition effects have this
 *  Uint16 attack_length; // Duration of the attack (ms).
 *  Uint16 attack_level;  // Level at the start of the attack.
 *  Uint16 fade_length;   // Duration of the fade out (ms).
 *  Uint16 fade_level;    // Level at the end of the fade.
 * ```
 *
 * Here we have an example of a constant effect evolution in time:
 *
 * ```
 *  Strength
 *  ^
 *  |
 *  |    effect level -->  _________________
 *  |                     /                 \
 *  |                    /                   \
 *  |                   /                     \
 *  |                  /                       \
 *  | attack_level --> |                        \
 *  |                  |                        |  <---  fade_level
 *  |
 *  +--------------------------------------------------> Time
 *                     [--]                 [---]
 *                     attack_length        fade_length
 *
 *  [------------------][-----------------------]
 *  delay               length
 * ```
 *
 * Note either the attack_level or the fade_level may be above the actual
 * effect level.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_HapticConstant
 * \sa SDL_HapticPeriodic
 * \sa SDL_HapticCondition
 * \sa SDL_HapticRamp
 * \sa SDL_HapticLeftRight
 * \sa SDL_HapticCustom
 */
[StructLayout(LayoutKind.Explicit)]
public unsafe struct SDL_HapticEffect
{
    [FieldOffset(0)] public SDL_HapticEffectType type;
    [FieldOffset(0)] public SDL_HapticConstant constant;
    [FieldOffset(0)] public SDL_HapticPeriodic periodic;
    [FieldOffset(0)] public SDL_HapticCondition condition;
    [FieldOffset(0)] public SDL_HapticRamp ramp;
    [FieldOffset(0)] public SDL_HapticLeftRight leftright;
    [FieldOffset(0)] public SDL_HapticCustom custom;
}

public static unsafe partial class SDL
{
    public const uint SDL_HAPTIC_INFINITY = 4294967295;  /* 4294967295U */

    public const uint SDL_HAPTIC_CONSTANT = 1;  /* (1u<<0) */

    public const uint SDL_HAPTIC_SINE = 2;  /* (1u<<1) */

    public const uint SDL_HAPTIC_SQUARE = 4;  /* (1u<<2) */

    public const uint SDL_HAPTIC_TRIANGLE = 8;  /* (1u<<3) */

    public const uint SDL_HAPTIC_SAWTOOTHUP = 16;  /* (1u<<4) */

    public const uint SDL_HAPTIC_SAWTOOTHDOWN = 32;  /* (1u<<5) */

    public const uint SDL_HAPTIC_RAMP = 64;  /* (1u<<6) */

    public const uint SDL_HAPTIC_SPRING = 128;  /* (1u<<7) */

    public const uint SDL_HAPTIC_DAMPER = 256;  /* (1u<<8) */

    public const uint SDL_HAPTIC_INERTIA = 512;  /* (1u<<9) */

    public const uint SDL_HAPTIC_FRICTION = 1024;  /* (1u<<10) */

    public const uint SDL_HAPTIC_LEFTRIGHT = 2048;  /* (1u<<11) */

    public const uint SDL_HAPTIC_RESERVED1 = 4096;  /* (1u<<12) */

    public const uint SDL_HAPTIC_RESERVED2 = 8192;  /* (1u<<13) */

    public const uint SDL_HAPTIC_RESERVED3 = 16384;  /* (1u<<14) */

    public const uint SDL_HAPTIC_CUSTOM = 32768;  /* (1u<<15) */

    public const uint SDL_HAPTIC_GAIN = 65536;  /* (1u<<16) */

    public const uint SDL_HAPTIC_AUTOCENTER = 131072;  /* (1u<<17) */

    public const uint SDL_HAPTIC_STATUS = 262144;  /* (1u<<18) */

    public const uint SDL_HAPTIC_PAUSE = 524288;  /* (1u<<19) */

    public const int SDL_HAPTIC_POLAR = 0;  /* 0 */

    public const int SDL_HAPTIC_CARTESIAN = 1;  /* 1 */

    public const int SDL_HAPTIC_SPHERICAL = 2;  /* 2 */

    public const int SDL_HAPTIC_STEERING_AXIS = 3;  /* 3 */

    /*
     * Get a list of currently connected haptic devices.
     *
     * \param count a pointer filled in with the number of haptic devices
     *              returned, may be NULL.
     * \returns a 0 terminated array of haptic device instance IDs or NULL on
     *          failure; call SDL_GetError() for more information. This should be
     *          freed with SDL_free() when it is no longer needed.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_OpenHaptic
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_HapticID* SDL_GetHaptics(int* count);

    /*
     * Get the implementation dependent name of a haptic device.
     *
     * This can be called before any haptic devices are opened.
     *
     * \param instance_id the haptic device instance ID.
     * \returns the name of the selected haptic device. If no name can be found,
     *          this function returns NULL; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetHapticName
     * \sa SDL_OpenHaptic
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetHapticNameForID(SDL_HapticID instance_id);

    /*
     * Open a haptic device for use.
     *
     * The index passed as an argument refers to the N'th haptic device on this
     * system.
     *
     * When opening a haptic device, its gain will be set to maximum and
     * autocenter will be disabled. To modify these values use SDL_SetHapticGain()
     * and SDL_SetHapticAutocenter().
     *
     * \param instance_id the haptic device instance ID.
     * \returns the device identifier or NULL on failure; call SDL_GetError() for
     *          more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CloseHaptic
     * \sa SDL_GetHaptics
     * \sa SDL_OpenHapticFromJoystick
     * \sa SDL_OpenHapticFromMouse
     * \sa SDL_SetHapticAutocenter
     * \sa SDL_SetHapticGain
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Haptic SDL_OpenHaptic(SDL_HapticID instance_id);

    /*
     * Get the SDL_Haptic associated with an instance ID, if it has been opened.
     *
     * \param instance_id the instance ID to get the SDL_Haptic for.
     * \returns an SDL_Haptic on success or NULL on failure or if it hasn't been
     *          opened yet; call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Haptic SDL_GetHapticFromID(SDL_HapticID instance_id);

    /*
     * Get the instance ID of an opened haptic device.
     *
     * \param haptic the SDL_Haptic device to query.
     * \returns the instance ID of the specified haptic device on success or 0 on
     *          failure; call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_HapticID SDL_GetHapticID(SDL_Haptic haptic);

    /*
     * Get the implementation dependent name of a haptic device.
     *
     * \param haptic the SDL_Haptic obtained from SDL_OpenJoystick().
     * \returns the name of the selected haptic device. If no name can be found,
     *          this function returns NULL; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetHapticNameForID
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetHapticName(SDL_Haptic haptic);

    /*
     * Query whether or not the current mouse has haptic capabilities.
     *
     * \returns true if the mouse is haptic or false if it isn't.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_OpenHapticFromMouse
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_IsMouseHaptic();

    /*
     * Try to open a haptic device from the current mouse.
     *
     * \returns the haptic device identifier or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CloseHaptic
     * \sa SDL_IsMouseHaptic
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Haptic SDL_OpenHapticFromMouse();

    /*
     * Query if a joystick has haptic features.
     *
     * \param joystick the SDL_Joystick to test for haptic capabilities.
     * \returns true if the joystick is haptic or false if it isn't.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_OpenHapticFromJoystick
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_IsJoystickHaptic(SDL_Joystick joystick);

    /*
     * Open a haptic device for use from a joystick device.
     *
     * You must still close the haptic device separately. It will not be closed
     * with the joystick.
     *
     * When opened from a joystick you should first close the haptic device before
     * closing the joystick device. If not, on some implementations the haptic
     * device will also get unallocated and you'll be unable to use force feedback
     * on that device.
     *
     * \param joystick the SDL_Joystick to create a haptic device from.
     * \returns a valid haptic device identifier on success or NULL on failure;
     *          call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CloseHaptic
     * \sa SDL_IsJoystickHaptic
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Haptic SDL_OpenHapticFromJoystick(SDL_Joystick joystick);

    /*
     * Close a haptic device previously opened with SDL_OpenHaptic().
     *
     * \param haptic the SDL_Haptic device to close.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_OpenHaptic
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_CloseHaptic(SDL_Haptic haptic);

    /*
     * Get the number of effects a haptic device can store.
     *
     * On some platforms this isn't fully supported, and therefore is an
     * approximation. Always check to see if your created effect was actually
     * created and do not rely solely on SDL_GetMaxHapticEffects().
     *
     * \param haptic the SDL_Haptic device to query.
     * \returns the number of effects the haptic device can store or a negative
     *          error code on failure; call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetMaxHapticEffectsPlaying
     * \sa SDL_GetHapticFeatures
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetMaxHapticEffects(SDL_Haptic haptic);

    /*
     * Get the number of effects a haptic device can play at the same time.
     *
     * This is not supported on all platforms, but will always return a value.
     *
     * \param haptic the SDL_Haptic device to query maximum playing effects.
     * \returns the number of effects the haptic device can play at the same time
     *          or -1 on failure; call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetMaxHapticEffects
     * \sa SDL_GetHapticFeatures
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetMaxHapticEffectsPlaying(SDL_Haptic haptic);

    /*
     * Get the haptic device's supported features in bitwise manner.
     *
     * \param haptic the SDL_Haptic device to query.
     * \returns a list of supported haptic features in bitwise manner (OR'd), or 0
     *          on failure; call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HapticEffectSupported
     * \sa SDL_GetMaxHapticEffects
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial uint SDL_GetHapticFeatures(SDL_Haptic haptic);

    /*
     * Get the number of haptic axes the device has.
     *
     * The number of haptic axes might be useful if working with the
     * SDL_HapticDirection effect.
     *
     * \param haptic the SDL_Haptic device to query.
     * \returns the number of axes on success or -1 on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetNumHapticAxes(SDL_Haptic haptic);

    /*
     * Check to see if an effect is supported by a haptic device.
     *
     * \param haptic the SDL_Haptic device to query.
     * \param effect the desired effect to query.
     * \returns true if the effect is supported or false if it isn't.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateHapticEffect
     * \sa SDL_GetHapticFeatures
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HapticEffectSupported(SDL_Haptic haptic, SDL_HapticEffect* effect);

    /*
     * Create a new haptic effect on a specified device.
     *
     * \param haptic an SDL_Haptic device to create the effect on.
     * \param effect an SDL_HapticEffect structure containing the properties of
     *               the effect to create.
     * \returns the ID of the effect on success or -1 on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_DestroyHapticEffect
     * \sa SDL_RunHapticEffect
     * \sa SDL_UpdateHapticEffect
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_HapticEffectID SDL_CreateHapticEffect(SDL_Haptic haptic, SDL_HapticEffect* effect);

    /*
     * Update the properties of an effect.
     *
     * Can be used dynamically, although behavior when dynamically changing
     * direction may be strange. Specifically the effect may re-upload itself and
     * start playing from the start. You also cannot change the type either when
     * running SDL_UpdateHapticEffect().
     *
     * \param haptic the SDL_Haptic device that has the effect.
     * \param effect the identifier of the effect to update.
     * \param data an SDL_HapticEffect structure containing the new effect
     *             properties to use.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateHapticEffect
     * \sa SDL_RunHapticEffect
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_UpdateHapticEffect(SDL_Haptic haptic, SDL_HapticEffectID effect, SDL_HapticEffect* data);

    /*
     * Run the haptic effect on its associated haptic device.
     *
     * To repeat the effect over and over indefinitely, set `iterations` to
     * `SDL_HAPTIC_INFINITY`. (Repeats the envelope - attack and fade.) To make
     * one instance of the effect last indefinitely (so the effect does not fade),
     * set the effect's `length` in its structure/union to `SDL_HAPTIC_INFINITY`
     * instead.
     *
     * \param haptic the SDL_Haptic device to run the effect on.
     * \param effect the ID of the haptic effect to run.
     * \param iterations the number of iterations to run the effect; use
     *                   `SDL_HAPTIC_INFINITY` to repeat forever.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetHapticEffectStatus
     * \sa SDL_StopHapticEffect
     * \sa SDL_StopHapticEffects
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RunHapticEffect(SDL_Haptic haptic, SDL_HapticEffectID effect, uint iterations);

    /*
     * Stop the haptic effect on its associated haptic device.
     *
     * \param haptic the SDL_Haptic device to stop the effect on.
     * \param effect the ID of the haptic effect to stop.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_RunHapticEffect
     * \sa SDL_StopHapticEffects
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_StopHapticEffect(SDL_Haptic haptic, SDL_HapticEffectID effect);

    /*
     * Destroy a haptic effect on the device.
     *
     * This will stop the effect if it's running. Effects are automatically
     * destroyed when the device is closed.
     *
     * \param haptic the SDL_Haptic device to destroy the effect on.
     * \param effect the ID of the haptic effect to destroy.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateHapticEffect
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DestroyHapticEffect(SDL_Haptic haptic, SDL_HapticEffectID effect);

    /*
     * Get the status of the current effect on the specified haptic device.
     *
     * Device must support the SDL_HAPTIC_STATUS feature.
     *
     * \param haptic the SDL_Haptic device to query for the effect status on.
     * \param effect the ID of the haptic effect to query its status.
     * \returns true if it is playing, false if it isn't playing or haptic status
     *          isn't supported.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetHapticFeatures
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetHapticEffectStatus(SDL_Haptic haptic, SDL_HapticEffectID effect);

    /*
     * Set the global gain of the specified haptic device.
     *
     * Device must support the SDL_HAPTIC_GAIN feature.
     *
     * The user may specify the maximum gain by setting the environment variable
     * `SDL_HAPTIC_GAIN_MAX` which should be between 0 and 100. All calls to
     * SDL_SetHapticGain() will scale linearly using `SDL_HAPTIC_GAIN_MAX` as the
     * maximum.
     *
     * \param haptic the SDL_Haptic device to set the gain on.
     * \param gain value to set the gain to, should be between 0 and 100 (0 -
     *             100).
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetHapticFeatures
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetHapticGain(SDL_Haptic haptic, int gain);

    /*
     * Set the global autocenter of the device.
     *
     * Autocenter should be between 0 and 100. Setting it to 0 will disable
     * autocentering.
     *
     * Device must support the SDL_HAPTIC_AUTOCENTER feature.
     *
     * \param haptic the SDL_Haptic device to set autocentering on.
     * \param autocenter value to set autocenter to (0-100).
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetHapticFeatures
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetHapticAutocenter(SDL_Haptic haptic, int autocenter);

    /*
     * Pause a haptic device.
     *
     * Device must support the `SDL_HAPTIC_PAUSE` feature. Call SDL_ResumeHaptic()
     * to resume playback.
     *
     * Do not modify the effects nor add new ones while the device is paused. That
     * can cause all sorts of weird errors.
     *
     * \param haptic the SDL_Haptic device to pause.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_ResumeHaptic
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_PauseHaptic(SDL_Haptic haptic);

    /*
     * Resume a haptic device.
     *
     * Call to unpause after SDL_PauseHaptic().
     *
     * \param haptic the SDL_Haptic device to unpause.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PauseHaptic
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_ResumeHaptic(SDL_Haptic haptic);

    /*
     * Stop all the currently playing effects on a haptic device.
     *
     * \param haptic the SDL_Haptic device to stop.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_RunHapticEffect
     * \sa SDL_StopHapticEffects
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_StopHapticEffects(SDL_Haptic haptic);

    /*
     * Check whether rumble is supported on a haptic device.
     *
     * \param haptic haptic device to check for rumble support.
     * \returns true if the effect is supported or false if it isn't.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_InitHapticRumble
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HapticRumbleSupported(SDL_Haptic haptic);

    /*
     * Initialize a haptic device for simple rumble playback.
     *
     * \param haptic the haptic device to initialize for simple rumble playback.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PlayHapticRumble
     * \sa SDL_StopHapticRumble
     * \sa SDL_HapticRumbleSupported
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_InitHapticRumble(SDL_Haptic haptic);

    /*
     * Run a simple rumble effect on a haptic device.
     *
     * \param haptic the haptic device to play the rumble effect on.
     * \param strength strength of the rumble to play as a 0-1 float value.
     * \param length length of the rumble to play in milliseconds.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_InitHapticRumble
     * \sa SDL_StopHapticRumble
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_PlayHapticRumble(SDL_Haptic haptic, float strength, uint length);

    /*
     * Stop the simple rumble on a haptic device.
     *
     * \param haptic the haptic device to stop the rumble effect on.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PlayHapticRumble
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_StopHapticRumble(SDL_Haptic haptic);
}
