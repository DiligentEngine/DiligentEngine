using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Profiling;
using Diligent.Runtime.Client;


using Math = Diligent.Core.Math;

namespace Diligent.Engine.DefaultApp;

/// `--measure` with a frame count: after a warm-up, the average of that many frames from the
/// profiler (every CPU scope and GPU pass, per frame), printed, written to the file
/// `--measure-out` names if given, and the application exits. For numbers that compare across
/// builds: measure a Release build.
public partial class DefaultApplication
{
    private const ulong MeasureWarmupFrames = 120;

    /// A frame's GPU passes arrive a few frames late.
    private const ulong MeasureGpuLagFrames = 4;

    /// By scope or pass name, the milliseconds summed over the frames measured.
    private readonly Dictionary<uint, double> m_measureCpuMs = [];
    private readonly Dictionary<uint, double> m_measureGpuMs = [];

    /// What the GPU counted per pass (where the device counts pipeline statistics), summed.
    private readonly Dictionary<uint, MeasuredPassCounts> m_measurePassCounts = [];

    /// The profiler's counters, summed.
    private readonly Dictionary<uint, double> m_measureCounters = [];

    private ulong m_measureFrames;

    /// The render subsystem's MeshScenes from the start: on by default, `--no-mesh-scene` turns it
    /// off (plain meshes extracted every frame), `--mesh-scene` names the default for runs compared
    /// under `--measure`.
    private bool m_meshScenesAtStart = true;

    private string m_measureOut = string.Empty;
    private string m_measureLabel = string.Empty;
    private ulong m_measureUpdates;

    /// The first profiler frame measured.
    private ulong m_measureFirst;
    private ulong m_measured;
    private double m_measureFrameMs;
    private double m_measureGpuFrameMs;
    private ulong m_measureGpuFrames;

    public bool Measuring => m_measureFrames > 0;

