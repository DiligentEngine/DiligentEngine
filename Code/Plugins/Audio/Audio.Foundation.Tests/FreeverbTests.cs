using System;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Audio.Tests;

/// The reverberator's maths, with no audio backend anywhere near it.
public sealed unsafe class FreeverbTests
{
    private const int Frames = 512;

    private static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    /// The energy in a block, which is what a tail is measured by: its samples are signed and
    /// average to nothing.
    private static float Energy(float[] samples, int from = 0)
    {
        float total = 0.0f;
        for (int i = from; i < samples.Length; i++)
        {
            total += samples[i] * samples[i];
        }

        return total;
    }

    private static void Impulse(float[] samples)
    {
        samples.AsSpan().Clear();
        samples[0] = 1.0f;
        samples[1] = 1.0f;
    }

    /// Wet at nothing is a passthrough: the input comes out unchanged and nothing rings after it,
    /// so a reverb turned off costs the signal nothing.
    [Fact]
    public void NoWetIsAPassthrough()
    {
        FreeverbState reverb = new FreeverbState();
        reverb.Initialize(44100);
        Assert.True(reverb.IsInitialized);

        AudioReverbParams parameters = new AudioReverbParams { Wet = 0.0f };
        reverb.SetParams(parameters);

        float[] input = new float[Frames * 2];
        float[] output = new float[Frames * 2];
        Impulse(input);

        fixed (float* inputPtr = input)
        fixed (float* outputPtr = output)
        {
            reverb.ProcessStereo(inputPtr, outputPtr, Frames);
        }

        Assert.True(Near(output[0], 1.0f));
        Assert.True(Near(output[1], 1.0f));
        Assert.True(Near(Energy(output, 2), 0.0f));
    }

    /// With wet, energy is still there WELL PAST the impulse, which is what a tail is.
    [Fact]
    public void ATailRingsOnAfterTheImpulse()
    {
        FreeverbState reverb = new FreeverbState();
        reverb.Initialize(44100);

        AudioReverbParams parameters = new AudioReverbParams
        {
            Wet = 0.8f,
            RoomSize = 0.8f,
            Damping = 0.1f,
        };
        reverb.SetParams(parameters);

        float[] input = new float[Frames * 2];
        float[] silence = new float[Frames * 2];
        float[] output = new float[Frames * 2];
        Impulse(input);

        fixed (float* inputPtr = input)
        fixed (float* silencePtr = silence)
        fixed (float* outputPtr = output)
        {
            reverb.ProcessStereo(inputPtr, outputPtr, Frames);

            // About half a second later, there is still something there.
            float late = 0.0f;
            for (int block = 0; block < 40; block++)
            {
                reverb.ProcessStereo(silencePtr, outputPtr, Frames);
                if (block > 20)
                {
                    late += Energy(output);
                }
            }

            Assert.True(late > 1.0e-6f);
        }
    }

    /// A smaller room damped harder carries LESS energy in the same late window: that is what the
    /// two knobs are for.
    [Fact]
    public void DampingAndRoomSizeShortenTheTail()
    {
        float large = MeasureLateEnergy(0.8f, 0.1f);
        float small = MeasureLateEnergy(0.2f, 0.9f);
        Assert.True(small < (large * 0.5f));
    }

    private static float MeasureLateEnergy(float roomSize, float damping)
    {
        float[] input = new float[Frames * 2];
        float[] silence = new float[Frames * 2];
        float[] output = new float[Frames * 2];
        Impulse(input);

        FreeverbState reverb = new FreeverbState();
        reverb.Initialize(44100);

        AudioReverbParams parameters = new AudioReverbParams
        {
            Wet = 0.8f,
            RoomSize = roomSize,
            Damping = damping,
        };
        reverb.SetParams(parameters);

        fixed (float* inputPtr = input)
        fixed (float* silencePtr = silence)
        fixed (float* outputPtr = output)
        {
            reverb.ProcessStereo(inputPtr, outputPtr, Frames);

            float late = 0.0f;
            for (int block = 0; block < 40; block++)
            {
                reverb.ProcessStereo(silencePtr, outputPtr, Frames);
                if (block > 20)
                {
                    late += Energy(output);
                }
            }

            return late;
        }
    }

    /// The SEND form pins the dry to nothing: the voices' sends feed it alongside the dry path, so
    /// passing the dry signal through again would double it.
    [Fact]
    public void TheSendFormPassesNoDrySignalButStillRings()
    {
        FreeverbState reverb = new FreeverbState();
        reverb.Initialize(44100);

        AudioReverbParams parameters = new AudioReverbParams
        {
            Wet = 1.0f,
            Dry = 0.0f,
            RoomSize = 0.8f,
            Damping = 0.1f,
        };
        reverb.SetParams(parameters);

        Assert.True(Near(reverb.Dry, 0.0f));

        float[] input = new float[Frames * 2];
        float[] silence = new float[Frames * 2];
        float[] output = new float[Frames * 2];
        Impulse(input);

        fixed (float* inputPtr = input)
        fixed (float* silencePtr = silence)
        fixed (float* outputPtr = output)
        {
            reverb.ProcessStereo(inputPtr, outputPtr, Frames);
            Assert.True(Near(output[0], 0.0f));
            Assert.True(Near(output[1], 0.0f));

            float tail = 0.0f;
            for (int block = 0; block < 20; block++)
            {
                reverb.ProcessStereo(silencePtr, outputPtr, Frames);
                tail += Energy(output);
            }

            Assert.True(tail > 1.0e-6f);
        }
    }

