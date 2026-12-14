using Diligent.Core;
using Diligent.Render;

namespace Diligent.Engine.GUI;

/// The GUI's arithmetic in the world, kept PURE so each piece is measured on its own: a world
/// panel's texture size, a ray from a pointer and where it crosses a panel, and where a billboard
/// shows in a view.
public static class GuiWorldMath
{
    /// A world panel's texture in pixels: its extent at its density, within 16 and 2044 on each
    /// axis: with the two pixel edge the subsystem pads each side with, never past 2048.
    public static Float2 WorldPanelPixels(GuiWorldPanelComponent panel)
    {
        float density = Math.Max(panel.PixelsPerMeter, 1.0f);
        int width = Math.Clamp((int)((panel.SizeMeters.X * density) + 0.5f), 16, 2044);
        int height = Math.Clamp((int)((panel.SizeMeters.Y * density) + 0.5f), 16, 2044);
        return new Float2(width, height);
    }

    /// The world ray under `pointer` (pixels) on a view of `viewSize` through an UNJITTERED
    /// camera, from the near plane, between the engine's NDC depths.
    public static void GuiPointerRay(ViewCamera camera, Float2 pointer, Float2 viewSize,
        out Float3 origin, out Float3 direction)
    {
        Float4x4 inverse = Math.Inverse(camera.ViewProjection);
        float ndcX = ((pointer.X / viewSize.X) * 2.0f) - 1.0f;
        float ndcY = 1.0f - ((pointer.Y / viewSize.Y) * 2.0f);

        origin = Unproject(inverse, ndcX, ndcY, Projection.NdcDepthNear);
        Float3 far = Unproject(inverse, ndcX, ndcY, Projection.NdcDepthFar);
        direction = Math.Normalized(far - origin);
    }

    /// The ray against a panel of `sizeMeters` in the plane of `panelWorld`, which its world right
    /// and up span. EITHER face is hit: a panel read from behind is still a panel.
    public static GuiPanelHit RayHitGuiPanel(Float3 origin, Float3 direction, Float4x4 panelWorld,
        Float2 sizeMeters)
    {
        GuiPanelHit result = new GuiPanelHit();
        Float3 centre = new Float3(panelWorld[3, 0], panelWorld[3, 1], panelWorld[3, 2]);
        Float3 right = Math.Normalized(new Float3(panelWorld[0, 0], panelWorld[0, 1], panelWorld[0, 2]));
        Float3 up = Math.Normalized(new Float3(panelWorld[1, 0], panelWorld[1, 1], panelWorld[1, 2]));
        Float3 normal = Math.Cross(right, up);

        float facing = Math.Dot(direction, normal);

        // Along the plane, so it never meets it.
        if (Math.Abs(facing) < 1.0e-6f)
        {
            return result;
        }

        float t = Math.Dot(centre - origin, normal) / facing;

        // Behind the pointer.
        if (t <= 0.0f)
        {
            return result;
        }

        Float3 local = (origin + (direction * t)) - centre;
        float x = Math.Dot(local, right);
        float y = Math.Dot(local, up);
        if ((Math.Abs(x) > (sizeMeters.X * 0.5f)) || (Math.Abs(y) > (sizeMeters.Y * 0.5f)))
        {
            return result;
        }

        result.Hit = true;
        result.Distance = t;
        result.Uv = new Float2((x / sizeMeters.X) + 0.5f, 0.5f - (y / sizeMeters.Y));
        return result;
    }

    /// `billboard` on an entity at `entityWorld`, seen through an UNJITTERED `viewProjection` from
    /// `cameraPosition`, in a view of `viewport` pixels.
    public static GuiBillboardPlacement PlaceBillboard(GuiBillboardComponent billboard,
        Float4x4 entityWorld, Float4x4 viewProjection, Float3 cameraPosition, Float2 viewport)
    {
        GuiBillboardPlacement placement = new GuiBillboardPlacement();
        Float3 point;
        if (billboard.Orientation == GuiBillboardOrientation.Cylindrical)
        {
            // A fixed lift in world space above the entity's origin, however it turns.
            Float3 anchor = Math.TransformPoint(new Float3(0.0f, 0.0f, 0.0f), entityWorld);
            point = anchor + billboard.Offset;
        }
        else
        {
            // The entity's own space, so the offset turns with it.
            point = Math.TransformPoint(billboard.Offset, entityWorld);
        }

        Float4 clip = new Float4(point.X, point.Y, point.Z, 1.0f) * viewProjection;

        // Behind the camera.
        if (clip.W <= 0.0f)
        {
            return placement;
        }

        placement.Shown = true;
        placement.Anchor = new Float2((((clip.X / clip.W) * 0.5f) + 0.5f) * viewport.X,
            (0.5f - ((clip.Y / clip.W) * 0.5f)) * viewport.Y);
        if (billboard.ScaleMode == GuiBillboardScale.Distance)
        {
            float distance = Math.Max(Math.Length(point - cameraPosition), 0.001f);
            placement.Scale = Math.Clamp(billboard.ReferenceDistance / distance, billboard.MinScale,
                billboard.MaxScale);
        }

        // As a canvas fits its reference resolution into the view (the smaller of the two ratios).
        Float2 reference = billboard.ReferenceResolution;
        if ((billboard.ScalerMode == GuiScalerMode.ReferenceResolution) && (reference.X > 0.0f)
            && (reference.Y > 0.0f) && (viewport.X > 0.0f) && (viewport.Y > 0.0f))
        {
            placement.Scale *= Math.Min(viewport.X / reference.X, viewport.Y / reference.Y);
        }

        return placement;
    }

    private static Float3 Unproject(Float4x4 inverse, float ndcX, float ndcY, float z)
    {
        // Row vectors, so the point goes on the left.
        Float4 clip = new Float4(ndcX, ndcY, z, 1.0f) * inverse;
        float w = (clip.W != 0.0f) ? clip.W : 1.0f;
        return new Float3(clip.X / w, clip.Y / w, clip.Z / w);
    }
}
