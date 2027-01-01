using System;
using System.Threading;

namespace Diligent.Audio;

/// A clip decoded ahead of the voice that plays it, for a streamed clip and one kept compressed.
///
/// A ring of blocks of decoded frames, about a second, with ONE writer (Fill, run by a job on the
/// global job system, or by the engine's update where there is no worker) and ONE reader (the
/// backend's mixing thread, through IAudioPcmSource), without locks. A seek bumps an epoch: the
/// writer decodes from the new place and tags its blocks with it, and the reader drops blocks of
/// an older one. Looping and loop points are the writer's: it wraps the decoder, so the reader
/// only ever sees frames in order, and the stream ends only when it does not loop.
///
/// The Beef's atomic loads and stores with an order are Volatile reads (acquire) and writes
/// (release) here, its relaxed ones Volatile as well, which costs nothing on the targets that
/// matter. IDisposable where the Beef's destructor deleted the decoder.
public sealed unsafe class AudioPcmStream : IAudioPcmSource, IDisposable
{
    public const uint BlockFrames = 2048;

    private readonly AudioStreamDecoder m_decoder = new AudioStreamDecoder();
    private uint m_channels;
    private uint m_sampleRate;

    /// The blocks' frames, BlockFrames each.
    private float[] m_samples = [];
    private Block[] m_blocks = [];

    // Shared between the threads: read and written atomically.

    /// Blocks written (the writer's).
    private ulong m_write;

    /// Blocks read (the reader's).
    private ulong m_read;

    /// Bumped by each seek.
    private ulong m_epoch;
    private ulong m_seekFrame;
    private bool m_looping;
    private ulong m_loopStart;
    private ulong m_loopEnd;

    /// The clip's frames, once known.
    private ulong m_length;

    // The writer's own.
    private ulong m_fillEpoch;

    /// The decoder's frame.
    private ulong m_position;
    private bool m_decoderDone;

    /// The last seek failed: the next block is an empty one marked as the end.
    private bool m_seekFailed;

    // The reader's own, and what it tells.

    /// Frames read of the current block.
    private uint m_offset;
    private ulong m_cursor;
    private ulong m_endedEpoch = ulong.MaxValue;

    public uint Channels => m_channels;

    public uint SampleRate => m_sampleRate;

    public float CursorSeconds => (m_sampleRate > 0)
        ? (float)((double)Volatile.Read(ref m_cursor) / m_sampleRate)
        : 0.0f;

    /// Whether a fill would decode anything: a block free, or a seek not yet taken.
    public bool WantsFill
    {
        get
        {
            if (Volatile.Read(ref m_epoch) != m_fillEpoch)
            {
                return true;
            }

            return !m_decoderDone
                && ((Volatile.Read(ref m_write) - Volatile.Read(ref m_read))
                    < (ulong)m_blocks.Length);
        }
    }

    public bool Ended => Volatile.Read(ref m_endedEpoch) == Volatile.Read(ref m_epoch);

    /// Over <paramref name="clip"/>'s stream source, or its bytes when it keeps them compressed
    /// (which then outlive the stream). False when they do not decode.
    public bool Open(AudioClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);

        bool opened = (clip.Stream && (clip.StreamSource is not null))
            ? m_decoder.OpenStream(clip.StreamSource.OpenStream())
            : m_decoder.OpenMemory(clip.EncodedData);
        if (!opened)
        {
            return false;
        }

        m_channels = m_decoder.Channels;
        m_sampleRate = m_decoder.SampleRate;
        Volatile.Write(ref m_length, m_decoder.FrameCount);

