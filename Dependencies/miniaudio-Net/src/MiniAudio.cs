using System.Runtime.InteropServices;

namespace MiniAudio;

/*
 * The HANDLE SURFACE over miniaudio, as declared in miniaudio_beef.h.
 *
 * miniaudio's own API is config struct heavy: nearly every object is created by filling a large
 * nested configuration and handing it a caller allocated instance. Mirroring those layouts here
 * would mean tracking a dozen of them exactly, and any drift between the two would be silent
 * memory corruption rather than a compile error. So the C side owns every allocation and only
 * opaque pointers and scalars cross.
 *
 * A result of nought is success, which is miniaudio's own convention.
 */

/// The engine's mixer, its device, and its resource manager.
public readonly struct mab_engine;

/// One playing voice.
public readonly struct mab_sound;

/// A bus: a sound to miniaudio, and a node like any other.
public readonly struct mab_sound_group;

/// A standalone decoder, for probing and for the import transforms.
public readonly struct mab_decoder;

/// Anything that can be wired into the graph.
public readonly struct mab_node;

/// The bridge that lets a streamed voice page out of the engine's own file system.
public readonly struct mab_vfs;

/// The sample format, as miniaudio numbers them.
public enum mab_format : uint
{
    Unknown = 0,
    U8 = 1,
    S16 = 2,
    S24 = 3,
    S32 = 4,
    F32 = 5,
}

/// How a spatialised voice falls off with distance.
public enum mab_attenuation : uint
{
    None = 0,
    Inverse = 1,
    Linear = 2,
    Exponential = 3,
}

/// What a seek offset is measured from, as the bridge receives it.
public enum mab_seek_origin
{
    Start = 0,
    Current = 1,
    End = 2,
}

/// What the file system bridge answers with.
///
/// These are called from miniaudio's OWN JOB THREADS, which page a streamed voice in, so an
/// implementation must be safe to call from a thread it does not own. A handle is whatever the
/// open answers.
///
/// The Beef declared these as `function` pointers; the C# counterpart is an unmanaged function
/// pointer, which means the managed implementations carry [UnmanagedCallersOnly] and capture
/// nothing. That is not a restriction the binding adds: a callback miniaudio invokes on its own
/// thread could never have been a closure.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct mab_vfs_callbacks
{
    /// Null means the path is not there.
    public delegate* unmanaged[Cdecl]<void*, byte*, void*> OnOpen;

    public delegate* unmanaged[Cdecl]<void*, void*, void> OnClose;

    /// How many bytes were actually read; short means the end.
    public delegate* unmanaged[Cdecl]<void*, void*, void*, nuint, nuint> OnRead;

    /// Nought on success.
    public delegate* unmanaged[Cdecl]<void*, void*, long, int, int> OnSeek;

    /// The cursor, or negative on failure.
    public delegate* unmanaged[Cdecl]<void*, void*, long> OnTell;

    /// The size in bytes, or negative when it is not known.
    public delegate* unmanaged[Cdecl]<void*, void*, long> OnSize;
}

public static unsafe partial class MiniAudioNative
{
    /// A voice DECODES AS IT PLAYS from its source rather than being held decoded.
    public const uint MAB_SOUND_FLAG_STREAM = 0x00000001;

    /// Decode the whole thing up front.
    public const uint MAB_SOUND_FLAG_DECODE = 0x00000002;

    /// Load on a worker rather than blocking the caller.
    public const uint MAB_SOUND_FLAG_ASYNC = 0x00000004;

    /// No resampler at all, which is cheaper for a voice that never changes pitch.
    public const uint MAB_SOUND_FLAG_NO_PITCH = 0x00000010;

    /// No spatialisation, for a voice that is always heard flat.
    public const uint MAB_SOUND_FLAG_NO_SPATIALIZATION = 0x00004000;

    private const string LibraryName = "miniaudio";

    // ---- the file system bridge ----

    [LibraryImport(LibraryName)]
    public static partial mab_vfs* mab_vfs_create(mab_vfs_callbacks* callbacks, void* user);

    [LibraryImport(LibraryName)]
    public static partial void mab_vfs_destroy(mab_vfs* vfs);

    // ---- the engine ----

    /// A NO DEVICE engine plays nothing and is pumped by hand through the read below, which
    /// is what makes the mixer testable without an audio device at all.
    [LibraryImport(LibraryName)]
    public static partial mab_engine* mab_engine_create(mab_vfs* vfs, uint listenerCount,
        int noDevice, uint channels, uint sampleRate);

    [LibraryImport(LibraryName)]
    public static partial void mab_engine_destroy(mab_engine* engine);

    [LibraryImport(LibraryName)]
    public static partial uint mab_engine_get_channels(mab_engine* engine);

    [LibraryImport(LibraryName)]
    public static partial uint mab_engine_get_sample_rate(mab_engine* engine);

    [LibraryImport(LibraryName)]
    public static partial uint mab_engine_get_listener_count(mab_engine* engine);

