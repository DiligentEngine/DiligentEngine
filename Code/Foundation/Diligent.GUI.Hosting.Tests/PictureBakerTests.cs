using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Imaging;
using Diligent.RHI;
using Diligent.VG.Renderer;
using Diligent.VG.SVG;
using Xunit;

namespace Diligent.GUI.Hosting.Tests;

/// The GPU picture baker on the Null RHI backend: a picture asked for is queued, baked when the
/// frame records, and registered with every target renderer under its key; asked again it is that
/// key; a size of its own is a bake of its own; one no draw asks for goes in time; a target added
/// late learns the bakes, and one taken out forgets them. Small pictures go into an atlas: queued,
/// drawn on their page when the frame records, then their region; one too large is not taken, one
/// no draw asks for goes, and a full atlas is packed anew from the pictures asked for lately.
public class PictureBakerTests
{
    [Fact]
    public void APictureAskedForIsBakedWhenTheFrameRecordsThenDrawnFromItsKey()
    {
        using Bed bed = new Bed();

        // Queued.
        Assert.Null(bed.Baker.Baked(bed.Document, 48, 24));
        Assert.Equal(1, bed.Baker.BakeCount);
        Assert.Equal(0ul, bed.Baker.Generation);
        Assert.True(bed.Frame(0));

        // The GUI redraws.
        Assert.Equal(1ul, bed.Baker.Generation);
        ImageData? key = bed.Baker.Baked(bed.Document, 48, 24);
        Assert.NotNull(key);
        Assert.Equal(48u, key.Width);
        Assert.Equal(24u, key.Height);
        Assert.True(bed.Target.IsExternalTextureRegistered(key));

        // Nothing new.
        Assert.False(bed.Frame(1));
        Assert.Equal(1ul, bed.Baker.Generation);

        // Another size is a bake of its own.
        Assert.Null(bed.Baker.Baked(bed.Document, 24, 12));
        Assert.True(bed.Frame(0));
        Assert.NotNull(bed.Baker.Baked(bed.Document, 24, 12));
        Assert.NotSame(key, bed.Baker.Baked(bed.Document, 24, 12));
        Assert.Equal(2, bed.Baker.BakeCount);
    }

    [Fact]
    public void ABakeNoDrawAsksForGoesAndTheGuisRendererForgetsIt()
    {
        using Bed bed = new Bed();
        _ = bed.Baker.Baked(bed.Document, 48, 24);
        _ = bed.Frame(0);
        ImageData? key = bed.Baker.Baked(bed.Document, 48, 24);
        Assert.NotNull(key);
        for (ulong frame = 0; frame < GpuPictureBaker.KeepFrames; frame++)
        {
            if (frame % 100 == 0)
            {
                // Still asked for: kept.
                Assert.Same(key, bed.Baker.Baked(bed.Document, 48, 24));
            }

            _ = bed.Frame((int)(frame % 2));
        }

        Assert.Equal(1, bed.Baker.BakeCount);
        for (ulong frame = 0; frame <= GpuPictureBaker.KeepFrames; frame++)
        {
            _ = bed.Frame((int)(frame % 2));
        }

        Assert.Equal(0, bed.Baker.BakeCount);
        Assert.False(bed.Target.IsExternalTextureRegistered(key));
    }

