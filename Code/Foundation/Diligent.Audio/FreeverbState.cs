using static Diligent.Core.Math;

namespace Diligent.Audio;

/// A Schroeder reverberator: eight damped combs in parallel into four allpasses in series, per
/// channel, with the right channel's buffers offset so the two decorrelate.
///
/// PURE MATHS, with no contact with the audio backend at all, so its state machine is testable
/// without a device. The engine runs it as the output's DSP stage (IAudioDsp) for a bus effect
/// or a scene's own reverb.
public sealed unsafe class FreeverbState
{
    private const int CombCount = 8;
    private const int AllpassCount = 4;

    /// How far the right channel's buffers are offset from the left's.
    private const uint StereoSpread = 23;

    /// The input gain the topology is defined with.
    private const float FixedGain = 0.015f;

    /// The canonical tunings, in samples at forty four thousand one hundred.
    private static readonly uint[] CombTunings =
        [1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617];

    private static readonly uint[] AllpassTunings = [556, 441, 341, 225];

    private readonly Comb[,] m_combs = new Comb[2, CombCount];
    private readonly Allpass[,] m_allpasses = new Allpass[2, AllpassCount];

    // Set from the game thread while the audio thread processes: each is read through
    // Volatile.Read once per block, so a block runs on one set of values (plain fields read
    // through a block were a data race, and a block could mix the old values with the new).
    //
    // The Beef spelled these `volatile float` fields. C# forbids a volatile float, so they are
    // plain fields written and read through Volatile, which is the same acquire/release ordering.
    private float m_feedback = 0.84f;
    private float m_damp = 0.2f;
    private float m_wet = 0.4f;

    /// Tracks one minus the wet unless the parameters pin it, which is the send form.
    private float m_dry = 0.6f;

    private bool m_initialized;

    public FreeverbState()
    {
        for (int channel = 0; channel < 2; channel++)
        {
            for (int i = 0; i < CombCount; i++)
            {
                m_combs[channel, i] = new Comb();
            }

            for (int i = 0; i < AllpassCount; i++)
            {
                m_allpasses[channel, i] = new Allpass();
            }
        }
    }

    public bool IsInitialized => m_initialized;

    public float Wet => System.Threading.Volatile.Read(ref m_wet);

    public float Dry => System.Threading.Volatile.Read(ref m_dry);

    /// Sizes the buffers for a rate. The lengths scale from the canonical tunings, so the tail is
    /// the same length in SECONDS whatever the rate.
    public void Initialize(uint sampleRate)
    {
        float scale = sampleRate / 44100.0f;

        for (int channel = 0; channel < 2; channel++)
        {
            uint spread = (channel == 1) ? StereoSpread : 0;

            for (int i = 0; i < CombCount; i++)
            {
                int length = System.Math.Max(4, (int)((CombTunings[i] + spread) * scale));
                m_combs[channel, i].Resize(length);
            }

            for (int i = 0; i < AllpassCount; i++)
            {
                int length = System.Math.Max(2, (int)((AllpassTunings[i] + spread) * scale));
                m_allpasses[channel, i].Resize(length);
            }
        }

        m_initialized = true;
    }

    public void SetParams(AudioReverbParams parameters)
    {
        float wet = Clamp(parameters.Wet, 0.0f, 1.0f);
        System.Threading.Volatile.Write(ref m_feedback,
            0.7f + (Clamp(parameters.RoomSize, 0.0f, 1.0f) * 0.28f));
        System.Threading.Volatile.Write(ref m_damp, Clamp(parameters.Damping, 0.0f, 1.0f) * 0.4f);
        System.Threading.Volatile.Write(ref m_wet, wet);
        System.Threading.Volatile.Write(ref m_dry,
            (parameters.Dry < 0.0f) ? (1.0f - wet) : Clamp(parameters.Dry, 0.0f, 1.0f));
    }

    /// Processes interleaved stereo: the output is the input at the dry level plus the tail at the
    /// wet one. A mono caller duplicates its channel.
    public void ProcessStereo(float* input, float* output, uint frameCount)
    {
        float dry = System.Threading.Volatile.Read(ref m_dry);
        float wet = System.Threading.Volatile.Read(ref m_wet);
        float damp = System.Threading.Volatile.Read(ref m_damp);
        float feedback = System.Threading.Volatile.Read(ref m_feedback);

        for (uint frame = 0; frame < frameCount; frame++)
        {
            float inLeft = input[(frame * 2) + 0];
            float inRight = input[(frame * 2) + 1];
            float feed = (inLeft + inRight) * FixedGain;

            float outLeft = 0.0f;
            float outRight = 0.0f;

            for (int i = 0; i < CombCount; i++)
            {
                outLeft += m_combs[0, i].Process(feed, damp, feedback);
                outRight += m_combs[1, i].Process(feed, damp, feedback);
            }

            for (int i = 0; i < AllpassCount; i++)
            {
                outLeft = m_allpasses[0, i].Process(outLeft);
                outRight = m_allpasses[1, i].Process(outRight);
            }

            output[(frame * 2) + 0] = (inLeft * dry) + (outLeft * wet * 3.0f);
            output[(frame * 2) + 1] = (inRight * dry) + (outRight * wet * 3.0f);
        }
    }

    /// Flushes a value that has decayed to nothing.
    ///
    /// A tail decays toward zero forever, and once it enters the denormal range the arithmetic can
    /// slow by orders of magnitude on some hardware, which turns a silent reverb into the most
    /// expensive thing in the mix.
    private static float Undenormal(float value)
        => ((value > -1.0e-18f) && (value < 1.0e-18f)) ? 0.0f : value;

    /// The Beef made these nested classes with the processing on the owner; the state and the step
    /// that advances it belong together, so each carries its own.
    private sealed class Comb
    {
        private float[] m_buffer = [];
        private int m_cursor;
        private float m_filterStore;

        public void Resize(int length)
        {
            // A new array is already zeroed, which is what the Beef's explicit clear loop did.
            m_buffer = new float[length];
            m_cursor = 0;
            m_filterStore = 0.0f;
        }

        public float Process(float input, float damp, float feedback)
        {
            float output = m_buffer[m_cursor];
            m_filterStore = Undenormal((output * (1.0f - damp)) + (m_filterStore * damp));
            m_buffer[m_cursor] = Undenormal(input + (m_filterStore * feedback));

            m_cursor++;
            if (m_cursor >= m_buffer.Length)
            {
                m_cursor = 0;
            }

            return output;
        }
    }

    private sealed class Allpass
    {
        private float[] m_buffer = [];
        private int m_cursor;

        public void Resize(int length)
        {
            m_buffer = new float[length];
            m_cursor = 0;
        }

        public float Process(float input)
        {
            float buffered = m_buffer[m_cursor];
            float output = buffered - input;
            m_buffer[m_cursor] = Undenormal(input + (buffered * 0.5f));

            m_cursor++;
            if (m_cursor >= m_buffer.Length)
            {
                m_cursor = 0;
            }

            return output;
        }
    }
}
