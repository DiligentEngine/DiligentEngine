using System;
using System.Buffers.Binary;
using Diligent.Core.IO;
using Xunit;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Profiling.Tests;

/// The profiler's stream: frames written with the tables they lean on and read back as a capture,
/// a source like the live store. A capture file is this stream saved; later a socket carries the
/// same bytes.
public class ProfileStreamTests
{
    [Fact]
    public void ACaptureReadsBackFrameForFrame()
    {
        Profiler p = new Profiler();
        Record(p);
        LiveProfileSource live = new LiveProfileSource(p);

        MemoryStream bytes = new MemoryStream();
        ProfileStreamWriter writer = new ProfileStreamWriter(bytes);
        StreamHeader header = new StreamHeader
        {
            TickFrequency = live.TickFrequency,
            Application = "Probe",
            Platform = "Linux64",
            Build = "test",
        };

        Assert.True(writer.WriteHeader(header));
        for (ulong n = live.OldestFrame; n <= live.NewestFrame; n++)
        {
            FrameRecord? frame = live.Frame(n);
            if (frame != null)
            {
                Assert.True(writer.WriteFrame(live, frame));
            }
        }

        bytes.Seek(0, SeekOrigin.Begin);
        ProfileCapture capture = new ProfileCapture();
        Assert.True(capture.Read(bytes));
        Assert.Equal("Probe", capture.Header.Application);
        Assert.Equal("test", capture.Header.Build);
        Assert.Equal(live.TickFrequency, capture.TickFrequency);
        Assert.Equal(3, capture.FrameCount);
        Assert.Equal(live.OldestFrame, capture.OldestFrame);
        Assert.Equal(live.NewestFrame, capture.NewestFrame);
        Assert.Equal(live.NameCount, capture.NameCount);
        Assert.Equal(live.Threads.Length, capture.Threads.Length);
        Assert.Equal(live.Threads[0].Name, capture.Threads[0].Name);
        Assert.Equal(1, capture.Counters.Length);
        Assert.Equal("Draws", capture.Counters[0].Name);
        Assert.Equal(CounterUnit.Count, capture.Counters[0].Unit);

        for (ulong n = live.OldestFrame; n <= live.NewestFrame; n++)
        {
            FrameRecord? a = live.Frame(n);
            FrameRecord? b = capture.Frame(n);
            Assert.NotNull(a);
            Assert.NotNull(b);
            Assert.Equal(a.BeginTick, b.BeginTick);
            Assert.Equal(a.EndTick, b.EndTick);
            Assert.Equal(a.Threads.Count, b.Threads.Count);
            Assert.Equal(a.Threads[0].Scopes.Count, b.Threads[0].Scopes.Count);
            for (int i = 0; i < a.Threads[0].Scopes.Count; i++)
            {
                ScopeEvent sa = a.Threads[0].Scopes[i];
                ScopeEvent sb = b.Threads[0].Scopes[i];
                Assert.Equal(live.NameOf(sa.Name), capture.NameOf(sb.Name));
                Assert.Equal(sa.Depth, sb.Depth);
                Assert.Equal(sa.BeginTick, sb.BeginTick);
                Assert.Equal(sa.EndTick, sb.EndTick);
            }

            Assert.Equal(a.GpuValid, b.GpuValid);
            Assert.Equal(a.Gpu.Count, b.Gpu.Count);
            Assert.Single(b.Counters);
            Assert.Equal(a.Counters[0].Value, b.Counters[0].Value);
        }

        FrameRecord? withGpu = capture.Frame(1);
        Assert.NotNull(withGpu);
        Assert.Single(withGpu.Gpu);
        Assert.Equal("forward", capture.NameOf(withGpu.Gpu[0].Name));
        Assert.Equal(100L, withGpu.Gpu[0].BeginTick);
        Assert.True(withGpu.Gpu[0].HasCounts);
        Assert.Equal(12ul, withGpu.Gpu[0].Counts.InputPrimitives);
        Assert.Equal(4096ul, withGpu.Gpu[0].Counts.FragmentInvocations);
        Assert.True(
            (capture.NameOf(capture.Frame(2)!.Threads[0].Scopes[0].Name) == "Late name")
            || (capture.NameOf(capture.Frame(2)!.Threads[0].Scopes[1].Name) == "Late name"));
        Assert.Null(capture.Frame(7));
    }

    /// Written in two goes (as a live stream is): the second sends only what is new since.
    [Fact]
    public void TablesTravelOnceAFramesNewNamesJustBeforeIt()
    {
        Profiler p = new Profiler();
        p.Arm();
        p.BeginFrame();
        Assert.True(p.BeginScope("First"));
        p.EndScope();
        p.EndFrame();
        LiveProfileSource live = new LiveProfileSource(p);
        MemoryStream bytes = new MemoryStream();
        ProfileStreamWriter writer = new ProfileStreamWriter(bytes);
        Assert.True(writer.WriteHeader(new StreamHeader()));
        Assert.True(writer.WriteFrame(live, p.LatestFrame!));
        long afterFirst = bytes.Size();
        Assert.True(writer.WriteFrame(live, p.LatestFrame!));
        long sameAgain = bytes.Size() - afterFirst; // no tables: just the frame chunk
        p.BeginFrame();
        Assert.True(p.BeginScope("Second"));
        p.EndScope();
        p.EndFrame();
        long beforeThird = bytes.Size();
        Assert.True(writer.WriteFrame(live, p.LatestFrame!));
        Assert.True(bytes.Size() - beforeThird > sameAgain, "carries the new name");
        bytes.Seek(0, SeekOrigin.Begin);
        ProfileCapture capture = new ProfileCapture();
        Assert.False(capture.Read(bytes), "the repeated frame number is refused");
        Assert.Equal(1u, capture.NameCount); // read up to it
        Assert.Equal(1, capture.FrameCount);
    }