    [Fact]
    public void ARendererAddedLateLearnsTheBakesOneTakenOutForgetsThem()
    {
        using Bed bed = new Bed();
        using VGRenderer second = new VGRenderer();
        Assert.True(second.Initialize(
            bed.Rhi.Device, bed.Rhi.Vs, bed.Rhi.Fs, TextureFormat.BGRA8UnormSrgb, 2).IsOk);
        _ = bed.Baker.Baked(bed.Document, 48, 24);
        _ = bed.Frame(0);
        ImageData? key = bed.Baker.Baked(bed.Document, 48, 24);
        Assert.NotNull(key);
        Assert.False(second.IsExternalTextureRegistered(key));

        // A window opened after the bake.
        bed.Baker.AddTarget(second);
        Assert.True(second.IsExternalTextureRegistered(key));
        _ = bed.Baker.Baked(bed.Document, 24, 12);
        _ = bed.Frame(1);
        Assert.True(second.IsExternalTextureRegistered(bed.Baker.Baked(bed.Document, 24, 12)));

        // Its window goes.
        bed.Baker.RemoveTarget(second);
        Assert.False(second.IsExternalTextureRegistered(key));
        Assert.True(bed.Target.IsExternalTextureRegistered(key));
        second.Dispose();
    }

    /// Added in the port: a baker without the two shaders every draw needs refuses to start, and
    /// what is asked of it stays queued, never baked.
    [Fact]
    public void ABakerWithoutItsShadersRefusesToStartAndBakesNothing()
    {
        using NullRhiBed rhi = new NullRhiBed();
        using GpuPictureBaker baker = new GpuPictureBaker(rhi.Device, null);
        Result started = baker.Initialize(new PictureBakerSetup());
        Assert.True(started.IsError);
        Assert.Equal(ErrorCode.InvalidArgument, started.Error);
        SVGDocument? document = HostingFixtures.LoadPicture(HostingFixtures.SquarePicture);
        Assert.NotNull(document);

        // Queued.
        Assert.Null(baker.Baked(document, 16, 16));
        ICommandEncoder encoder = rhi.Encoder();
        Assert.False(baker.Record(encoder, 0));
        rhi.Done(encoder);
        Assert.Equal(0ul, baker.Generation);
        Assert.Equal(1, baker.BakeCount);

        // Still waiting.
        Assert.Null(baker.Baked(document, 16, 16));
    }

    [Fact]
    public void AnIconAskedForInTheAtlasIsQueuedBakedOnItsPageWhenTheFrameRecordsThenItsRegion()
    {
        using Bed bed = new Bed();

        // Queued.
        Assert.False(bed.Baker.AtlasRegion(bed.Document, 24, 12, true).HasValue);
        Assert.Equal(1, bed.Baker.AtlasPictureCount);
        Assert.True(bed.Frame(0));
        Assert.Equal(1ul, bed.Baker.Generation);
        PictureRegion? region = bed.Baker.AtlasRegion(bed.Document, 24, 12, true);
        Assert.True(region.HasValue);
        Assert.NotNull(region!.Value.Page);
        Assert.Equal(GpuPictureBaker.AtlasPageSize, region.Value.Page!.Width);
        Assert.True(HostingFixtures.Near(region.Value.Source.Width, 24.0f));
        Assert.True(HostingFixtures.Near(region.Value.Source.Height, 12.0f));

        // Inside its gutter.
        Assert.True(region.Value.Source.X >= GpuPictureBaker.AtlasGutter);
        Assert.True(bed.Target.IsExternalTextureRegistered(region.Value.Page));

        // The same picture as authored is a bake of its own, on the same page, beside it.
        Assert.False(bed.Baker.AtlasRegion(bed.Document, 24, 12, false).HasValue);
        Assert.True(bed.Frame(1));
        PictureRegion? coloured = bed.Baker.AtlasRegion(bed.Document, 24, 12, false);
        Assert.True(coloured.HasValue);
        Assert.Same(region.Value.Page, coloured!.Value.Page);
        Assert.False(HostingFixtures.Near(coloured.Value.Source.X, region.Value.Source.X));
        Assert.Equal(1, bed.Baker.AtlasPageCount);

        // Nothing new.
        Assert.False(bed.Frame(0));
    }

