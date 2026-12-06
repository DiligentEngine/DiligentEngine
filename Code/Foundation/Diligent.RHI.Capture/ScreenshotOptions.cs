using System;
using System.Globalization;

namespace Diligent.RHI.Capture;

/// The --screenshot flags: capture to Path at rendered frame Frame (1 based) or, when AfterSeconds
/// is set, at the first frame past that many seconds of run time, which is frame rate independent
/// and the form a "screenshot after 15 seconds" wants; with a count, that many consecutive frames
/// from there; exit once the last is written when asked. An empty path is no capture.
public sealed class ScreenshotOptions
{
    public string Path { get; set; } = string.Empty;

    /// A few frames for the scene to load and settle.
    public uint Frame { get; set; } = 30;

    /// Above nought wins over Frame.
    public float AfterSeconds { get; set; }

    /// --screenshot-exit: quit once the file is written.
    public bool ExitAfter { get; set; }

    /// --screenshot-count: this many consecutive frames from the due one. A single screenshot
    /// cannot show frame to frame change (TAA's jitter in a player), and separate runs differ in
    /// more than the frame.
    public uint Count { get; set; } = 1;

    public bool Requested => Path.Length != 0;

    /// Reads --screenshot path, --screenshot-frame n, --screenshot-after seconds,
    /// --screenshot-count n and --screenshot-exit out of a command line and ignores everything
    /// else, which has its own readers.
    public static ScreenshotOptions FromArguments(ReadOnlySpan<string> args)
    {
        ScreenshotOptions options = new ScreenshotOptions();
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (string.Equals(arg, "--screenshot", StringComparison.Ordinal)
                && (i + 1 < args.Length))
            {
                options.Path = args[++i];
            }
            else if (string.Equals(arg, "--screenshot-frame", StringComparison.Ordinal)
                && (i + 1 < args.Length))
            {
                _ = uint.TryParse(args[++i], CultureInfo.InvariantCulture, out uint frame);

                // Never "frame 0": the count is 1 based.
                options.Frame = (frame > 0) ? frame : 1;
            }
            else if (string.Equals(arg, "--screenshot-after", StringComparison.Ordinal)
                && (i + 1 < args.Length))
            {
                _ = float.TryParse(args[++i], CultureInfo.InvariantCulture, out float seconds);
                options.AfterSeconds = seconds;
            }
            else if (string.Equals(arg, "--screenshot-count", StringComparison.Ordinal)
                && (i + 1 < args.Length))
            {
                _ = uint.TryParse(args[++i], CultureInfo.InvariantCulture, out uint count);

                // Never "no frames".
                options.Count = (count > 0) ? count : 1;
            }
            else if (string.Equals(arg, "--screenshot-exit", StringComparison.Ordinal))
            {
                options.ExitAfter = true;
            }
        }

        return options;
    }

    /// The file for the indexth frame of a run: the path itself for one frame, else the path with
    /// "-index" before its extension ("shot.png" is "shot-0.png", "shot-1.png", ...). A dot in a
    /// directory name is not an extension.
    public string PathFor(uint index)
    {
        if (Count <= 1)
        {
            return Path;
        }

        int dot = Path.Length;
        for (int i = Path.Length; i > 0; i--)
        {
            char c = Path[i - 1];
            if (c == '.')
            {
                dot = i - 1;
                break;
            }

            if ((c == '/') || (c == '\\'))
            {
                break;
            }
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{Path.AsSpan(0, dot)}-{index}{Path.AsSpan(dot)}");
    }

    /// Whether this frame, the framesth rendered at seconds of run time, is the one.
    public bool Due(ulong frames, float seconds) =>
        (AfterSeconds > 0.0f) ? (seconds >= AfterSeconds) : (frames == Frame);
}
