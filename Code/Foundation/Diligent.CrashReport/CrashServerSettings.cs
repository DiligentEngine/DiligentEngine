using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Diligent.Core;
using Diligent.Core.IO;
using Path = Diligent.Core.IO.Path;

namespace Diligent.CrashReport;

/// Where crash reports are sent: a collector's host and port, and the token it accepts.
public sealed class CrashServerAddress
{
    public CrashServerAddress(string host, ushort port, string token)
    {
        Host = host;
        Port = port;
        Token = token;
    }

    public string Host { get; }

    public ushort Port { get; }

    public string Token { get; }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Host}:{Port}");
}

/// Which collector, if any, this machine sends its crashes to.
///
/// The environment first (`DILIGENT_CRASH_SERVER=host:port` with `DILIGENT_CRASH_TOKEN`, or
/// `DILIGENT_CRASH_SERVER=off` to send nothing), then `crash-server.json` in the user data folder:
/// `{"server": "host:port", "token": "..."}`. With neither, nothing is sent: a crash report leaves
/// the machine only when its owner named where to.
public static class CrashServerSettings
{
    public const string ServerVariable = "DILIGENT_CRASH_SERVER";

    public const string TokenVariable = "DILIGENT_CRASH_TOKEN";

    public const string FileName = "crash-server.json";

    /// The collector's port when an address names none.
    public const ushort DefaultPort = 7406;

    /// The settings file this machine reads.
    public static string SettingsPath() =>
        Path.Join(SystemPaths.GetUserDataDirectory(), FileName);

    /// The collector this machine sends to, or null.
    public static CrashServerAddress? Read() =>
        Read(Environment.GetEnvironmentVariable(ServerVariable),
            Environment.GetEnvironmentVariable(TokenVariable), SettingsPath());

    /// The collector named by <paramref name="server"/> and <paramref name="token"/> (the
    /// environment's), else by the file at <paramref name="settingsPath"/>, or null.
    public static CrashServerAddress? Read(string? server, string? token, string settingsPath)
    {
        if (!string.IsNullOrEmpty(server))
        {
            if (server.Equals("off", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrEmpty(token))
            {
                return null;
            }

            return TryParseServer(server, out string host, out ushort port)
                ? new CrashServerAddress(host, port, token)
                : null;
        }

        List<byte> contents = [];
        if (!FileSystem.ReadFile(settingsPath, contents).IsOk)
        {
            return null;
        }

        try
        {
            using JsonDocument document =
                JsonDocument.Parse(Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(contents)));
            JsonElement root = document.RootElement;
            if ((root.ValueKind != JsonValueKind.Object)
                || !root.TryGetProperty("server", out JsonElement serverElement)
                || (serverElement.ValueKind != JsonValueKind.String)
                || !root.TryGetProperty("token", out JsonElement tokenElement)
                || (tokenElement.ValueKind != JsonValueKind.String))
            {
                return null;
            }

            string? fileToken = tokenElement.GetString();
            return !string.IsNullOrEmpty(fileToken)
                && TryParseServer(serverElement.GetString() ?? string.Empty, out string host,
                    out ushort port)
                ? new CrashServerAddress(host, port, fileToken)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// `host:port`, or `host` alone for <see cref="DefaultPort"/>.
    public static bool TryParseServer(string text, out string host, out ushort port)
    {
        host = string.Empty;
        port = DefaultPort;
        string trimmed = text.Trim();
        int colon = trimmed.LastIndexOf(':');
        if (colon >= 0)
        {
            if (!ushort.TryParse(trimmed.AsSpan(colon + 1), NumberStyles.None,
                    CultureInfo.InvariantCulture, out port) || (port == 0))
            {
                return false;
            }

            trimmed = trimmed[..colon];
        }

        if ((trimmed.Length == 0) || trimmed.Contains(' ', StringComparison.Ordinal))
        {
            return false;
        }

        host = trimmed;
        return true;
    }
}
