using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Imaging;
using Diligent.RHI;
using Xunit;

namespace Diligent.VG.Renderer.Tests;

/// Taking a batch to the GPU: the vertex conversion, the frame ring, the pipelines a command
/// picks, and the texture cache.
///
/// One case installs the global logger, so this class runs alone.
[Collection("GlobalLogger")]
public class VGRendererTests
{
    /// The colour passes through RAW. The shader owns the single decode to linear, and converting
    /// here as well would decode twice.
    [Fact]
    public void TheRenderVertexPassesColourThroughRaw()
    {
        VGVertex source = new VGVertex(new Float2(1, 2), new Float2(0.25f, 0.75f),
            new Color(0.5f, 0.25f, 0.125f, 0.5f), 0.5f);
        VGRenderVertex converted = new VGRenderVertex(source);

        Assert.Equal(1.0f, converted.Position.X);
        Assert.Equal(2.0f, converted.Position.Y);
        Assert.Equal(0.25f, converted.TexCoord.X);
        Assert.Equal(0.75f, converted.TexCoord.Y);
        Assert.Equal(0.5f, converted.Color.R); // not decoded on the way through
        Assert.Equal(0.25f, converted.Color.G);
        Assert.Equal(0.125f, converted.Color.B);
        Assert.Equal(0.5f, converted.Color.A);
        Assert.Equal(0.5f, converted.Coverage);
    }

    /// The stride the vertex layout declares. A struct that grew without the layout following
    /// would make every attribute after the change read the wrong bytes.
    [Fact]
    public void TheRenderVertexStrideMatchesItsLayout()
    {
        Assert.Equal(VGRenderVertex.SizeInBytes,
            System.Runtime.InteropServices.Marshal.SizeOf<VGRenderVertex>());
        Assert.Equal(44, VGRenderVertex.SizeInBytes);
    }

    [Fact]
    public void InitialisingBringsUpTheRenderer()
    {
        using RendererFixture fixture = new RendererFixture();
        Assert.True(fixture.Renderer.IsInitialized);
    }

    /// Without a stencil attachment the stencil families are never built, and the host reads that
    /// off the renderer rather than guessing.
    [Fact]
    public void StencilSupportFollowsTheTargetConfig()
    {
        using RendererFixture plain = new RendererFixture();
        Assert.False(plain.Renderer.StencilFillsSupported);

        using RendererFixture stencil = new RendererFixture(true);
        Assert.True(stencil.Renderer.StencilFillsSupported,
            "the null backend accepts a stencil format");
    }

    /// The format is PROBED rather than assumed, because drivers commonly accept only one of the
    /// combined formats.
    [Fact]
    public void TheStencilFormatIsProbed()
    {
        using RendererFixture fixture = new RendererFixture();
        TextureFormat format = VGRenderer.PickStencilCapableFormat(fixture.Device, 1);
        Assert.NotEqual(TextureFormat.Undefined, format);
        Assert.True(TextureFormats.HasStencil(format), "and it actually carries stencil");
    }

    // ---- preparing ----

    [Fact]
    public void PreparingABatchYieldsAValidSlice()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData white = White();

        VGBatch batch = new VGBatch();
        FillBatch(batch, white);

        fixture.Renderer.BeginFrame(0);
        VGRenderSlice slice = fixture.Renderer.Prepare(batch, 0, 800, 600);

