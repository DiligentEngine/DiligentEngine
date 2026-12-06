using System;
using System.Text;
using Diligent.Core;
using Diligent.RHI;
using Xunit;

namespace Diligent.RHI.Null.Tests;

/// Buffers by handle, and when a destroyed one is really freed. A destroyed buffer's handle is
/// stale at once; the buffer itself waits until every recording begun before the destroy has been
/// submitted or discarded, and until those submissions complete (the tracker's rule, on its own
/// and through the null device, whose submissions complete as they are made).
///
/// The sink the label case installs is global to the process, so this class runs alone.
[Collection("RhiLogSink")]
public class BufferLifetimeTests
{
    /// An object the tracker frees: counts its frees.
    private sealed class Freed
    {
        public int Count;
    }

    [Fact]
    public void ARetiredObjectWaitsForTheSubmissionsMadeBeforeItAndNoOthers()
    {
        SubmissionTracker tracker = new SubmissionTracker();
        int queue = tracker.AddQueue();
        Freed freed = new Freed();
        ulong first = tracker.NextSubmission(queue);
        Retire(tracker, freed);
        CollectAt(tracker, 0);
        Assert.Equal(0, freed.Count); // the submission before it has not completed
        ulong later = tracker.NextSubmission(queue);
        CollectAt(tracker, first);
        Assert.Equal(1, freed.Count); // a submission after the retire is not waited for
        Assert.True(later > first);
        Assert.Equal(0, tracker.RetiredCount);
    }

    [Fact]
    public void OneRecordedBeforeTheDestroyAndSubmittedAfterItHoldsTheObjectToThatSubmission()
    {
        SubmissionTracker tracker = new SubmissionTracker();
        int queue = tracker.AddQueue();
        Freed freed = new Freed();

        // A frame's commands are recorded, then an upload destroys a buffer and submits, then the
        // frame's commands are submitted.
        ulong frame = tracker.Begin();
        Retire(tracker, freed);
        ulong upload = tracker.Begin();
        ulong uploadValue = tracker.NextSubmission(queue);
        tracker.End(upload, queue, uploadValue);
        CollectAt(tracker, uploadValue);
        Assert.Equal(0, freed.Count); // the frame's commands are still open
        ulong frameValue = tracker.NextSubmission(queue);
        tracker.End(frame, queue, frameValue);
        CollectAt(tracker, uploadValue);
        Assert.Equal(0, freed.Count); // submitted, not complete
        CollectAt(tracker, frameValue);
        Assert.Equal(1, freed.Count);
    }

    [Fact]
    public void ARecordingDiscardedUnsubmittedHoldsNothingBackAndOneBegunAfterTheDestroyIsNotWaitedFor()
    {
        SubmissionTracker tracker = new SubmissionTracker();
        int queue = tracker.AddQueue();
        Freed freed = new Freed();
        ulong abandoned = tracker.Begin();
        Retire(tracker, freed);
        ulong after = tracker.Begin(); // cannot name the destroyed object
        CollectAt(tracker, 0);
        Assert.Equal(0, freed.Count);
        tracker.End(abandoned); // discarded: never submitted
        CollectAt(tracker, 0);
        Assert.Equal(1, freed.Count); // the open later recording did not hold it
        tracker.End(after, queue, tracker.NextSubmission(queue));
        tracker.End(after, queue, 99); // a second end does nothing
    }

    [Fact]
    public void QueuesAreWaitedForEachOnItsOwn()
    {
        SubmissionTracker tracker = new SubmissionTracker();
        int graphics = tracker.AddQueue();
        int compute = tracker.AddQueue();
        Freed freed = new Freed();
        ulong g = tracker.NextSubmission(graphics);
        ulong c = tracker.NextSubmission(compute);
        Retire(tracker, freed);

        ulong[] completed = [g, 0];
        tracker.Collect(completed);
        Assert.Equal(0, freed.Count); // compute's submission still running
        completed[1] = c;
        tracker.Collect(completed);
        Assert.Equal(1, freed.Count);
    }

    [Fact]
    public void TheTrackerFreesWhatItStillHoldsWhenItGoes()
    {
        Freed freed = new Freed();
        SubmissionTracker tracker = new SubmissionTracker();
        int queue = tracker.AddQueue();
        tracker.NextSubmission(queue);
        Retire(tracker, freed);
        Retire(tracker, freed);

        // FreeAll, where the Beef let the scope's end run the destructor.
        tracker.FreeAll();
        Assert.Equal(2, freed.Count);
    }

    [Fact]
    public void ADestroyedBuffersHandleIsStaleAtOnceEveryCopyOfItAndEveryCallOnItDoesNothing()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        BufferHandle buffer = Make(device);
        BufferHandle copy = buffer;
        Assert.NotNull(device.Describe(buffer));
        Assert.Equal(256ul, device.Describe(buffer)!.Value.Size);
        unsafe
        {
            Assert.True(device.Map(buffer) != null);
        }

