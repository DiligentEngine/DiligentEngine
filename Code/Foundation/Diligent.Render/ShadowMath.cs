using System;
using Diligent.Core;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// Fitting shadow maps: the cascades for a directional light, and the atlas entries for the local
/// ones.
///
/// Pure maths, so all of it is testable without a device.
public static class ShadowMath
{
    /// The share of a cascade's depth range, at its far end, over which the shader blends toward
    /// the next cascade: a receiver there samples both. Matches SampleCSM in lighting.hlsli.
    public const float CascadeBlendBand = 0.15f;

    /// How far a view's directional shadows reach from its draw eye: the scene's `distance` past
    /// the eye (at least a metre), clamped to the camera's far plane. A view drawn from behind its
    /// eye (ViewCamera.PullBack) reaches that much further, so its shadows cover the same ground.
    public static float ShadowReach(ViewCamera camera, float distance) =>
        System.Math.Min(camera.FarZ, System.Math.Max(distance, 1.0f) + camera.PullBack);

    /// Unprojects a clip space corner back into the world.
    public static Float3 UnprojectNDC(Float4x4 inverseViewProj, float ndcX, float ndcY, float ndcZ)
    {
        Float4 clip = new Float4(ndcX, ndcY, ndcZ, 1.0f) * inverseViewProj;
        float inverseW = (Abs(clip.W) > 1e-6f) ? (1.0f / clip.W) : 1.0f;
        return new Float3(clip.X * inverseW, clip.Y * inverseW, clip.Z * inverseW);
    }