    /// Takes `--measure` and its frame count, `--measure-out` and its path, `--mesh-scene` and
    /// `--no-mesh-scene` from the command line.
    public void SetMeasureArguments(ReadOnlySpan<string> args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if ((args[i] == "--measure") && (i + 1 < args.Length))
            {
                m_measureFrames = (long.TryParse(args[++i], CultureInfo.InvariantCulture,
                    out long frames) && (frames > 0)) ? (ulong)frames : 0;
            }
            else if ((args[i] == "--measure-out") && (i + 1 < args.Length))
            {
                m_measureOut = args[++i];
            }
            else if (args[i] == "--mesh-scene")
            {
                // The default, named for runs compared under --measure.
                m_meshScenesAtStart = true;
            }
            else if (args[i] == "--no-mesh-scene")
            {
                // Plain meshes extracted every frame, as before mesh scenes.
                m_meshScenesAtStart = false;
            }
        }
    }

    /// What the measurement's report names as what was measured (the player its project and
    /// scene).
    public void SetMeasureLabel(string label) => m_measureLabel = label;

    private static void AddMeasuredMs(Dictionary<uint, double> sums, uint name, double ms)
    {
        sums[name] = sums.TryGetValue(name, out double value) ? (value + ms) : ms;
    }

    /// Milliseconds to the microsecond, for a report that reads and compares.
    private static double Micro(double ms) => Diligent.Core.Math.Round(ms * 1000.0) / 1000.0;

    private static void AppendMeasuredSums(StringBuilder outText, Profiler profiler,
        Dictionary<uint, double> sums, ulong frames)
    {
        List<(uint Name, double Ms)> rows = [];
        foreach (KeyValuePair<uint, double> entry in sums)
        {
            rows.Add((entry.Key, entry.Value / frames));
        }

        rows.Sort((a, b) => b.Ms.CompareTo(a.Ms));
        foreach ((uint Name, double Ms) row in rows)
        {
            _ = outText.Append(CultureInfo.InvariantCulture,
                $"  {Micro(row.Ms)} ms  {profiler.NameOf(row.Name)}\n");
        }
    }

    /// After the warm-up, one profiler frame per update, read once its GPU passes are in.
    private void MeasureStep(IApplicationHost host)
    {
        if (!GlobalProfiler.Has)
        {
            return;
        }

        Profiler profiler = GlobalProfiler.Current!;
        if (++m_measureUpdates == 1)
        {
            profiler.Arm();
            return;
        }

        if ((m_measureUpdates < MeasureWarmupFrames)
            || (profiler.LatestRecordedFrame < MeasureGpuLagFrames))
        {
            return;
        }

        ulong number = profiler.LatestRecordedFrame - MeasureGpuLagFrames;
        if (m_measureFirst == 0)
        {
            m_measureFirst = number;
        }

        if (number < m_measureFirst + m_measured)
        {
            // Read already.
            return;
        }

        FrameRecord? frame = profiler.Frame(m_measureFirst + m_measured);
        m_measured++;
        if (frame != null)
        {
            m_measureFrameMs += frame.Ms;
            foreach (ThreadFrame thread in frame.Threads)
            {
                foreach (ScopeEvent span in thread.Scopes)
                {
                    AddMeasuredMs(m_measureCpuMs, span.Name,
                        ProfileClock.ToMilliseconds(span.EndTick - span.BeginTick));
                }
            }

            if (frame.GpuValid && (frame.Gpu.Count != 0))
            {
                long begin = long.MaxValue;
                long end = long.MinValue;
                foreach (GpuPassEvent pass in frame.Gpu)
                {
                    AddMeasuredMs(m_measureGpuMs, pass.Name,
                        ProfileClock.ToMilliseconds(pass.EndTick - pass.BeginTick));
                    if (pass.HasCounts)
                    {
                        _ = m_measurePassCounts.TryGetValue(pass.Name,
                            out MeasuredPassCounts counts);
                        counts.Primitives += pass.Counts.InputPrimitives;
                        counts.Vertices += pass.Counts.VertexInvocations;
                        counts.Fragments += pass.Counts.FragmentInvocations;
                        counts.Frames++;
                        m_measurePassCounts[pass.Name] = counts;
                    }

                    begin = System.Math.Min(begin, pass.BeginTick);
                    end = System.Math.Max(end, pass.EndTick);
                }

                m_measureGpuFrameMs += ProfileClock.ToMilliseconds(end - begin);
                m_measureGpuFrames++;
            }

            foreach (CounterValue counter in frame.Counters)
            {
                AddMeasuredMs(m_measureCounters, counter.Counter, counter.Value);
            }
        }

        if (m_measured >= m_measureFrames)
        {
            StringBuilder report = new StringBuilder();
            BuildMeasurement(profiler, report);
            Console.Write(report.ToString());
            if (!string.IsNullOrEmpty(m_measureOut))
            {
                try
                {
                    System.IO.File.WriteAllText(m_measureOut, report.ToString());
                }
                catch (System.IO.IOException)
                {
                    Console.Error.WriteLine($"--measure-out: could not write {m_measureOut}");
                }
                catch (UnauthorizedAccessException)
                {
                    Console.Error.WriteLine($"--measure-out: could not write {m_measureOut}");
                }
            }

            host.RequestExit(0);
            m_measureFrames = 0;
        }
    }

    private void BuildMeasurement(Profiler profiler, StringBuilder outText)
    {
        string label = string.IsNullOrEmpty(m_measureLabel) ? "(unlabelled)" : m_measureLabel;
        double gpuFrameMs = (m_measureGpuFrames > 0)
            ? (m_measureGpuFrameMs / m_measureGpuFrames)
            : 0.0;
        _ = outText.Append(CultureInfo.InvariantCulture,
            $"=== measure: {label}, {m_measured} frames after {MeasureWarmupFrames} warm-up ===\n");
        _ = outText.Append(CultureInfo.InvariantCulture,
            $"frame {Micro(m_measureFrameMs / m_measured)} ms  gpu frame {Micro(gpuFrameMs)} ms ({m_measureGpuFrames} frames with GPU passes)\n");
        _ = outText.Append("cpu scopes, per frame (summed over threads and calls):\n");
        AppendMeasuredSums(outText, profiler, m_measureCpuMs, m_measured);
        _ = outText.Append("gpu passes, per frame:\n");
        AppendMeasuredSums(outText, profiler, m_measureGpuMs, m_measured);

        if (m_measurePassCounts.Count != 0)
        {
            _ = outText.Append("gpu pass counts, per frame (pipeline statistics):\n");
            List<(string Name, MeasuredPassCounts Counts)> passes = [];
            foreach (KeyValuePair<uint, MeasuredPassCounts> entry in m_measurePassCounts)
            {
                passes.Add((profiler.NameOf(entry.Key), entry.Value));
            }

            passes.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            foreach ((string Name, MeasuredPassCounts Counts) pass in passes)
            {
                double frames = pass.Counts.Frames;
                _ = outText.Append(CultureInfo.InvariantCulture,
                    $"  {pass.Name}: {Diligent.Core.Math.Round(pass.Counts.Primitives / frames)} primitives, {Diligent.Core.Math.Round(pass.Counts.Vertices / frames)} vertex invocations, {Diligent.Core.Math.Round(pass.Counts.Fragments / frames)} fragment invocations\n");
            }
        }

        if (m_measureCounters.Count != 0)
        {
            // The engine's counters (the device's draws and binds, memory, the renderer's bytes),
            // by name, so two reports read line against line.
            _ = outText.Append("counters, per frame:\n");
            ReadOnlySpan<CounterInfo> infos = profiler.Counters;
            List<(string Name, double Value)> rows = [];
            foreach (KeyValuePair<uint, double> entry in m_measureCounters)
            {
                string name = (entry.Key < (uint)infos.Length)
                    ? infos[(int)entry.Key].Name
                    : "?";
                rows.Add((name, entry.Value / m_measured));
            }

            rows.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            foreach ((string Name, double Value) row in rows)
            {
                _ = outText.Append(CultureInfo.InvariantCulture,
                    $"  {row.Name}: {Micro(row.Value)}\n");
            }
        }
    }

    /// What the GPU counted for one pass over the frames measured.
    private struct MeasuredPassCounts
    {
        public double Primitives;

        public double Vertices;

        public double Fragments;

        public ulong Frames;
    }
}
