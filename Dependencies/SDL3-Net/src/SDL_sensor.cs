// Generated from SDL3's SDL_sensor.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * The opaque structure used to identify an opened SDL sensor.
 *
 * \since This struct is available since SDL 3.2.0.
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_Sensor : System.IEquatable<SDL_Sensor>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_Sensor other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_Sensor other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_Sensor a, SDL_Sensor b) => a.Equals(b);
    public static bool operator !=(SDL_Sensor a, SDL_Sensor b) => !a.Equals(b);
}
/*
 * The different sensors defined by SDL.
 *
 * Additional sensors may be available, using platform dependent semantics.
 *
 * Here are the additional Android sensors:
 *
 * https://developer.android.com/reference/android/hardware/SensorEvent.html#values
 *
 * Accelerometer sensor notes:
 *
 * The accelerometer returns the current acceleration in SI meters per second
 * squared. This measurement includes the force of gravity, so a device at
 * rest will have an value of SDL_STANDARD_GRAVITY away from the center of the
 * earth, which is a positive Y value.
 *
 * - `values[0]`: Acceleration on the x axis
 * - `values[1]`: Acceleration on the y axis
 * - `values[2]`: Acceleration on the z axis
 *
 * For phones and tablets held in natural orientation and game controllers
 * held in front of you, the axes are defined as follows:
 *
 * - -X ... +X : left ... right
 * - -Y ... +Y : bottom ... top
 * - -Z ... +Z : farther ... closer
 *
 * The accelerometer axis data is not changed when the device is rotated.
 *
 * Gyroscope sensor notes:
 *
 * The gyroscope returns the current rate of rotation in radians per second.
 * The rotation is positive in the counter-clockwise direction. That is, an
 * observer looking from a positive location on one of the axes would see
 * positive rotation on that axis when it appeared to be rotating
 * counter-clockwise.
 *
 * - `values[0]`: Angular speed around the x axis (pitch)
 * - `values[1]`: Angular speed around the y axis (yaw)
 * - `values[2]`: Angular speed around the z axis (roll)
 *
 * For phones and tablets held in natural orientation and game controllers
 * held in front of you, the axes are defined as follows:
 *
 * - -X ... +X : left ... right
 * - -Y ... +Y : bottom ... top
 * - -Z ... +Z : farther ... closer
 *
 * The gyroscope axis data is not changed when the device is rotated.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_GetCurrentDisplayOrientation
 */
public enum SDL_SensorType
{
    SDL_SENSOR_INVALID = -1,  /* -1 */
    SDL_SENSOR_UNKNOWN = 0,
    SDL_SENSOR_ACCEL = 1,
    SDL_SENSOR_GYRO = 2,
    SDL_SENSOR_ACCEL_L = 3,
    SDL_SENSOR_GYRO_L = 4,
    SDL_SENSOR_ACCEL_R = 5,
    SDL_SENSOR_GYRO_R = 6,
    SDL_SENSOR_COUNT = 7,
}

public static unsafe partial class SDL
{
    /*
     * Get a list of currently connected sensors.
     *
     * \param count a pointer filled in with the number of sensors returned, may
     *              be NULL.
     * \returns a 0 terminated array of sensor instance IDs or NULL on failure;
     *          call SDL_GetError() for more information. This should be freed
     *          with SDL_free() when it is no longer needed.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_SensorID* SDL_GetSensors(int* count);

    /*
     * Get the implementation dependent name of a sensor.
     *
     * This can be called before any sensors are opened.
     *
     * \param instance_id the sensor instance ID.
     * \returns the sensor name, or NULL if `instance_id` is not valid.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetSensorNameForID(SDL_SensorID instance_id);

    /*
     * Get the type of a sensor.
     *
     * This can be called before any sensors are opened.
     *
     * \param instance_id the sensor instance ID.
     * \returns the SDL_SensorType, or `SDL_SENSOR_INVALID` if `instance_id` is
     *          not valid.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_SensorType SDL_GetSensorTypeForID(SDL_SensorID instance_id);

    /*
     * Get the platform dependent type of a sensor.
     *
     * This can be called before any sensors are opened.
     *
     * \param instance_id the sensor instance ID.
     * \returns the sensor platform dependent type, or -1 if `instance_id` is not
     *          valid.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetSensorNonPortableTypeForID(SDL_SensorID instance_id);

    /*
     * Open a sensor for use.
     *
     * \param instance_id the sensor instance ID.
     * \returns an SDL_Sensor object or NULL on failure; call SDL_GetError() for
     *          more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Sensor SDL_OpenSensor(SDL_SensorID instance_id);

    /*
     * Return the SDL_Sensor associated with an instance ID.
     *
     * \param instance_id the sensor instance ID.
     * \returns an SDL_Sensor object or NULL on failure; call SDL_GetError() for
     *          more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Sensor SDL_GetSensorFromID(SDL_SensorID instance_id);

    /*
     * Get the properties associated with a sensor.
     *
     * \param sensor the SDL_Sensor object.
     * \returns a valid property ID on success or 0 on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PropertiesID SDL_GetSensorProperties(SDL_Sensor sensor);

    /*
     * Get the implementation dependent name of a sensor.
     *
     * \param sensor the SDL_Sensor object.
     * \returns the sensor name or NULL on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetSensorName(SDL_Sensor sensor);

    /*
     * Get the type of a sensor.
     *
     * \param sensor the SDL_Sensor object to inspect.
     * \returns the SDL_SensorType type, or `SDL_SENSOR_INVALID` if `sensor` is
     *          NULL.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_SensorType SDL_GetSensorType(SDL_Sensor sensor);

    /*
     * Get the platform dependent type of a sensor.
     *
     * \param sensor the SDL_Sensor object to inspect.
     * \returns the sensor platform dependent type, or -1 if `sensor` is NULL.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetSensorNonPortableType(SDL_Sensor sensor);

    /*
     * Get the instance ID of a sensor.
     *
     * \param sensor the SDL_Sensor object to inspect.
     * \returns the sensor instance ID, or 0 on failure; call SDL_GetError() for
     *          more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_SensorID SDL_GetSensorID(SDL_Sensor sensor);

    /*
     * Get the current state of an opened sensor.
     *
     * The number of values and interpretation of the data is sensor dependent.
     *
     * \param sensor the SDL_Sensor object to query.
     * \param data a pointer filled with the current sensor state.
     * \param num_values the number of values to write to data.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetSensorData(SDL_Sensor sensor, float* data, int num_values);

    /*
     * Close a sensor previously opened with SDL_OpenSensor().
     *
     * \param sensor the SDL_Sensor object to close.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_CloseSensor(SDL_Sensor sensor);

    /*
     * Update the current state of the open sensors.
     *
     * This is called automatically by the event loop if sensor events are
     * enabled.
     *
     * This needs to be called from the thread that initialized the sensor
     * subsystem.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_UpdateSensors();
}
