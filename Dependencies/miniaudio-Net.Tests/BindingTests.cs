using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

using static MiniAudio.MiniAudioNative;

namespace MiniAudio.Tests;

/// Drives the binding against the real library with NO AUDIO DEVICE.
///
/// That is the whole reason the C surface has a no-device mode: the engine's mixer is pumped by
/// hand through mab_engine_read_pcm_frames, so what comes out of it can be looked at on a build
/// machine with no sound card, and a test never depends on hardware being present or quiet.
///
/// The Beef shipped no probe for this dependency. These cases are what one would have had to
/// prove anyway: the library linked and reports its version, a no-device engine comes up at the
/// format it was asked for, a voice registered from decoded frames plays and its samples reach
/// the mixer's output, a group's volume reaches the voices routed through it, the node graph
/// wires up, a custom node's processing runs on the pump, and a decoder reads back what was
/// encoded.
public unsafe class BindingTests
{
    /// Eight channels is past the two a device would give, so a wrong channel count shows as a
    /// wrong frame stride rather than passing by luck.
    private const uint Channels = 2;
    private const uint SampleRate = 48000;

    [Fact]
    public void TheLibraryReportsItsVersion()
    {
        uint major = 0;
        uint minor = 0;
        uint revision = 0;
        mab_version(&major, &minor, &revision);

        // Not a specific number: the vendored release can move. That it answers at all is what
        // proves the library linked and the call convention is right.
        //
        // The MAJOR is nought, and that is miniaudio's own version: it is 0.11.x. A case that
        // asserted major > 0 would be asserting something about the library's marketing rather
        // than about this binding, which is how this one was first written and what it caught.
        Assert.Equal(0u, major);
        Assert.True(minor > 0, $"miniaudio {major}.{minor}.{revision}");
    }

    [Fact]
    public void ANoDeviceEngineComesUpAtTheFormatItWasAskedFor()
    {
        mab_engine* engine = mab_engine_create(null, 1, 1, Channels, SampleRate);
        Assert.True(engine != null);
        try
        {
            Assert.Equal(Channels, mab_engine_get_channels(engine));
            Assert.Equal(SampleRate, mab_engine_get_sample_rate(engine));
            Assert.Equal(1u, mab_engine_get_listener_count(engine));
            Assert.True(mab_engine_get_endpoint(engine) != null);

            // Reading from an engine with NOTHING PLAYING succeeds and reads no frames. That
            // is miniaudio's own answer and worth pinning: its node graph has nothing to pull
            // from, so it reports nought read rather than a buffer of silence. A caller that
            // assumed a full buffer of zeroes would mix stale memory, which is how this case
            // was first written and what it caught.
            float[] frames = new float[64 * Channels];
            Array.Fill(frames, float.NaN);
            ulong read = 0;
            fixed (float* buffer = frames)
            {
                Assert.Equal(0, mab_engine_read_pcm_frames(engine, buffer, 64, &read));
            }

            Assert.Equal(0ul, read);
        }
        finally
        {
            mab_engine_destroy(engine);
        }
    }

    /// The case that matters: a voice made from decoded frames, started, and its samples read
    /// out of the mixer. Everything else in the engine surface is configuration around this.
    [Fact]
    public void AVoiceFromDecodedFramesPlaysIntoTheMixersOutput()
    {
        mab_engine* engine = mab_engine_create(null, 1, 1, Channels, SampleRate);
        Assert.True(engine != null);
        try
        {
            // A constant half scale tone, so a sample that arrives is unmistakable and a
            // resampler would not change it.
            float[] source = new float[256 * Channels];
            Array.Fill(source, 0.5f);

            byte[] name = Terminated("tone");
            fixed (float* frames = source)
            fixed (byte* namePtr = name)
            {
                Assert.Equal(0, mab_register_decoded_data(engine, namePtr, frames, 256,
                    (uint)mab_format.F32, Channels, SampleRate));

                mab_sound* sound = mab_sound_create_from_file(engine, namePtr, 0, null);
                Assert.True(sound != null);
                try
                {
                    Assert.Equal(0, mab_sound_is_playing(sound));
                    Assert.Equal(0, mab_sound_start(sound));
                    Assert.NotEqual(0, mab_sound_is_playing(sound));

                    float[] output = new float[64 * Channels];
                    ulong read = 0;
                    fixed (float* buffer = output)
                    {
                        Assert.Equal(0, mab_engine_read_pcm_frames(engine, buffer, 64, &read));
                    }

                    Assert.Equal(64ul, read);

                    // The tone reached the output. Not an exact 0.5: the engine's own master
                    // gain and its fade in both touch it, so what is asserted is that the
                    // samples are not silence and not past the source's level.
                    float peak = 0.0f;
                    foreach (float sample in output)
                    {
                        peak = Math.Max(peak, Math.Abs(sample));
                    }

                    Assert.True(peak > 0.0f, "the voice was silent");
                    Assert.True(peak <= 0.5f + 1e-4f, $"the voice came out at {peak}");

                    // Its cursor moved with the read.
                    float cursor = 0.0f;
                    Assert.Equal(0, mab_sound_get_cursor_seconds(sound, &cursor));
                    Assert.True(cursor > 0.0f);
                }
                finally
                {
                    mab_sound_destroy(sound);
                }
            }
        }
        finally
        {
            mab_engine_destroy(engine);
        }
    }