    /// Fits the cascades to a camera's frustum.
    ///
    /// The splits blend a logarithmic distribution with a uniform one, which is what keeps the near
    /// cascade tight without leaving the far one starved. Each cascade is fitted to the BOUNDING
    /// SPHERE of its slice rather than to the slice's box: a sphere is invariant under rotation, so
    /// turning the camera does not resize the cascade and make the shadows swim.
    ///
    /// Two snaps hold the rest of the shimmer down. The radius snaps to a fraction, so it steps
    /// rather than creeping; and the whole cascade snaps to WHOLE TEXELS in light clip space, so
    /// its texels advance in integer steps as the camera moves rather than sliding under the
    /// geometry and crawling along every edge.
    ///
    /// `lambda` blends the splits: nought is uniform and one logarithmic, more of the map near the
    /// camera; halfway is the practical split.
    ///
    /// `receivers` is a nullable value where the Beef took an `AABB*`: the pointer was only ever a
    /// way to say "no bounds", which is what null says here.
    public static ShadowCascades ComputeCascades(ViewCamera camera, Float3 lightDir,
        float shadowDistance, uint resolution, float lambda = 0.5f, AABB? receivers = null)
    {
        ShadowCascades cascades = new ShadowCascades
        {
            Valid = true,
        };

        const int CascadeCount = ShadowCascades.Count;

        // The camera's own near plane, read from its projection.
        float nearZ = camera.NearPlane;
        float farZ = Max(nearZ + 1.0f, shadowDistance);

        // The frustum corners below span the CAMERA's whole depth range, so a split depth has to
        // become a fraction of that rather than of the shorter shadow range.
        float cameraFar = Max(farZ, camera.FarPlane);

        // The log split needs a near plane in front of the eye.
        float logNear = Max(nearZ, 0.01f);

        Span<float> splits = stackalloc float[CascadeCount + 1];
        splits[0] = nearZ;
        for (int i = 1; i <= CascadeCount; i++)
        {
            float fraction = i / (float)CascadeCount;
            float logarithmic = logNear * Pow(farZ / logNear, fraction);
            float uniform = nearZ + ((farZ - nearZ) * fraction);
            splits[i] = (lambda * logarithmic) + ((1.0f - lambda) * uniform);
        }

        Float4x4 inverseViewProj = Inverse(camera.ViewProjection);
        Span<Float3> nearCorners = stackalloc Float3[4];
        Span<Float3> farCorners = stackalloc Float3[4];
        ReadOnlySpan<float> xs = [-1.0f, 1.0f, 1.0f, -1.0f];
        ReadOnlySpan<float> ys = [-1.0f, -1.0f, 1.0f, 1.0f];
        for (int i = 0; i < 4; i++)
        {
            nearCorners[i] =
                UnprojectNDC(inverseViewProj, xs[i], ys[i], Projection.NdcDepthNear);
            farCorners[i] = UnprojectNDC(inverseViewProj, xs[i], ys[i], Projection.NdcDepthFar);
        }

        Float3 direction = Normalized(lightDir);

        // Straight down or straight up leaves no sideways up vector to look with.
        Float3 up = (Abs(direction.Y) > 0.95f)
            ? new Float3(0.0f, 0.0f, 1.0f) : new Float3(0.0f, 1.0f, 0.0f);

        Span<Float3> corners = stackalloc Float3[8];
        for (int c = 0; c < CascadeCount; c++)
        {
            float fromNear = (splits[c] - nearZ) / (cameraFar - nearZ);
            float toFar = (splits[c + 1] - nearZ) / (cameraFar - nearZ);

            for (int i = 0; i < 4; i++)
            {
                Float3 edge = farCorners[i] - nearCorners[i];
                corners[i] = nearCorners[i] + (edge * fromNear);
                corners[i + 4] = nearCorners[i] + (edge * toFar);
            }

            Float3 center = new Float3(0.0f, 0.0f, 0.0f);
            for (int i = 0; i < 8; i++)
            {
                center += corners[i];
            }

            center *= 1.0f / 8.0f;

            float radius = 0.0f;
            for (int i = 0; i < 8; i++)
            {
                radius = Max(radius, Length(corners[i] - center));
            }

            // How far toward the light the box reaches past its centre: the slice's own three
            // radii.
            float towardLight = (Ceil(radius * 16.0f) / 16.0f) * 3.0f;

            if (receivers.HasValue && receivers.Value.IsValid())
            {
                AABB bounds = receivers.Value;
                AABB slice = AABB.Empty();
                for (int i = 0; i < 8; i++)
                {
                    slice.Expand(corners[i]);
                }

                AABB overlap = new AABB(Max(slice.Min, bounds.Min), Min(slice.Max, bounds.Max));
                if (!overlap.IsValid())
                {
                    // Nothing here to shadow: keep the slice's box.
                    cascades.HasReceivers[c] = false;
                }
                else
                {
                    // In eighths of the slice's radius, which depends only on the projection, so
                    // the box does not swim as the camera turns.
                    float step = radius / 8.0f;
                    float fitted = Ceil(Length(overlap.Extents()) / step) * step;
                    if (fitted < radius)
                    {
                        radius = fitted;
                        center = overlap.Center();
                    }
                }
            }

            // Snapped, so the cascade's size steps rather than creeping frame to frame.
            radius = Ceil(radius * 16.0f) / 16.0f;

            cascades.TexelWorldSize[c] = (radius * 2.0f) / resolution;
            cascades.SplitFar[c] = splits[c + 1];

            // A fitted box keeps the slice's reach toward the light, so every caster the slice's
            // box would have drawn still lands in it, and its depth never grows.
            float depth = towardLight + (radius * 3.0f);

            // A caster in the box shadows a receiver in it no further along the light than this.
            cascades.CasterReach = Max(cascades.CasterReach, depth);
            Float3 eye = center - (direction * towardLight);
            Float4x4 view = Float4x4.LookAtRH(eye, center, up);
            Float4x4 projection =
                Float4x4.OrthographicRH(radius * 2.0f, radius * 2.0f, 0.0f, depth);
            Float4x4 viewProj = view * projection;

            // The texel snap: shift the cascade so the world origin lands on a whole texel.
            Float3 originClip = TransformPoint(new Float3(0.0f, 0.0f, 0.0f), viewProj);
            float half = resolution * 0.5f;
            float offsetX = (Floor((originClip.X * half) + 0.5f) - (originClip.X * half)) / half;
            float offsetY = (Floor((originClip.Y * half) + 0.5f) - (originClip.Y * half)) / half;
            viewProj.M[3][0] += offsetX;
            viewProj.M[3][1] += offsetY;

            cascades.ViewProjection[c] = viewProj;
        }

        return cascades;
    }