        device.Unmap(buffer);

        device.DestroyBuffer(ref buffer);
        Assert.False(buffer.IsValid); // the caller's own copy is cleared
        Assert.Null(device.Describe(copy));
        unsafe
        {
            Assert.True(device.Map(copy) == null);
        }

        device.Unmap(copy); // does nothing
        device.FlushRange(copy, 0, 16); // does nothing
        BufferHandle again = copy;
        device.DestroyBuffer(ref again); // destroying twice does nothing
        Assert.False(again.IsValid);

        // A new buffer in the freed slot is a different handle; the old one still names nothing.
        BufferHandle next = Make(device, 64);
        Assert.Equal(copy.Index, next.Index);
        Assert.NotEqual(copy, next);
        Assert.Null(device.Describe(copy));
        Assert.Equal(64ul, device.Describe(next)!.Value.Size);
        device.DestroyBuffer(ref next);
    }

    [Fact]
    public void ABufferDestroyedWhileARecordingMadeBeforeItIsOpenIsFreedAtThatRecordingsSubmit()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        ulong before = BufferBytes(device);
        BufferHandle buffer = Make(device, 1024);
        Assert.Equal(before + 1024, BufferBytes(device));

        ICommandPool? pool = device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value; // recording begins
        device.DestroyBuffer(ref buffer);
        Assert.Equal(before + 1024, BufferBytes(device)); // the open recording may name it
        ICommandBuffer commandBuffer = encoder.Finish();

        // Finished: its command buffer still holds the recording.
        pool.DestroyEncoder(ref encoder);
        Assert.Equal(before + 1024, BufferBytes(device));

        ICommandBuffer[] commandBuffers = [commandBuffer];
        device.GetQueue(QueueType.Graphics, 0).Submit(commandBuffers);
        Assert.Equal(before, BufferBytes(device)); // submitted and (here) complete: freed
        device.DestroyCommandPool(ref pool);
    }

    [Fact]
    public void APoolsResetDiscardsWhatItNeverSubmittedAndABufferItHeldBackGoes()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        ulong before = BufferBytes(device);
        BufferHandle buffer = Make(device, 512);
        ICommandPool? pool = device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder encoder = pool.CreateEncoder().Value;
        encoder.Finish(); // never submitted
        device.DestroyBuffer(ref buffer);
        Assert.Equal(before + 512, BufferBytes(device));
        pool.Reset();

        // Nothing: a collect happens on the next destroy or submit.
        device.DestroyBuffer(ref buffer);
        BufferHandle other = Make(device, 16);
        device.DestroyBuffer(ref other); // collects
        Assert.Equal(before, BufferBytes(device));
        device.DestroyCommandPool(ref pool);
    }

    [Fact]
    public void ABufferHandleFromOneDeviceIsRefusedByAnother()
    {
        using NullHost host = new NullHost();
        IDevice a = host.Device;
        IDevice b = host.MakeDevice();
        BufferHandle fromA = Make(a, 32);
        BufferHandle fromB = Make(b, 48);
        Assert.Equal(fromB.Index, fromA.Index); // the same slot in each device's table
        Assert.Null(b.Describe(fromA));
        Assert.Null(a.Describe(fromB));
        Assert.Equal(32ul, a.Describe(fromA)!.Value.Size);
        a.DestroyBuffer(ref fromA);
        b.DestroyBuffer(ref fromB);
    }

    /// A buffer left when its device goes is freed with it, which is the device's Dispose: the
    /// Beef leaned on its destructor and the leak checker, and C# has neither, so the counters
    /// are what say the memory went.
    [Fact]
    public void ABufferLeftWhenItsDeviceGoesIsFreedWithIt()
    {
        using NullHost host = new NullHost();
        NullDevice device = host.Null;
        ICommandPool? pool = device.CreateCommandPool(QueueType.Graphics).Value;

        // A recording never ended holds a destroyed buffer back.
        Assert.True(pool.CreateEncoder().IsOk);
        BufferHandle held = Make(device, 8);
        device.DestroyBuffer(ref held);
        Make(device, 8); // never destroyed
        Assert.Equal(1, device.RetiredCount);
        device.DestroyCommandPool(ref pool);

        device.Dispose();
        Assert.Equal(0ul, device.Counters().BufferBytes); // both went with it
        Assert.Equal(0, device.RetiredCount);
    }

    /// A resource's label is the device's to tell, before and after its destroy, and a stale use
    /// is reported once per handle, by that label. A liveness question is never reported.
    [Fact]
    public void ALabelIsKeptPastTheDestroyAndAStaleUseIsReportedOnceByIt()
    {
        using NullDevice device = new NullDevice();
        BufferDesc desc = new BufferDesc
        {
            Size = 64,
            Usage = BufferUsage.Uniform,
            Label = "label.probe.buffer",
        };

        BufferHandle buffer = device.CreateBuffer(desc).Value;
        Assert.Equal("label.probe.buffer", device.GetLabel(buffer));
        BufferHandle kept = buffer;
        device.DestroyBuffer(ref buffer);
        Assert.Equal("label.probe.buffer", device.GetLabel(kept)); // after the destroy

        StaleLines lines = new StaleLines
        {
            Needle = "label.probe.buffer",
        };

        RhiLog.SetSink(lines.Take);
        try
        {
            Assert.Null(device.Describe(kept));
            unsafe
            {
                Assert.True(device.Map(kept) == null);
            }

            BufferHandle again = kept;
            device.DestroyBuffer(ref again); // a second destroy is a stale use too
            Assert.Equal(1, lines.Count); // once per handle, named

            // A label is copied at creation: the caller's string may go. C# strings are immutable,
            // so the Beef's "the caller mutated its String afterwards" case cannot arise; what is
            // still worth holding is that the label comes back as given.
            desc.Label = "label.probe.copied";
            BufferHandle copied = device.CreateBuffer(desc).Value;
            Assert.Equal("label.probe.copied", device.GetLabel(copied));
            device.DestroyBuffer(ref copied);

            // One made without a label is reported as that, not as long gone.
            desc.Label = null;
            BufferHandle unlabelled = device.CreateBuffer(desc).Value;
            BufferHandle unlabelledKept = unlabelled;
            device.DestroyBuffer(ref unlabelled);
            lines.Needle = "last created as '(no label)'";
            lines.Count = 0;
            unsafe
            {
                Assert.True(device.Map(unlabelledKept) == null);
            }

            Assert.Equal(1, lines.Count); // named as having no label

            // One the table never knew (another slot of its pool) is long gone, or another
            // device's.
            lines.Needle = ": destroyed long ago, or another device's";
            unsafe
            {
                Assert.True(device.Map(new BufferHandle(40, kept.Generation)) == null);
            }

            Assert.Equal(2, lines.Count); // named as long gone
            lines.Count = 1; // as the view checks below expect

            // Whether a view is live is a question that expects a stale one: never reported.
            TextureHandle texture = device
                .CreateTexture(TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 4, 4)).Value;
            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Label = "label.probe.view",
            };

            TextureViewHandle view = device.CreateTextureView(texture, viewDesc).Value;
            TextureViewHandle keptView = view;
            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref texture);
            lines.Needle = "label.probe.view";
            Assert.False(device.IsLive(keptView));
            Assert.Equal(1, lines.Count); // IsLive reported nothing
            Assert.Equal(TextureHandle.Invalid, device.TextureOf(keptView));
            Assert.Equal(2, lines.Count); // a use of it is
        }
        finally
        {
            RhiLog.SetSink(null);
        }
    }

    /// A debugger reads a handle's label through Core, by the handle type's noun and its pool.
    ///
    /// Through Describe, the managed form, where the Beef test called DebugHandleLabel: that one
    /// is `[UnmanagedCallersOnly]` here, a real exported symbol for a native debugger and not
    /// callable from managed code at all, and Describe is what it answers with.
    [Fact]
    public void ADebuggerReadsAHandlesLabelThroughCoreByItsNounAndPool()
    {
        using NullDevice device = new NullDevice();
        BufferDesc desc = new BufferDesc
        {
            Size = 64,
            Usage = BufferUsage.Uniform,
            Label = "debugger.probe",
        };

        BufferHandle buffer = device.CreateBuffer(desc).Value;
        Assert.Equal("'debugger.probe'", Describe("Buffer", buffer));
        BufferHandle kept = buffer;
        device.DestroyBuffer(ref buffer);
        Assert.Equal("stale (was 'debugger.probe')", Describe("Buffer", kept));

        // Another type's pool of the same id knows nothing of it.
        Assert.Equal("stale", Describe("Texture", kept));

        // A pool nothing registered answers empty.
        StringBuilder none = new StringBuilder();
        HandleLabels.Describe("NoSuchThing", 0, 1 << 24, none);
        Assert.Equal(0, none.Length);
    }

    private static string Describe(string noun, BufferHandle handle)
    {
        StringBuilder text = new StringBuilder();
        HandleLabels.Describe(noun, handle.Index, handle.Generation, text);
        return text.ToString();
    }

    private static void CollectAt(SubmissionTracker tracker, ulong completed)
    {
        ulong[] values = [completed];
        tracker.Collect(values);
    }

    private static void Retire(SubmissionTracker tracker, Freed freed) =>
        tracker.Retire(freed, held => ((Freed)held).Count++);

    private static BufferHandle Make(IDevice device, ulong size = 256)
    {
        BufferDesc desc = new BufferDesc
        {
            Label = "BufferLifetimeTests",
            Size = size,
            Usage = BufferUsage.Uniform,
        };

        return device.CreateBuffer(desc).Value;
    }

    private static ulong BufferBytes(IDevice device) => device.Counters().BufferBytes;
}