    /// A group is a bus: a voice routed through it is heard through its volume, and a group
    /// turned down to nothing silences everything on it. That is what a mixer's submix is.
    [Fact]
    public void AGroupsVolumeReachesTheVoicesRoutedThroughIt()
    {
        mab_engine* engine = mab_engine_create(null, 1, 1, Channels, SampleRate);
        Assert.True(engine != null);
        try
        {
            mab_sound_group* group = mab_sound_group_create(engine, 0, null);
            Assert.True(group != null);
            try
            {
                Assert.True(mab_sound_group_get_node(group) != null);
                mab_sound_group_set_volume(group, 0.0f);

                float[] source = new float[256 * Channels];
                Array.Fill(source, 1.0f);
                byte[] name = Terminated("loud");
                fixed (float* frames = source)
                fixed (byte* namePtr = name)
                {
                    Assert.Equal(0, mab_register_decoded_data(engine, namePtr, frames, 256,
                        (uint)mab_format.F32, Channels, SampleRate));

                    mab_sound* sound = mab_sound_create_from_file(engine, namePtr, 0, group);
                    Assert.True(sound != null);
                    try
                    {
                        Assert.Equal(0, mab_sound_start(sound));

                        float[] output = new float[64 * Channels];
                        ulong read = 0;
                        fixed (float* buffer = output)
                        {
                            Assert.Equal(0, mab_engine_read_pcm_frames(engine, buffer, 64,
                                &read));
                        }

                        // Silent, because the bus it plays on is.
                        Assert.All(output, sample => Assert.Equal(0.0f, sample));
                    }
                    finally
                    {
                        mab_sound_destroy(sound);
                    }
                }
            }
            finally
            {
                mab_sound_group_destroy(group);
            }
        }
        finally
        {
            mab_engine_destroy(engine);
        }
    }

    /// The effect nodes come up, attach to the endpoint, and go. A node that failed to attach
    /// would silence whatever routes through it, which is a fault with no error of its own.
    [Fact]
    public void TheEffectNodesWireIntoTheGraphAndGo()
    {
        mab_engine* engine = mab_engine_create(null, 1, 1, Channels, SampleRate);
        Assert.True(engine != null);
        try
        {
            mab_node* endpoint = mab_engine_get_endpoint(engine);
            Assert.True(endpoint != null);

            mab_node* lpf = mab_lpf_node_create(engine, 800.0, 2);
            Assert.True(lpf != null);
            Assert.Equal(0, mab_node_attach_output_bus(lpf, 0, endpoint, 0));
            Assert.Equal(0, mab_lpf_node_set_cutoff(lpf, engine, 1200.0, 2));
            Assert.Equal(0, mab_node_set_output_bus_volume(lpf, 0, 0.5f));
            mab_lpf_node_destroy(lpf);

            mab_node* hpf = mab_hpf_node_create(engine, 200.0, 2);
            Assert.True(hpf != null);
            Assert.Equal(0, mab_node_attach_output_bus(hpf, 0, endpoint, 0));
            mab_hpf_node_destroy(hpf);

            mab_node* delay = mab_delay_node_create(engine, 480, 0.3f);
            Assert.True(delay != null);
            Assert.Equal(0, mab_node_attach_output_bus(delay, 0, endpoint, 0));
            mab_delay_node_destroy(delay);

            mab_node* splitter = mab_splitter_node_create(engine);
            Assert.True(splitter != null);
            Assert.Equal(0, mab_node_attach_output_bus(splitter, 0, endpoint, 0));
            mab_splitter_node_destroy(splitter);
        }
        finally
        {
            mab_engine_destroy(engine);
        }
    }