    /// The view depths cascade `c` of `cascades` shades, as SampleCSM picks it: its own slice, and
    /// the blend band at the far end of the slice before (a receiver there samples this one too).
    /// `cameraNear` is the view's near plane, where the first slice starts.
    public static void CascadeReceiverDepths(ShadowCascades cascades, float cameraNear, int c,
        out float outNear, out float outFar)
    {
        outFar = cascades.SplitFar[c];
        if (c == 0)
        {
            outNear = cameraNear;
            return;
        }

        float prevFar = cascades.SplitFar[c - 1];
        float prevNear = (c == 1) ? 0.0f : cascades.SplitFar[c - 2];
        outNear = Max(cameraNear, prevFar - ((prevFar - prevNear) * CascadeBlendBand));
    }

    /// The part of a view between two of its view depths (the depth the shader compares with the
    /// cascades' splits): its frustum with the near and far planes moved there, planes pointing
    /// outward, the depths kept to what the view sees. The cuts are taken along the view's own
    /// axis, between its projection's near and far planes, rather than from the planes themselves,
    /// which an endless projection does not have.
    public static BoundingFrustum ShadowSliceFrustum(ViewCamera camera, float nearDepth,
        float farDepth)
    {
        BoundingFrustum frustum = new BoundingFrustum(camera.ViewProjection);
        float nearZ = camera.NearPlane;
        float projectionFar = Max(camera.FarPlane, nearZ + 1e-3f);
        Float4x4 inverseViewProj = Inverse(camera.ViewProjection);
        Float3 nearCentre =
            UnprojectNDC(inverseViewProj, 0.0f, 0.0f, Projection.NdcDepthNear);
        Float3 farCentre = UnprojectNDC(inverseViewProj, 0.0f, 0.0f, Projection.NdcDepthFar);
        Float3 axis = Normalized(farCentre - nearCentre);

        Float3 At(float depth) => nearCentre + ((farCentre - nearCentre)
            * ((Clamp(depth, nearZ, projectionFar) - nearZ) / (projectionFar - nearZ)));

        frustum.Planes[1] = Plane.FromPointNormal(At(farDepth), axis);
        if (nearDepth > nearZ)
        {
            frustum.Planes[0] = Plane.FromPointNormal(At(Min(nearDepth, farDepth)), -axis);
        }

        return frustum;
    }

    /// What of a view receives its directional shadows: its frustum from the near plane to
    /// `shadowDistance`, the depth the cascades cover.
    public static BoundingFrustum ShadowReceiverFrustum(ViewCamera camera, float shadowDistance) =>
        ShadowSliceFrustum(camera, camera.NearPlane, shadowDistance);

    /// How far along the light a caster's shadow can still land on something: `reach` (the furthest
    /// a cascade carries a shadow), cut short where the sweep of its sphere (xyz centre, w radius)
    /// along `lightDir` (unit) leaves `receivers`, the bounds of everything the scene draws. Past
    /// them there is nothing for the shadow to fall on: a tree's shadow ends at the ground, not
    /// hundreds of metres beyond it. Invalid bounds (nothing drawn) leave `reach` as it is.
    public static float ShadowSweepLength(Float4 sphere, Float3 lightDir, float reach,
        AABB receivers)
    {
        if (!receivers.IsValid())
        {
            return reach;
        }

        float r = sphere.W;
        ReadOnlySpan<float> centre = [sphere.X, sphere.Y, sphere.Z];
        ReadOnlySpan<float> direction = [lightDir.X, lightDir.Y, lightDir.Z];
        ReadOnlySpan<float> lo =
            [receivers.Min.X - r, receivers.Min.Y - r, receivers.Min.Z - r];
        ReadOnlySpan<float> hi =
            [receivers.Max.X + r, receivers.Max.Y + r, receivers.Max.Z + r];
        float exit = reach;
        for (int a = 0; a < 3; a++)
        {
            if (direction[a] > 1e-6f)
            {
                exit = Min(exit, (hi[a] - centre[a]) / direction[a]);
            }
            else if (direction[a] < -1e-6f)
            {
                exit = Min(exit, (lo[a] - centre[a]) / direction[a]);
            }
        }

        return Clamp(exit, 0.0f, reach);
    }

