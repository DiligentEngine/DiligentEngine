using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;

namespace Diligent.VG.Tests;

/// The vertex the tessellators emit.
public class VGVertexTests
{
    /// The stride the renderer's vertex layout declares. If the struct grows without the layout
    /// following, every attribute after the change reads the wrong bytes.
    [Fact]
    public void TheStrideMatchesTheDeclaredSize()
    {
        Assert.Equal(VGVertex.SizeInBytes, Unsafe.SizeOf<VGVertex>());

        // Two float2s, a float4 colour, a coverage and an effect float2.
        Assert.Equal(44, VGVertex.SizeInBytes);
    }

    /// The colour stays FLOAT end to end. Packing it to bytes quantised gradients and antialiased
    /// fringes for no GPU benefit, because the attribute re-expands anyway.
    [Fact]
    public void TheColourKeepsItsPrecision()
    {
        VGVertex vertex = VGVertex.Solid(new Float2(0, 0),
            new Color(0.1f, 0.2f, 0.3f, 0.4f));
        Assert.Equal(0.1f, vertex.Color.R);
        Assert.Equal(0.2f, vertex.Color.G);
        Assert.Equal(0.3f, vertex.Color.B);
        Assert.Equal(0.4f, vertex.Color.A);
    }

    /// A solid vertex samples the middle of whatever is bound, so a solid draw needs no pipeline
    /// of its own.
    [Fact]
    public void ASolidVertexSamplesTheMiddle()
    {
        VGVertex vertex = VGVertex.Solid(new Float2(3, 4), Color.Red);
        Assert.Equal(new Float2(3, 4), vertex.Position);
        Assert.Equal(VGVertex.SolidUV, vertex.TexCoord.X);
        Assert.Equal(VGVertex.SolidUV, vertex.TexCoord.Y);
        Assert.Equal(1.0f, vertex.Coverage); // opaque unless a fringe says otherwise

        VGVertex byComponent = VGVertex.Solid(3, 4, Color.Red);
        Assert.Equal(vertex.Position, byComponent.Position);
        Assert.Equal(vertex.TexCoord, byComponent.TexCoord);
    }

    [Fact]
    public void ATexturedVertexKeepsItsCoordinatesAndCoverage()
    {
        VGVertex vertex = new VGVertex(new Float2(1, 2), new Float2(0.25f, 0.75f), Color.Blue,
            0.5f);
        Assert.Equal(new Float2(0.25f, 0.75f), vertex.TexCoord);
        Assert.Equal(0.5f, vertex.Coverage);

        VGVertex byComponent = new VGVertex(1, 2, 0.25f, 0.75f, Color.Blue, 0.5f);
        Assert.Equal(vertex.Position, byComponent.Position);
        Assert.Equal(vertex.TexCoord, byComponent.TexCoord);
        Assert.Equal(vertex.Coverage, byComponent.Coverage);
    }

    /// A vertex asked for the only way one should be asked for is opaque white at the origin,
    /// which is what an unwritten slot in a batch should look like rather than a transparent black
    /// hole. C# runs no constructor for `default`, so this is the line that says the Beef's field
    /// initialisers are still there.
    [Fact]
    public void TheDefaultIsOpaqueWhite()
    {
        VGVertex vertex = new VGVertex();
        Assert.Equal(1.0f, vertex.Coverage);
        Assert.Equal(Color.White, vertex.Color);
        Assert.Equal(Float2.Zero, vertex.Position);
        Assert.Equal(Float2.Zero, vertex.Effect);
    }

    /// Every field where the renderer's vertex layout reads it (VGRenderer's attributes), the
    /// render vertex the same.
    [Fact]
    public void EachFieldSitsWhereTheLayoutReadsIt()
    {
        Assert.Equal(0, OffsetOf(nameof(VGVertex.Position)));
        Assert.Equal(8, OffsetOf(nameof(VGVertex.TexCoord)));
        Assert.Equal(16, OffsetOf(nameof(VGVertex.Color)));
        Assert.Equal(32, OffsetOf(nameof(VGVertex.Coverage)));
        Assert.Equal(36, OffsetOf(nameof(VGVertex.Effect)));
    }

    /// The box vertex's own stride, which the box pipeline declares separately.
    [Fact]
    public void TheBoxVertexStrideMatchesItsDeclaredSize()
    {
        Assert.Equal(VGBoxVertex.SizeInBytes, Unsafe.SizeOf<VGBoxVertex>());
        Assert.Equal(136, VGBoxVertex.SizeInBytes);
    }

    /// The per pipeline constructors write their values where the shaders read them.
    [Fact]
    public void ThePerPipelineConstructorsWriteWhereTheShadersRead()
    {
        // The box shadow: the SDF operand rides TexCoord and the signed corner radius Coverage.
        VGVertex shadow = VGVertex.BoxShadow(new Float2(1.0f, 2.0f), new Float2(-0.5f, 0.25f),
            Color.Red, -1.5f);
        Assert.Equal(new Float2(1.0f, 2.0f), shadow.Position);
        Assert.Equal(new Float2(-0.5f, 0.25f), shadow.TexCoord);
        Assert.Equal(Color.Red, shadow.Color);
        Assert.Equal(-1.5f, shadow.Coverage);
        Assert.Equal(new Float2(0.0f, 0.0f), shadow.Effect);

        // A glyph: full coverage, the edge shift and ramp in Effect.
        VGVertex glyph = VGVertex.Glyph(new Float2(3.0f, 4.0f), new Float2(0.1f, 0.2f),
            Color.White, new Float2(0.125f, 0.25f));
        Assert.Equal(new Float2(0.1f, 0.2f), glyph.TexCoord);
        Assert.Equal(1.0f, glyph.Coverage);
        Assert.Equal(new Float2(0.125f, 0.25f), glyph.Effect);

        // A layer composite: the filter as offsets from none, so a plain composite carries zeros.
        VGVertex plain = VGVertex.LayerComposite(new Float2(0.0f, 0.0f), new Float2(1.0f, 1.0f),
            Color.White, 1.0f, 1.0f);
        Assert.Equal(new Float2(0.0f, 0.0f), plain.Effect);
        Assert.Equal(1.0f, plain.Coverage);

        VGVertex filtered = VGVertex.LayerComposite(new Float2(0.0f, 0.0f), new Float2(1.0f, 1.0f),
            Color.White, 0.25f, 1.5f);
        Assert.Equal(new Float2(0.75f, 0.5f), filtered.Effect);
    }

    private static int OffsetOf(string field) =>
        Marshal.OffsetOf<VGVertex>(field).ToInt32();
}
