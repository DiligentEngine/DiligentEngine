using System;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.Math;

namespace Particles.Tests;

/// Particle curves on Core's types: float curves of CurveKeys sampled by EvaluateCurve, colour
/// curves as gradients, size over lifetime as Size with SeparateAxes and SizeY.
public class ParticleCurveTests
{
    [Fact]
    public void AFloatCurveIsOfCoresKeysCubicByDefaultAndLinearWhenAsked()
    {
        ParticleCurveFloat eased = new ParticleCurveFloat();
        _ = eased.AddKey(0.0f, 0.0f);
        _ = eased.AddKey(1.0f, 10.0f);
        Assert.Equal(CurveKeyInterpolation.Cubic, eased.Keys[0].Interpolation);

        // smoothstep(0.25)
        Assert.Equal(10.0f * 0.15625f, eased.Evaluate(0.25f), 0.001f);

        ParticleCurveFloat straight = ParticleCurveFloat.Linear(0.0f, 10.0f);
        Assert.Equal(2.5f, straight.Evaluate(0.25f), 0.001f);
        Assert.Equal(5.0f, ParticleCurveFloat.Ease(0.0f, 10.0f).Evaluate(0.5f), 0.001f);
        Assert.Equal(eased.Evaluate(0.25f),
            ParticleCurveFloat.Ease(0.0f, 10.0f).Evaluate(0.25f), 0.001f);

        // The same function Core's curve samples with.
        Buffer8<CurveKey> keys = straight.Keys;
        Assert.Equal(EvaluateCurve(((ReadOnlySpan<CurveKey>)keys)[..2], 0.7f),
            straight.Evaluate(0.7f), 0.001f);
    }

    [Fact]
    public void AColourCurveIsAGradientItsAlphaStopsApart()
    {
        ParticleCurveColor fade =
            ParticleCurveColor.FadeAlpha(new Float4(1.0f, 0.5f, 0.0f, 1.0f), 0.5f);
        Assert.Equal(1, fade.ColorCount);
        Assert.Equal(3, fade.AlphaCount);
        Assert.Equal(1.0f, fade.Evaluate(0.25f).W, 0.001f);
        Assert.Equal(0.5f, fade.Evaluate(0.75f).W, 0.001f);
        Assert.Equal(0.5f, fade.Evaluate(0.75f).Y, 0.001f);

        ParticleCurveColor ramp = new ParticleCurveColor();
        _ = ramp.AddKey(0.0f, new Float4(0.0f, 0.0f, 0.0f, 1.0f));
        _ = ramp.AddKey(1.0f, new Float4(1.0f, 1.0f, 1.0f, 0.0f));

        // sRGB values, straight, as before.
        Assert.Equal(0.5f, ramp.Evaluate(0.5f).X, 0.001f);
        Assert.Equal(0.5f, ramp.Evaluate(0.5f).W, 0.001f);
        ramp.Interpolation = GradientInterpolation.LinearLight;
        Assert.True(ramp.Evaluate(0.5f).X > 0.5f);

        // Empty: white.
        Assert.Equal(1.0f, new ParticleCurveColor().Evaluate(0.3f).X, 0.001f);
    }

    [Fact]
    public void SizeSetsBothAxesOrYFromSizeYWithSeparateAxes()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(8);
        SizeOverLifetimeBehavior behavior = new SizeOverLifetimeBehavior
        {
            Size = ParticleCurveFloat.Linear(1.0f, 3.0f),
            SizeY = ParticleCurveFloat.Constant(9.0f),
        };

        behavior.DeclareStreams(streams);
        streams.AliveCount = 1;
        streams.Ages![0] = 0.5f;
        streams.Lifetimes![0] = 1.0f;

        Diligent.Core.Random rng = new Diligent.Core.Random(1);
        ParticleUpdateContext context = new ParticleUpdateContext(ref rng)
        {
            DeltaTime = 0.016f,
        };

        behavior.Update(streams, ref context);
        Assert.Equal(2.0f, streams.Sizes![0].X, 0.001f);

        // One curve, both axes.
        Assert.Equal(2.0f, streams.Sizes[0].Y, 0.001f);