    /// Whether a directional light's caster can shadow what the view receives shadows on. A shadow
    /// falls from its caster along the light. A cascade draws a caster whose sphere touches its
    /// box, and the shadow pass clamps depth, so the part of it that sticks out toward the light
    /// (up to its diameter) still casts: its shadow lands at most `reach`
    /// (ShadowCascades.CasterReach) plus that diameter from its centre. The caster matters only
    /// when its bounding sphere (xyz centre, w radius), swept that far along `lightDir` (unit, the
    /// direction light travels), touches `receivers`. Conservative: a caster it rejects writes no
    /// shadow the view samples. A caster beside or behind the view whose shadow falls away from it,
    /// or every caster of a view turned to the sky, is rejected.
    public static bool CasterShadowReachesView(BoundingFrustum receivers, Float3 lightDir,
        float reach, Float4 sphere)
    {
        Float3 centre = new Float3(sphere.X, sphere.Y, sphere.Z);
        float sweep = reach + (2.0f * sphere.W);
        for (int i = 0; i < BoundingFrustum.PlaneCount; i++)
        {
            Plane plane = receivers.Planes[i];

            // The capsule is outside the plane when both its ends are further out than its radius.
            float start = Dot(plane.Normal, centre) + plane.D;
            float end = start + (Dot(plane.Normal, lightDir) * sweep);
            if (Min(start, end) > sphere.W)
            {
                return false;
            }
        }

        return true;
    }

    /// Whether a cached (static) atlas tile must be redrawn for a moving caster (a figure, a door)
    /// touching its light's volume: one there now, or one there last frame, which has just left and
    /// whose shadow the cache still holds.
    public static bool MovingCasterTouchesTile(Float3 tileCenter, float tileRadius,
        ReadOnlySpan<BoundingSphere> now, ReadOnlySpan<BoundingSphere> before)
    {
        foreach (BoundingSphere sphere in now)
        {
            if (Length(sphere.Center - tileCenter) <= (tileRadius + sphere.Radius))
            {
                return true;
            }
        }

        foreach (BoundingSphere sphere in before)
        {
            if (Length(sphere.Center - tileCenter) <= (tileRadius + sphere.Radius))
            {
                return true;
            }
        }

        return false;
    }

    /// Which part of the atlas a tile occupies.
    public static AtlasTile AtlasTileRect(uint tileIndex, uint atlasResolution,
        uint tileResolution)
    {
        uint columns = Columns(atlasResolution, tileResolution);
        return new AtlasTile((tileIndex % columns) * tileResolution,
            (tileIndex / columns) * tileResolution, tileResolution, tileResolution);
    }

