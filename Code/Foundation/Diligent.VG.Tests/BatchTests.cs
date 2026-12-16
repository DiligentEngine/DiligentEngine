using Diligent.Core;
using Diligent.Imaging;
using Xunit;

namespace Diligent.VG.Tests;

/// The batch a context fills and a renderer walks, and the clip stack that writes into it.
public class BatchTests
{
    /// All three parts must be present. Geometry with no command is never submitted, and a command
    /// with no geometry draws nothing.
    [Fact]
    public void ABatchIsEmptyUntilItHasAllThreeParts()
    {
        VGBatch batch = new VGBatch();
        Assert.True(batch.IsEmpty);

        batch.Vertices.Add(VGVertex.Solid(new Float2(0, 0), Color.Red));
        Assert.True(batch.IsEmpty, "vertices alone are not a draw");

        batch.Indices.Add(0);
        Assert.True(batch.IsEmpty, "nor geometry with no command");

        batch.Commands.Add(new VGCommand());
        Assert.False(batch.IsEmpty);
    }

    [Fact]
    public void ACommandResolvesItsOwnTexture()
    {
        VGBatch batch = new VGBatch();
        OwnedImageData white = new OwnedImageData(1, 1, PixelFormat.RGBA8, default,
            ImageColorSpace.Linear);
        batch.Textures.Add(white);

        VGCommand withTexture = new VGCommand
        {
            TextureIndex = 0,
        };

        batch.Commands.Add(withTexture);
        batch.Commands.Add(new VGCommand());

        VGCommand outOfRange = new VGCommand
        {
            TextureIndex = 7,
        };

        batch.Commands.Add(outOfRange);

        Assert.Same(white, batch.GetTextureForCommand(0));
        Assert.Null(batch.GetTextureForCommand(1)); // negative means none
        Assert.Null(batch.GetTextureForCommand(2)); // and so does out of range
    }

    /// A renderer tells two contents apart by the revision, so no two batches share one, and
    /// clearing or marking a batch changes its own.
    [Fact]
    public void ARevisionNamesOneContent()
    {
        VGBatch batch = new VGBatch();
        ulong made = batch.Revision;
        Assert.NotEqual(made, new VGBatch().Revision);
        Assert.Equal(made, batch.Revision);

        batch.Clear();
        ulong cleared = batch.Revision;
        Assert.NotEqual(made, cleared);

        batch.MarkChanged();
        Assert.NotEqual(cleared, batch.Revision);
    }

    /// Clearing empties the TEXTURE LIST too, so the caller re-adds the white fallback at index
    /// zero rather than inheriting a stale list.
    [Fact]
    public void ClearingEmptiesTheTextureListAsWell()
    {
        VGBatch batch = new VGBatch();
        OwnedImageData image = new OwnedImageData(1, 1, PixelFormat.RGBA8, default,
            ImageColorSpace.Linear);

        batch.Vertices.Add(VGVertex.Solid(new Float2(0, 0), Color.Red));
        batch.Indices.Add(0);
        batch.Commands.Add(new VGCommand());
        batch.Textures.Add(image);
        batch.EvictedTextures.Add(image);

        batch.Clear();

        Assert.True(batch.IsEmpty);
        Assert.Empty(batch.Textures);
        Assert.Empty(batch.EvictedTextures);
    }

    /// A command's defaults are the ordinary case: direct fill, no clip, normal blend, no texture.
    [Fact]
    public void ACommandDefaultsToAnOrdinaryDraw()
    {
        VGCommand command = new VGCommand();
        Assert.Equal(-1, command.TextureIndex);
        Assert.Equal(VGClipMode.None, command.ClipMode);
        Assert.Equal(VGBlendMode.Normal, command.BlendMode);
        Assert.Equal(VGDrawMode.Default, command.DrawMode);
        Assert.Equal(VGFillPhase.Direct, command.FillPhase);
        Assert.Equal(FillRule.NonZero, command.FillRule);
        Assert.Equal(VGGradientSpread.Pad, command.GradientSpread);
        Assert.Equal(0, command.StencilRef);
        Assert.Equal(-1, command.Layer);
        Assert.Equal(-1, command.CompositeLayer);
    }

