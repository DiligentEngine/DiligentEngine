using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// The box shadow primitive: four quadrant quads carrying the rounded box distance operand in
/// sigma units, which is what lets the shader finish the distance per pixel.
public class VGBoxShadowTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    [Fact]
    public void FillBoxShadowEmitsFourQuadrantQuadsOverTheBlurredExtent()
    {
        VGContext context = new VGContext();

        // A blur of twelve is a sigma of six, so the shadow reaches eighteen past the box on every
        // side.
        context.FillBoxShadow(new Rectangle(10, 20, 100, 50), new CornerRadii(8.0f), 12.0f,
            new Color(0, 0, 0, 0.5f));
        VGBatch batch = context.GetBatch();

        Assert.True(FindCommandWithMode(batch, VGDrawMode.BoxShadow, out VGCommand command));
        Assert.Equal(24, command.IndexCount); // four quads
        Assert.Equal(0, command.TextureIndex); // no texture: the solid slot

        // The sixteen vertices span the box grown by three sigma.
        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        int shadowVertices = 0;
        foreach (VGVertex vertex in batch.Vertices)
        {
            if ((vertex.Color.A <= 0.49f) || (vertex.Color.A >= 0.51f))
            {
                continue;
            }

            shadowVertices++;
            minX = Min(minX, vertex.Position.X);
            maxX = Max(maxX, vertex.Position.X);
            minY = Min(minY, vertex.Position.Y);
            maxY = Max(maxY, vertex.Position.Y);

            // Every vertex carries the corner radius in sigma units, positive when outset.
            Assert.True(Near(vertex.Coverage, 8.0f / 6.0f));
        }

        Assert.Equal(16, shadowVertices);
        Assert.True(Near(minX, 10.0f - 18.0f));
        Assert.True(Near(maxX, 110.0f + 18.0f));
        Assert.True(Near(minY, 20.0f - 18.0f));
        Assert.True(Near(maxY, 70.0f + 18.0f));

        // The centre vertex of each quadrant sits deep inside, at q = -(half - r) / sigma.
        int centres = 0;
        foreach (VGVertex vertex in batch.Vertices)
        {
            if (!Near(vertex.Position.X, 60.0f) || !Near(vertex.Position.Y, 45.0f))
            {
                continue;
            }

            centres++;
            Assert.True(Near(vertex.TexCoord.X, -(50.0f - 8.0f) / 6.0f));
            Assert.True(Near(vertex.TexCoord.Y, -(25.0f - 8.0f) / 6.0f));
        }

        Assert.Equal(4, centres);
    }

    /// The mode is RESTORED, so an ordinary fill after a shadow is not shaded as one.
    [Fact]
    public void AFillAfterAShadowIsBackInTheDefaultMode()
    {
        VGContext context = new VGContext();
        context.FillBoxShadow(new Rectangle(10, 20, 100, 50), new CornerRadii(8.0f), 12.0f,
            new Color(0, 0, 0, 0.5f));
        context.FillRect(new Rectangle(0, 0, 5, 5), Color.Red);

        Assert.True(FindCommandWithMode(context.GetBatch(), VGDrawMode.Default, out _));
    }

    /// No blur is a hard edge, which the ordinary rounded rect path already draws crisply.
    [Fact]
    public void AZeroBlurOutsetShadowIsAPlainRoundedRect()
    {
        VGContext context = new VGContext();
        context.FillBoxShadow(new Rectangle(10, 10, 40, 40), new CornerRadii(4.0f), 0.0f,
            Color.Black);

        VGBatch batch = context.GetBatch();
        Assert.False(FindCommandWithMode(batch, VGDrawMode.BoxShadow, out _));
        Assert.True(FindCommandWithMode(batch, VGDrawMode.Default, out _), "the rounded rect");
    }

    [Fact]
    public void AnInsetShadowStaysInsideTheBoxAndFlagsItselfNegative()
    {
        VGContext context = new VGContext();
        context.FillBoxShadow(new Rectangle(10, 10, 40, 40), new CornerRadii(4.0f), 8.0f,
            Color.Black, true);

        VGBatch batch = context.GetBatch();
        Assert.True(FindCommandWithMode(batch, VGDrawMode.BoxShadow, out _));
        foreach (VGVertex vertex in batch.Vertices)
        {
            Assert.True(vertex.Position.X >= 10.0f - 0.001f);
            Assert.True(vertex.Position.X <= 50.0f + 0.001f);
            Assert.True(vertex.Coverage < 0.0f, "the inset flag");
        }
    }

    /// A hard inset shadow has nowhere to fade, so it is nothing at all.
    [Fact]
    public void AZeroBlurInsetShadowDrawsNothing()
    {
        VGContext context = new VGContext();
        context.FillBoxShadow(new Rectangle(10, 10, 40, 40), new CornerRadii(4.0f), 0.0f,
            Color.Black, true);

        Assert.Empty(context.GetBatch().Vertices);
    }

    /// The first command drawn in a mode, or false when nothing was.
    private static bool FindCommandWithMode(VGBatch batch, VGDrawMode mode, out VGCommand found)
    {
        foreach (VGCommand command in batch.Commands)
        {
            if (command.DrawMode == mode)
            {
                found = command;
                return true;
            }
        }

        found = default;
        return false;
    }
}
