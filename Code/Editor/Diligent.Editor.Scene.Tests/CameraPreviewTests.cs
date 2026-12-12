using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene.Tests;

public class CameraPreviewTests
{
    [Fact]
    public void BuildOverrideMapsAComponentAndWorldToACameraOverride()
    {
        CameraComponent cam = new CameraComponent
        {
            FovYRadians = 1.0f,
            Aspect = 4.0f / 3.0f,
            NearZ = 0.5f,
            FarZ = 250.0f,
            ClearColor = new Color(0.1f, 0.2f, 0.3f, 1.0f),
        };

        Float4x4 world = Float4x4.Translation(new Float3(10.0f, 5.0f, 3.0f));
        CameraOverride ov = CameraPreview.BuildOverride(cam, world);

        Assert.True(MatNear(ov.Camera.View, Inverse(world)));
        Assert.True(MatNear(ov.Camera.Projection,
            Float4x4.PerspectiveFovRH(1.0f, 4.0f / 3.0f, 0.5f, 250.0f)));
        Assert.True(System.Math.Abs(ov.Camera.Position.X - 10.0f) < 1e-4f);
        Assert.True(System.Math.Abs(ov.Camera.Position.Y - 5.0f) < 1e-4f);
        Assert.True(System.Math.Abs(ov.Camera.Position.Z - 3.0f) < 1e-4f);
        Assert.Equal(250.0f, ov.Camera.FarZ);

        // The clear colour (authored sRGB) decoded to linear, as the runtime extraction does.
        Assert.True(System.Math.Abs(ov.ClearColor.R - SrgbToLinear(0.1f)) < 1e-5f);
        Assert.True(System.Math.Abs(ov.ClearColor.B - SrgbToLinear(0.3f)) < 1e-5f);
        Assert.Equal(1.0f, ov.ClearColor.A);
    }

    [Fact]
    public void ResolveVisibilityAndPinLogic()
    {
        EntityHandle camEntity = new EntityHandle(1, 1);
        EntityHandle meshEntity = new EntityHandle(2, 1);
        EntityHandle none = EntityHandle.Invalid;

        // A camera selected, no pin: visible on the selection.
        CameraPreviewResolution r = CameraPreview.Resolve(camEntity, true, none, false);
        Assert.True(r.Visible);
        Assert.Equal(camEntity, r.Target);
        Assert.False(r.Unpin);

        // A non camera selected, no pin: hidden.
        r = CameraPreview.Resolve(meshEntity, false, none, false);
        Assert.False(r.Visible);
        Assert.False(r.Target.IsAssigned);
        Assert.False(r.Unpin);

        // Nothing selected, no pin: hidden.
        r = CameraPreview.Resolve(none, false, none, false);
        Assert.False(r.Visible);

        // A valid pin beats a different selection, and survives deselection.
        r = CameraPreview.Resolve(meshEntity, false, camEntity, true);
        Assert.True(r.Visible);
        Assert.Equal(camEntity, r.Target);
        Assert.False(r.Unpin);
        r = CameraPreview.Resolve(none, false, camEntity, true);
        Assert.True(r.Visible);
        Assert.Equal(camEntity, r.Target);

        // A stale pin with a non camera selection: hide and auto unpin.
        r = CameraPreview.Resolve(meshEntity, false, camEntity, false);
        Assert.False(r.Visible);
        Assert.True(r.Unpin);

        // A stale pin while a camera is selected: show the selection, clear the pin.
        r = CameraPreview.Resolve(camEntity, true, meshEntity, false);
        Assert.True(r.Visible);
        Assert.Equal(camEntity, r.Target);
        Assert.True(r.Unpin);
    }

    /// An orthographic camera previews orthographic, as the game draws it.
    [Fact]
    public void AnOrthographicCameraPreviewsOrthographicLikeTheGameDrawsIt()
    {
        CameraComponent cam = new CameraComponent
        {
            Aspect = 2.0f,
            Projection = CameraProjection.Orthographic,
            OrthoHeight = 12.0f,
        };

        CameraOverride ov = CameraPreview.BuildOverride(cam, Float4x4.Identity());
        Assert.True(MatNear(ov.Camera.Projection, cam.MakeProjection(2.0f)));
        Assert.True(MatNear(ov.Camera.Projection,
            Float4x4.OrthographicRH(24.0f, 12.0f, cam.NearZ, cam.FarZ)));
    }

    private static bool MatNear(Float4x4 a, Float4x4 b)
    {
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                if (System.Math.Abs(a.M[r][c] - b.M[r][c]) > 1e-4f)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
