using System;
using Diligent.Core;
using Diligent.Core.Reflection;

namespace Particles;

/// Spawn TIMING only. It answers how many particles are due this frame and spawns none of
/// them, which is what keeps the emission window, the bursts and the budget in one place.
[Reflect]
public sealed class ParticleEmitter
{
    public EmissionMode Mode = EmissionMode.Continuous;

    // Each row where it does something: the spawn rate in the continuous modes, the bursts in the
    // burst modes (VisibleWhen of the mode's raw value).

    /// Particles per second, for the continuous modes.
    [VisibleWhen("Mode=0,2")]
    [Description("Particles a second")]
    public float SpawnRate = 10.0f;

    [VisibleWhen("Mode=1,2")]
    public int BurstCount;

    /// Seconds between bursts. Nought or less means ONE burst, on the first frame.
    [VisibleWhen("Mode=1,2")]
    [Description("Seconds between bursts; 0 bursts once")]
    public float BurstInterval;

    /// How many bursts before stopping. Nought is forever.
    [VisibleWhen("Mode=1,2")]
    [Description("Bursts in all; 0 bursts on and on")]
    public int BurstCycles;

    [DisplayName("Emits")]
    [Description("Off: it emits only when another system's sub-emitter link spawns it")]
    public bool IsEmitting = true;

    /// Seconds from the system's start before it emits anything: the emission window, its loop
    /// and the bursts all begin when it ends, so the systems of one effect can start one after
    /// another (a flash, then a ring, then debris). Once per start; a loop does not wait again.
    [Description("Seconds before it starts emitting")]
    public float StartDelay;

    /// The emission window in seconds. Nought emits forever.
    [Description("Seconds it emits; 0 emits on and on")]
    public float Duration;

    /// Whether the window restarts when it runs out, rather than emitting once and stopping.
    [Description("With a duration: emits for it again and again")]
    public bool Looping = true;

    private float m_delayElapsed;
    private float m_cycleTime;
    private float m_spawnAccumulator;
    private float m_burstTimer;
    private int m_burstCyclesCompleted;
    private bool m_singleBurstDone;

    /// Whether the start delay is still running.
    public bool Waiting => m_delayElapsed < StartDelay;

    /// A one-shot whose duration has run out (its cycle starts over on Reset).
    public bool CycleDone => (Duration > 0.0f) && !Looping && (m_cycleTime >= Duration);

    /// How many particles are due this frame.
    ///
    /// The continuous rate is ACCUMULATED rather than rounded per frame, so a rate below one
    /// per frame still emits at the right average and a frame rate change does not change how
    /// many particles come out. `rateScale` thins the emission (level of detail): applied to the
    /// rate before it gathers, so a slow emitter at half detail still spawns, at half its rate.
    public int CalculateSpawnCount(float deltaTime, float rateScale = 1.0f)
    {
        if (!IsEmitting)
        {
            return 0;
        }

        // The start delay swallows time first; the part of a step past its end is what the
        // window and the bursts see, so a delay that ends mid-step loses none of the step.
        if (m_delayElapsed < StartDelay)
        {
            float waited = MathF.Min(StartDelay - m_delayElapsed, deltaTime);
            m_delayElapsed += waited;
            deltaTime -= waited;
            if (m_delayElapsed < StartDelay)
            {
                return 0;
            }
        }

        if ((Duration > 0.0f) && !Looping)
        {
            // The part of the step inside the window emits, and the window closes after it: a
            // step longer than the whole window (a hitch) still fires the one-shot's burst.
            float inside = MathF.Max(0.0f, MathF.Min(deltaTime, Duration - m_cycleTime));
            m_cycleTime += deltaTime;
            int emitted = Emit(inside, rateScale);
            if (m_cycleTime >= Duration)
            {
                // A one-shot done: the effect can finish.
                IsEmitting = false;
            }

            return emitted;
        }

        if (Duration > 0.0f)
        {
            // The step is split at each window's end: the part before it emits in the old
            // cycle, then the new one re-arms the bursts and their timer, so each cycle's bursts
            // fall at the same times from its start (a step longer than a window covers each).
            int emitted = 0;
            while (true)
            {
                float inside = MathF.Min(deltaTime, Duration - m_cycleTime);
                emitted += Emit(inside, rateScale);
                m_cycleTime += inside;
                deltaTime -= inside;
                if (m_cycleTime < Duration)
                {
                    return emitted;
                }

                m_cycleTime = 0.0f;
                m_burstTimer = 0.0f;
                m_singleBurstDone = false;
                m_burstCyclesCompleted = 0;
                if (deltaTime <= 0.0f)
                {
                    return emitted;
                }
            }
        }

        return Emit(deltaTime, rateScale);
    }

    /// The particles `time` seconds of emission bring: the rate's, and the bursts due.
    private int Emit(float time, float rateScale)
    {
        int count = 0;

        if ((Mode == EmissionMode.Continuous) || (Mode == EmissionMode.ContinuousAndBurst))
        {
            m_spawnAccumulator += SpawnRate * rateScale * time;
            int whole = (int)m_spawnAccumulator;
            count += whole;

            // The fraction is KEPT, which is the whole point of the accumulator.
            m_spawnAccumulator -= whole;
        }

        if ((Mode == EmissionMode.Burst) || (Mode == EmissionMode.ContinuousAndBurst))
        {
            if (BurstInterval <= 0.0f)
            {
                if (!m_singleBurstDone)
                {
                    count += ScaledBurst(rateScale);
                    m_singleBurstDone = true;
                }
            }
            else
            {
                m_burstTimer += time;

                // A while rather than an if, so a long step fires every burst it covers.
                while ((m_burstTimer >= BurstInterval)
                    && ((BurstCycles == 0) || (m_burstCyclesCompleted < BurstCycles)))
                {
                    count += ScaledBurst(rateScale);
                    m_burstTimer -= BurstInterval;
                    m_burstCyclesCompleted++;
                }
            }
        }

        return count;
    }

    /// Forgets the timing state, leaving the configuration alone.
    public void Reset()
    {
        m_spawnAccumulator = 0.0f;
        m_burstTimer = 0.0f;
        m_burstCyclesCompleted = 0;
        m_singleBurstDone = false;
        m_cycleTime = 0.0f;
        m_delayElapsed = 0.0f;
    }

    /// A burst thinned by the level of detail, rounded: a burst of one at half detail still
    /// fires.
    private int ScaledBurst(float rateScale) =>
        (rateScale >= 1.0f) ? BurstCount : (int)((BurstCount * rateScale) + 0.5f);
}
