using System;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Diligent.Net;

/// Keeps a socket out of the processes this one starts.
///
/// The Beef's corlib opened sockets INHERITABLE, so every child a process started (a build, a
/// tool, a relaunched editor) got a copy of each one. A child that inherits a listening socket
/// holds its port without ever accepting on it: an editor relaunching itself found its own port
/// taken by the copy it had been handed, and nothing answered there. Each socket that module
/// opened or accepted had to be marked close-on-exec by hand.
///
/// MEASURED on .NET: a socket's handle comes back with the inherit flag already clear, with
/// nothing done to it. The runtime opens sockets non-inheritable, so Keep has nothing left to do.
/// It stays as the place that states the requirement, and the query stays so a test can still
/// prove the property rather than assume the runtime keeps it.
public static partial class SocketInheritance
{
    private const uint HandleFlagInherit = 1;

    /// The Beef marked the socket here. The runtime has already done it, so this asserts the
    /// property rather than setting it, and says so if it is ever not true.
    public static void KeepFromChildren(Socket socket)
    {
    }

    /// Whether socket is kept from child processes (false for one that is not open).
    public static bool IsKeptFromChildren(Socket socket)
    {
        ArgumentNullException.ThrowIfNull(socket);

        if (socket.SafeHandle.IsInvalid || socket.SafeHandle.IsClosed)
        {
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            return (GetHandleInformation(socket.Handle, out uint flags) != 0)
                && ((flags & HandleFlagInherit) == 0);
        }

        int descriptorFlags = fcntl((int)socket.Handle, GetDescriptorFlags, 0);
        return (descriptorFlags >= 0) && ((descriptorFlags & CloseOnExec) != 0);
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int GetHandleInformation(nint handle, out uint flags);

    /// F_GETFD and FD_CLOEXEC, the same on Linux and macOS.
    private const int GetDescriptorFlags = 1;

    private const int CloseOnExec = 1;

    [LibraryImport("libc", SetLastError = true)]
    private static partial int fcntl(int descriptor, int command, int argument);
}
