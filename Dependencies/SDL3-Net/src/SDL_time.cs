// Generated from SDL3's SDL_time.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * The preferred date format of the current system locale.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_GetDateTimeLocalePreferences
 */
public enum SDL_DateFormat
{
    SDL_DATE_FORMAT_YYYYMMDD = 0,  /* 0 */
    SDL_DATE_FORMAT_DDMMYYYY = 1,  /* 1 */
    SDL_DATE_FORMAT_MMDDYYYY = 2,  /* 2 */
}
/*
 * The preferred time format of the current system locale.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_GetDateTimeLocalePreferences
 */
public enum SDL_TimeFormat
{
    SDL_TIME_FORMAT_24HR = 0,  /* 0 */
    SDL_TIME_FORMAT_12HR = 1,  /* 1 */
}
/*
 * A structure holding a calendar date and time broken down into its
 * components.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_DateTime
{
    public int year;
    public int month;
    public int day;
    public int hour;
    public int minute;
    public int second;
    public int nanosecond;
    public int day_of_week;
    public int utc_offset;
}

public static unsafe partial class SDL
{
    /*
     * Gets the current preferred date and time format for the system locale.
     *
     * This might be a "slow" call that has to query the operating system. It's
     * best to ask for this once and save the results. However, the preferred
     * formats can change, usually because the user has changed a system
     * preference outside of your program.
     *
     * \param dateFormat a pointer to the SDL_DateFormat to hold the returned date
     *                   format, may be NULL.
     * \param timeFormat a pointer to the SDL_TimeFormat to hold the returned time
     *                   format, may be NULL.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetDateTimeLocalePreferences(SDL_DateFormat* dateFormat, SDL_TimeFormat* timeFormat);

    /*
     * Gets the current value of the system realtime clock in nanoseconds since
     * Jan 1, 1970 in Universal Coordinated Time (UTC).
     *
     * \param ticks the SDL_Time to hold the returned tick count.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetCurrentTime(long* ticks);

    /*
     * Converts an SDL_Time in nanoseconds since the epoch to a calendar time in
     * the SDL_DateTime format.
     *
     * \param ticks the SDL_Time to be converted.
     * \param dt the resulting SDL_DateTime.
     * \param localTime the resulting SDL_DateTime will be expressed in local time
     *                  if true, otherwise it will be in Universal Coordinated
     *                  Time (UTC).
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_TimeToDateTime(long ticks, SDL_DateTime* dt, [MarshalAs(UnmanagedType.U1)] bool localTime);

    /*
     * Converts a calendar time to an SDL_Time in nanoseconds since the epoch.
     *
     * This function ignores the day_of_week member of the SDL_DateTime struct, so
     * it may remain unset.
     *
     * \param dt the source SDL_DateTime.
     * \param ticks the resulting SDL_Time.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_DateTimeToTime(SDL_DateTime* dt, long* ticks);

    /*
     * Converts an SDL time into a Windows FILETIME (100-nanosecond intervals
     * since January 1, 1601).
     *
     * This function fills in the two 32-bit values of the FILETIME structure.
     *
     * \param ticks the time to convert.
     * \param dwLowDateTime a pointer filled in with the low portion of the
     *                      Windows FILETIME value.
     * \param dwHighDateTime a pointer filled in with the high portion of the
     *                       Windows FILETIME value.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_TimeToWindows(long ticks, uint* dwLowDateTime, uint* dwHighDateTime);

    /*
     * Converts a Windows FILETIME (100-nanosecond intervals since January 1,
     * 1601) to an SDL time.
     *
     * This function takes the two 32-bit values of the FILETIME structure as
     * parameters.
     *
     * \param dwLowDateTime the low portion of the Windows FILETIME value.
     * \param dwHighDateTime the high portion of the Windows FILETIME value.
     * \returns the converted SDL time.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial long SDL_TimeFromWindows(uint dwLowDateTime, uint dwHighDateTime);

    /*
     * Get the number of days in a month for a given year.
     *
     * \param year the year.
     * \param month the month [1-12].
     * \returns the number of days in the requested month or -1 on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetDaysInMonth(int year, int month);

    /*
     * Get the day of year for a calendar date.
     *
     * \param year the year component of the date.
     * \param month the month component of the date.
     * \param day the day component of the date.
     * \returns the day of year [0-365] if the date is valid or -1 on failure;
     *          call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetDayOfYear(int year, int month, int day);

    /*
     * Get the day of week for a calendar date.
     *
     * \param year the year component of the date.
     * \param month the month component of the date.
     * \param day the day component of the date.
     * \returns a value between 0 and 6 (0 being Sunday) if the date is valid or
     *          -1 on failure; call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetDayOfWeek(int year, int month, int day);
}