    [Fact]
    public void AnUnknownChunkIsSkippedAForeignOrCutStreamRefused()
    {
        Profiler p = new Profiler();
        Record(p);
        LiveProfileSource live = new LiveProfileSource(p);
        MemoryStream bytes = new MemoryStream();
        ProfileStreamWriter writer = new ProfileStreamWriter(bytes);
        Assert.True(writer.WriteHeader(new StreamHeader()));

        // A chunk from a later version: tag 200, three bytes.
        byte[] unknown = [200, 3, 0, 0, 0, 1, 2, 3];
        bytes.Write(unknown);
        Assert.True(writer.WriteFrame(live, p.LatestFrame!));
        bytes.Seek(0, SeekOrigin.Begin);
        ProfileCapture capture = new ProfileCapture();
        Assert.True(capture.Read(bytes));
        Assert.Equal(1, capture.FrameCount);

        // Cut short in the frame chunk.
        byte[] whole = bytes.Bytes.ToArray();
        MemoryStream cut = new MemoryStream();
        cut.Write(whole.AsSpan(0, whole.Length - 5));
        cut.Seek(0, SeekOrigin.Begin);
        ProfileCapture partial = new ProfileCapture();
        Assert.False(partial.Read(cut));

        // A length past the end is refused before anything is sized to it.
        MemoryStream lying = new MemoryStream();
        ProfileStreamWriter liar = new ProfileStreamWriter(lying);
        Assert.True(liar.WriteHeader(new StreamHeader()));
        byte[] huge = [4, 0xFF, 0xFF, 0xFF, 0x7F];
        lying.Write(huge);
        lying.Seek(0, SeekOrigin.Begin);
        Assert.False(new ProfileCapture().Read(lying));

        // Not a profile stream at all.
        MemoryStream other = new MemoryStream();
        byte[] notMagic = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(notMagic, 0x12345678);
        other.Write(notMagic);
        other.Seek(0, SeekOrigin.Begin);
        Assert.False(new ProfileCapture().Read(other));
    }

    /// The bytes are the format's, field for field (other readers depend on them): a header of
    /// magic, version, a u64 frequency and three strings, then a names chunk of a tag, a u32
    /// length, a u32 first id and a u32 count. A count once went out eight bytes wide, which a
    /// round trip through this reader alone could miss.
    [Fact]
    public void TheBytesAreTheFormatsFieldForField()
    {
        Profiler p = new Profiler();
        p.Arm();
        p.BeginFrame();
        Assert.True(p.BeginScope("First"));
        p.EndScope();
        p.EndFrame();
        LiveProfileSource live = new LiveProfileSource(p);
        MemoryStream bytes = new MemoryStream();
        ProfileStreamWriter writer = new ProfileStreamWriter(bytes);
        Assert.True(writer.WriteHeader(new StreamHeader()));
        Assert.Equal(4 + 4 + 8 + (3 * 4), bytes.Size());
        Assert.True(writer.WriteFrame(live, p.LatestFrame!));
        ReadOnlySpan<byte> b = bytes.Bytes;
        Assert.Equal(ProfileStream.Magic, BinaryPrimitives.ReadUInt32LittleEndian(b));
        Assert.Equal((byte)StreamChunk.Names, b[28]);
        Assert.Equal(4u + 4 + 4 + 5, BinaryPrimitives.ReadUInt32LittleEndian(b[29..]));
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(b[33..]));
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(b[37..]));
        Assert.Equal(5u, BinaryPrimitives.ReadUInt32LittleEndian(b[41..]));
        const int Threads = 45 + 5;
        Assert.Equal((byte)StreamChunk.Threads, b[Threads]);
        Assert.Equal(4u + 4 + 4 + 4 + (uint)p.Threads[0].Name.Length,
            BinaryPrimitives.ReadUInt32LittleEndian(b[(Threads + 1)..]));
    }

    /// Three frames: scopes, a GPU pass with counts on the second, a counter on each.
    private static void Record(Profiler p)
    {
        uint draws = p.RegisterCounter("Draws", CounterUnit.Count);
        p.Arm();
        for (uint f = 0; f < 3; f++)
        {
            p.BeginFrame();
            Assert.True(p.BeginScope("Update"));
            Assert.True(p.BeginScope((f == 2) ? "Late name" : "Physics"));
            p.EndScope();
            p.EndScope();
            p.SetCounter(draws, 10.0 + f);
            p.EndFrame();
        }

        GpuPassEvent pass = new GpuPassEvent(p.InternName("forward"), 0, 0, 100, 200);
        pass.HasCounts = true;
        pass.Counts.InputPrimitives = 12;
        pass.Counts.FragmentInvocations = 4096;
        p.SubmitGpuPasses(1, new GpuPassEvent[] { pass });
    }
}