    /// A dry left unset TRACKS one minus the wet, which is the insert mix: the wetter it gets, the
    /// less of the original comes through, and the total stays about level.
    [Fact]
    public void AnUnsetDryTracksTheWet()
    {
        FreeverbState reverb = new FreeverbState();
        reverb.Initialize(44100);

        AudioReverbParams parameters = new AudioReverbParams { Wet = 0.25f };
        reverb.SetParams(parameters);
        Assert.True(Near(reverb.Dry, 0.75f));

        parameters.Wet = 0.9f;
        reverb.SetParams(parameters);
        Assert.True(Near(reverb.Dry, 0.1f));
    }

    /// The parameters are CLAMPED, so a value outside its range settles at the edge rather than
    /// making the feedback greater than one, which would ring louder forever.
    [Fact]
    public void TheParametersAreClamped()
    {
        FreeverbState reverb = new FreeverbState();
        reverb.Initialize(44100);

        AudioReverbParams parameters = new AudioReverbParams
        {
            Wet = 5.0f,
            RoomSize = 5.0f,
            Damping = -1.0f,
        };
        reverb.SetParams(parameters);

        Assert.True(Near(reverb.Wet, 1.0f));
        Assert.True(Near(reverb.Dry, 0.0f));

        // And it stays finite under a long run at the extreme.
        float[] silence = new float[Frames * 2];
        float[] output = new float[Frames * 2];
        float[] input = new float[Frames * 2];
        Impulse(input);

        fixed (float* inputPtr = input)
        fixed (float* silencePtr = silence)
        fixed (float* outputPtr = output)
        {
            reverb.ProcessStereo(inputPtr, outputPtr, Frames);
            for (int block = 0; block < 100; block++)
            {
                reverb.ProcessStereo(silencePtr, outputPtr, Frames);
            }
        }

        foreach (float sample in output)
        {
            Assert.False(float.IsNaN(sample));
            Assert.True(Abs(sample) < 1000.0f);
        }
    }

    /// The buffers scale with the RATE, so the tail is the same length in seconds whatever the
    /// engine is running at.
    [Fact]
    public void TheTailIsTheSameLengthAtAnyRate()
    {
        float atStandard = MeasureTailSeconds(44100);
        float atHigher = MeasureTailSeconds(48000);
        Assert.True(Abs(atStandard - atHigher) < ((atStandard * 0.25f) + 0.1f));
    }

    private static float MeasureTailSeconds(uint sampleRate)
    {
        FreeverbState reverb = new FreeverbState();
        reverb.Initialize(sampleRate);

        AudioReverbParams parameters = new AudioReverbParams
        {
            Wet = 1.0f,
            RoomSize = 0.7f,
            Damping = 0.2f,
        };
        reverb.SetParams(parameters);

        // One block is a fixed number of FRAMES, so a higher rate needs more of them to cover the
        // same time. Measured in seconds, the two should agree.
        int frames = (int)(sampleRate / 20);
        float[] input = new float[frames * 2];
        float[] silence = new float[frames * 2];
        float[] output = new float[frames * 2];
        input[0] = 1.0f;
        input[1] = 1.0f;

        fixed (float* inputPtr = input)
        fixed (float* silencePtr = silence)
        fixed (float* outputPtr = output)
        {
            reverb.ProcessStereo(inputPtr, outputPtr, (uint)frames);

            int blocks = 0;
            for (; blocks < 200; blocks++)
            {
                reverb.ProcessStereo(silencePtr, outputPtr, (uint)frames);
                float energy = 0.0f;
                for (int i = 0; i < frames * 2; i++)
                {
                    energy += output[i] * output[i];
                }

                if (energy < 1.0e-9f)
                {
                    break;
                }
            }

            // Each block is a twentieth of a second at either rate.
            return blocks / 20.0f;
        }
    }

    /// The parameters are set from the game thread while the audio thread processes; a block reads
    /// them once. A block processed after SetParams uses the new values.
    [Fact]
    public void ParametersSetBetweenBlocksTakeEffectOnTheNextBlock()
    {
        FreeverbState reverb = new FreeverbState();
        reverb.Initialize(48000);
        AudioReverbParams dryOnly = new AudioReverbParams { Wet = 0.0f, Dry = 1.0f };
        reverb.SetParams(dryOnly);

        float[] input = new float[16];
        for (int i = 0; i < 16; i++)
        {
            input[i] = (0.25f * (i % 4)) - 0.3f;
        }

        float[] output = new float[16];
        fixed (float* inputPtr = input)
        fixed (float* outputPtr = output)
        {
            reverb.ProcessStereo(inputPtr, outputPtr, 8);
            for (int i = 0; i < 16; i++)
            {
                Assert.True(Abs(output[i] - input[i]) < 1.0e-5f,
                    "dry alone: the input as it was");
            }

            AudioReverbParams wetOnly = new AudioReverbParams { Wet = 1.0f, Dry = 0.0f };
            reverb.SetParams(wetOnly);
            Assert.True(Abs(reverb.Wet - 1.0f) < 1.0e-5f);
            Assert.True(Abs(reverb.Dry) < 1.0e-5f);

            reverb.ProcessStereo(inputPtr, outputPtr, 8);
            bool changed = false;
            for (int i = 0; i < 16; i++)
            {
                changed = changed || (Abs(output[i] - input[i]) > 1.0e-3f);
            }

            Assert.True(changed, "no dry path: what comes out is the tail");
        }
    }
}
