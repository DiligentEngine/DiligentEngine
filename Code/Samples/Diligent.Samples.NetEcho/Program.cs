using System;
using System.Text;
using Diligent.Net;

namespace Diligent.Samples.NetEcho;

/// The network stack end to end, with no graphics anywhere: a reliable server and client over
/// REAL localhost sockets exchange a few lines, the server echoing each one back.
///
/// Real sockets rather than the loopback link on purpose. The loopback exercises the protocol;
/// this exercises the protocol ON the operating system's datagrams, which is where fragmenting,
/// reordering and the bind itself actually live.
public static class Program
{
    private const int LineCount = 3;

    public static int Main(string[] args)
    {
        // Port nought, so the system picks one.
        using UdpSocket serverSocket = new UdpSocket(0);
        using UdpSocket clientSocket = new UdpSocket(0);
        if (!serverSocket.IsOpen || !clientSocket.IsOpen)
        {
            Console.Error.WriteLine("NetEcho: the UDP sockets could not be opened");
            return 1;
        }

        Console.WriteLine(
            $"NetEcho: server on :{serverSocket.BoundPort}, client on :{clientSocket.BoundPort}");

        ReliableTransport server = new ReliableTransport(serverSocket);
        ReliableTransport client = new ReliableTransport(clientSocket);
        server.SetAccepting(true);
        uint serverAsSeenByClient = client.Connect(serverSocket.LocalEndpoint);

        string[] lines = ["hello", "from the client", "over reliable UDP"];

        bool clientConnected = false;
        int sent = 0;
        int echoed = 0;

        NetEvent polled = new NetEvent();

        // BOUNDED rather than open ended: a sample that cannot finish has to fail rather than
        // hang, since this is the shape a smoke test runs in.
        for (int tick = 0; (tick < 1000) && (echoed < LineCount); tick++)
        {
            client.Update(10.0f);
            server.Update(10.0f);

            // The server echoes whatever arrives straight back to whoever sent it.
            while (server.Poll(polled))
            {
                if (polled.Kind == NetEventKind.Connected)
                {
                    Console.WriteLine($"NetEcho: server: peer {polled.PeerId} connected");
                }
                else if (polled.Kind == NetEventKind.Received)
                {
                    string text = Encoding.UTF8.GetString(polled.Payload.ToArray());
                    Console.WriteLine($"NetEcho: server: recv '{text}' -> echo");
                    server.Send(polled.PeerId, 0, polled.Payload.ToArray(),
                        Reliability.ReliableOrdered);
                }
            }

            while (client.Poll(polled))
            {
                if (polled.Kind == NetEventKind.Connected)
                {
                    clientConnected = true;
                    Console.WriteLine("NetEcho: client: connected to the server");
                }
                else if (polled.Kind == NetEventKind.Received)
                {
                    string text = Encoding.UTF8.GetString(polled.Payload.ToArray());
                    Console.WriteLine($"NetEcho: client: echo <- '{text}'");
                    echoed++;
                }
            }

            // PACED rather than sent at once, so the lines arrive as a conversation does and the
            // ordering guarantee is what puts them back in order.
            if (clientConnected && (sent < LineCount) && ((tick % 5) == 0))
            {
                client.Send(serverAsSeenByClient, 0, Encoding.UTF8.GetBytes(lines[sent++]),
                    Reliability.ReliableOrdered);
            }
        }

        if (echoed == LineCount)
        {
            Console.WriteLine($"NetEcho: all {LineCount} lines round tripped - OK");
            return 0;
        }

        Console.Error.WriteLine($"NetEcho: only {echoed} of {LineCount} lines echoed");
        return 1;
    }
}