    [LibraryImport(LibraryName)]
    public static partial void mab_engine_set_volume(mab_engine* engine, float volume);

    /// Stops the engine's device and starts it again, every sound kept where it is.
    [LibraryImport(LibraryName)]
    public static partial int mab_engine_stop(mab_engine* engine);

    [LibraryImport(LibraryName)]
    public static partial int mab_engine_start(mab_engine* engine);

    [LibraryImport(LibraryName)]
    public static partial int mab_engine_read_pcm_frames(mab_engine* engine, void* framesOut,
        ulong frameCount, ulong* framesRead);

    /// The graph's endpoint, which is what a bus with no effects attaches to.
    [LibraryImport(LibraryName)]
    public static partial mab_node* mab_engine_get_endpoint(mab_engine* engine);

    [LibraryImport(LibraryName)]
    public static partial void mab_engine_listener_set_position(mab_engine* engine, uint index,
        float x, float y, float z);

    [LibraryImport(LibraryName)]
    public static partial void mab_engine_listener_set_direction(mab_engine* engine, uint index,
        float x, float y, float z);

    [LibraryImport(LibraryName)]
    public static partial void mab_engine_listener_set_world_up(mab_engine* engine, uint index,
        float x, float y, float z);

    [LibraryImport(LibraryName)]
    public static partial void mab_engine_listener_set_velocity(mab_engine* engine, uint index,
        float x, float y, float z);

    [LibraryImport(LibraryName)]
    public static partial void mab_engine_listener_set_enabled(mab_engine* engine, uint index,
        int enabled);

    /// The resource manager holds these BY REFERENCE, so the bytes must outlive every voice
    /// playing them.
    [LibraryImport(LibraryName)]
    public static partial int mab_register_encoded_data(mab_engine* engine, byte* name,
        void* data, nuint sizeInBytes);

    [LibraryImport(LibraryName)]
    public static partial int mab_register_decoded_data(mab_engine* engine, byte* name,
        void* frames, ulong frameCount, uint format, uint channels, uint sampleRate);

    // ---- sounds and groups ----

    [LibraryImport(LibraryName)]
    public static partial mab_sound* mab_sound_create_from_file(mab_engine* engine, byte* name,
        uint flags, mab_sound_group* group);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_destroy(mab_sound* sound);

    [LibraryImport(LibraryName)]
    public static partial mab_node* mab_sound_get_node(mab_sound* sound);

    [LibraryImport(LibraryName)]
    public static partial int mab_sound_start(mab_sound* sound);

    [LibraryImport(LibraryName)]
    public static partial int mab_sound_stop_with_fade_ms(mab_sound* sound, ulong milliseconds);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_fade_in_ms(mab_sound* sound, float from, float to,
        ulong milliseconds);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_reset_stop_time_and_fade(mab_sound* sound);

    [LibraryImport(LibraryName)]
    public static partial int mab_sound_is_playing(mab_sound* sound);

    [LibraryImport(LibraryName)]
    public static partial int mab_sound_at_end(mab_sound* sound);

    [LibraryImport(LibraryName)]
    public static partial int mab_sound_get_cursor_seconds(mab_sound* sound, float* cursor);

    /// miniaudio's own, which the bundled library exports on every platform: a mab_sound is an
    /// ma_sound. A streamed clip may land at the nearest block its codec can seek to.
    [LibraryImport(LibraryName)]
    public static partial int ma_sound_seek_to_second(mab_sound* sound, float seconds);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_volume(mab_sound* sound, float volume);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_pitch(mab_sound* sound, float pitch);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_pan(mab_sound* sound, float pan);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_looping(mab_sound* sound, int looping);

    [LibraryImport(LibraryName)]
    public static partial int mab_sound_set_loop_point_frames(mab_sound* sound, ulong beginFrame,
        ulong endFrame);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_spatialization_enabled(mab_sound* sound,
        int enabled);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_positioning_absolute(mab_sound* sound);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_position(mab_sound* sound, float x, float y,
        float z);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_velocity(mab_sound* sound, float x, float y,
        float z);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_attenuation_model(mab_sound* sound, uint model);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_min_distance(mab_sound* sound, float distance);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_max_distance(mab_sound* sound, float distance);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_rolloff(mab_sound* sound, float rolloff);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_doppler_factor(mab_sound* sound, float factor);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_set_cone(mab_sound* sound, float innerRadians,
        float outerRadians, float outerGain);

    [LibraryImport(LibraryName)]
    public static partial mab_sound_group* mab_sound_group_create(mab_engine* engine, uint flags,
        mab_node* parent);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_group_destroy(mab_sound_group* group);

    [LibraryImport(LibraryName)]
    public static partial mab_node* mab_sound_group_get_node(mab_sound_group* group);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_group_set_volume(mab_sound_group* group, float volume);

    [LibraryImport(LibraryName)]
    public static partial int mab_sound_group_start(mab_sound_group* group);