        // About a second of blocks, and never fewer than four.
        uint count = System.Math.Max(4u, ((m_sampleRate + BlockFrames - 1) / BlockFrames) + 1);
        m_blocks = new Block[count];
        m_samples = new float[count * BlockFrames * m_channels];
        return true;
    }

    public void Dispose() => m_decoder.Dispose();

    // ---- the engine's side (its own thread) ----

    public void SetLooping(bool looping) => Volatile.Write(ref m_looping, looping);

    /// The loop's frames (an end of nought: the clip's end).
    public void SetLoopPoints(ulong startFrame, ulong endFrame)
    {
        Volatile.Write(ref m_loopStart, startFrame);
        Volatile.Write(ref m_loopEnd, endFrame);
    }

    /// Plays on from <paramref name="frame"/>: what is decoded ahead is dropped, and the next fill
    /// starts there.
    public void Seek(ulong frame)
    {
        Volatile.Write(ref m_seekFrame, frame);
        Volatile.Write(ref m_cursor, frame); // where it plays from, told at once
        _ = Interlocked.Increment(ref m_epoch);
    }

    // ---- the job that fills it (one at a time) ----

    /// Decodes into every free block.
    public void Fill()
    {
        ulong epoch = Volatile.Read(ref m_epoch);
        if (epoch != m_fillEpoch)
        {
            m_fillEpoch = epoch;
            m_position = Volatile.Read(ref m_seekFrame);
            m_decoderDone = false;

            // A seek the decoder cannot take (to the clip's very end, or past it) ends the clip
            // there, or wraps to the loop when it loops. It is told with an empty block marked as
            // the end: without one the reader never learns the clip ended, and the voice plays
            // silence for ever.
            m_seekFailed = !m_decoder.SeekToFrame(m_position) && (m_position != 0)
                && !(Volatile.Read(ref m_looping) && Wrap());
        }

        while (!m_decoderDone)
        {
            ulong write = Volatile.Read(ref m_write);
            if ((write - Volatile.Read(ref m_read)) >= (ulong)m_blocks.Length)
            {
                return; // full
            }

            if (Volatile.Read(ref m_epoch) != epoch)
            {
                return; // a seek came in: the next fill takes it
            }

            int index = (int)(write % (ulong)m_blocks.Length);
            ref Block block = ref m_blocks[index];
            block.StartFrame = m_position;
            if (m_seekFailed)
            {
                m_seekFailed = false;
                block.Frames = 0;
                block.End = true;
            }
            else
            {
                fixed (float* samples = &m_samples[index * (int)BlockFrames * (int)m_channels])
                {
                    block.Frames = Decode(samples, out block.End);
                }
            }

            block.Epoch = epoch;
            m_decoderDone = block.End;
            Volatile.Write(ref m_write, write + 1);
        }
    }

    // ---- the backend's side (its mixing thread) ----

    public ulong Read(float* outFrames, ulong frames)
    {
        ulong done = 0;
        ulong epoch = Volatile.Read(ref m_epoch);
        while (done < frames)
        {
            ulong read = Volatile.Read(ref m_read);
            if (read == Volatile.Read(ref m_write))
            {
                break; // an underrun (or the end, once the last block is through)
            }

            int index = (int)(read % (ulong)m_blocks.Length);
            Block block = m_blocks[index];
            if (block.Epoch != epoch)
            {
                m_offset = 0; // from before a seek: dropped
                Volatile.Write(ref m_read, read + 1);
                continue;
            }

            ulong take = System.Math.Min((ulong)(block.Frames - m_offset), frames - done);
            int from = ((index * (int)BlockFrames) + (int)m_offset) * (int)m_channels;
            int count = (int)(take * m_channels);
            m_samples.AsSpan(from, count).CopyTo(new Span<float>(outFrames + (done * m_channels),
                count));
            done += take;
            m_offset += (uint)take;
            Volatile.Write(ref m_cursor, InLoop(block.StartFrame + m_offset));
            if (m_offset >= block.Frames)
            {
                m_offset = 0;
                Volatile.Write(ref m_read, read + 1);
                if (block.End)
                {
                    Volatile.Write(ref m_endedEpoch, epoch);
                    break;
                }
            }
        }

        return done;
    }

    /// A frame counted on from a block's first is past the loop's end when the block wraps:
    /// folded back into the loop.
    private ulong InLoop(ulong frame)
    {
        if (!Volatile.Read(ref m_looping))
        {
            return frame;
        }

        ulong loopEnd = Volatile.Read(ref m_loopEnd);
        ulong end = (loopEnd > 0) ? loopEnd : Volatile.Read(ref m_length);
        ulong start = Volatile.Read(ref m_loopStart);
        if ((end <= start) || (frame < end))
        {
            return frame;
        }

        return start + ((frame - start) % (end - start));
    }

    /// Decodes one block's worth into <paramref name="outSamples"/>, wrapping at the loop or the
    /// clip's end when it loops. <paramref name="end"/> says the clip ended without looping.
    private uint Decode(float* outSamples, out bool end)
    {
        end = false;
        uint filled = 0;
        uint emptyWraps = 0; // a loop that decodes nothing would spin: give up after two
        while (filled < BlockFrames)
        {
            bool looping = Volatile.Read(ref m_looping);
            ulong loopEnd = looping ? Volatile.Read(ref m_loopEnd) : 0;
            if ((loopEnd > 0) && (m_position >= loopEnd))
            {
                if (!Wrap() || (++emptyWraps > 2))
                {
                    end = true;
                    break;
                }

                continue;
            }

            ulong want = BlockFrames - filled;
            if (loopEnd > 0)
            {
                want = System.Math.Min(want, loopEnd - m_position);
            }

            ulong got = m_decoder.Read(outSamples + (filled * m_channels), want);
            filled += (uint)got;
            m_position += got;
            if (got > 0)
            {
                emptyWraps = 0;
            }

            if ((got < want) && ((loopEnd == 0) || (m_position < loopEnd)))
            {
                // The clip's end, and so its length (some containers cannot tell it before).
                Volatile.Write(ref m_length, m_position);
                if (!looping || !Wrap() || (++emptyWraps > 2))
                {
                    end = true;
                    break;
                }
            }
        }

        return filled;
    }

    private bool Wrap()
    {
        m_position = Volatile.Read(ref m_loopStart);
        return m_decoder.SeekToFrame(m_position);
    }

    private struct Block
    {
        public ulong Epoch;

        /// Where in the clip it begins (the cursor).
        public ulong StartFrame;
        public uint Frames;

        /// The clip's last block (it does not loop).
        public bool End;
    }
}
