using Diligent.Core;
using Diligent.RHI.Vulkan;
using Xunit;
using static Diligent.Core.Math;

namespace Terrain.Tests;

/// Terrain ground truth at the pixel level on a REAL device.
///
/// The null device suite proves the shaders COMPILE and the draws come out. These prove the
/// pixels are right: that a lit dome covers the view and actually shades, and that the
/// scene's own sun is what drives that shading rather than something baked in.
///
/// The material cases live beside this in TerrainSplatProbeTests.
public class TerrainPixelProbeTests
{
    private const double Pixels = (double)TerrainProbeRenderer.Size * TerrainProbeRenderer.Size;

    [Fact]
    public void ALitDomeRendersAndShades()
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture();
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        TerrainProbeConfig config = new TerrainProbeConfig
        {
            Terrain = TerrainFixtures.MakeDome(),
        };

        TerrainProbe probe = TerrainProbeRenderer.Render(fixture, config);
        Assert.True(probe.Valid, "the dome rendered");

        // It rendered AND it covers the view.
        Assert.True(probe.Filled > Pixels * 0.5, "the dome covers the view");

        // And it SHADES: a flat fill would be symmetric about both axes.
        double asymmetry = System.Math.Abs(probe.LeftLuma - probe.RightLuma)
            + System.Math.Abs(probe.TopLuma - probe.BottomLuma);
        Assert.True(asymmetry > probe.Total * 0.02, "and shades rather than filling flat");
    }

    [Fact]
    public void TheScenesSunDrivesTheShading()
    {
        // The same dome under a sun from one side and then the other. If the scene's light is
        // what shades it, the asymmetry INVERTS; if the shading were baked into the shader,
        // both would come out the same way round.
        using TerrainProbeFixture fixture = new TerrainProbeFixture();
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        TerrainProbeConfig config = new TerrainProbeConfig
        {
            Terrain = TerrainFixtures.MakeDome(),
            ToLight = Normalized(new Float3(0.85f, 0.5f, 0.0f)),
        };

        TerrainProbe fromPlusX = TerrainProbeRenderer.Render(fixture, config);

        config.ToLight = Normalized(new Float3(-0.85f, 0.5f, 0.0f));
        TerrainProbe fromMinusX = TerrainProbeRenderer.Render(fixture, config);

        Assert.True(fromPlusX.Valid && fromMinusX.Valid, "both rendered");

        double deltaA = fromPlusX.LeftLuma - fromPlusX.RightLuma;
        double deltaB = fromMinusX.LeftLuma - fromMinusX.RightLuma;

        Assert.True(deltaA * deltaB < 0.0, "the asymmetry inverted with the sun");
        Assert.True(System.Math.Abs(deltaA) > fromPlusX.Total * 0.02,
            "and it is a real asymmetry");
        Assert.True(System.Math.Abs(deltaB) > fromMinusX.Total * 0.02, "both ways round");
    }

    /// The ridge both CASTS into the cascade and RECEIVES from it, on EVERY backend.
    ///
    /// Flat ground has one normal, so without shadows a low sun lights both sides of the
    /// ridge equally; with the cascade the ridge darkens the side away from the sun. Either
    /// half of cast or receive missing and the asymmetry never appears.
    ///
    /// WebGPU is not along for symmetry. The cascade cast pass is where the live CSM bound
    /// while attached hazard lives: Vulkan tolerates the read and write bind, WebGPU rejects
    /// the pass outright. With that bug WebGPU silently drops the cast and receive work and
    /// the asymmetry vanishes, so running the same scene here is the regression net.
    ///
    /// A THEORY where the Beef looped over the backends inside one case, so a box with two of
    /// the three reports which one failed.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void TheRidgeCastsACascadedShadowOntoTheGround(ProbeBackend kind)
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        TerrainProbeConfig config = new TerrainProbeConfig
        {
            Terrain = TerrainFixtures.MakeRidge(),

            // Top down and far enough out to hold the whole ridge, under a LOW sun so the
            // shadow it throws is long across the ground rather than tucked under it.
            Eye = new Float3(0.0f, 260.0f, 0.01f),
            Target = new Float3(0.0f, 0.0f, 0.0f),
            Up = new Float3(0.0f, 0.0f, 1.0f),
            ToLight = Normalized(new Float3(0.9f, 0.42f, 0.0f)),
            Shadows = false,
        };

        TerrainProbe unshadowed = TerrainProbeRenderer.Render(fixture, config);
        if (!unshadowed.Valid)
        {
            Assert.Skip($"{kind}: the unshadowed frame did not render on this machine");
            return;
        }

        config.Shadows = true;
        TerrainProbe shadowed = TerrainProbeRenderer.Render(fixture, config);
        Assert.True(shadowed.Valid, $"{kind}: the shadowed frame rendered");

        double unshadowedAsymmetry =
            System.Math.Abs(unshadowed.LeftGround - unshadowed.RightGround)
            / (unshadowed.LeftGround + unshadowed.RightGround);
        double shadowedAsymmetry = System.Math.Abs(shadowed.LeftGround - shadowed.RightGround)
            / (shadowed.LeftGround + shadowed.RightGround);

        Assert.True(unshadowedAsymmetry < 0.06,
            $"{kind}: unshadowed, both sides are lit alike");
        Assert.True(shadowedAsymmetry > 0.15, $"{kind}: the cast shadow darkens one side");
        Assert.True(shadowed.Total < unshadowed.Total * 0.99,
            $"{kind}: and a shadow only removes light");
    }

    /// Every backend must render the dome the SAME, with Vulkan as the reference.
    ///
    /// This is where a shader cook divergence surfaces: the integer Load on the R16Uint height
    /// texture, which is the load bearing WGSL portability bet, the GBuffer MRT layout, or the
    /// normal and lit path differing between the SPIR-V and WGSL frontends. Asserting against
    /// Vulkan's numbers rather than against constants is what makes it a parity check; the
    /// constants would drift with any deliberate change to the terrain shading.
    [Theory]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void EveryBackendMatchesTheVulkanReference(ProbeBackend kind)
    {
        using TerrainProbeFixture reference = new TerrainProbeFixture(ProbeBackend.Vulkan);
        if (!reference.Ready)
        {
            Assert.Skip(reference.NotReady());
            return;
        }

        TerrainProbeConfig config = new TerrainProbeConfig
        {
            Terrain = TerrainFixtures.MakeDome(),
        };

        TerrainProbe expected = TerrainProbeRenderer.Render(reference, config);
        if (!expected.Valid)
        {
            Assert.Skip("the Vulkan reference frame did not render on this machine");
            return;
        }

        using TerrainProbeFixture fixture = new TerrainProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        TerrainProbe probe = TerrainProbeRenderer.Render(fixture, config);
        Assert.True(probe.Valid, $"{kind}: the dome rendered");

        // It rendered terrain rather than a black or failed frame, THEN it matches.
        Assert.True(probe.Filled > Pixels * 0.5, $"{kind}: the dome covers the view");
        Within(kind, "filled", probe.Filled, expected.Filled, 0.02);
        Within(kind, "total", probe.Total, expected.Total, 0.05);
        Within(kind, "left luma", probe.LeftLuma, expected.LeftLuma, 0.05);
        Within(kind, "bottom luma", probe.BottomLuma, expected.BottomLuma, 0.05);
    }

    /// A cut at the dome's centre opens the frame to the clear colour, and the MASK is what
    /// shapes its rim.
    ///
    /// Two readings of the same cut. With the mask bound, the pixel shaders discard inside it
    /// and the rim is the mask's half iso line. With it unbound, the geometry rule draws
    /// alone, a quad surviving while one corner is still solid, so the half cell ring the
    /// shader would have discarded comes back as lit pixels. The difference between the two
    /// IS the alpha tested rim.
    ///
    /// Vulkan runs with validation ON here: the HOLES depth pipeline pairs the terrain vertex
    /// stage with the depth pass's fragment stage, and a mismatch between them is a validation
    /// error a driver will otherwise run straight past, discarding by whatever the interpolant
    /// happened to hold.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    public void ACutAtTheDomesCentreShowsTheClearColourAndTheMaskCutsItsRim(ProbeBackend kind)
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture(kind,
            kind == ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        int errorsBefore = VulkanRhi.ValidationErrorCount;

        TerrainProbeConfig solidConfig = new TerrainProbeConfig
        {
            Terrain = TerrainFixtures.MakeDome(),
        };

        TerrainProbe reference = TerrainProbeRenderer.Render(fixture, solidConfig);
        if (!reference.Valid)
        {
            Assert.Skip($"{kind}: the solid frame did not render on this machine");
            return;
        }

        // Seventeen cut samples a side, so the readout block at the centre lies inside it.
        Diligent.Heightfield.Heightfield holed = TerrainFixtures.MakeDome();
        int centre = holed.Size / 2;
        for (int z = centre - 8; z <= (centre + 8); z++)
        {
            for (int x = centre - 8; x <= (centre + 8); x++)
            {
                holed.SetHole(x, z, true);
            }
        }

        TerrainProbeConfig holedConfig = new TerrainProbeConfig
        {
            Terrain = holed,
        };

        TerrainProbe cut = TerrainProbeRenderer.Render(fixture, holedConfig);
        Assert.True(cut.Valid, $"{kind}: the cut frame rendered");

        Assert.True(reference.CenterLuma > 0.0, $"{kind}: the dome's top is lit");
        Assert.Equal(0.0, cut.CenterLuma);
        Assert.True(cut.Filled < reference.Filled, $"{kind}: the cut removed pixels");
        Assert.True(cut.Filled > (reference.Filled / 2),
            $"{kind}: and the rest of the dome is still there");

        // The same cut with the mask unbound: the geometry rule alone.
        holedConfig.HoleMask = false;
        TerrainProbe geometryOnly = TerrainProbeRenderer.Render(fixture, holedConfig);
        Assert.True(geometryOnly.Valid, $"{kind}: the unmasked frame rendered");
        Assert.Equal(0.0, geometryOnly.CenterLuma);
        Assert.True(geometryOnly.Filled > (cut.Filled + 64),
            $"{kind}: the rim ring only the mask removes");

        if (kind == ProbeBackend.Vulkan)
        {
            Assert.Equal(errorsBefore, VulkanRhi.ValidationErrorCount);
        }
    }

    /// Relative comparison against the reference, which is what tolerates driver rounding
    /// while still catching a frontend that shades differently.
    private static void Within(ProbeBackend kind, string what, double actual, double expected,
        double epsilon)
    {
        double allowed = System.Math.Abs(expected) * epsilon;
        Assert.True(System.Math.Abs(actual - expected) <= allowed,
            $"{kind}: {what} {actual} is not within {epsilon} of Vulkan's {expected}");
    }
}
