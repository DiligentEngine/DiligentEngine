using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MiniAudio;
using Xunit;

using static MiniAudio.MiniAudioNative;

namespace Diligent.Audio.Tests;

/// The binding itself: that the native library links, and that a headless engine comes up.
///
/// These call the C surface directly rather than through the engine, so a link or ABI fault shows
/// up here rather than as a mysterious failure somewhere in the mixer.
public sealed unsafe class MiniaudioBindingTests
{
    private static int s_processedFrames;

    [Fact]
    public void TheLibraryLinksAndReportsItsVersion()
    {
        uint major = 0;
        uint minor = 0;
        uint revision = 0;
        mab_version(&major, &minor, &revision);

        // The binding was generated against 0.11.x, and a major change would break it.
        Assert.Equal(0u, major);
        Assert.Equal(11u, minor);
    }

    /// A HEADLESS engine opens no device at all and is pumped by hand, which is what makes the
    /// mixer testable on a machine with no sound card and in a build with no audio at all.
    [Fact]
    public void AHeadlessEngineComesUpAtTheRateItWasAsked()
    {
        mab_engine* engine = mab_engine_create(null, 1, 1, 2, 48000);
        Assert.True(engine != null);
        try
        {
            Assert.Equal(2u, mab_engine_get_channels(engine));
            Assert.Equal(48000u, mab_engine_get_sample_rate(engine));
            Assert.Equal(1u, mab_engine_get_listener_count(engine));
        }
        finally
        {
            mab_engine_destroy(engine);
        }
    }

    /// A graph with NOTHING ATTACHED produces nothing, rather than a block of silence: the read
    /// succeeds and answers no frames at all. A pump loop therefore has to treat a read of nought
    /// as the end of what there is, not as a failure to make progress.
    [Fact]
    public void AnEmptyGraphProducesNothingRatherThanSilence()
    {
        mab_engine* engine = mab_engine_create(null, 1, 1, 2, 48000);
        Assert.True(engine != null);
        try
        {
            float* frames = stackalloc float[512 * 2];
            ulong read = 0;
            Assert.Equal(0, mab_engine_read_pcm_frames(engine, frames, 512, &read));
            Assert.Equal(0ul, read);
        }
        finally
        {
            mab_engine_destroy(engine);
        }
    }

    /// The graph's endpoint exists on a headless engine too, so a bus has something to attach to
    /// whether or not a device was opened.
    [Fact]
    public void AHeadlessEngineStillHasAGraphEndpoint()
    {
        mab_engine* engine = mab_engine_create(null, 1, 1, 2, 48000);
        Assert.True(engine != null);
        try
        {
            Assert.True(mab_engine_get_endpoint(engine) != null);
        }
        finally
        {
            mab_engine_destroy(engine);
        }
    }

    [Fact]
    public void AGroupWiresIntoTheGraphAndBackOut()
    {
        mab_engine* engine = mab_engine_create(null, 1, 1, 2, 48000);
        Assert.True(engine != null);
        try
        {
            mab_sound_group* group = mab_sound_group_create(engine, 0, null);
            Assert.True(group != null);
            try
            {
                mab_node* node = mab_sound_group_get_node(group);
                Assert.True(node != null);
                Assert.Equal(0, mab_node_attach_output_bus(node, 0,
                    mab_engine_get_endpoint(engine), 0));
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

    /// The effect nodes are created against the engine, so they inherit its channel count and rate
    /// rather than being told them twice.
    [Fact]
    public void TheEffectNodesBuildAgainstTheEngine()
    {
        mab_engine* engine = mab_engine_create(null, 1, 1, 2, 48000);
        Assert.True(engine != null);
        try
        {
            mab_node* lowpass = mab_lpf_node_create(engine, 800.0, 2);
            Assert.True(lowpass != null);
            Assert.Equal(0, mab_lpf_node_set_cutoff(lowpass, engine, 400.0, 2));
            mab_lpf_node_destroy(lowpass);

            mab_node* highpass = mab_hpf_node_create(engine, 200.0, 2);
            Assert.True(highpass != null);
            mab_hpf_node_destroy(highpass);

            mab_node* delay = mab_delay_node_create(engine, 4800, 0.4f);
            Assert.True(delay != null);
            mab_delay_node_destroy(delay);

            mab_node* splitter = mab_splitter_node_create(engine);
            Assert.True(splitter != null);
            mab_splitter_node_destroy(splitter);
        }
        finally
        {
            mab_engine_destroy(engine);
        }
    }

    /// A custom node's processing runs on the AUDIO THREAD, and here that is the pumping thread,
    /// so the count is observable straight after.
    [Fact]
    public void ACustomNodeProcessesWhatTheEngineMixes()
    {
        mab_engine* engine = mab_engine_create(null, 1, 1, 2, 48000);
        Assert.True(engine != null);
        try
        {
            s_processedFrames = 0;
            mab_node* node = mab_custom_node_create(engine, &CountFrames, null);
            Assert.True(node != null);
            try
            {
                Assert.Equal(0, mab_node_attach_output_bus(node, 0,
                    mab_engine_get_endpoint(engine), 0));

                float* frames = stackalloc float[256 * 2];
                ulong read = 0;
                Assert.Equal(0, mab_engine_read_pcm_frames(engine, frames, 256, &read));
                Assert.Equal(256ul, read);

                // It processes CONTINUOUSLY, so it runs even with nothing feeding it.
                Assert.True(s_processedFrames > 0);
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

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void CountFrames(void* user, float* framesIn, float* framesOut,
        uint frameCount, uint channels)
    {
        s_processedFrames += (int)frameCount;
        long bytes = (long)frameCount * channels * sizeof(float);
        System.Buffer.MemoryCopy(framesIn, framesOut, bytes, bytes);
    }
}
