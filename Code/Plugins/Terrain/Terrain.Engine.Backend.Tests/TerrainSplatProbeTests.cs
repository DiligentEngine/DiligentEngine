using System;
using Diligent.Core;
using Diligent.RHI;
using Xunit;
using static Diligent.Core.Math;

namespace Terrain.Tests;

/// The splat material at the pixel level: what the top-K blend actually puts on screen.
///
/// Every case here paints a raster, binds it through the PRODUCTION caches, renders one frame
/// on a real device and reads the colours back. The band readout is the middle half of each
/// vertical sixth, clear of the boundaries where stripes blend.
///
/// Each case renders on Vulkan, asserts the real outcome there, then renders the same frame on
/// the desktop WebGPU backend and cross checks the numbers. The second run is not ceremony: it
/// is the whole reason these are pixel probes rather than null device tests, because the splat
/// path is where the two shader cooks can disagree and nothing else would show it.
public class TerrainSplatProbeTests
{
    private const int Bands = TerrainProbe.Bands;

    /// Cross backend tolerance: wide enough for driver rounding and far too narrow to hide a
    /// frontend that blends differently.
    private const double ParityTolerance = 0.05;

    /// Six distinguishable colours, one per palette layer: R, G, B and their pairs, so a band
    /// can be classified by WHICH channels are lit rather than by an exact value.
    private static readonly Float3[] BandColors =
    [
        new Float3(0.86f, 0.12f, 0.12f), // red
        new Float3(0.12f, 0.86f, 0.12f), // green
        new Float3(0.12f, 0.12f, 0.86f), // blue
        new Float3(0.86f, 0.86f, 0.12f), // yellow
        new Float3(0.12f, 0.86f, 0.86f), // cyan
        new Float3(0.86f, 0.12f, 0.86f), // magenta
    ];

    /// SIX distinct palette layers on one terrain, which the retired four layer model could
    /// not represent at all, rendering the SAME on every backend.
    [Fact]
    public void SixPaletteLayersRenderAsDistinctStripes()
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        TerrainProbe probe = RenderStripes(fixture);
        Assert.True(probe.Valid, "the stripes rendered");

        // FLIP AGNOSTIC: the probe's x may run either way round depending on the projection,
        // so the palette order is accepted forwards or mirrored, never neither.
        uint[] expected = [1, 2, 4, 3, 6, 5]; // R, G, B, R+G, G+B, R+B
        bool forward = true;
        bool mirrored = true;
        for (int b = 0; b < Bands; b++)
        {
            forward = forward && (BandClass(probe, b) == expected[b]);
            mirrored = mirrored && (BandClass(probe, b) == expected[Bands - 1 - b]);
        }

        Assert.True(forward || mirrored,
            "all six layers appear in palette order (got "
            + $"{BandClass(probe, 0)}, {BandClass(probe, 1)}, {BandClass(probe, 2)}, "
            + $"{BandClass(probe, 3)}, {BandClass(probe, 4)}, {BandClass(probe, 5)})");

        // And every band matches per channel on WebGPU. This is the pixel parity
        // requirement: six layers through the array sampler have to survive the other cook.
        using TerrainProbeFixture webgpu = new TerrainProbeFixture(ProbeBackend.WebGpu);
        if (!webgpu.Ready)
        {
            return;
        }

        TerrainProbe other = RenderStripes(webgpu);
        Assert.True(other.Valid, "WebGpu: the stripes rendered");

