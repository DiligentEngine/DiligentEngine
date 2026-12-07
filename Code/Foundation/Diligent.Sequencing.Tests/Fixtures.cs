using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core.Reflection;
using Diligent.Scenes;

namespace Diligent.Sequencing.Tests;

/// The generated catalog of this suite's reflected types: the lamp a property track keys.
[ReflectCatalog]
public static partial class SequencingTestReflection
{
}

/// A lamp with a brightness, for the property tracks.
[Reflect]
public struct SeqLamp
{
    public float Brightness;

    public SeqLamp()
    {
        Brightness = 1.0f;
    }
}

public sealed class SeqLampManager : ComponentManager<SeqLamp>
{
}

/// Each report as a line: "event:&lt;name&gt;=&lt;value&gt;@bound|@none", "held:&lt;marker&gt;",
/// "finished".
internal sealed class SequenceRecorder : ISequenceListener
{
    public List<string> Heard { get; } = [];

    public void OnSequenceEvent(EntityHandle target, string name, string value) =>
        Heard.Add(string.Create(CultureInfo.InvariantCulture,
            $"event:{name}={value}{(target.IsAssigned ? "@bound" : "@none")}"));

    public void OnSequenceHeld(string marker) =>
        Heard.Add(string.Create(CultureInfo.InvariantCulture, $"held:{marker}"));

    public void OnSequenceFinished() => Heard.Add("finished");

    public int Count(string line)
    {
        int n = 0;
        foreach (string h in Heard)
        {
            if (string.Equals(h, line, StringComparison.Ordinal))
            {
                n++;
            }
        }

        return n;
    }

    public bool Has(string line) => Count(line) > 0;
}

/// What a play tells its runners of pauses.
internal sealed class PauseLog
{
    public int Paused;
    public int Resumed;
}

/// A kind whose runner counts what the play tells it of pauses.
internal sealed class PauseProbeTrack : SequenceTrack
{
    /// BORROWED.
    public PauseLog? Log;

    public override float Duration => 1.0f;

    public override bool NeedsBinding => false;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "The base says a kind may reflect; this one does not, and must say so to match.")]
    public override SequenceTrackRunner Begin(SequenceTrackContext context) => new Runner(Log!);

    private sealed class Runner : SequenceTrackRunner
    {
        private readonly PauseLog m_log;

        public Runner(PauseLog log) => m_log = log;

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a runner may reflect; this one does not, and must say so to match.")]
        public override void Evaluate(SequenceStep sequenceStep)
        {
        }

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a runner may reflect; this one does not, and must say so to match.")]
        public override void Release(bool restore)
        {
        }

        public override void SetPaused(bool paused)
        {
            if (paused)
            {
                m_log.Paused++;
            }
            else
            {
                m_log.Resumed++;
            }
        }
    }
}

/// A line a runner holds the play at until the test reads it.
internal sealed class HoldLine
{
    public float HoldAt = 0.5f;
    public bool Read;
    public int Evaluated;
}

/// A kind whose runner holds the play at its line's time until the line is read.
internal sealed class HoldProbeTrack : SequenceTrack
{
    /// BORROWED.
    public HoldLine? Line;

    public override float Duration => 1.0f;

    public override bool NeedsBinding => false;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "The base says a kind may reflect; this one does not, and must say so to match.")]
    public override SequenceTrackRunner Begin(SequenceTrackContext context) => new Runner(Line!);

    private sealed class Runner : SequenceTrackRunner
    {
        private readonly HoldLine m_line;

        public Runner(HoldLine line) => m_line = line;

        public override bool IsHolding => !m_line.Read;

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a runner may reflect; this one does not, and must say so to match.")]
        public override void Evaluate(SequenceStep sequenceStep) => m_line.Evaluated++;

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a runner may reflect; this one does not, and must say so to match.")]
        public override void Release(bool restore)
        {
        }

        public override float HoldTime(float after, float upTo) =>
            ((m_line.HoldAt > after) && (m_line.HoldAt <= upTo)) ? m_line.HoldAt : -1.0f;
    }
}

/// A world with a lamp and a mentor.
internal sealed class SequenceStage : IDisposable
{
    public SequenceStage()
    {
        SequenceTracks.RegisterTypes();
        Lamps = World.AddSystem<SeqLampManager>();
        Mentor = World.CreateEntity("Mentor");
        Lamp = World.CreateEntity("Lamp");
        Lamps.Add(Lamp).Brightness = 1.0f;
    }

    public Scene World { get; } = new Scene("sequence");

    public SeqLampManager Lamps { get; }

    public EntityHandle Mentor { get; }

    public EntityHandle Lamp { get; }

    public float Brightness(EntityHandle entity) => Lamps.Get(entity).Brightness;

    public float X(EntityHandle entity) => World.GetLocalTransform(entity).Position.X;

    public void Dispose() => World.Dispose();
}