    [LibraryImport(LibraryName)]
    public static partial int mab_sound_group_stop(mab_sound_group* group);

    /// A group IS a sound, so the same fade then stop declick applies: halting the group node
    /// freezes every voice routed through it in place.
    [LibraryImport(LibraryName)]
    public static partial int mab_sound_group_stop_with_fade_ms(mab_sound_group* group,
        ulong milliseconds);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_group_set_fade_in_ms(mab_sound_group* group, float from,
        float to, ulong milliseconds);

    [LibraryImport(LibraryName)]
    public static partial void mab_sound_group_reset_stop_time_and_fade(mab_sound_group* group);

    // ---- the node graph ----

    [LibraryImport(LibraryName)]
    public static partial int mab_node_attach_output_bus(mab_node* node, uint outputBus,
        mab_node* other, uint otherInputBus);

    [LibraryImport(LibraryName)]
    public static partial int mab_node_set_output_bus_volume(mab_node* node, uint outputBus,
        float volume);

    [LibraryImport(LibraryName)]
    public static partial mab_node* mab_lpf_node_create(mab_engine* engine, double cutoff,
        uint order);

    [LibraryImport(LibraryName)]
    public static partial int mab_lpf_node_set_cutoff(mab_node* node, mab_engine* engine,
        double cutoff, uint order);

    [LibraryImport(LibraryName)]
    public static partial void mab_lpf_node_destroy(mab_node* node);

    [LibraryImport(LibraryName)]
    public static partial mab_node* mab_hpf_node_create(mab_engine* engine, double cutoff,
        uint order);

    [LibraryImport(LibraryName)]
    public static partial void mab_hpf_node_destroy(mab_node* node);

    [LibraryImport(LibraryName)]
    public static partial mab_node* mab_delay_node_create(mab_engine* engine, uint delayFrames,
        float decay);

    [LibraryImport(LibraryName)]
    public static partial void mab_delay_node_destroy(mab_node* node);

    [LibraryImport(LibraryName)]
    public static partial mab_node* mab_splitter_node_create(mab_engine* engine);

    [LibraryImport(LibraryName)]
    public static partial void mab_splitter_node_destroy(mab_node* node);

    /// A node whose processing lives outside C, which is what carries a reverb written here.
    /// It processes CONTINUOUSLY, so a tail keeps ringing after its input stops.
    ///
    /// One block of it runs on the AUDIO THREAD: the frames are interleaved at the engine's own
    /// channel count, and it must neither allocate nor block, because everything else waiting on
    /// the mixer is waiting on this.
    [LibraryImport(LibraryName)]
    public static partial mab_node* mab_custom_node_create(mab_engine* engine,
        delegate* unmanaged[Cdecl]<void*, float*, float*, uint, uint, void> process, void* user);

    [LibraryImport(LibraryName)]
    public static partial void mab_custom_node_destroy(mab_node* node);

    // ---- decoding ----

    /// Channels and a rate of nought keep the source's own.
    [LibraryImport(LibraryName)]
    public static partial mab_decoder* mab_decoder_create_memory(void* data, nuint sizeInBytes,
        uint format, uint channels, uint sampleRate);

    /// Over `read` and `seek`, which reach `user`; it and what it reads stay alive until
    /// destroyed. `read` is a byte source a decoder pulls from (user, outBytes, bytes), returning
    /// how many it read; `seek` (user, offset, origin as a mab_seek_origin) answers nonzero on
    /// success. The Beef's mab_decoder_read_proc and mab_decoder_seek_proc typealiases.
    [LibraryImport(LibraryName)]
    public static partial mab_decoder* mab_decoder_create_callbacks(
        delegate* unmanaged[Cdecl]<void*, void*, nuint, nuint> read,
        delegate* unmanaged[Cdecl]<void*, long, int, int> seek, void* user, uint format,
        uint channels, uint sampleRate);

    /// Moves to frame `frame`; miniaudio's result, nought on success.
    [LibraryImport(LibraryName)]
    public static partial int mab_decoder_seek_to_frame(mab_decoder* decoder, ulong frame);

    [LibraryImport(LibraryName)]
    public static partial void mab_decoder_destroy(mab_decoder* decoder);

    [LibraryImport(LibraryName)]
    public static partial uint mab_decoder_get_channels(mab_decoder* decoder);

    [LibraryImport(LibraryName)]
    public static partial uint mab_decoder_get_sample_rate(mab_decoder* decoder);

    [LibraryImport(LibraryName)]
    public static partial int mab_decoder_get_length_frames(mab_decoder* decoder,
        ulong* frameCount);

    [LibraryImport(LibraryName)]
    public static partial int mab_decoder_read_pcm_frames(mab_decoder* decoder, void* framesOut,
        ulong frameCount, ulong* framesRead);

    /// miniaudio's own version, so a mismatch between this binding and the library it was
    /// generated against is visible rather than mysterious.
    [LibraryImport(LibraryName)]
    public static partial void mab_version(uint* major, uint* minor, uint* revision);
}