        behavior.SeparateAxes = true;
        behavior.Update(streams, ref context);
        Assert.Equal(2.0f, streams.Sizes[0].X, 0.001f);
        Assert.Equal(9.0f, streams.Sizes[0].Y, 0.001f);
    }

    [Fact]
    public void TheNewLayoutRoundTripsThroughText()
    {
        SizeOverLifetimeBehavior size = new SizeOverLifetimeBehavior
        {
            Size = ParticleCurveFloat.Ease(0.5f, 2.0f),
            SeparateAxes = true,
            SizeY = ParticleCurveFloat.Linear(1.0f, 4.0f),
        };

        ColorOverLifetimeBehavior color = new ColorOverLifetimeBehavior
        {
            Curve = ParticleCurveColor.FadeAlpha(new Float4(0.2f, 0.4f, 0.6f, 1.0f)),
        };

        color.Curve.Interpolation = GradientInterpolation.OkLab;
        AlphaOverLifetimeBehavior alpha = new AlphaOverLifetimeBehavior
        {
            Curve = ParticleCurveFloat.FadeOut(1.0f, 0.5f),
        };

        string sizeText = WriteText(size);
        string colorText = WriteText(color);
        string alphaText = WriteText(alpha);

        SizeOverLifetimeBehavior sizeBack = new SizeOverLifetimeBehavior();
        Assert.True(ReadText(sizeText, sizeBack), sizeText);
        Assert.True(sizeBack.SeparateAxes);
        Assert.Equal(2, sizeBack.Size.KeyCount);
        Assert.Equal(CurveTangentMode.Flat, sizeBack.Size.Keys[1].TangentMode);
        Assert.Equal(CurveKeyInterpolation.Linear, sizeBack.SizeY.Keys[1].Interpolation);
        Assert.Equal(2.5f, sizeBack.SizeY.Evaluate(0.5f), 0.001f);

        ColorOverLifetimeBehavior colorBack = new ColorOverLifetimeBehavior();
        Assert.True(ReadText(colorText, colorBack), colorText);
        Assert.Equal(GradientInterpolation.OkLab, colorBack.Curve.Interpolation);
        Assert.Equal(3, colorBack.Curve.AlphaCount);
        Assert.Equal(0.6f, colorBack.Curve.Colors[0].Color.B, 0.001f);

        AlphaOverLifetimeBehavior alphaBack = new AlphaOverLifetimeBehavior();
        Assert.True(ReadText(alphaText, alphaBack), alphaText);
        Assert.Equal(3, alphaBack.Curve.KeyCount);
        Assert.Equal(CurveTangentMode.Flat, alphaBack.Curve.Keys[2].TangentMode);
        Assert.Equal(0.5f, alphaBack.Curve.Evaluate(0.75f), 0.001f);
    }

    /// A cooked product is binary, so the layout round-trips there too.
    [Fact]
    public void TheNewLayoutRoundTripsThroughBinary()
    {
        SizeOverLifetimeBehavior size = new SizeOverLifetimeBehavior
        {
            Size = ParticleCurveFloat.Ease(0.5f, 2.0f),
            SeparateAxes = true,
            SizeY = ParticleCurveFloat.Linear(1.0f, 4.0f),
        };

        MemoryStream stream = new MemoryStream();
        BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
        ((ISerializable)size).Serialize(writer);
        Assert.True(writer.IsOk);

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        SizeOverLifetimeBehavior back = new SizeOverLifetimeBehavior();
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        ((ISerializable)back).Serialize(reader);
        Assert.True(reader.IsOk);
        Assert.True(back.SeparateAxes);
        Assert.Equal(2.5f, back.SizeY.Evaluate(0.5f), 0.001f);
    }

    private static string WriteText(ISerializable value)
    {
        XmlSerializer writer = new XmlSerializer();
        value.Serialize(writer);
        return writer.GetOutput();
    }

    private static bool ReadText(string text, ISerializable value)
    {
        XmlDocument document = new XmlDocument();
        if (!document.Parse(text).IsOk())
        {
            return false;
        }

        XmlSerializer reader = new XmlSerializer(document);
        value.Serialize(reader);
        return reader.IsOk;
    }
}