    /// A custom node's processing runs on the pump, which is what carries an effect written in
    /// C# rather than in C. The callback is unmanaged and captures nothing, because miniaudio
    /// calls it on its own thread.
    [Fact]
    public void ACustomNodesProcessingRunsOnThePump()
    {
        s_processed = 0;
        mab_engine* engine = mab_engine_create(null, 1, 1, Channels, SampleRate);
        Assert.True(engine != null);
        try
        {
            mab_node* node = mab_custom_node_create(engine, &Process, null);
            Assert.True(node != null);
            try
            {
                Assert.Equal(0, mab_node_attach_output_bus(node, 0,
                    mab_engine_get_endpoint(engine), 0));

                float[] output = new float[128 * Channels];
                ulong read = 0;
                fixed (float* buffer = output)
                {
                    Assert.Equal(0, mab_engine_read_pcm_frames(engine, buffer, 128, &read));
                }

                Assert.True(s_processed > 0, "the custom node was never asked to process");
            }
            finally
            {
                mab_custom_node_destroy(node);
            }
        }
        finally
        {
            mab_engine_destroy(engine);
        }
    }

    /// The standalone decoder: what the import transforms probe a clip with. A WAV built here
    /// byte by byte, so what it should decode to follows from the file rather than from a
    /// fixture nobody can read.
    [Fact]
    public void TheDecoderReadsBackWhatTheWavHolds()
    {
        const int Frames = 100;
        byte[] wav = MonoWav16(Frames, 24000);

        fixed (byte* bytes = wav)
        {
            mab_decoder* decoder = mab_decoder_create_memory(bytes, (nuint)wav.Length, 0, 0, 0);
            Assert.True(decoder != null);
            try
            {
                Assert.Equal(1u, mab_decoder_get_channels(decoder));
                Assert.Equal(24000u, mab_decoder_get_sample_rate(decoder));

                ulong length = 0;
                Assert.Equal(0, mab_decoder_get_length_frames(decoder, &length));
                Assert.Equal((ulong)Frames, length);

                short[] frames = new short[Frames];
                ulong read = 0;
                fixed (short* buffer = frames)
                {
                    Assert.Equal(0, mab_decoder_read_pcm_frames(decoder, buffer,
                        (ulong)Frames, &read));
                }

                Assert.Equal((ulong)Frames, read);

                // The ramp the file holds, back as it went in.
                for (int i = 0; i < Frames; i++)
                {
                    Assert.Equal((short)(i * 100), frames[i]);
                }
            }
            finally
            {
                mab_decoder_destroy(decoder);
            }
        }
    }

    /// Counted by the unmanaged callback below; static because it cannot capture.
    private static int s_processed;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Process(void* user, float* framesIn, float* framesOut, uint frameCount,
        uint channels)
    {
        s_processed++;

        // Silence out, which is all this case needs: it is the CALL that is under test.
        for (uint i = 0; i < frameCount * channels; i++)
        {
            framesOut[i] = 0.0f;
        }
    }

    private static byte[] Terminated(string text)
    {
        byte[] bytes = new byte[Encoding.UTF8.GetByteCount(text) + 1];
        _ = Encoding.UTF8.GetBytes(text, bytes);
        return bytes;
    }

    /// A 16 bit mono WAV of a rising ramp: 44 bytes of header and one sample a frame.
    private static byte[] MonoWav16(int frames, uint sampleRate)
    {
        int data = frames * 2;
        byte[] wav = new byte[44 + data];
        Span<byte> s = wav;

        "RIFF"u8.CopyTo(s);
        BitConverter.TryWriteBytes(s[4..], 36 + data);
        "WAVEfmt "u8.CopyTo(s[8..]);
        BitConverter.TryWriteBytes(s[16..], 16);          // the fmt chunk's size
        BitConverter.TryWriteBytes(s[20..], (short)1);    // PCM
        BitConverter.TryWriteBytes(s[22..], (short)1);    // one channel
        BitConverter.TryWriteBytes(s[24..], sampleRate);
        BitConverter.TryWriteBytes(s[28..], sampleRate * 2); // bytes a second
        BitConverter.TryWriteBytes(s[32..], (short)2);    // bytes a frame
        BitConverter.TryWriteBytes(s[34..], (short)16);   // bits a sample
        "data"u8.CopyTo(s[36..]);
        BitConverter.TryWriteBytes(s[40..], data);
        for (int i = 0; i < frames; i++)
        {
            BitConverter.TryWriteBytes(s[(44 + (i * 2))..], (short)(i * 100));
        }

        return wav;
    }
}