    /// Finishes a local shadow entry from a light's view, its cone and its assigned tile.
    ///
    /// The near plane is scaled TO THE RANGE rather than fixed: a tiny near plane wrecks the depth
    /// precision, so everything past a few units crams into the last thousandth of the depth
    /// buffer, the separation between occluder and receiver falls under the bias, and nothing casts
    /// a shadow at all.
    public static GpuLocalShadow MakeLocalShadow(Float4x4 view, float range, float fov,
        uint tileIndex, uint atlasResolution, uint tileResolution)
    {
        GpuLocalShadow shadow = new GpuLocalShadow();

        float farZ = Max(0.2f, range);
        float nearZ = Max(0.2f, farZ * 0.05f);
        shadow.ViewProjection = view * Float4x4.PerspectiveFovRH(fov, 1.0f, nearZ, farZ);

        uint columns = Columns(atlasResolution, tileResolution);
        float scale = tileResolution / (float)atlasResolution;
        shadow.AtlasScaleBias = new Float4(scale, scale, (tileIndex % columns) * scale,
            (tileIndex / columns) * scale);

        // One tile texel at distance one from the light spans 2 tan(fov / 2) / tileResolution world
        // units.
        shadow.NormalBiasPerDistance = (tileResolution > 0)
            ? (2.0f * Tan(fov * 0.5f) / tileResolution) : 0.0f;
        return shadow;
    }

    /// The caster light's own biases on a built entry: the texel to world scale MakeLocalShadow put
    /// in NormalBiasPerDistance, times the light's texels.
    public static GpuLocalShadow WithLightBiases(GpuLocalShadow shadow, LocalShadowCaster caster)
    {
        GpuLocalShadow result = shadow;
        result.NormalBiasPerDistance *= caster.NormalBias;
        result.DepthBias = caster.DepthBias;
        return result;
    }

    /// A spot light's entry: one perspective view looking down its cone.
    public static GpuLocalShadow BuildSpotShadow(LocalShadowCaster caster, uint tileIndex,
        uint atlasResolution, uint tileResolution)
    {
        Float3 direction = Normalized(caster.DirectionWS);
        Float3 up = (Abs(direction.Y) > 0.95f)
            ? new Float3(0.0f, 0.0f, 1.0f) : new Float3(0.0f, 1.0f, 0.0f);

        // The cone is padded a touch, and kept under half a turn.
        float fov = Min((caster.OuterAngle * 2.0f) + 0.05f, 3.0f);

        Float4x4 view = Float4x4.LookAtRH(caster.PositionWS, caster.PositionWS + direction, up);
        return WithLightBiases(
            MakeLocalShadow(view, caster.Range, fov, tileIndex, atlasResolution, tileResolution),
            caster);
    }

    /// One cube face of a point light's shadow.
    ///
    /// The field of view is deliberately WIDER than a right angle. The shader picks a face by the
    /// dominant axis of the direction to the fragment, so a fragment exactly on the boundary lands
    /// at the tile's very edge, where the filter taps fall off it or into the neighbouring tile: a
    /// seam along every face boundary. The padding pulls those fragments inward.
    public static GpuLocalShadow BuildPointShadowFace(LocalShadowCaster caster, uint face,
        uint tileIndex, uint atlasResolution, uint tileResolution)
    {
        ReadOnlySpan<Float3> faceDirections =
        [
            new Float3(1, 0, 0), new Float3(-1, 0, 0), new Float3(0, 1, 0),
            new Float3(0, -1, 0), new Float3(0, 0, 1), new Float3(0, 0, -1),
        ];
        uint index = (face < 6) ? face : 0;
        Float3 direction = faceDirections[(int)index];

        // The vertical faces cannot use an up axis of Y, since it is the axis they look along.
        Float3 up = (index == 2)
            ? new Float3(0, 0, -1)
            : ((index == 3) ? new Float3(0, 0, 1) : new Float3(0, 1, 0));
        Float4x4 view = Float4x4.LookAtRH(caster.PositionWS, caster.PositionWS + direction, up);

        return WithLightBiases(
            MakeLocalShadow(view, caster.Range, 1.745f, tileIndex, atlasResolution,
                tileResolution),
            caster);
    }

    private static uint Columns(uint atlasResolution, uint tileResolution)
    {
        uint perRow = (tileResolution > 0) ? (atlasResolution / tileResolution) : 1;
        return (perRow > 0) ? perRow : 1;
    }
}
