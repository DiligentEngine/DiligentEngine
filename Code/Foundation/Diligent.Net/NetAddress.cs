using System;
using System.Net;
using System.Net.Sockets;

namespace Diligent.Net;

/// Packing and resolving for IPv4 datagram endpoints.
///
/// An endpoint's value is (ip &lt;&lt; 16) | port in HOST order. IPv4 only, which is what the
/// reliable transport's connection keying assumes.
public static class NetAddress
{
    public static DatagramEndpoint MakeEndpoint(uint ip, ushort port) =>
        new DatagramEndpoint(((ulong)ip << 16) | port);

    public static uint EndpointIp(DatagramEndpoint endpoint) => (uint)(endpoint.Value >> 16);

    public static ushort EndpointPort(DatagramEndpoint endpoint) =>
        (ushort)(endpoint.Value & 0xFFFF);

    /// Host order, so the octets read left to right the way the dotted quad does.
    public static uint PackIPv4(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        Span<byte> octets = stackalloc byte[4];
        if (!address.TryWriteBytes(octets, out int written) || (written != 4))
        {
            return 0;
        }

        return ((uint)octets[0] << 24) | ((uint)octets[1] << 16) | ((uint)octets[2] << 8)
            | octets[3];
    }

    public static IPAddress UnpackIPv4(uint ip) =>
        new IPAddress(new byte[] { (byte)(ip >> 24), (byte)(ip >> 16), (byte)(ip >> 8), (byte)ip });

    /// A strict dotted quad, the way inet_pton reads one: four decimal octets, one dot between
    /// each, and nothing else.
    ///
    /// Read HERE rather than by the platform, so what counts as a literal cannot drift between an
    /// inet_pton that takes shortened forms and one that does not. IPAddress.TryParse accepts
    /// several of those shortened forms, which is exactly why it is not used.
    public static bool ParseIPv4(ReadOnlySpan<char> text, out uint outIp)
    {
        outIp = 0;

        uint packed = 0;
        int index = 0;
        for (int part = 0; part < 4; part++)
        {
            int digits = 0;
            uint octet = 0;
            while ((index < text.Length) && char.IsAsciiDigit(text[index]))
            {
                octet = (octet * 10) + (uint)(text[index] - '0');
                digits++;
                if ((octet > 255) || (digits > 3))
                {
                    return false;
                }

                index++;
            }

            if (digits == 0)
            {
                return false;
            }

            packed = (packed << 8) | octet;
            if (part == 3)
            {
                break;
            }

            // Every octet but the last is followed by exactly one dot.
            if ((index >= text.Length) || (text[index] != '.'))
            {
                return false;
            }

            index++;
        }

        // A trailing anything, a fifth octet included, is not a dotted quad.
        if (index != text.Length)
        {
            return false;
        }

        outIp = packed;
        return true;
    }

    /// The address for a host, which may be a dotted quad or a name.
    ///
    /// A NAME BLOCKS for the lookup, so this belongs at a connect edge and not in a frame. False
    /// when the host does not resolve to an IPv4 address.
    public static bool ResolveHostIPv4(string host, out uint outIp)
    {
        outIp = 0;

        // Windows resolves an EMPTY name to the local host where Linux calls it unknown, so the
        // refusal has to be ours.
        if (string.IsNullOrEmpty(host))
        {
            return false;
        }

        // A literal never touches the resolver, so it answers with no network reachable.
        if (ParseIPv4(host, out outIp))
        {
            return true;
        }

        // The Beef needed Socket.Init() here to start Winsock before a resolver call, and copied
        // the host into a NUL terminated string because corlib handed a view's pointer straight to
        // getaddrinfo. Neither has a counterpart: the runtime starts the stack itself, and a C#
        // string carries its own length.
        try
        {
            IPAddress[] addresses = Dns.GetHostAddresses(host, AddressFamily.InterNetwork);
            if (addresses.Length == 0)
            {
                return false;
            }

            outIp = PackIPv4(addresses[0]);
            return true;
        }
        catch (SocketException)
        {
            // A name that does not resolve, which is an answer and not a fault.
            return false;
        }
        catch (ArgumentException)
        {
            // A name the resolver will not even consider.
            return false;
        }
    }

    /// The endpoint for a host and port, or an invalid one when the host does not resolve.
    public static DatagramEndpoint ResolveEndpoint(string host, ushort port) =>
        ResolveHostIPv4(host, out uint ip) ? MakeEndpoint(ip, port) : default;

    /// The IPv4 address socket is bound to, packed as PackIPv4 packs it; nought (any) when it is
    /// bound to every interface, not bound, or the query fails.
    ///
    /// The Beef declared `getsockname` as a raw extern, because its corlib socket could bind port
    /// zero but never reported back what the operating system chose. MEASURED here: .NET's
    /// LocalEndPoint reports both the address and the chosen port, so the syscall is not needed.
    public static uint BoundIp(Socket socket)
    {
        ArgumentNullException.ThrowIfNull(socket);

        return (socket.IsBound && (socket.LocalEndPoint is IPEndPoint endpoint))
            ? PackIPv4(endpoint.Address)
            : 0;
    }

    /// The port socket is bound to, or nought when it is not bound or the query fails.
    public static ushort BoundPort(Socket socket)
    {
        ArgumentNullException.ThrowIfNull(socket);

        return (socket.IsBound && (socket.LocalEndPoint is IPEndPoint endpoint))
            ? (ushort)endpoint.Port
            : (ushort)0;
    }
}
