using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core.IO;
using MiniAudio;

using static MiniAudio.MiniAudioNative;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Audio;

/// Decodes a container a piece at a time as interleaved float PCM in its own channel count, from
/// bytes held in memory or from a stream: a streamed clip, or one kept compressed. One thread uses
/// it at a time; it allocates nothing of its own once open.
///
/// The Beef handed miniaudio `this` as the callbacks' user pointer; here it is a GCHandle, held
/// while open, and the callbacks are [UnmanagedCallersOnly] statics, as the engine's own bridges
/// are. Disposing closes it, where the Beef's destructor did; an open decoder is rooted by its
/// handle, so one never closed is never collected.
public sealed unsafe class AudioStreamDecoder : IDisposable
{
    private mab_decoder* m_decoder;
    private ReadOnlyMemory<byte> m_bytes;

    /// The bytes as a list (a clip's encoded data), read where they are, else null.
    private List<byte>? m_list;
    private ulong m_position; // in the bytes
    private IStream? m_stream; // OWNED
    private GCHandle m_self;

    public bool IsOpen => m_decoder is not null;

    public uint Channels { get; private set; }

    public uint SampleRate { get; private set; }

    /// 0 when the container cannot tell (some mp3s).
    public ulong FrameCount { get; private set; }

    /// Over <paramref name="bytes"/>, which outlive the decoder. False when they are not decodable
    /// audio.
    public bool OpenMemory(ReadOnlyMemory<byte> bytes)
    {
        Close();
        m_bytes = bytes;
        return Open(&ReadMemory, &SeekMemory);
    }

    /// Over <paramref name="bytes"/>, which outlive the decoder and do not change while it is
    /// open: a clip's encoded data, read in place rather than copied. False when they are not
    /// decodable audio.
    public bool OpenMemory(List<byte> bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        Close();
        m_list = bytes;
        return Open(&ReadMemory, &SeekMemory);
    }

    /// Over <paramref name="stream"/>, which the decoder now OWNS (disposed on close, or at once
    /// when it is refused). False when it is not decodable audio.
    public bool OpenStream(IStream? stream)
    {
        Close();
        if (stream == null)
        {
            return false;
        }

        m_stream = stream;
        if (!stream.IsValid)
        {
            Close();
            return false;
        }

        return Open(&ReadStream, &SeekStream);
    }

    public void Close()
    {
        CloseNative();
        (m_stream as IDisposable)?.Dispose();
        m_stream = null;
        m_bytes = default;
        m_list = null;
        m_position = 0;
        Channels = 0;
        SampleRate = 0;
        FrameCount = 0;
    }

    public void Dispose()
    {
        Close();
        GC.SuppressFinalize(this);
    }

    /// Reads up to <paramref name="frames"/> frames into <paramref name="outSamples"/>
    /// (frames * Channels floats); fewer at the end.
    public ulong Read(float* outSamples, ulong frames)
    {
        if ((m_decoder is null) || (frames == 0))
        {
            return 0;
        }

        ulong read = 0;
        _ = mab_decoder_read_pcm_frames(m_decoder, outSamples, frames, &read);
        return read;
    }

    /// Moves to frame <paramref name="frame"/>; false when the container cannot.
    public bool SeekToFrame(ulong frame) =>
        (m_decoder is not null) && (mab_decoder_seek_to_frame(m_decoder, frame) == 0);

    private bool Open(delegate* unmanaged[Cdecl]<void*, void*, nuint, nuint> read,
        delegate* unmanaged[Cdecl]<void*, long, int, int> seek)
    {
        m_self = GCHandle.Alloc(this);
        m_decoder = mab_decoder_create_callbacks(read, seek, (void*)GCHandle.ToIntPtr(m_self),
            (uint)mab_format.F32, 0, 0);
        if (m_decoder is not null)
        {
            Channels = mab_decoder_get_channels(m_decoder);
            SampleRate = mab_decoder_get_sample_rate(m_decoder);
            ulong frames = 0;
            if (mab_decoder_get_length_frames(m_decoder, &frames) == 0)
            {
                FrameCount = frames;
            }
        }

        if ((m_decoder is null) || (Channels == 0) || (SampleRate == 0))
        {
            Close();
            return false;
        }

        return true;
    }

    /// The native half: the decoder and the handle its callbacks reach this through.
    private void CloseNative()
    {
        if (m_decoder is not null)
        {
            mab_decoder_destroy(m_decoder);
        }

        m_decoder = null;
        if (m_self.IsAllocated)
        {
            m_self.Free();
        }
    }

    /// The bytes an OpenMemory gave, whichever form they came in.
    private ReadOnlySpan<byte> Bytes =>
        (m_list is not null) ? CollectionsMarshal.AsSpan(m_list) : m_bytes.Span;

    private static AudioStreamDecoder Self(void* user) =>
        (AudioStreamDecoder)GCHandle.FromIntPtr((nint)user).Target!;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nuint ReadMemory(void* user, void* outBytes, nuint bytes)
    {
        AudioStreamDecoder self = Self(user);
        ReadOnlySpan<byte> all = self.Bytes;
        ulong length = (ulong)all.Length;
        ulong left = length - System.Math.Min(self.m_position, length);
        int count = (int)System.Math.Min(left, (ulong)bytes);
        if (count > 0)
        {
            all.Slice((int)self.m_position, count)
                .CopyTo(new Span<byte>(outBytes, count));
        }

        self.m_position += (ulong)count;
        return (nuint)count;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int SeekMemory(void* user, long offset, int origin)
    {
        AudioStreamDecoder self = Self(user);
        long length = self.Bytes.Length;
        long start = (origin == (int)mab_seek_origin.Start) ? 0
            : (origin == (int)mab_seek_origin.Current) ? (long)self.m_position : length;
        long target = start + offset;
        if ((target < 0) || (target > length))
        {
            return 0;
        }

        self.m_position = (ulong)target;
        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nuint ReadStream(void* user, void* outBytes, nuint bytes)
    {
        int got = Self(user).m_stream!.Read(new Span<byte>(outBytes, (int)bytes));
        return (got > 0) ? (nuint)got : 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int SeekStream(void* user, long offset, int origin)
    {
        SeekOrigin mapped = (origin == (int)mab_seek_origin.Start) ? SeekOrigin.Begin
            : (origin == (int)mab_seek_origin.Current) ? SeekOrigin.Current : SeekOrigin.End;
        return (Self(user).m_stream!.Seek(offset, mapped) >= 0) ? 1 : 0;
    }
}
