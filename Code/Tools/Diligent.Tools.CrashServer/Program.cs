namespace Diligent.Tools.CrashServer;

using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.CrashReport;
using Diligent.Http;
using Path = Diligent.Core.IO.Path;

/// The crash collector: run it on one machine, and the engine's programs on the others send it
/// their crashes.
///
///     Diligent.Tools.CrashServer [--port &lt;port&gt;] [--data &lt;dir&gt;]
///
/// It listens on every interface, on port 7406 unless told another, and keeps crashes under
/// `CrashServer` in the user data folder unless told another. The first run mints the token a
/// sender must show, kept in the data folder's `token`, and every run prints what a sending
/// machine puts in its own `crash-server.json`. The page, `http://&lt;this machine&gt;:7406/`,
/// lists the crashes. Ctrl+C stops it.
///
/// For a local network only: it speaks plain HTTP, and anyone who can reach it can read what it
/// keeps.
public static class Program
{
    private const string TokenFile = "token";

    /// The pause when a pump found nothing to do, short enough that a dump's parts keep moving.
    private const int IdleMilliseconds = 2;

    private static volatile bool s_stopping;

    public static int Main(string[] args) => CrashWatch.Run(args, Start);

    private static int Start(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        ushort port = CrashServerSettings.DefaultPort;
        string data = Path.Join(SystemPaths.GetUserDataDirectory(), "CrashServer");
        for (int index = 0; index < args.Length; ++index)
        {
            if ((args[index] == "--port") && (index + 1 < args.Length)
                && ushort.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture,
                    out ushort chosen))
            {
                port = chosen;
                ++index;
            }
            else if ((args[index] == "--data") && (index + 1 < args.Length))
            {
                data = args[++index];
            }
            else
            {
                Console.Error.WriteLine("usage: Diligent.Tools.CrashServer [--port <port>] [--data <dir>]");
                return 2;
            }
        }

        if (!FileSystem.CreateDirectory(data))
        {
            Console.Error.WriteLine($"the data folder {data} could not be made");
            return 1;
        }

        string token = ReadOrMintToken(Path.Join(data, TokenFile));
        if (token.Length == 0)
        {
            Console.Error.WriteLine($"the token could not be kept in {data}");
            return 1;
        }

        CrashCollector collector = new CrashCollector(data, token, Console.Out);
        HttpServerConfig config = HttpServerConfig.Create();
        config.Port = port;
        config.LoopbackOnly = false;
        config.MaxBodyBytes = CrashCollector.MaxBodyBytes;

        using HttpServer server = new HttpServer();
        server.SetHandler(collector.Handle);
        if (!server.Start(config))
        {
            Console.Error.WriteLine($"port {port} could not be opened (another program on it?)");
            return 1;
        }

        Console.WriteLine($"Crash collector on port {server.BoundPort}, keeping {collector.Count} crashes in {data}");
        Console.WriteLine($"Page: http://{Environment.MachineName}:{server.BoundPort}/");
        Console.WriteLine($"On each machine that sends crashes, put this in {CrashServerSettings.FileName} "
            + "in its user data folder (%LOCALAPPDATA%\\Diligent on Windows, ~/.local/share/Diligent on Linux), "
            + "with this machine's address:");
        Console.WriteLine($"  {{\"server\": \"{Environment.MachineName}:{server.BoundPort}\", \"token\": \"{token}\"}}");

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            s_stopping = true;
        };

        while (!s_stopping)
        {
            if (server.Pump() == 0)
            {
                Thread.Sleep(IdleMilliseconds);
            }
        }

        return 0;
    }

    /// The token in <paramref name="path"/>, or a new one written there.
    private static string ReadOrMintToken(string path)
    {
        System.Collections.Generic.List<byte> contents = [];
        if (FileSystem.ReadFile(path, contents).IsOk)
        {
            string kept = Encoding.UTF8.GetString([.. contents]).Trim();
            if (kept.Length > 0)
            {
                return kept;
            }
        }

        string minted = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        return FileSystem.WriteFile(path, Encoding.UTF8.GetBytes(minted + "\n")).IsOk
            ? minted
            : string.Empty;
    }
}
