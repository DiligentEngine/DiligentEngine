using System;
using Diligent.Core;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// Fitting the shadow maps.
public sealed class ShadowMathTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    private static ViewCamera Camera(float farZ = 100.0f)
    {
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0, 0), new Float3(0, 0, -1),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0f, 1.6f, 0.1f, farZ),
            FarZ = farZ,
        };
        return camera;
    }

    private static ViewCamera Looking(Float3 eye, Float3 at, Float3 up, float aspect)
    {
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(eye, at, up),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, aspect, 0.1f, 250.0f),
            FarZ = 250.0f,
        };
        return camera;
    }

    private static float DepthOf(Float4x4 viewProj, float distance)
    {
        Float4 clip = new Float4(0, 0, -distance, 1.0f) * viewProj;
        return (Abs(clip.W) > 0.0001f) ? (clip.Z / clip.W) : 0.0f;
    }

    /// A round trip: a clip corner unprojected and projected again lands where it started.
    [Fact]
    public void UnprojectingInvertsTheProjection()
    {
        ViewCamera camera = Camera();
        Float4x4 viewProj = camera.ViewProjection;
        Float4x4 inverse = Inverse(viewProj);

        Float3 world = ShadowMath.UnprojectNDC(inverse, 0.5f, -0.25f, 0.5f);
        Float4 backToClip = new Float4(world.X, world.Y, world.Z, 1.0f) * viewProj;

        Assert.True(Near(backToClip.X / backToClip.W, 0.5f, 0.001f));
        Assert.True(Near(backToClip.Y / backToClip.W, -0.25f, 0.001f));
        Assert.True(Near(backToClip.Z / backToClip.W, 0.5f, 0.001f));
    }

    /// The cascades cover the shadow distance, each ending further out than the last.
    [Fact]
    public void TheCascadeSplitsAscendToTheShadowDistance()
    {
        ShadowCascades cascades =
            ShadowMath.ComputeCascades(Camera(), new Float3(0, -1, 0), 100.0f, 1024);

        Assert.True(cascades.Valid);
        for (int i = 1; i < ShadowCascades.Count; i++)
        {
            Assert.True(cascades.SplitFar[i] > cascades.SplitFar[i - 1]);
        }

        Assert.True(Near(cascades.SplitFar[ShadowCascades.Count - 1], 100.0f, 0.5f),
            "the last one reaches the shadow distance");
    }

    /// The near cascades are TIGHTER, which is the whole reason for cascading: the texels near the
    /// camera cover less world.
    [Fact]
    public void TheNearCascadesAreTighter()
    {
        ShadowCascades cascades =
            ShadowMath.ComputeCascades(Camera(), new Float3(0, -1, 0), 100.0f, 1024);

        for (int i = 1; i < ShadowCascades.Count; i++)
        {
            Assert.True(cascades.TexelWorldSize[i] > cascades.TexelWorldSize[i - 1]);
        }
    }

    /// The split blends a logarithmic distribution with a uniform one, so the first cascade ends
    /// well short of an even quarter of the range.
    [Fact]
    public void TheSplitsAreBlendedRatherThanEven()
    {
        ShadowCascades cascades =
            ShadowMath.ComputeCascades(Camera(), new Float3(0, -1, 0), 100.0f, 1024);

        const float EvenQuarter = 25.0f;
        Assert.True(cascades.SplitFar[0] < EvenQuarter, "nearer than an even split would be");
        Assert.True(cascades.SplitFar[0] > 0.1f);
    }

    /// A cascade's extent is invariant under CAMERA ROTATION, which is what the bounding sphere fit
    /// buys: a box fit would resize as the camera turns and make the shadows swim.
    [Fact]
    public void RotatingTheCameraDoesNotResizeACascade()
    {
        ShadowCascades straight =
            ShadowMath.ComputeCascades(Camera(), new Float3(0, -1, 0), 100.0f, 1024);

        ViewCamera turned = Camera();
        turned.View = Float4x4.LookAtRH(new Float3(0, 0, 0), new Float3(0.7f, 0, -0.7f),
            new Float3(0, 1, 0));
        ShadowCascades rotated =
            ShadowMath.ComputeCascades(turned, new Float3(0, -1, 0), 100.0f, 1024);

        for (int i = 0; i < ShadowCascades.Count; i++)
        {
            Assert.True(Near(straight.TexelWorldSize[i], rotated.TexelWorldSize[i], 0.001f),
                $"cascade {i} changed size when the camera turned");
        }
    }

    /// A LIGHT STRAIGHT DOWN still produces a usable frame: the up axis it looks with cannot be the
    /// axis it looks along.
    [Fact]
    public void ALightStraightDownStillFits()
    {
        ShadowCascades down =
            ShadowMath.ComputeCascades(Camera(), new Float3(0, -1, 0), 100.0f, 1024);
        ShadowCascades up =
            ShadowMath.ComputeCascades(Camera(), new Float3(0, 1, 0), 100.0f, 1024);

        for (int i = 0; i < ShadowCascades.Count; i++)
        {
            Assert.True(down.TexelWorldSize[i] > 0.0f);
            Assert.True(up.TexelWorldSize[i] > 0.0f);

            // A degenerate frame would leave the matrix full of nothing.
            Assert.NotEqual(default, down.ViewProjection[i]);
        }
    }

    /// A shadow distance shorter than the near plane is clamped rather than inverting the range.
    [Fact]
    public void ADegenerateShadowDistanceIsClamped()
    {
        ShadowCascades cascades =
            ShadowMath.ComputeCascades(Camera(), new Float3(0, -1, 0), 0.0f, 1024);

        Assert.True(cascades.Valid);
        for (int i = 1; i < ShadowCascades.Count; i++)
        {
            Assert.True(cascades.SplitFar[i] >= cascades.SplitFar[i - 1]);
        }
    }

    /// A higher resolution makes each texel cover LESS world, which is what sharpens the shadows.
    [Fact]
    public void MoreTexelsCoverLessWorldEach()
    {
        ShadowCascades coarse =
            ShadowMath.ComputeCascades(Camera(), new Float3(0, -1, 0), 100.0f, 512);
        ShadowCascades fine =
            ShadowMath.ComputeCascades(Camera(), new Float3(0, -1, 0), 100.0f, 2048);

        for (int i = 0; i < ShadowCascades.Count; i++)
        {
            Assert.True(fine.TexelWorldSize[i] < coarse.TexelWorldSize[i]);
        }
    }

    /// The tiles walk across each row and then down.
    [Fact]
    public void TheTilesWalkTheAtlas()
    {
        AssertTile(0, 0, 512, 512, ShadowMath.AtlasTileRect(0, 2048, 512));
        AssertTile(512, 0, 512, 512, ShadowMath.AtlasTileRect(1, 2048, 512));
        AssertTile(1536, 0, 512, 512, ShadowMath.AtlasTileRect(3, 2048, 512));
        AssertTile(0, 512, 512, 512, ShadowMath.AtlasTileRect(4, 2048, 512));
        AssertTile(1536, 1536, 512, 512, ShadowMath.AtlasTileRect(15, 2048, 512));
    }

    /// A tile size of nothing does not divide by nothing.
    [Fact]
    public void ADegenerateTileSizeStillAnswers()
    {
        AtlasTile tile = ShadowMath.AtlasTileRect(3, 2048, 0);
        Assert.Equal(0u, tile.Width);
    }

    /// The scale and bias map a light's clip space into ITS tile, so the sample lands in the right
    /// part of the shared atlas.
    [Fact]
    public void TheEntryMapsIntoItsOwnTile()
    {
        GpuLocalShadow shadow =
            ShadowMath.MakeLocalShadow(Float4x4.Identity(), 10.0f, 1.0f, 5, 2048, 512);

        Assert.True(Near(shadow.AtlasScaleBias.X, 0.25f));
        Assert.True(Near(shadow.AtlasScaleBias.Y, 0.25f));
        Assert.True(Near(shadow.AtlasScaleBias.Z, 0.25f), "the second column");
        Assert.True(Near(shadow.AtlasScaleBias.W, 0.25f), "of the second row");
    }

    /// The near plane scales WITH the range: a fixed tiny near plane crams everything past a few
    /// units into the last thousandth of the depth buffer, and nothing casts at all.
    [Fact]
    public void TheNearPlaneScalesWithTheRange()
    {
        GpuLocalShadow near =
            ShadowMath.MakeLocalShadow(Float4x4.Identity(), 4.0f, 1.0f, 0, 2048, 512);
        GpuLocalShadow far =
            ShadowMath.MakeLocalShadow(Float4x4.Identity(), 400.0f, 1.0f, 0, 2048, 512);

        // A point midway along each light's range should sit at a comparable depth in both, which
        // it cannot if the near plane is fixed.
        float nearDepth = DepthOf(near.ViewProjection, 2.0f);
        float farDepth = DepthOf(far.ViewProjection, 200.0f);
        Assert.True(Near(nearDepth, farDepth, 0.02f), $"{nearDepth} against {farDepth}");
    }

    /// A spot's frame looks DOWN ITS CONE, and its field of view opens a little wider than the cone
    /// so the filter taps at the rim stay inside the tile.
    [Fact]
    public void ASpotLooksDownItsCone()
    {
        LocalShadowCaster caster = new LocalShadowCaster
        {
            Type = 2,
            PositionWS = new Float3(0, 10, 0),
            DirectionWS = new Float3(0, -1, 0),
            Range = 20.0f,
            OuterAngle = 0.5f,
        };

        GpuLocalShadow shadow = ShadowMath.BuildSpotShadow(caster, 0, 2048, 512);

        // A point straight below the light is in front of it, so it lands within clip space.
        Float4 clip = new Float4(0, 0, 0, 1.0f) * shadow.ViewProjection;
        Assert.True(clip.W > 0.0f, "in front of the light");
        Assert.True(Abs(clip.X / clip.W) < 1.0f);
        Assert.True(Abs(clip.Y / clip.W) < 1.0f);
    }

    /// Every cube face frames the axis it names, and a face index past the sixth falls back rather
    /// than reading past the table.
    [Fact]
    public void EachCubeFaceLooksDownItsAxis()
    {
        LocalShadowCaster caster = new LocalShadowCaster
        {
            Type = 1,
            PositionWS = new Float3(0, 0, 0),
            Range = 20.0f,
        };

        // A point on the positive X axis belongs to the first face.
        GpuLocalShadow face = ShadowMath.BuildPointShadowFace(caster, 0, 0, 2048, 512);
        Float4 clip = new Float4(5.0f, 0, 0, 1.0f) * face.ViewProjection;
        Assert.True(clip.W > 0.0f);
        Assert.True(Abs(clip.X / clip.W) < 0.5f, "and near the middle of it");

        GpuLocalShadow outOfRange = ShadowMath.BuildPointShadowFace(caster, 99, 0, 2048, 512);
        Assert.Equal(face.ViewProjection, outOfRange.ViewProjection);
    }

    /// The vertical faces cannot use an up axis of Y, since that is what they look along: a
    /// degenerate frame would leave the matrix full of nothing.
    [Fact]
    public void TheVerticalFacesUseAnotherUpAxis()
    {
        LocalShadowCaster caster = new LocalShadowCaster
        {
            PositionWS = new Float3(0, 0, 0),
            Range = 20.0f,
        };

        for (uint face = 2; face <= 3; face++)
        {
            GpuLocalShadow built = ShadowMath.BuildPointShadowFace(caster, face, 0, 2048, 512);
            Float4 clip = new Float4(0, (face == 2) ? 5.0f : -5.0f, 0, 1.0f) * built.ViewProjection;
            Assert.True(clip.W > 0.0f, $"face {face} does not frame its own axis");
        }
    }

    /// The faces open WIDER than a right angle, so a fragment on the exact boundary between two
    /// faces lands inside its tile rather than on the very edge where the filter taps would fall
    /// into the neighbouring one.
    [Fact]
    public void TheCubeFacesOverlapAtTheirBoundaries()
    {
        LocalShadowCaster caster = new LocalShadowCaster
        {
            PositionWS = new Float3(0, 0, 0),
            Range = 20.0f,
        };

        GpuLocalShadow face = ShadowMath.BuildPointShadowFace(caster, 0, 0, 2048, 512);

        // Exactly on the boundary between the positive X and positive Z faces.
        Float4 clip = new Float4(5.0f, 0.0f, 5.0f, 1.0f) * face.ViewProjection;
        Assert.True(clip.W > 0.0f);
        Assert.True(Abs(clip.X / clip.W) < 0.99f, "pulled in off the edge");
    }

    /// A local light's own biases reach its atlas entries: the depth bias as it is, and the normal
    /// offset as world units per unit of distance, its texels times a tile texel's size at distance
    /// one.
    [Fact]
    public void ALocalLightsBiasesReachItsShadowEntries()
    {
        LocalShadowCaster caster = new LocalShadowCaster
        {
            Type = 2,
            PositionWS = new Float3(0, 5, 0),
            DirectionWS = new Float3(0, -1, 0),
            Range = 20.0f,
            OuterAngle = 0.5f,
            NormalBias = 0.5f,
            DepthBias = 0.004f,
        };

        GpuLocalShadow spot = ShadowMath.BuildSpotShadow(caster, 0, 2048, 512);
        float fov = Min((caster.OuterAngle * 2.0f) + 0.05f, 3.0f);
        Assert.True(Abs(spot.NormalBiasPerDistance
            - (0.5f * 2.0f * Tan(fov * 0.5f) / 512.0f)) < 1e-6f);
        Assert.Equal(0.004f, spot.DepthBias);

        caster.Type = 1;
        GpuLocalShadow face = ShadowMath.BuildPointShadowFace(caster, 0, 1, 2048, 512);
        Assert.True(Abs(face.NormalBiasPerDistance
            - (0.5f * 2.0f * Tan(1.745f * 0.5f) / 512.0f)) < 1e-6f);
        Assert.Equal(0.004f, face.DepthBias);

        // The defaults are today's values.
        LocalShadowCaster defaults = new LocalShadowCaster();
        Assert.Equal(ShadowBiasDefaults.NormalBias, defaults.NormalBias);
        Assert.Equal(ShadowBiasDefaults.LocalDepthBias, defaults.DepthBias);
        Assert.Equal(1.0f, new GpuLight().ShadowStrength);
    }

    /// A cached tile redraws while a moving caster is in it, and once after it leaves: last frame's
    /// sphere still reaches it, so the figure's shadow leaves the cache too.
    [Fact]
    public void ACachedTileRedrawsWhileAMovingCasterIsInItAndOnceAfterItLeaves()
    {
        Float3 torch = new Float3(0.0f, 1.5f, 0.0f);
        BoundingSphere[] inside = [new BoundingSphere(new Float3(2.0f, 0.9f, 0.0f), 1.0f)];
        BoundingSphere[] away = [new BoundingSphere(new Float3(20.0f, 0.9f, 0.0f), 1.0f)];

        // Its sphere reaches the 6 m volume.
        BoundingSphere[] grazing = [new BoundingSphere(new Float3(6.5f, 0.9f, 0.0f), 1.0f)];
        Assert.True(ShadowMath.MovingCasterTouchesTile(torch, 6.0f, inside, default));
        Assert.True(ShadowMath.MovingCasterTouchesTile(torch, 6.0f, grazing, default));
        Assert.False(ShadowMath.MovingCasterTouchesTile(torch, 6.0f, away, default));

        // Walked out this frame: last frame's sphere still redraws the tile.
        Assert.True(ShadowMath.MovingCasterTouchesTile(torch, 6.0f, away, inside));
        Assert.False(ShadowMath.MovingCasterTouchesTile(torch, 6.0f, away, away));
    }

    /// The cascades start at the camera's own near plane: a camera whose near plane is 2 m, with
    /// uniform splits (lambda nought) over a 60 m reach, ends its first cascade a quarter of the
    /// way from 2 m to 60 m, not from the 0.1 m once assumed.
    [Fact]
    public void TheCascadesStartAtTheCamerasOwnNearPlane()
    {
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 2, 0), new Float3(0, 2, -10),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 16.0f / 9.0f, 2.0f, 400.0f),
            FarZ = 400.0f,
        };
        Float3 sun = Normalized(new Float3(-0.17f, -0.87f, -0.47f));
        ShadowCascades cascades = ShadowMath.ComputeCascades(camera, sun, 60.0f, 1024, 0.0f);
        Assert.True(Near(cascades.SplitFar[0], 2.0f + (58.0f / 4.0f), 0.02f),
            $"{cascades.SplitFar[0]}");
    }

    /// A view's camera reads its kind, planes and height from its projection.
    [Fact]
    public void AViewsCameraReadsItsKindPlanesAndHeightFromItsProjection()
    {
        ViewCamera camera = new ViewCamera
        {
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 16.0f / 9.0f, 0.5f, 300.0f),
        };
        Assert.False(camera.IsOrthographic);
        Assert.True(Near(camera.NearPlane, 0.5f, 1.0e-3f)
            && Near(camera.FarPlane, 300.0f, 0.05f));
        Assert.Equal(0.0f, camera.OrthoHeight);

        camera.Projection = Float4x4.OrthographicRH(32.0f, 18.0f, 0.1f, 2000.0f);
        Assert.True(camera.IsOrthographic);
        Assert.True(Near(camera.NearPlane, 0.1f, 2.0e-3f)
            && Near(camera.FarPlane, 2000.0f, 0.2f));
        Assert.True(Near(camera.OrthoHeight, 18.0f, 1.0e-3f));
    }

    /// An orthographic view's cascades cover its box from the near plane to the reach: a camera
    /// 30 m back and 20 m tall, a point anywhere across the view at any depth up to the reach,
    /// lands inside the cascade that covers its depth.
    [Fact]
    public void AnOrthographicViewsCascadesCoverItsBoxFromTheNearPlaneToTheReach()
    {
        Float3 eye = new Float3(0, 5, 30);
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(eye, new Float3(0, 0, 0), new Float3(0, 1, 0)),
            Projection = Float4x4.OrthographicRH(20.0f * 16.0f / 9.0f, 20.0f, 0.1f, 200.0f),
            FarZ = 200.0f,
        };
        Float3 sun = Normalized(new Float3(-0.17f, -0.87f, -0.47f));
        ShadowCascades cascades = ShadowMath.ComputeCascades(camera, sun, 60.0f, 1024);
        Assert.True(cascades.Valid);
        Float4x4 toWorld = Inverse(camera.View);
        float halfW = 10.0f * 16.0f / 9.0f * 0.95f;
        float halfH = 10.0f * 0.95f;
        ReadOnlySpan<float> depths = [0.5f, 12.0f, 35.0f, 59.0f];
        ReadOnlySpan<Float2> corners =
        [
            new Float2(-1, -1), new Float2(1, -1), new Float2(1, 1), new Float2(-1, 1),
            new Float2(0, 0),
        ];
        foreach (float depth in depths)
        {
            int c = 0;
            while ((c + 1 < ShadowCascades.Count) && (cascades.SplitFar[c] < depth))
            {
                c++;
            }

            foreach (Float2 k in corners)
            {
                Float3 world =
                    TransformPoint(new Float3(k.X * halfW, k.Y * halfH, -depth), toWorld);
                Float3 lightClip = TransformPoint(world, cascades.ViewProjection[c]);
                Assert.True((Abs(lightClip.X) <= 1.0f) && (Abs(lightClip.Y) <= 1.0f),
                    $"depth {depth}, cascade {c}: {lightClip}");
                Assert.True((lightClip.Z >= 0.0f) && (lightClip.Z <= 1.0f),
                    $"depth {depth}, cascade {c}: {lightClip}");
            }
        }
    }

    /// An orthographic view's sky draws through a perspective stand-in; a perspective view's sky is
    /// the view's own.
    [Fact]
    public void AnOrthographicViewsSkyDrawsThroughAPerspectiveStandIn()
    {
        Float3 eye = new Float3(0, 2, 10);
        ViewCamera camera = new ViewCamera
        {
            Position = eye,
            View = Float4x4.LookAtRH(eye, new Float3(0, 2, 0), new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0f, 16.0f / 9.0f, 0.1f, 500.0f),
        };
        Float4x4 perspectiveSky = SkyProjection.SkyViewProjection(camera);
        Float4x4 perspectiveView = camera.ViewProjection;
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                Assert.Equal(perspectiveView.M[r][c], perspectiveSky.M[r][c]);
            }
        }

        // An orthographic view's: a 60 degree perspective looking where the view looks.
        camera.Projection = Float4x4.OrthographicRH(16.0f, 9.0f, 0.1f, 500.0f);
        Float4x4 sky = SkyProjection.SkyViewProjection(camera);

        // w carries depth again: the view-projection's w column is not nought (view.hlsli's test).
        Assert.True(Abs(sky.M[0][3]) + Abs(sky.M[1][3]) + Abs(sky.M[2][3]) > 0.5f);
        Float4x4 inverseSky = Inverse(sky);

        Float3 Ray(float x, float y)
        {
            Float4 h = new Float4(x, y, Projection.NdcDepthFar, 1.0f) * inverseSky;
            return Normalized(new Float3(h.X / h.W, h.Y / h.W, h.Z / h.W) - eye);
        }

        Float3 centre = Ray(0.0f, 0.0f);
        Assert.True(Near(centre.Z, -1.0f, 1.0e-4f));

        // Half of 60 degrees above the view.
        Float3 top = Ray(0.0f, 1.0f);
        Assert.True(Near(Atan2(top.Y, -top.Z), 0.5235988f, 1.0e-3f));

        // A direction lands where it did for a still camera, and moves when the camera turns: the
        // sky's motion (a direction through an orthographic matrix has w nought, no motion at all).
        static Float2 NdcOf(Float4x4 viewProj, Float3 direction)
        {
            Float4 clip = new Float4(direction.X, direction.Y, direction.Z, 0.0f) * viewProj;
            return new Float2(clip.X / clip.W, clip.Y / clip.W);
        }

        Float3 ray = Normalized(new Float3(0.2f, 0.1f, -1.0f));
        Float2 still = NdcOf(sky, ray);
        ViewCamera turned = camera;
        turned.View = Float4x4.LookAtRH(eye, new Float3(0.3f, 2, 0), new Float3(0, 1, 0));
        Float2 moved = NdcOf(SkyProjection.SkyViewProjection(turned), ray);
        Assert.True(Abs(moved.X - still.X) > 0.01f);
        // The Beef wrote `moved.X == moved.X`, relying on NaN not equalling itself; C# names the
        // same check, and the compiler rejects the self comparison outright.
        Assert.True(float.IsFinite(moved.X));
    }

    /// A view drawn from behind its eye reaches as far past the eye: the cascades start at the draw
    /// eye, so an orthographic editor view pulled back 40 m must reach 40 m further from there, or
    /// its shadows would end 40 m short of where they did.
    [Fact]
    public void AViewDrawnFromBehindItsEyeReachesAsFarPastTheEye()
    {
        ViewCamera camera = new ViewCamera
        {
            FarZ = 1000.0f,
        };
        Assert.True(Abs(ShadowMath.ShadowReach(camera, 120.0f) - 120.0f) < 1e-3f);
        Assert.True(Abs(ShadowMath.ShadowReach(camera, 0.0f) - 1.0f) < 1e-3f, "at least a metre");
        camera.PullBack = 40.0f;
        camera.FarZ = 1040.0f;
        Assert.True(Abs(ShadowMath.ShadowReach(camera, 120.0f) - 160.0f) < 1e-3f);
        Assert.True(Abs(ShadowMath.ShadowReach(camera, 5000.0f) - 1040.0f) < 1e-3f,
            "never past the far plane");
    }

    /// A caster counts when its shadow can fall on what the view receives: the view's frustum cut
    /// at the shadow distance.
    [Fact]
    public void ACasterCountsWhenItsShadowCanFallOnWhatTheViewReceives()
    {
        // A camera at the origin looking down -Z (60 degrees, near 0.1, far 100), shadows to 50 m,
        // the sun straight down and carried 30 m.
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0, 0), new Float3(0, 0, -1),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
        };
        BoundingFrustum receivers = ShadowMath.ShadowReceiverFrustum(camera, 50.0f);
        Float3 down = new Float3(0, -1, 0);
        const float Reach = 30.0f;

        Assert.True(ShadowMath.CasterShadowReachesView(receivers, down, Reach,
            new Float4(0, 0, -10, 1)), "in view");

        // Above the view, out of it, but its shadow falls through it.
        Assert.True(ShadowMath.CasterShadowReachesView(receivers, down, Reach,
            new Float4(0, 20, -10, 1)), "above, shadowing it");

        // Higher than the light carries a shadow.
        Assert.False(ShadowMath.CasterShadowReachesView(receivers, down, Reach,
            new Float4(0, 40, -10, 1)), "beyond the reach");

        // Just within reach once its diameter counts: the shadow pass clamps a caster's depth, so
        // the part sticking out toward the light still casts.
        Assert.True(ShadowMath.CasterShadowReachesView(receivers, down, Reach,
            new Float4(0, 37, -10, 1)), "its diameter counts");

        // Behind the camera, its shadow falling straight down behind it too.
        Assert.False(ShadowMath.CasterShadowReachesView(receivers, down, Reach,
            new Float4(0, 0, 20, 1)), "behind");

        // In front but past the shadow distance (inside the camera's far plane).
        Assert.False(ShadowMath.CasterShadowReachesView(receivers, down, Reach,
            new Float4(0, 0, -80, 1)), "past the cut");

        // Its radius counts: just beyond the cut, but large enough to reach back into it.
        Assert.True(ShadowMath.CasterShadowReachesView(receivers, down, Reach,
            new Float4(0, 0, -55, 6)), "its radius counts");

        // The view turned to the sky from 2 m up: the forest below shadows nothing it sees.
        ViewCamera sky = camera;
        sky.View = Float4x4.LookAtRH(new Float3(0, 2, 0), new Float3(0, 3, 0),
            new Float3(0, 0, -1));
        BoundingFrustum skyward = ShadowMath.ShadowReceiverFrustum(sky, 50.0f);
        for (float x = -40.0f; x <= 40.0f; x += 10.0f)
        {
            for (float z = -40.0f; z <= 40.0f; z += 10.0f)
            {
                Assert.False(ShadowMath.CasterShadowReachesView(skyward, down, Reach,
                    new Float4(x, 0.5f, z, 1.0f)), "below a skyward view");
            }
        }

        // A caster up in the view (a branch overhead) still casts.
        Assert.True(ShadowMath.CasterShadowReachesView(skyward, down, Reach,
            new Float4(0, 10, 0, 1)), "overhead");
    }

    /// CasterReach is the deepest cascade's depth: as far as any shadow is carried.
    [Fact]
    public void TheCasterReachIsTheDeepestCascadesDepth()
    {
        ViewCamera camera = Looking(new Float3(0, 2, 0), new Float3(0, 2, -1),
            new Float3(0, 1, 0), 16.0f / 9.0f);
        const uint Resolution = 1024;
        ShadowCascades cascades = ShadowMath.ComputeCascades(camera,
            Normalized(new Float3(0.3f, -1.0f, 0.2f)), 200.0f, Resolution);

        // Each cascade's box is six radii deep along the light, its radius half its width.
        float deepest = 0.0f;
        for (int c = 0; c < ShadowCascades.Count; c++)
        {
            deepest = Max(deepest, cascades.TexelWorldSize[c] * Resolution * 0.5f * 6.0f);
        }

        Assert.True(cascades.CasterReach > 0.0f);
        Assert.True(Near(cascades.CasterReach, deepest, 0.01f));
    }

    /// Fitted to the scene, a cascade shrinks to what of its slice holds anything; one past the
    /// scene draws nothing.
    [Fact]
    public void AFittedCascadeShrinksToWhatOfItsSliceHoldsAnything()
    {
        // A view 2 m up looking down -Z over a scene 30 m tall that ends partway along it.
        ViewCamera camera = Looking(new Float3(0, 2, 0), new Float3(0, 2, -1),
            new Float3(0, 1, 0), 1.0f);
        Float3 light = Normalized(new Float3(0.3f, -1.0f, 0.2f));
        const uint Resolution = 1024;
        ShadowCascades slices =
            ShadowMath.ComputeCascades(camera, light, 200.0f, Resolution);

        // The scene ends just before the last cascade's slice begins.
        AABB scene = new AABB(new Float3(-50.0f, -13.0f, -(slices.SplitFar[2] - 1.0f)),
            new Float3(50.0f, 17.0f, 10.0f));
        ShadowCascades fitted =
            ShadowMath.ComputeCascades(camera, light, 200.0f, Resolution, 0.5f, scene);

        // The near cascade's slice lies wholly in the scene: unchanged.
        Assert.True(fitted.HasReceivers[0]);
        Assert.True(Near(fitted.TexelWorldSize[0], slices.TexelWorldSize[0], 0.0001f));

        // The last slice is past the scene: nothing to shadow there.
        Assert.False(fitted.HasReceivers[3]);

        // The third slice spans far more height than the scene's 30 m: it shrinks to the overlap,
        // its texels finer, and still holds what of the scene is in it.
        Assert.True(fitted.HasReceivers[2]);
        Assert.True(fitted.TexelWorldSize[2] < slices.TexelWorldSize[2]);
        float mid = (slices.SplitFar[1] + slices.SplitFar[2]) * 0.5f;
        BoundingFrustum fittedBox = new BoundingFrustum(fitted.ViewProjection[2]);
        ReadOnlySpan<Float3> inScene =
        [
            new Float3(0, 0, -mid), new Float3(-10, 15, -mid), new Float3(10, -12, -mid),
        ];
        foreach (Float3 p in inScene)
        {
            Assert.NotEqual(ContainmentType.Disjoint, fittedBox.Contains(p));
        }

        // A fitted box reaches no deeper than the slice's would.
        Assert.True(fitted.CasterReach > 0.0f);
        Assert.True(fitted.CasterReach <= slices.CasterReach + 0.001f);

        // No bounds (a scene that draws nothing) fits nothing: the boxes stay the slices'.
        ShadowCascades none =
            ShadowMath.ComputeCascades(camera, light, 200.0f, Resolution, 0.5f, AABB.Empty());
        for (int c = 0; c < ShadowCascades.Count; c++)
        {
            Assert.True(none.HasReceivers[c]);
            Assert.True(Near(none.TexelWorldSize[c], slices.TexelWorldSize[c], 0.0001f));
        }
    }

    /// A cascade shades its slice and the blend band before it, where SampleCSM blends into it.
    [Fact]
    public void ACascadeShadesItsSliceAndTheBlendBandBeforeIt()
    {
        ShadowCascades cascades = new ShadowCascades();
        cascades.SplitFar[0] = 10.0f;
        cascades.SplitFar[1] = 30.0f;
        cascades.SplitFar[2] = 60.0f;
        cascades.SplitFar[3] = 100.0f;
        ShadowMath.CascadeReceiverDepths(cascades, 0.1f, 0, out float nearDepth,
            out float farDepth);
        Assert.True(Near(nearDepth, 0.1f, 0.0001f),
            "the first starts at the view's near plane");
        Assert.True(Near(farDepth, 10.0f, 0.0001f));
        ShadowMath.CascadeReceiverDepths(cascades, 0.1f, 1, out nearDepth, out farDepth);
        Assert.True(Near(nearDepth, 10.0f - (10.0f * ShadowMath.CascadeBlendBand), 0.0001f));
        Assert.True(Near(farDepth, 30.0f, 0.0001f));
        ShadowMath.CascadeReceiverDepths(cascades, 0.1f, 3, out nearDepth, out farDepth);
        Assert.True(Near(nearDepth, 60.0f - (30.0f * ShadowMath.CascadeBlendBand), 0.0001f));
        Assert.True(Near(farDepth, 100.0f, 0.0001f));

        // A slice of the view: a point between its depths is inside, one nearer or further is not.
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0, 0), new Float3(0, 0, -1),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 250.0f),
        };
        BoundingFrustum slice = ShadowMath.ShadowSliceFrustum(camera, 30.0f, 60.0f);
        Assert.NotEqual(ContainmentType.Disjoint, slice.Contains(new Float3(0, 0, -45)));
        Assert.Equal(ContainmentType.Disjoint, slice.Contains(new Float3(0, 0, -20)));
        Assert.Equal(ContainmentType.Disjoint, slice.Contains(new Float3(0, 0, -70)));
    }

    /// A shadow runs along the light no further than the scene's bounds.
    [Fact]
    public void AShadowRunsAlongTheLightNoFurtherThanTheScenesBounds()
    {
        // A forest 200 m across, from the ground (0) to the treetops (20 m).
        AABB scene = new AABB(new Float3(-100.0f, 0.0f, -100.0f),
            new Float3(100.0f, 20.0f, 100.0f));

        // What the cascades alone would allow.
        const float Reach = 480.0f;

        // Straight down from 10 m up (radius 1): to the ground, and its own radius past it.
        Assert.True(Near(ShadowMath.ShadowSweepLength(new Float4(0, 10, 0, 1),
            new Float3(0, -1, 0), Reach, scene), 11.0f, 0.001f));

        // Sideways from the middle: to the far side of the scene, not the cascades' whole reach.
        Assert.True(Near(ShadowMath.ShadowSweepLength(new Float4(0, 10, 0, 1),
            new Float3(1, 0, 0), Reach, scene), 101.0f, 0.001f));

        // A low sun: whichever bound the sweep meets first.
        Float3 low = Normalized(new Float3(1.0f, -0.5f, 0.0f));
        float expected = 11.0f / 0.5f * Length(new Float3(1.0f, -0.5f, 0.0f));
        Assert.True(Near(ShadowMath.ShadowSweepLength(new Float4(0, 10, 0, 1), low, Reach, scene),
            expected, expected * 0.001f));

        // Already past the scene along the light: nothing left for its shadow to land on.
        Assert.True(Near(ShadowMath.ShadowSweepLength(new Float4(0, -50, 0, 1),
            new Float3(0, -1, 0), Reach, scene), 0.0f, 0.0001f));

        // A scene with no bounds leaves the cascades' reach.
        Assert.True(Near(ShadowMath.ShadowSweepLength(new Float4(0, 10, 0, 1),
            new Float3(0, -1, 0), Reach, AABB.Empty()), Reach, 0.0001f));
    }

    private static void AssertTile(uint x, uint y, uint width, uint height, AtlasTile tile)
    {
        Assert.Equal(x, tile.X);
        Assert.Equal(y, tile.Y);
        Assert.Equal(width, tile.Width);
        Assert.Equal(height, tile.Height);
    }
}
