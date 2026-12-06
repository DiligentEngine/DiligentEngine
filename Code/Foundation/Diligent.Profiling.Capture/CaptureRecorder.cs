using System;
using System.Globalization;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using FileMode = Diligent.Core.IO.FileMode;

namespace Diligent.Profiling.Capture;

/// A capture of the next few seconds, written as a file: started by a key or a flag in any player
/// (or by a tool), it arms the profiler, lets the time run, waits a few frames more for the last
/// frames' GPU passes (they arrive when their frame slot comes round), then writes the frames as a
/// profile stream (.aeprofile, which the editor's panel opens) and as Chrome trace JSON beside it
/// (for Perfetto), and lets the profiler go. The host advances it after each frame's end.
public sealed class CaptureRecorder
{
    /// Frames waited after the time is up, for the last frames' GPU passes (frames in flight).
    public const uint GpuGraceFrames = 4;

    private static readonly CaptureRecorder s_process = new CaptureRecorder();

    private string m_folder = string.Empty;
    private string m_base = string.Empty;
    private State m_state = State.Idle;
    private long m_durationTicks;
    private long m_startTick;
    private ulong m_firstFrame;
    private ulong m_lastFrame;
    private uint m_grace;

    private enum State
    {
        Idle,

        /// The time running.
        Recording,

        /// For the last frames' GPU passes.
        Waiting,
    }

    /// The process's recorder: the key, the flag and the tools share it.
    public static CaptureRecorder Process => s_process;

    /// Who records: the application (a player sets its project's name), written into each
    /// capture's header and its file name.
    public string Application { get; private set; } = "Engine";

    public string Platform { get; private set; } = string.Empty;

    public string Build { get; private set; } = string.Empty;

    public bool Capturing => m_state != State.Idle;

    /// The last capture's stream file (its Chrome JSON beside it, ".json"); empty before one.
    public string LastCapture { get; private set; } = string.Empty;

    /// Writes source's frames first to last as a capture: basePath.aeprofile, the profile stream,
    /// and basePath.json beside it, Chrome trace JSON for Perfetto. The folder must exist. Returns
    /// the stream file's path, or empty when it could not be written.
    public static string WriteCaptureFiles(IProfileSource source, ulong first, ulong last,
        string basePath, StreamHeader header)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(header);

        string streamPath = string.Create(CultureInfo.InvariantCulture,
            $"{basePath}.aeprofile");
        {
            FileStream file = new FileStream(streamPath, FileMode.Write);
            try
            {
                if (!file.IsValid)
                {
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Profiler: capture: cannot write {streamPath}");
                    return string.Empty;
                }

                ProfileStreamWriter writer = new ProfileStreamWriter(file);
                _ = writer.WriteHeader(header);
                for (ulong n = first; n <= last; n++)
                {
                    FrameRecord? frame = source.Frame(n);
                    if (frame != null)
                    {
                        _ = writer.WriteFrame(source, frame);
                    }
                }
            }
            finally
            {
                file.Dispose();
            }
        }

        string json = ChromeTrace.Write(source, first, last, header.Application);
        FileStream jsonFile = new FileStream(
            string.Create(CultureInfo.InvariantCulture, $"{basePath}.json"), FileMode.Write);
        try
        {
            if (jsonFile.IsValid)
            {
                _ = jsonFile.Write(Encoding.UTF8.GetBytes(json));
            }
        }
        finally
        {
            jsonFile.Dispose();
        }

        return streamPath;
    }

    public void SetApplication(string name) => Application = name;

    /// The platform and build (the host sets them), written into each capture's header.
    public void SetBuild(string platform, string build)
    {
        Platform = platform;
        Build = build;
    }

    /// Captures the next seconds (at least one frame) into folder (made when missing), named after
    /// the application. False when a capture is already running.
    public bool Start(Profiler profiler, double seconds, string folder)
    {
        ArgumentNullException.ThrowIfNull(profiler);

        if (m_state != State.Idle)
        {
            return false;
        }

        m_folder = folder;
        m_base = string.Create(CultureInfo.InvariantCulture,
            $"{folder}/{Application}-{DateTime.Now.Ticks}");
        m_durationTicks = (long)(double.Max(seconds, 0.0) * ProfileClock.TicksPerSecond);
        m_startTick = ProfileClock.Now();
        m_firstFrame = profiler.CurrentFrameNumber;
        m_grace = 0;
        profiler.Arm();
        m_state = State.Recording;
        return true;
    }

    /// After each frame's end (the frame thread). True on the frame a capture was written.
    public bool OnFrameEnd(Profiler profiler)
    {
        ArgumentNullException.ThrowIfNull(profiler);

        if (m_state == State.Recording)
        {
            if ((ProfileClock.Now() - m_startTick < m_durationTicks)
                || (profiler.CurrentFrameNumber == m_firstFrame))
            {
                return false;
            }

            // The last frame that ended.
            m_lastFrame = profiler.CurrentFrameNumber - 1;
            m_state = State.Waiting;
        }

        if (m_state != State.Waiting)
        {
            return false;
        }

        m_grace++;
        if (m_grace < GpuGraceFrames)
        {
            return false;
        }

        Write(profiler);
        profiler.Disarm();
        m_state = State.Idle;
        return true;
    }

    private void Write(Profiler profiler)
    {
        // Its parents too.
        _ = FileSystem.CreateDirectory(m_folder);

        LiveProfileSource source = new LiveProfileSource(profiler);
        StreamHeader header = new StreamHeader
        {
            TickFrequency = source.TickFrequency,
            Application = Application,
            Platform = Platform,
            Build = Build,
        };

        string written = WriteCaptureFiles(source, ulong.Max(m_firstFrame, source.OldestFrame),
            m_lastFrame, m_base, header);
        if (written.Length != 0)
        {
            LastCapture = written;
        }
    }
}