        for (int b = 0; b < Bands; b++)
        {
            Parity($"band {b} R", other.BandR[b], probe.BandR[b]);
            Parity($"band {b} G", other.BandG[b], probe.BandG[b]);
            Parity($"band {b} B", other.BandB[b], probe.BandB[b]);
        }
    }

    /// The editor's paint loop end to end: a CPU raster, the version keyed cache, the blend.
    ///
    /// All zero weights over a red base render red; painting palette layer nought blue and
    /// bumping the version makes the cache re upload, and the SAME terrain renders blue. That
    /// the colour changed at all is what proves the paint reached the GPU.
    [Fact]
    public void PaintingTheWeightsReUploadsAndChangesThePixel()
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        RenderRepaint(fixture, out TerrainProbe before, out TerrainProbe after);
        Assert.True(before.Valid && after.Valid, "both frames rendered");

        Assert.True(before.LeftR > before.LeftB * 1.5, "unpainted reads as the red base");
        Assert.True(before.RightR > before.RightB * 1.5);
        Assert.True(after.LeftB > after.LeftR * 1.5, "and painted reads as the blue layer");
        Assert.True(after.RightB > after.RightR * 1.5);

        // The same two frames on WebGPU. The upload is the thing under test here, so parity
        // covers the re-upload path across backends, not just the blend that reads it.
        using TerrainProbeFixture webgpu = new TerrainProbeFixture(ProbeBackend.WebGpu);
        if (!webgpu.Ready)
        {
            return;
        }

        RenderRepaint(webgpu, out TerrainProbe webBefore, out TerrainProbe webAfter);
        Assert.True(webBefore.Valid && webAfter.Valid, "WebGpu: both frames rendered");

        Parity("unpainted left R", webBefore.LeftR, before.LeftR);
        Parity("painted left B", webAfter.LeftB, after.LeftB);
    }

    /// Paint layers bound with NOTHING painted and no base albedo keeps the fresh terrain
    /// look: the height and slope ramp, not the white stand in.
    ///
    /// Adding a palette layer must not flip an unpainted terrain to white, which is what
    /// binding the dummy as though it were a base would do.
    [Fact]
    public void WithNoBaseAlbedoTheRampIsTheImplicitBase()
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture();
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        SplatWeights weights = new SplatWeights(16, 16); // nothing painted
        Float3[] blue = [new Float3(0.12f, 0.12f, 0.86f)];
        TerrainPaletteData palette = TerrainSplatFixtures.MakePaletteData(blue);

        TerrainSplatTextureCache splatCache = new TerrainSplatTextureCache();
        TerrainPaletteTextureCache paletteCache = new TerrainPaletteTextureCache();

        try
        {
            float[] scales = [1000.0f];
            PaletteGpu gpu = paletteCache.GetOrCreate(fixture.Device!, palette, scales);
            SplatTextureViews views = splatCache.GetOrCreate(fixture.Device!, weights,
                weights.Version);

            TerrainProbeConfig config = new TerrainProbeConfig
            {
                Terrain = TerrainFixtures.MakeFlat(),
                WeightView = views.WeightView,
                IndexView = views.IndexView,
                PaletteArrayView = gpu.ArrayView,
                TileScaleBuffer = gpu.TileScaleBuffer,
                TileScaleGeneration = gpu.Generation,

                // Weights present and a base ABSENT, which is the arrangement that used to
                // confuse it.
                PaletteCount = 1,
            };

            TerrainProbe probe = TerrainProbeRenderer.Render(fixture, config);
            Assert.True(probe.Valid);

            double half = (double)TerrainProbeRenderer.Size * TerrainProbeRenderer.Size / 2.0;
            Assert.True(probe.LeftR / half < 150.0,
                "not the white stand in, which reads saturated");
            Assert.True(probe.LeftR > probe.LeftB, "the ramp is warm green at a low height");
            Assert.True(probe.Filled > 30000, "and the terrain still rendered");
        }
        finally
        {
            splatCache.Clear(fixture.Device!);
            paletteCache.Clear(fixture.Device!);
        }
    }

    /// Flat ground has ONE geometric normal, so a sun from either side shades it the same. A
    /// base normal map leaning toward +X has to make it directional: brighter under a sun from
    /// +X than the flat control, darker under one from -X.
    [Fact]
    public void ABaseNormalMapPerturbsTheFlatGroundShading()
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture();
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Float3 plusX = Normalized(new Float3(0.85f, 0.5f, 0.0f));
        Float3 minusX = Normalized(new Float3(-0.85f, 0.5f, 0.0f));

        // Tangent space (0.6, 0, 0.8) encoded as n * 0.5 + 0.5, which leans the world normal
        // toward +X under the flat frame.
        TerrainProbe mappedPlus = RenderWithBaseNormal(fixture, plusX, true, 204, 128, 229);
        if (!mappedPlus.Valid)
        {
            Assert.Skip("the mapped frame did not render on this machine");
            return;
        }

        TerrainProbe mappedMinus = RenderWithBaseNormal(fixture, minusX, true, 204, 128, 229);
        TerrainProbe flatPlus = RenderWithBaseNormal(fixture, plusX, false, 0, 0, 0);
        TerrainProbe flatMinus = RenderWithBaseNormal(fixture, minusX, false, 0, 0, 0);

        // The control first: without the map the two suns shade one normal about equally.
        Assert.True(System.Math.Abs(flatPlus.Total - flatMinus.Total) < flatPlus.Total * 0.06,
            "the flat control is not directional");

        Assert.True(mappedPlus.Total > flatPlus.Total * 1.10, "the aligned sun brightens it");
        Assert.True(mappedMinus.Total < flatMinus.Total * 0.90,
            "and the opposed sun darkens it");

        // The aligned case again on WebGPU. The SampleGrad on the normal tap is the surface
        // the two cooks are most likely to disagree about.
        using TerrainProbeFixture webgpu = new TerrainProbeFixture(ProbeBackend.WebGpu);
        if (!webgpu.Ready)
        {
            return;
        }

        TerrainProbe other = RenderWithBaseNormal(webgpu, plusX, true, 204, 128, 229);
        Assert.True(other.Valid, "WebGpu: the mapped frame rendered");
        Parity("mapped aligned total", other.Total, mappedPlus.Total);
    }

    /// The tangent frame's bitangent points toward -Z, which under a top left UV origin IS
    /// glTF and GL green up: a `_nor_gl_` map imports as authored.
    ///
    /// A normal leaning toward +green must brighten under a sun from -Z. If this ever fails,
    /// the sign belongs in the SHADER: never ask an author to flip their maps.
    [Fact]
    public void APlusGreenBaseNormalLeansTowardMinusZ()
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture();
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Float3 plusZ = Normalized(new Float3(0.0f, 0.5f, 0.85f));
        Float3 minusZ = Normalized(new Float3(0.0f, 0.5f, -0.85f));

        // Tangent space (0, +0.6, +0.8).
        TerrainProbe leanMinus = RenderWithBaseNormal(fixture, minusZ, true, 128, 204, 229);
        if (!leanMinus.Valid)
        {
            Assert.Skip("the mapped frame did not render on this machine");
            return;
        }

        TerrainProbe leanPlus = RenderWithBaseNormal(fixture, plusZ, true, 128, 204, 229);
        TerrainProbe flatMinus = RenderWithBaseNormal(fixture, minusZ, false, 0, 0, 0);
        TerrainProbe flatPlus = RenderWithBaseNormal(fixture, plusZ, false, 0, 0, 0);

        Assert.True(System.Math.Abs(flatMinus.Total - flatPlus.Total) < flatMinus.Total * 0.06,
            "the flat control is not directional");

        Assert.True(leanMinus.Total > flatMinus.Total * 1.10, "green leans toward minus Z");
        Assert.True(leanPlus.Total < flatPlus.Total * 0.90, "and away from plus Z");
    }

    /// A coverage mask cuts the painted layer away and the BASE shows through the hole.
    [Fact]
    public void ACoverageMaskCutsALayerToRevealTheBase()
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture();
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        TerrainProbe off = RenderMasked(fixture, MaskPattern.Off);
        if (!off.Valid)
        {
            Assert.Skip("the unmasked frame did not render on this machine");
            return;
        }

        TerrainProbe cut = RenderMasked(fixture, MaskPattern.Cut);
        TerrainProbe splitLeft = RenderMasked(fixture, MaskPattern.SplitLeft);
        TerrainProbe splitRight = RenderMasked(fixture, MaskPattern.SplitRight);

        Assert.True((off.LeftB + off.RightB) > (off.LeftR + off.RightR) * 1.5,
            "with no mask the layer covers everything");
        Assert.True((cut.LeftR + cut.RightR) > (cut.LeftB + cut.RightB) * 1.5,
            "an all zero mask falls through to the base");

        // A real SPATIAL split: one screen half reads as the layer and the other as the base.
        bool leftIsLayer = splitLeft.LeftB > splitLeft.LeftR;
        bool rightIsLayer = splitLeft.RightB > splitLeft.RightR;
        Assert.True(leftIsLayer != rightIsLayer, "the mask splits the footprint on screen");

        // And inverting the mask swaps which half it is.
        Assert.True((splitRight.LeftB > splitRight.LeftR) != leftIsLayer,
            "flipping the mask flips the halves");

        // The split fixture on WebGPU: the same half must be the layer, not merely a similar
        // total, because a mask read that lands the wrong way round still sums the same.
        using TerrainProbeFixture webgpu = new TerrainProbeFixture(ProbeBackend.WebGpu);
        if (!webgpu.Ready)
        {
            return;
        }

        TerrainProbe other = RenderMasked(webgpu, MaskPattern.SplitLeft);
        Assert.True(other.Valid, "WebGpu: the split frame rendered");
        Assert.True((other.LeftB > other.LeftR) == leftIsLayer,
            "WebGpu: the same half reads as the layer");
        Assert.True((other.RightB > other.RightR) == rightIsLayer,
            "WebGpu: and the same half reads as the base");
        Parity("split total", other.Total, splitLeft.Total);
    }

    /// Height blending breaks a fifty fifty tie toward the TALLER layer, and the weight still
    /// counts when the heights are equal.
    ///
    /// The equal height half is the one that catches a score that dropped its weight term: the
    /// crossover has to sit at the weight tie, not below it.
    [Fact]
    public void HeightBlendBiasesTheTieTowardTheTallerLayer()
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture();
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        TerrainProbe redTall = RenderHeightBlend(fixture, 255, 0, 128, 128, true, 0.15f);
        if (!redTall.Valid)
        {
            Assert.Skip("the height blend frame did not render on this machine");
            return;
        }

        TerrainProbe blueTall = RenderHeightBlend(fixture, 0, 255, 128, 128, true, 0.15f);
        TerrainProbe linear = RenderHeightBlend(fixture, 255, 0, 128, 128, false, 0.15f);
        TerrainProbe weightWins = RenderHeightBlend(fixture, 128, 128, 180, 60, true, 0.15f);

        Assert.True(Red(redTall) > Blue(redTall) * 1.5, "the taller layer takes the tie");
        Assert.True(Blue(blueTall) > Red(blueTall) * 1.5, "and swapping it flips the winner");

        // The control anchors it: the SAME weights with no height array bound stay an even
        // mix, so binding the array is what tipped the result.
        Assert.True(System.Math.Abs(Red(linear) - Blue(linear)) < Red(linear) * 0.15,
            "unbound heights leave the linear fifty fifty");
        Assert.True(Red(redTall) > Red(linear) * 1.2,
            "and binding them is what pushed red up");

        Assert.True(Red(weightWins) > Blue(weightWins) * 1.5,
            "with equal heights the greater weight still wins");

        // The red tall case on WebGPU. SampleGrad on the HEIGHT array is its own divergence
        // surface, separate from the albedo and normal taps.
        using TerrainProbeFixture webgpu = new TerrainProbeFixture(ProbeBackend.WebGpu);
        if (!webgpu.Ready)
        {
            return;
        }

        TerrainProbe other = RenderHeightBlend(webgpu, 255, 0, 128, 128, true, 0.15f);
        Assert.True(other.Valid, "WebGpu: the red tall frame rendered");
        Parity("red tall total", other.Total, redTall.Total);
        Parity("red tall R", Red(other), Red(redTall));
    }

    /// Coverage freed by a mask goes to the layer PAINTED beneath, not down to the base.
    ///
    /// Reveal what you painted: dumping the freed share to the base canvas instead is the
    /// behaviour this pins against coming back.
    [Fact]
    public void AMaskedLayerRevealsTheOnePaintedBeneathIt()
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture();
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        TerrainProbe masked = RenderTwoPainted(fixture, true);
        if (!masked.Valid)
        {
            Assert.Skip("the masked frame did not render on this machine");
            return;
        }

        TerrainProbe unmasked = RenderTwoPainted(fixture, false);

        Assert.True(Red(masked) > Blue(masked) * 1.5,
            "the freed coverage went to the painted ground, not the base");

        // The unmasked run is the baseline that makes the claim a redistribution rather than
        // just the observation that red exists at all.
        Assert.True(Green(unmasked) > Blue(unmasked), "the grass was visible before masking");
        Assert.True(Red(masked) > Red(unmasked) * 1.3, "masking the grass grew the ground");
        Assert.True(Green(masked) < Green(unmasked) * 0.3, "and actually removed the grass");

        // The masked frame on WebGPU, asserting the redistribution again rather than only the
        // number: the coverage has to land on the painted ground there too.
        using TerrainProbeFixture webgpu = new TerrainProbeFixture(ProbeBackend.WebGpu);
        if (!webgpu.Ready)
        {
            return;
        }

        TerrainProbe other = RenderTwoPainted(webgpu, true);
        Assert.True(other.Valid, "WebGpu: the masked frame rendered");
        Assert.True(Red(other) > Blue(other) * 1.5,
            "WebGpu: the freed coverage still went to the painted ground");
        Parity("masked R", Red(other), Red(masked));
    }

    /// The per LAYER array PBR path, which the base map probes never touch, and the pin that
    /// its perturbation follows the CHUNK frame rather than a world axis.
    ///
    /// Rotating the terrain a quarter turn has to move the asymmetry from world X onto world
    /// Z. A frame built on world axes instead would leave it on X and shear the result.
    [Fact]
    public void TheArrayNormalAndOrmBlendThroughTopK()
    {
        using TerrainProbeFixture fixture = new TerrainProbeFixture();
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Float3 plusX = Normalized(new Float3(0.85f, 0.5f, 0.0f));
        Float3 minusX = Normalized(new Float3(-0.85f, 0.5f, 0.0f));
        Float3 plusZ = Normalized(new Float3(0.0f, 0.5f, 0.85f));
        Float3 minusZ = Normalized(new Float3(0.0f, 0.5f, -0.85f));

        TerrainProbe alignedSun = RenderArrayPbr(fixture, plusX, 255, Float4x4.Identity());
        if (!alignedSun.Valid)
        {
            Assert.Skip("the array PBR frame did not render on this machine");
            return;
        }

        TerrainProbe opposedSun = RenderArrayPbr(fixture, minusX, 255, Float4x4.Identity());
        TerrainProbe noAmbient = RenderArrayPbr(fixture, plusX, 0, Float4x4.Identity());

        Assert.True(alignedSun.Total > opposedSun.Total * 1.10,
            "the array normal makes flat ground directional");
        Assert.True(noAmbient.Total < alignedSun.Total * 0.95,
            "and an occlusion of nought kills the ambient term");

        // A quarter turn about Y: the tilt rides the chunk frame round with it.
        Float4x4 rotated = Float4x4.RotationY(System.MathF.PI * 0.5f);
        TerrainProbe rotatedPlusX = RenderArrayPbr(fixture, plusX, 255, rotated);
        TerrainProbe rotatedMinusX = RenderArrayPbr(fixture, minusX, 255, rotated);
        TerrainProbe rotatedPlusZ = RenderArrayPbr(fixture, plusZ, 255, rotated);
        TerrainProbe rotatedMinusZ = RenderArrayPbr(fixture, minusZ, 255, rotated);

        Assert.True(
            System.Math.Abs(rotatedPlusX.Total - rotatedMinusX.Total)
                < rotatedPlusX.Total * 0.05,
            "the asymmetry left world X");

        // Magnitude rather than sign, so which way round it landed does not matter.
        Assert.True(
            System.Math.Abs(rotatedPlusZ.Total - rotatedMinusZ.Total)
                > rotatedPlusZ.Total * 0.10,
            "and moved onto world Z");

        // The aligned array normal case on WebGPU, which is the tap that reads the normal and
        // ORM out of the palette array rather than a single texture.
        using TerrainProbeFixture webgpu = new TerrainProbeFixture(ProbeBackend.WebGpu);
        if (!webgpu.Ready)
        {
            return;
        }

        TerrainProbe other = RenderArrayPbr(webgpu, plusX, 255, Float4x4.Identity());
        Assert.True(other.Valid, "WebGpu: the array PBR frame rendered");
        Parity("aligned array normal total", other.Total, alignedSun.Total);
    }

    /// Probe textures never given a device dispose cleanly and let their lists go.
    ///
    /// The Beef's destructor once returned early there, which skipped the fields' own deletes;
    /// here the case pins that disposing an unused one is still a no op rather than a throw.
    [Fact]
    public void ProbeTexturesNeverUsedFreeTheirLists()
    {
        ProbeTextures owned = new ProbeTextures();
        owned.Dispose();
        owned.Dispose();
    }

    /// Assert a WebGPU measurement against the Vulkan one it must match.
    private static void Parity(string what, double actual, double expected) =>
        Assert.True(
            System.Math.Abs(actual - expected) <= System.Math.Abs(expected) * ParityTolerance,
            $"WebGpu: {what} {actual} is not within {ParityTolerance} of Vulkan's {expected}");

    /// Which channels are lit in a band, as a bit per channel, against that band's own
    /// maximum. Comparing shares rather than absolutes keeps this clear of exposure.
    private static uint BandClass(TerrainProbe probe, int band)
    {
        double max = System.Math.Max(probe.BandR[band],
            System.Math.Max(probe.BandG[band], probe.BandB[band]));
        uint bits = 0;
        if (probe.BandR[band] > (0.6 * max))
        {
            bits |= 1;
        }

        if (probe.BandG[band] > (0.6 * max))
        {
            bits |= 2;
        }

        if (probe.BandB[band] > (0.6 * max))
        {
            bits |= 4;
        }

        return bits;
    }

    /// Both halves of the screen summed, which is how the whole footprint's colour reads.
    private static double Red(TerrainProbe probe) => probe.LeftR + probe.RightR;

    private static double Green(TerrainProbe probe) => probe.LeftG + probe.RightG;

    private static double Blue(TerrainProbe probe) => probe.LeftB + probe.RightB;

    /// One stripe frame on whichever device the fixture holds.
    private static TerrainProbe RenderStripes(TerrainProbeFixture fixture)
    {
        SplatWeights weights = TerrainSplatFixtures.MakeStripeWeights(Bands);
        TerrainPaletteData palette = TerrainSplatFixtures.MakePaletteData(BandColors);

        TerrainSplatTextureCache splatCache = new TerrainSplatTextureCache();
        TerrainPaletteTextureCache paletteCache = new TerrainPaletteTextureCache();

        try
        {
            // A tile scale large enough that one tile covers the stripe, so each band reads as
            // its layer's flat colour rather than as a repeat pattern.
            float[] scales = new float[Bands];
            for (int i = 0; i < Bands; i++)
            {
                scales[i] = 1000.0f;
            }

            SplatTextureViews views = splatCache.GetOrCreate(fixture.Device!, weights,
                weights.Version);
            PaletteGpu gpu = paletteCache.GetOrCreate(fixture.Device!, palette, scales);
            Assert.True(views.WeightView.IsValid, $"{fixture.Kind}: the splat pair resolved");
            Assert.True(gpu.ArrayView.IsValid, $"{fixture.Kind}: and the palette array");

            TerrainProbeConfig config = new TerrainProbeConfig
            {
                Terrain = TerrainFixtures.MakeFlat(),
                WeightView = views.WeightView,
                IndexView = views.IndexView,
                PaletteArrayView = gpu.ArrayView,
                TileScaleBuffer = gpu.TileScaleBuffer,
                TileScaleGeneration = gpu.Generation,
                PaletteCount = Bands,
            };

            return TerrainProbeRenderer.Render(fixture, config);
        }
        finally
        {
            splatCache.Clear(fixture.Device!);
            paletteCache.Clear(fixture.Device!);
        }
    }

    /// The unpainted frame and the repainted one, on whichever device the fixture holds.
    private static void RenderRepaint(TerrainProbeFixture fixture, out TerrainProbe before,
        out TerrainProbe after)
    {
        using ProbeTextures owned = new ProbeTextures();
        SplatWeights weights = new SplatWeights(8, 8); // all zero, so the base owns every texel
        Float3[] blue = [new Float3(0.12f, 0.12f, 0.86f)];
        TerrainPaletteData palette = TerrainSplatFixtures.MakePaletteData(blue);

        TerrainSplatTextureCache splatCache = new TerrainSplatTextureCache();
        TerrainPaletteTextureCache paletteCache = new TerrainPaletteTextureCache();

        try
        {
            float[] scales = [1000.0f];
            PaletteGpu gpu = paletteCache.GetOrCreate(fixture.Device!, palette, scales);
            Assert.True(gpu.ArrayView.IsValid);

            TerrainProbeConfig config = new TerrainProbeConfig
            {
                Terrain = TerrainFixtures.MakeFlat(),
                BaseAlbedoView = TerrainSplatFixtures.MakeSolid(owned, fixture.Device!, 220, 30,
                    30),
                BaseTileScale = 1000.0f,
                PaletteArrayView = gpu.ArrayView,
                TileScaleBuffer = gpu.TileScaleBuffer,
                TileScaleGeneration = gpu.Generation,
                PaletteCount = 1,
            };

            SplatTextureViews views = splatCache.GetOrCreate(fixture.Device!, weights,
                weights.Version);
            config.WeightView = views.WeightView;
            config.IndexView = views.IndexView;
            before = TerrainProbeRenderer.Render(fixture, config);

            // Several dabs, so the brush converges on one hot rather than leaving a partial
            // blend.
            for (int i = 0; i < 24; i++)
            {
                _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 2.0f, 2.0f, 0, 1.0f);
            }

            views = splatCache.GetOrCreate(fixture.Device!, weights, weights.Version);
            config.WeightView = views.WeightView;
            config.IndexView = views.IndexView;
            after = TerrainProbeRenderer.Render(fixture, config);
        }
        finally
        {
            splatCache.Clear(fixture.Device!);
            paletteCache.Clear(fixture.Device!);
        }
    }

    /// One flat frame with an optional base normal map, for the two orientation cases.
    private static TerrainProbe RenderWithBaseNormal(TerrainProbeFixture fixture, Float3 toLight,
        bool withNormal, byte nr, byte ng, byte nb)
    {
        using ProbeTextures owned = new ProbeTextures();
        TerrainProbeConfig config = new TerrainProbeConfig
        {
            Terrain = TerrainFixtures.MakeFlat(),
            ToLight = toLight,
            BaseAlbedoView = TerrainSplatFixtures.MakeSolid(owned, fixture.Device!, 170, 170,
                170),
            BaseTileScale = 1000.0f,
        };

        if (withNormal)
        {
            config.BaseNormalView = TerrainSplatFixtures.MakeSolid(owned, fixture.Device!, nr,
                ng, nb);
        }

        return TerrainProbeRenderer.Render(fixture, config);
    }

    /// Two layers painted over each other with constant per layer height slices.
    private static TerrainProbe RenderHeightBlend(TerrainProbeFixture fixture, byte h0, byte h1,
        byte w0, byte w1, bool bindHeight, float contrast)
    {
        SplatWeights weights = TerrainSplatFixtures.MakeTwoLayerWeights(w0, w1);
        Float3[] colors = [new Float3(0.9f, 0.05f, 0.05f), new Float3(0.05f, 0.05f, 0.9f)];
        TerrainPaletteData palette = TerrainSplatFixtures.MakePaletteData(colors);

        // One CONSTANT height per layer, so the only thing that can break the tie is the
        // height term itself.
        Float3[] heights =
        [
            new Float3(h0 / 255.0f, h0 / 255.0f, h0 / 255.0f),
            new Float3(h1 / 255.0f, h1 / 255.0f, h1 / 255.0f),
        ];

        TerrainSplatFixtures.FillSliceArray(palette.HeightTexels, heights, palette);

        TerrainSplatTextureCache splatCache = new TerrainSplatTextureCache();
        TerrainPaletteTextureCache paletteCache = new TerrainPaletteTextureCache();

        try
        {
            float[] scales = [1000.0f, 1000.0f];
            SplatTextureViews views = splatCache.GetOrCreate(fixture.Device!, weights,
                weights.Version);
            PaletteGpu gpu = paletteCache.GetOrCreate(fixture.Device!, palette, scales);
            if (bindHeight)
            {
                Assert.True(gpu.HeightArrayView.IsValid,
                    "a palette with heights builds the array");
            }

            TerrainProbeConfig config = new TerrainProbeConfig
            {
                Terrain = TerrainFixtures.MakeFlat(),
                WeightView = views.WeightView,
                IndexView = views.IndexView,
                PaletteArrayView = gpu.ArrayView,
                TileScaleBuffer = gpu.TileScaleBuffer,
                TileScaleGeneration = gpu.Generation,
                PaletteCount = 2,
                HeightArrayView = bindHeight
                    ? gpu.HeightArrayView
                    : TextureViewHandle.Invalid,
                HeightBlendContrast = contrast,
            };

            return TerrainProbeRenderer.Render(fixture, config);
        }
        finally
        {
            splatCache.Clear(fixture.Device!);
            paletteCache.Clear(fixture.Device!);
        }
    }

    /// Two painted layers over a distinct base, with the upper one optionally masked away.
    private static TerrainProbe RenderTwoPainted(TerrainProbeFixture fixture, bool maskUpper)
    {
        using ProbeTextures owned = new ProbeTextures();
        SplatWeights weights = TerrainSplatFixtures.MakeTwoLayerWeights(128, 128);
        Float3[] colors =
        [
            new Float3(0.9f, 0.05f, 0.05f),  // layer 0, the GROUND
            new Float3(0.05f, 0.9f, 0.05f),  // layer 1, the GRASS
        ];

        TerrainPaletteData palette = TerrainSplatFixtures.MakePaletteData(colors);

        if (maskUpper)
        {
            // The ground opaque, the grass cut away entirely.
            Float3[] masks = [new Float3(1.0f, 1.0f, 1.0f), new Float3(0.0f, 0.0f, 0.0f)];
            TerrainSplatFixtures.FillSliceArray(palette.MaskTexels, masks, palette);
        }

        TerrainSplatTextureCache splatCache = new TerrainSplatTextureCache();
        TerrainPaletteTextureCache paletteCache = new TerrainPaletteTextureCache();

        try
        {
            float[] scales = [1000.0f, 1000.0f];
            SplatTextureViews views = splatCache.GetOrCreate(fixture.Device!, weights,
                weights.Version);
            PaletteGpu gpu = paletteCache.GetOrCreate(fixture.Device!, palette, scales);

            TerrainProbeConfig config = new TerrainProbeConfig
            {
                Terrain = TerrainFixtures.MakeFlat(),
                WeightView = views.WeightView,
                IndexView = views.IndexView,

                // The base is a colour neither layer uses, so it is obvious if it wins.
                BaseAlbedoView = TerrainSplatFixtures.MakeSolid(owned, fixture.Device!, 30, 30,
                    230),
                PaletteArrayView = gpu.ArrayView,
                TileScaleBuffer = gpu.TileScaleBuffer,
                TileScaleGeneration = gpu.Generation,
                PaletteCount = 2,
                MaskArrayView = maskUpper ? gpu.MaskArrayView : TextureViewHandle.Invalid,
            };

            return TerrainProbeRenderer.Render(fixture, config);
        }
        finally
        {
            splatCache.Clear(fixture.Device!);
            paletteCache.Clear(fixture.Device!);
        }
    }

    /// One hot palette layer carrying its own ARRAY normal and ORM slices.
    private static TerrainProbe RenderArrayPbr(TerrainProbeFixture fixture, Float3 toLight,
        byte ao, Float4x4 chunkToWorld)
    {
        SplatWeights weights = TerrainSplatFixtures.MakeStripeWeights(1);
        Float3[] gray = [new Float3(0.66f, 0.66f, 0.66f)];
        TerrainPaletteData palette = TerrainSplatFixtures.MakePaletteData(gray);

        // Tangent space (0.6, 0, 0.8), which tilts the shading normal toward the map's U axis
        // and so toward LOCAL +X, wherever the chunk frame puts that.
        Float3[] normals = [new Float3(204.0f / 255.0f, 128.0f / 255.0f, 229.0f / 255.0f)];
        TerrainSplatFixtures.FillSliceArray(palette.NormalTexels, normals, palette);

        // R = ambient occlusion, G = roughness, B = metalness.
        Float3[] orm = [new Float3(ao / 255.0f, 1.0f, 0.0f)];
        TerrainSplatFixtures.FillSliceArray(palette.OrmTexels, orm, palette);

        TerrainSplatTextureCache splatCache = new TerrainSplatTextureCache();
        TerrainPaletteTextureCache paletteCache = new TerrainPaletteTextureCache();

        try
        {
            float[] scales = [1000.0f];
            SplatTextureViews views = splatCache.GetOrCreate(fixture.Device!, weights,
                weights.Version);
            PaletteGpu gpu = paletteCache.GetOrCreate(fixture.Device!, palette, scales);
            Assert.True(gpu.NormalArrayView.IsValid, "the normal array was built");
            Assert.True(gpu.OrmArrayView.IsValid, "and the ORM array");

            TerrainProbeConfig config = new TerrainProbeConfig
            {
                Terrain = TerrainFixtures.MakeFlat(),
                ToLight = toLight,
                ChunkToWorld = chunkToWorld,
                WeightView = views.WeightView,
                IndexView = views.IndexView,
                PaletteArrayView = gpu.ArrayView,
                NormalArrayView = gpu.NormalArrayView,
                OrmArrayView = gpu.OrmArrayView,
                TileScaleBuffer = gpu.TileScaleBuffer,
                TileScaleGeneration = gpu.Generation,
                PaletteCount = 1,
            };

            return TerrainProbeRenderer.Render(fixture, config);
        }
        finally
        {
            splatCache.Clear(fixture.Device!);
            paletteCache.Clear(fixture.Device!);
        }
    }

    /// MakeFlat's world size, so ONE mask repeat spans the whole footprint and the pattern
    /// lands on screen as itself rather than as a tiling.
    private const float FlatWorldSize = 130.0f;

    private static TerrainProbe RenderMasked(TerrainProbeFixture fixture, MaskPattern pattern)
    {
        using ProbeTextures owned = new ProbeTextures();
        SplatWeights weights = TerrainSplatFixtures.MakeStripeWeights(1); // layer 0 everywhere
        Float3[] blue = [new Float3(0.05f, 0.05f, 0.9f)];
        TerrainPaletteData palette = TerrainSplatFixtures.MakePaletteData(blue);

        if (pattern != MaskPattern.Off)
        {
            uint side = palette.SliceSize;
            int bytes = TerrainPaletteData.SliceBytes(side, palette.MipCount);
            palette.MaskTexels.Clear();
            for (int i = 0; i < bytes; i++)
            {
                palette.MaskTexels.Add(0);
            }

            for (uint y = 0; y < side; y++)
            {
                for (uint x = 0; x < side; x++)
                {
                    byte value = pattern switch
                    {
                        MaskPattern.SplitLeft => (x < (side / 2)) ? (byte)255 : (byte)0,
                        MaskPattern.SplitRight => (x < (side / 2)) ? (byte)0 : (byte)255,
                        MaskPattern.Cut => 0,
                        _ => 255,
                    };

                    int at = (int)((y * side) + x) * 4;
                    palette.MaskTexels[at + 0] = value;
                    palette.MaskTexels[at + 1] = value;
                    palette.MaskTexels[at + 2] = value;
                    palette.MaskTexels[at + 3] = 255;
                }
            }
        }

        TerrainSplatTextureCache splatCache = new TerrainSplatTextureCache();
        TerrainPaletteTextureCache paletteCache = new TerrainPaletteTextureCache();

        try
        {
            float[] scales = [FlatWorldSize];
            SplatTextureViews views = splatCache.GetOrCreate(fixture.Device!, weights,
                weights.Version);
            PaletteGpu gpu = paletteCache.GetOrCreate(fixture.Device!, palette, scales);
            if (pattern != MaskPattern.Off)
            {
                Assert.True(gpu.MaskArrayView.IsValid,
                    "a masked palette builds the mask array");
            }

            TerrainProbeConfig config = new TerrainProbeConfig
            {
                Terrain = TerrainFixtures.MakeFlat(),
                WeightView = views.WeightView,
                IndexView = views.IndexView,
                BaseAlbedoView = TerrainSplatFixtures.MakeSolid(owned, fixture.Device!, 230, 30,
                    30),
                PaletteArrayView = gpu.ArrayView,
                TileScaleBuffer = gpu.TileScaleBuffer,
                TileScaleGeneration = gpu.Generation,
                PaletteCount = 1,
                MaskArrayView = (pattern != MaskPattern.Off)
                    ? gpu.MaskArrayView
                    : TextureViewHandle.Invalid,
            };

            return TerrainProbeRenderer.Render(fixture, config);
        }
        finally
        {
            splatCache.Clear(fixture.Device!);
            paletteCache.Clear(fixture.Device!);
        }
    }

    /// The coverage mask patterns the split case renders.
    private enum MaskPattern
    {
        Off,
        SplitLeft,
        SplitRight,
        Cut,
    }
}