    // ---- clip stack ----

    /// A push emits stencil geometry and takes the next stencil value, so nesting depth is the
    /// value a draw tests against.
    [Fact]
    public void PushingAClipEmitsStencilGeometry()
    {
        ClipPathManager clips = new ClipPathManager();
        VGBatch batch = new VGBatch();
        Path path = Rect(0, 0, 10, 10);

        Assert.Equal(0, clips.CurrentStencilRef);
        Assert.Equal(0, clips.Depth);

        clips.PushClipPath(path, FillRule.NonZero, batch);

        Assert.Equal(1, clips.Depth);
        Assert.Equal(1, clips.CurrentStencilRef);
        Assert.Single(batch.Commands);
        Assert.Equal(VGClipMode.Stencil, batch.Commands[0].ClipMode);
        Assert.Equal(1, batch.Commands[0].StencilRef);
        Assert.True(batch.Commands[0].IndexCount > 0);
    }

    /// A clip is tessellated WITHOUT antialiasing: it is a hard test, and a fringe of partial
    /// coverage would write stencil for pixels only partly inside.
    [Fact]
    public void AClipIsNotAntiAliased()
    {
        ClipPathManager clips = new ClipPathManager();
        VGBatch batch = new VGBatch();

        clips.PushClipPath(Rect(0, 0, 10, 10), FillRule.NonZero, batch);

        Assert.Equal(4, batch.Vertices.Count); // the corners only, with no fringe ring
        foreach (VGVertex vertex in batch.Vertices)
        {
            Assert.Equal(1.0f, vertex.Coverage);
        }
    }

    [Fact]
    public void NestingRaisesTheStencilValueAndPoppingRestoresIt()
    {
        ClipPathManager clips = new ClipPathManager();
        VGBatch batch = new VGBatch();

        clips.PushClipPath(Rect(0, 0, 20, 20), FillRule.NonZero, batch);
        clips.PushClipPath(Rect(5, 5, 10, 10), FillRule.NonZero, batch);

        Assert.Equal(2, clips.Depth);
        Assert.Equal(2, clips.CurrentStencilRef);
        Assert.Equal(2, batch.Commands[1].StencilRef);

        clips.PopClip();
        Assert.Equal(1, clips.Depth);
        Assert.Equal(1, clips.CurrentStencilRef);

        clips.PopClip();
        Assert.Equal(0, clips.Depth);
        Assert.Equal(0, clips.CurrentStencilRef);
    }

    /// An unbalanced pop resets to no clip rather than going negative, which would make every
    /// following draw test against a value nothing ever wrote.
    [Fact]
    public void AnUnbalancedPopResetsToNoClip()
    {
        ClipPathManager clips = new ClipPathManager();
        clips.PopClip();
        Assert.Equal(0, clips.CurrentStencilRef);
        Assert.Equal(0, clips.Depth);
    }

    /// A clip path that tessellates to nothing still counts as pushed, so its pop balances.
    [Fact]
    public void AnEmptyClipStillCountsAsPushed()
    {
        ClipPathManager clips = new ClipPathManager();
        VGBatch batch = new VGBatch();

        clips.PushClipPath(new Path(), FillRule.NonZero, batch);

        Assert.Equal(1, clips.Depth); // the stack is balanced
        Assert.Empty(batch.Commands); // but there is nothing to draw
    }

    [Fact]
    public void ClearingTheStackResetsIt()
    {
        ClipPathManager clips = new ClipPathManager();
        VGBatch batch = new VGBatch();
        Path path = Rect(0, 0, 10, 10);

        clips.PushClipPath(path, FillRule.NonZero, batch);
        clips.PushClipPath(path, FillRule.NonZero, batch);
        clips.Clear();

        Assert.Equal(0, clips.Depth);
        Assert.Equal(0, clips.CurrentStencilRef);
    }

    private static Path Rect(float x, float y, float w, float h)
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(x, y);
        builder.LineTo(x + w, y);
        builder.LineTo(x + w, y + h);
        builder.LineTo(x, y + h);
        builder.Close();
        return builder.ToPath();
    }
}