    [Fact]
    public void APictureLargerThanAnAtlasKeepsIsNotTakenOneNoDrawAsksForGoes()
    {
        using Bed bed = new Bed();
        Assert.False(bed.Baker.AtlasRegion(
            bed.Document, PictureRegion.LargestAtlasPicture + 1, 12, true).HasValue);
        Assert.Equal(0, bed.Baker.AtlasPictureCount);
        _ = bed.Baker.AtlasRegion(bed.Document, 24, 12, true);
        _ = bed.Frame(0);
        for (ulong frame = 0; frame <= GpuPictureBaker.KeepFrames + 1; frame++)
        {
            _ = bed.Frame((int)(frame % 2));
        }

        Assert.Equal(0, bed.Baker.AtlasPictureCount);
    }

    [Fact]
    public void AFullAtlasIsPackedAnewFromThePicturesAskedForLately()
    {
        using Bed bed = new Bed();

        // Pictures of the largest size an atlas keeps, each its own document: every page full.
        uint side = PictureRegion.LargestAtlasPicture;
        int perRow = (int)(GpuPictureBaker.AtlasPageSize / (side + (2 * GpuPictureBaker.AtlasGutter)));
        int fit = perRow * perRow * GpuPictureBaker.MostAtlasPages;
        List<SVGDocument> documents = [];
        for (int i = 0; i <= fit; i++)
        {
            SVGDocument? document = HostingFixtures.LoadPicture(HostingFixtures.SquarePicture);
            Assert.NotNull(document);
            documents.Add(document);
        }

        for (int i = 0; i < fit; i++)
        {
            _ = bed.Baker.AtlasRegion(documents[i], side, side, true);
        }

        Assert.Equal(fit, bed.Baker.AtlasPictureCount);
        Assert.Equal(GpuPictureBaker.MostAtlasPages, bed.Baker.AtlasPageCount);

        // Long after, only the first asked for still; then one more than fits: packed anew round
        // it.
        for (ulong frame = 0; frame <= GpuPictureBaker.RecentFrames + 1; frame++)
        {
            _ = bed.Baker.AtlasRegion(documents[0], side, side, true);
            _ = bed.Frame((int)(frame % 2));
        }

        _ = bed.Baker.AtlasRegion(documents[fit], side, side, true);
        Assert.Equal(2, bed.Baker.AtlasPictureCount);
        _ = bed.Frame(0);

        // Drawn again.
        Assert.True(bed.Baker.AtlasRegion(documents[0], side, side, true).HasValue);
        Assert.True(bed.Baker.AtlasRegion(documents[fit], side, side, true).HasValue);
    }

    /// A Null device, the GUI's renderer, a baker on it, and an encoder a frame records on.
    private sealed class Bed : IDisposable
    {
        public Bed()
        {
            Rhi = new NullRhiBed();
            Target = new VGRenderer();
            Assert.True(Target.Initialize(
                Rhi.Device, Rhi.Vs, Rhi.Fs, TextureFormat.BGRA8UnormSrgb, 2).IsOk);
            Baker = new GpuPictureBaker(Rhi.Device, null);
            PictureBakerSetup setup = new PictureBakerSetup
            {
                VertexShader = Rhi.Vs,
                FragmentShader = Rhi.Fs,
                Format = TextureFormat.BGRA8UnormSrgb,
            };

            Assert.True(Baker.Initialize(setup).IsOk);
            Baker.AddTarget(Target);
            SVGDocument? document = HostingFixtures.LoadPicture(HostingFixtures.RedPicture);
            Assert.NotNull(document);
            Document = document;
        }

        public NullRhiBed Rhi { get; }

        public VGRenderer Target { get; }

        public GpuPictureBaker Baker { get; }

        public SVGDocument Document { get; }

        /// One frame: the baker records on an encoder of its own.
        public bool Frame(int frameIndex)
        {
            ICommandEncoder encoder = Rhi.Encoder();
            bool baked = Baker.Record(encoder, frameIndex);
            Rhi.Done(encoder);
            return baked;
        }

        public void Dispose()
        {
            Baker.Dispose();
            Target.Dispose();
            Rhi.Dispose();
        }
    }
}