        Assert.True(slice.IsValid);
        Assert.Equal(0u, slice.VertexByteOffset);
        Assert.Equal(0u, slice.IndexByteOffset);
        Assert.Equal(0u, slice.UniformByteOffset);
        Assert.Equal(1, slice.DrawCommandCount);
    }

    /// A second slice in the same frame starts where the first ended: the buffers are a shared
    /// ring, and each surface takes its own span.
    [Fact]
    public void ASecondSliceFollowsTheFirst()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData white = White();

        VGBatch batch = new VGBatch();
        FillBatch(batch, white);

        fixture.Renderer.BeginFrame(0);
        VGRenderSlice first = fixture.Renderer.Prepare(batch, 0, 800, 600);
        VGRenderSlice second = fixture.Renderer.Prepare(batch, 0, 800, 600);

        Assert.Equal((uint)(4 * VGRenderVertex.SizeInBytes), second.VertexByteOffset);
        Assert.Equal(6u * sizeof(uint), second.IndexByteOffset);
        Assert.True(second.UniformByteOffset > first.UniformByteOffset, "its own uniform slot");
        Assert.Equal(first.DrawCommandCount, second.DrawCommandStart);
    }

    /// Beginning the frame again resets the ring, so the offsets start over.
    [Fact]
    public void BeginningAFrameResetsItsRing()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData white = White();

        VGBatch batch = new VGBatch();
        FillBatch(batch, white);

        fixture.Renderer.BeginFrame(0);
        fixture.Renderer.Prepare(batch, 0, 800, 600);

        fixture.Renderer.BeginFrame(0);
        VGRenderSlice slice = fixture.Renderer.Prepare(batch, 0, 800, 600);
        Assert.Equal(0u, slice.VertexByteOffset);
    }

    /// A batch drawn again unchanged uploads once into each frame slot, and again once it changes:
    /// cleared and filled, appended to, or marked.
    [Fact]
    public void AnUnchangedBatchUploadsOncePerSlot()
    {
        using RendererFixture fixture = new RendererFixture();
        VGRenderer renderer = fixture.Renderer;
        OwnedImageData white = White();
        VGBatch batch = new VGBatch();
        FillBatch(batch, white);

        for (int frame = 0; frame < 6; frame++)
        {
            Assert.True(PrepareAlone(renderer, batch, frame % 2).IsValid);
        }

        Assert.Equal(2ul, renderer.GeometryUploadCount);

        // The same counts, other content.
        batch.Clear();
        FillBatch(batch, white);
        PrepareAlone(renderer, batch, 0);
        Assert.Equal(3ul, renderer.GeometryUploadCount);

        batch.MarkChanged();
        PrepareAlone(renderer, batch, 0);
        Assert.Equal(4ul, renderer.GeometryUploadCount);

        batch.Vertices.Add(VGVertex.Solid(new Float2(0, 0), Color.Red));
        PrepareAlone(renderer, batch, 0);
        PrepareAlone(renderer, batch, 0);
        Assert.Equal(5ul, renderer.GeometryUploadCount);
    }

    /// A frame whose batch did not change allocates nothing.
    [Fact]
    public void PreparingAnUnchangedBatchAllocatesNothing()
    {
        using RendererFixture fixture = new RendererFixture();
        VGRenderer renderer = fixture.Renderer;
        VGBatch batch = new VGBatch();
        FillBatch(batch, White(), 64);
        for (int frame = 0; frame < 4; frame++)
        {
            PrepareAlone(renderer, batch, frame % 2);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 64; frame++)
        {
            PrepareAlone(renderer, batch, frame % 2);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// A slice written over is uploaded again when it comes back, even at the offset it had.
    [Fact]
    public void ASliceAfterAChangedOneIsUploadedAgain()
    {
        using RendererFixture fixture = new RendererFixture();
        VGRenderer renderer = fixture.Renderer;
        OwnedImageData white = White();
        VGBatch small = new VGBatch();
        VGBatch second = new VGBatch();
        VGBatch large = new VGBatch();
        FillBatch(small, white);
        FillBatch(second, white);
        FillBatch(large, white, 4);

        renderer.BeginFrame(0);
        renderer.Prepare(small, 0, 800, 600);
        renderer.Prepare(second, 0, 800, 600);

        // Both unchanged.
        renderer.BeginFrame(0);
        renderer.Prepare(small, 0, 800, 600);
        renderer.Prepare(second, 0, 800, 600);
        Assert.Equal(2ul, renderer.GeometryUploadCount);

        // Over the second's bytes.
        PrepareAlone(renderer, large, 0);
        Assert.Equal(3ul, renderer.GeometryUploadCount);

        renderer.BeginFrame(0);
        renderer.Prepare(small, 0, 800, 600);
        renderer.Prepare(second, 0, 800, 600);
        Assert.Equal(5ul, renderer.GeometryUploadCount);
    }

    /// A layer composite's texcoords come from the target's extent, so a new extent uploads.
    [Fact]
    public void ANewExtentUploadsAgain()
    {
        using RendererFixture fixture = new RendererFixture();
        VGRenderer renderer = fixture.Renderer;
        VGBatch batch = new VGBatch();
        FillBatch(batch, White());

        renderer.BeginFrame(0);
        renderer.Prepare(batch, 0, 800, 600);
        renderer.BeginFrame(0);
        renderer.Prepare(batch, 0, 640, 480);
        Assert.Equal(2ul, renderer.GeometryUploadCount);
    }

    /// Buffers made larger hold nothing, so what was in the old ones is uploaded again.
    [Fact]
    public void GrownBuffersAreFilledAgain()
    {
        using RendererFixture fixture = new RendererFixture();
        VGRenderer renderer = fixture.Renderer;
        OwnedImageData white = White();
        VGBatch small = new VGBatch();
        FillBatch(small, white);
        PrepareAlone(renderer, small, 0);

        // Refused, and the slot's buffers grow at its next BeginFrame.
        VGBatch huge = new VGBatch();
        FillBatch(huge, white, 200_000);
        Assert.False(PrepareAlone(renderer, huge, 0).IsValid);
        ulong before = renderer.GeometryUploadCount;

        Assert.True(PrepareAlone(renderer, small, 0).IsValid);
        Assert.Equal(before + 1, renderer.GeometryUploadCount);
    }

    private static VGRenderSlice PrepareAlone(VGRenderer renderer, VGBatch batch, int slot)
    {
        renderer.BeginFrame(slot);
        return renderer.Prepare(batch, slot, 800, 600);
    }

    /// A batch whose indices outgrow the frame's buffers draws once they grow. The growth target
    /// came from the vertices alone, so a batch with few vertices and many indices (the index
    /// buffer holds three a vertex of capacity) asked for the size the buffers already were, and
    /// never drew.
    [Fact]
    public void ABatchWhoseIndicesOutgrowTheBuffersDrawsOnceTheyGrow()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData white = White();

        VGBatch batch = new VGBatch();
        FillBatch(batch, white);
        Assert.Equal(4, batch.Vertices.Count);
        Assert.Single(batch.Commands);

        uint[] quad = new uint[6];
        for (int i = 0; i < 6; i++)
        {
            quad[i] = batch.Indices[i];
        }

        // Past the starting index capacity, by indices alone.
        const int Indices = (131072 * 3) + 600;
        batch.Indices.Clear();
        for (int i = 0; i < Indices; i++)
        {
            batch.Indices.Add(quad[i % 6]);
        }

        VGCommand command = batch.Commands[0];
        command.StartIndex = 0;
        command.IndexCount = Indices;
        batch.Commands[0] = command;

        fixture.Renderer.BeginFrame(0);

        // This frame's buffers are too small.
        Assert.False(fixture.Renderer.Prepare(batch, 0, 800, 600).IsValid);
        fixture.Renderer.BeginFrame(1);

        // The next frame's have grown.
        Assert.True(fixture.Renderer.Prepare(batch, 1, 800, 600).IsValid);
    }

    /// A frame past its uniform slots says so once. A slice past the frame's uniform slots drew
    /// nothing, without a word.
    [Fact]
    public void AFramePastItsUniformSlotsSaysSoOnce()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData white = White();
        VGBatch batch = new VGBatch();
        FillBatch(batch, white);

        RingLogger log = new RingLogger(32, LogLevel.Warning, "VGRendererTests");
        ILogger? previous = GlobalLogger.Detach();
        GlobalLogger.Init(log);
        int drawn = 0;
        try
        {
            for (int frame = 0; frame < 2; frame++)
            {
                fixture.Renderer.BeginFrame(frame);
                drawn = 0;

                // One slot a slice: past the 256 a frame.
                for (int i = 0; i < 300; i++)
                {
                    if (fixture.Renderer.Prepare(batch, frame, 800, 600).IsValid)
                    {
                        drawn++;
                    }
                }
            }
        }
        finally
        {
            _ = GlobalLogger.Detach();
            if (previous != null)
            {
                GlobalLogger.Init(previous);
            }
        }

        Assert.Equal(256, drawn);

        // The first frame past them, not every slice or frame.
        int warnings = 0;
        for (int i = 0; i < log.Count; i++)
        {
            if (log.GetMessage(i).Contains("uniform slots", StringComparison.Ordinal))
            {
                warnings++;
            }
        }

        Assert.Equal(1, warnings);
    }

    /// An empty batch has nothing to upload, and an invalid slice draws nothing.
    [Fact]
    public void AnEmptyBatchYieldsAnInvalidSlice()
    {
        using RendererFixture fixture = new RendererFixture();
        VGBatch batch = new VGBatch();

        fixture.Renderer.BeginFrame(0);
        Assert.False(fixture.Renderer.Prepare(batch, 0, 800, 600).IsValid);
    }

    /// The command texture indices are REBASED into the shared list, because several batches share
    /// one frame's texture table.
    [Fact]
    public void CommandTextureIndicesAreRebased()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData white = White();
        OwnedImageData other = new OwnedImageData(2, 2, PixelFormat.RGBA8, new byte[16],
            ImageColorSpace.Linear);

        VGBatch first = new VGBatch();
        FillBatch(first, white);

        VGBatch second = new VGBatch();
        FillBatch(second, other);

        fixture.Renderer.BeginFrame(0);
        fixture.Renderer.Prepare(first, 0, 800, 600);
        fixture.Renderer.Prepare(second, 0, 800, 600);

        // Both cached: the second batch's index zero became index one in the shared list.
        Assert.Equal(2, fixture.Renderer.CachedTextureCount);
    }

    // ---- the scissor ----

    /// Clamped to the content box FIRST and offset second, so a viewport's content can never bleed
    /// into a neighbouring view.
    [Fact]
    public void TheScissorClampsThenOffsets()
    {
        ScissorRect inside = VGRenderer.ComputeScissor(new Rectangle(10, 20, 30, 40), 0, 0, 800,
            600);
        Assert.Equal(10, inside.X);
        Assert.Equal(20, inside.Y);
        Assert.Equal(30u, inside.Width);
        Assert.Equal(40u, inside.Height);

        // Past the content box on both sides: clamped to it, then offset.
        ScissorRect clamped = VGRenderer.ComputeScissor(new Rectangle(-50, -50, 1000, 1000), 100,
            200, 800, 600);
        Assert.Equal(100, clamped.X); // the negative edge clamps to zero, then offsets
        Assert.Equal(200, clamped.Y);
        Assert.Equal(800u, clamped.Width); // and the far edge clamps to the content extent
        Assert.Equal(600u, clamped.Height);
    }

    /// A clip entirely outside the content is EMPTY rather than negative, which would be a wrapped
    /// unsigned extent covering everything.
    [Fact]
    public void AClipOutsideTheContentIsEmpty()
    {
        ScissorRect outside = VGRenderer.ComputeScissor(new Rectangle(2000, 2000, 100, 100), 0, 0,
            800, 600);
        Assert.Equal(0u, outside.Width);
        Assert.Equal(0u, outside.Height);
    }

    /// The near edge rounds UP and the far edge DOWN, so a partially covered pixel is excluded: a
    /// scissor that grew by rounding would let content spill past its clip.
    [Fact]
    public void ThePartialPixelsAreExcluded()
    {
        ScissorRect rect = VGRenderer.ComputeScissor(new Rectangle(10.3f, 20.7f, 30.4f, 40.2f), 0,
            0, 800, 600);
        Assert.Equal(11, rect.X); // rounded in
        Assert.Equal(21, rect.Y);
        Assert.Equal(29u, rect.Width); // and the far edge rounded in too
        Assert.Equal(39u, rect.Height);
    }

    // ---- the texture cache ----

    [Fact]
    public void ATextureIsUploadedOnceAndCached()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData white = White();

        VGBatch batch = new VGBatch();
        FillBatch(batch, white);

        fixture.Renderer.BeginFrame(0);
        fixture.Renderer.Prepare(batch, 0, 800, 600);
        Assert.Equal(1, fixture.Renderer.CachedTextureCount);

        fixture.Renderer.Prepare(batch, 0, 800, 600);
        Assert.Equal(1, fixture.Renderer.CachedTextureCount); // the same source, cached
    }

    /// A caller owned view registers under an image identity, so drawing that image samples the
    /// given texture rather than uploading pixels.
    [Fact]
    public void AnExternalViewRegistersAndUnregisters()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData key = Key();

        TextureHandle texture = MakeTexture(fixture, "AnExternalViewRegistersAndUnregisters");
        TextureViewHandle view = MakeView(fixture, texture,
            "AnExternalViewRegistersAndUnregisters");

        Assert.False(fixture.Renderer.IsExternalTextureRegistered(key));

        fixture.Renderer.RegisterExternalTexture(key, view);
        Assert.True(fixture.Renderer.IsExternalTextureRegistered(key));
        Assert.Equal(1, fixture.Renderer.CachedTextureCount);

        fixture.Renderer.UnregisterExternalTexture(key);
        Assert.False(fixture.Renderer.IsExternalTextureRegistered(key));
        Assert.Equal(0, fixture.Renderer.CachedTextureCount);

        // The caller's own view and texture survive: the renderer never owned them.
        fixture.Device.DestroyTextureView(ref view);
        fixture.Device.DestroyTexture(ref texture);
    }

    /// Re-registering rebinds rather than duplicating.
    [Fact]
    public void ReRegisteringRebinds()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData key = Key();

        TextureHandle texture = MakeTexture(fixture, "ReRegisteringRebinds");
        TextureViewHandle first = MakeView(fixture, texture, "ReRegisteringRebinds");
        TextureViewHandle second = MakeView(fixture, texture, "ReRegisteringRebinds");

        fixture.Renderer.RegisterExternalTexture(key, first);
        fixture.Renderer.RegisterExternalTexture(key, second);
        Assert.Equal(1, fixture.Renderer.CachedTextureCount);

        fixture.Renderer.UnregisterExternalTexture(key);
        fixture.Device.DestroyTextureView(ref second);
        fixture.Device.DestroyTextureView(ref first);
        fixture.Device.DestroyTexture(ref texture);
    }

    /// An eviction takes an entry out of the cache at once (the key may be re-registered this
    /// frame) and destroys its GPU objects: the device keeps them while frames in flight use them.
    [Fact]
    public void AnEvictionDestroysTheEntrysGpuObjects()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData white = White();

        VGBatch batch = new VGBatch();
        FillBatch(batch, white);

        fixture.Renderer.BeginFrame(0);
        fixture.Renderer.Prepare(batch, 0, 800, 600);
        Assert.Equal(1, fixture.Renderer.CachedTextureCount);

        // The batch's eviction list is the invalidation signal.
        uint texturesBefore = fixture.LiveTextures;
        VGBatch eviction = new VGBatch();
        eviction.EvictedTextures.Add(white);
        fixture.Renderer.BeginFrame(1);
        fixture.Renderer.Prepare(eviction, 1, 800, 600);

        Assert.Equal(0, fixture.Renderer.CachedTextureCount); // out of the live cache at once
        Assert.Equal(texturesBefore - 1, fixture.LiveTextures); // its texture left the table
    }

    /// An external entry is NOT evicted by a batch: its owner invalidates it, because only the
    /// owner knows when its view dies.
    [Fact]
    public void ABatchEvictionSkipsAnExternalEntry()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData key = Key();

        TextureHandle texture = MakeTexture(fixture, "ABatchEvictionSkipsAnExternalEntry");
        TextureViewHandle view = MakeView(fixture, texture, "ABatchEvictionSkipsAnExternalEntry");

        fixture.Renderer.RegisterExternalTexture(key, view);
        uint texturesBefore = fixture.LiveTextures;
        fixture.Renderer.EvictCachedTexture(key);

        Assert.Equal(1, fixture.Renderer.CachedTextureCount); // left for its owner
        Assert.Equal(texturesBefore, fixture.LiveTextures); // its texture untouched

        fixture.Renderer.UnregisterExternalTexture(key);
        fixture.Device.DestroyTextureView(ref view);
        fixture.Device.DestroyTexture(ref texture);
    }

    /// Clearing the cache after an eviction destroys what is left, and nothing twice.
    [Fact]
    public void ClearingAfterAnEvictionEmptiesTheCache()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData white = White();

        VGBatch batch = new VGBatch();
        FillBatch(batch, white);
        fixture.Renderer.BeginFrame(0);
        fixture.Renderer.Prepare(batch, 0, 800, 600);

        uint texturesBefore = fixture.LiveTextures;
        fixture.Renderer.EvictCachedTexture(white);
        Assert.Equal(texturesBefore - 1, fixture.LiveTextures);

        fixture.Renderer.ClearTextureCache();
        Assert.Equal(0, fixture.Renderer.CachedTextureCount);
    }

    /// An unknown key evicts nothing, and a null one is harmless.
    [Fact]
    public void EvictingSomethingUncachedIsHarmless()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData stranger = Key(1, 1);

        fixture.Renderer.EvictCachedTexture(stranger);
        fixture.Renderer.EvictCachedTexture(null);
        fixture.Renderer.UnregisterExternalTexture(stranger);
        Assert.Equal(0, fixture.Renderer.CachedTextureCount);
    }

    /// Tearing the renderer down must leave a still registered EXTERNAL view alone.
    ///
    /// An external view belongs to whoever handed it over, so the cache holds it borrowed.
    /// Disposing it here would be a double free the moment the owner tidies up, and the owner is
    /// the one who cannot see that it already happened. The eviction cases above cover the same
    /// rule on the other path; this one covers the teardown, which is the path an early return is
    /// easiest to accidentally move below.
    [Fact]
    public void DisposingLeavesAStillRegisteredExternalViewAlone()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData key = Key();

        TextureHandle texture = MakeTexture(fixture, "DisposingLeavesAnExternalViewAlone");
        TextureViewHandle view = MakeView(fixture, texture,
            "DisposingLeavesAnExternalViewAlone");

        // A renderer of its own, so its teardown can be watched without taking the fixture's
        // device down with it.
        VGRenderer renderer = new VGRenderer();
        Assert.True(renderer.Initialize(fixture.Device, fixture.VertexShader,
            fixture.FragmentShader, TextureFormat.BGRA8Unorm, RendererFixture.FrameCount).IsOk);

        renderer.RegisterExternalTexture(key, view);
        Assert.True(renderer.IsExternalTextureRegistered(key));
        Assert.Equal(1, renderer.CachedTextureCount);

        renderer.Dispose();

        // Ours to free, and still ours: had the renderer taken it, this would be the second
        // destroy of the same view and the device would report a stale use.
        Assert.True(fixture.Device.IsLive(view));
        fixture.Device.DestroyTextureView(ref view);
        fixture.Device.DestroyTexture(ref texture);
    }

    /// The quality pass's targets: off until configured, then created, resized and described.
    [Fact]
    public void PassTargetsConfigureCreateResizeAndDescribeTheQualityPass()
    {
        using RendererFixture fixture = new RendererFixture();

        // Released before the fixture's device.
        using VGPassTargets targets = new VGPassTargets();
        Assert.False(targets.IsValid);
        Assert.Equal(1u, targets.ConfigFor().SampleCount); // off: a plain pass

        targets.Configure(fixture.Device);
        Assert.True(targets.IsValid);
        Assert.NotEqual(TextureFormat.Undefined, targets.StencilFormat);
        VGTargetConfig config = targets.ConfigFor(VGBlendSpace.Encoded);
        Assert.Equal(VGPassTargets.DefaultSamples, config.SampleCount);
        Assert.Equal(targets.StencilFormat, config.DepthStencilFormat);
        Assert.Equal(VGBlendSpace.Encoded, config.BlendSpace);

        Assert.True(targets.Create(TextureFormat.BGRA8Unorm, 64, 32));
        Assert.True(targets.Matches(64, 32));
        Assert.False(targets.NeedsResize(64, 32));
        Assert.True(targets.NeedsResize(80, 32));
        Assert.False(targets.NeedsResize(0, 0), "a minimised window keeps its targets");
        Assert.True(targets.Resize(80, 32));
        Assert.True(targets.Matches(80, 32));

        // The pass: one colour attachment resolved into the given view, the stencil cleared.
        ICommandPool? encoderPool = fixture.Device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = encoderPool.CreateEncoder().Value;
        RenderPassDesc pass = targets.BeginPass(encoder, TextureViewHandle.Invalid,
            ClearColor.Black, "test pass");
        Assert.Equal(1, pass.ColorAttachments.Count);
        Assert.Equal(LoadOp.Clear, pass.ColorAttachments[0].LoadOp);
        Assert.Equal(StoreOp.DontCare, pass.ColorAttachments[0].StoreOp);
        Assert.True(pass.DepthStencilAttachment.HasValue);
        Assert.Equal(LoadOp.Clear, pass.DepthStencilAttachment.Value.StencilLoadOp);
        Assert.Equal(0u, pass.DepthStencilAttachment.Value.StencilClearValue);
        Assert.Equal("test pass", pass.Label);
        encoderPool.DestroyEncoder(ref encoder);
        fixture.Device.DestroyCommandPool(ref encoderPool);

        // A zero size creates nothing, and leaves the targets off until the next Create.
        Assert.False(targets.Create(TextureFormat.BGRA8Unorm, 0, 0));
        Assert.False(targets.Matches(80, 32));
        Assert.False(targets.NeedsResize(80, 32));
        Assert.False(targets.Resize(80, 32), "off: a resize does not bring them back");
    }

    internal static OwnedImageData White() =>
        new OwnedImageData(1, 1, PixelFormat.RGBA8, new byte[] { 255, 255, 255, 255 },
            ImageColorSpace.Linear);

    internal static OwnedImageData Key(uint width = 4, uint height = 4) =>
        new OwnedImageData(width, height, PixelFormat.RGBA8, default, ImageColorSpace.Linear);

    internal static void FillBatch(VGBatch batch, ImageData white, int quads = 1)
    {
        batch.Textures.Add(white);
        for (int q = 0; q < quads; q++)
        {
            uint baseIndex = (uint)batch.Vertices.Count;
            float offset = q * 20.0f;
            batch.Vertices.Add(VGVertex.Solid(new Float2(offset, 0), Color.Red));
            batch.Vertices.Add(VGVertex.Solid(new Float2(offset + 10, 0), Color.Red));
            batch.Vertices.Add(VGVertex.Solid(new Float2(offset + 10, 10), Color.Red));
            batch.Vertices.Add(VGVertex.Solid(new Float2(offset, 10), Color.Red));

            foreach (uint index in (ReadOnlySpan<uint>)[0, 1, 2, 0, 2, 3])
            {
                batch.Indices.Add(baseIndex + index);
            }
        }

        VGCommand command = new VGCommand
        {
            StartIndex = 0,
            IndexCount = batch.Indices.Count,
            TextureIndex = 0,
        };

        batch.Commands.Add(command);
    }

    private static TextureHandle MakeTexture(RendererFixture fixture, string name)
    {
        TextureDesc desc = new TextureDesc
        {
            Label = $"VGRendererTests.{name}",
            Format = TextureFormat.RGBA8Unorm,
            Width = 4,
            Height = 4,
            Usage = TextureUsage.Sampled,
        };

        return fixture.Device.CreateTexture(desc).Value;
    }

    private static TextureViewHandle MakeView(RendererFixture fixture, TextureHandle texture,
        string name) =>
        fixture.Device.CreateTextureView(texture, new TextureViewDesc
        {
            Label = $"VGRendererTests.{name}",
        }).Value;
}
