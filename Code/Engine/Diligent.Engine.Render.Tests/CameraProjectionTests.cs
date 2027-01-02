namespace Diligent.Engine.Render.Tests;

using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

/// A camera's projection: perspective or orthographic, built in one place, extracted at the
/// view's aspect, stored with the scene, and read from a record written before it existed.
public sealed class CameraProjectionTests
{
    [Fact]
    public void MakeProjectionBuildsAPerspectiveOrAnOrthographicMatrix()
    {
        CameraComponent camera = new CameraComponent
        {
            FovYRadians = 1.2f,
            NearZ = 0.5f,
            FarZ = 300.0f,
            OrthoHeight = 40.0f,
        };

        Float4x4 perspective = camera.MakeProjection(2.0f);
        Assert.True(Same(perspective, Float4x4.PerspectiveFovRH(1.2f, 2.0f, 0.5f, 300.0f)));
        Assert.False(perspective.IsOrthographic);

        camera.Projection = CameraProjection.Orthographic;
        Float4x4 orthographic = camera.MakeProjection(2.0f);

        // The height is authored; the width follows the aspect.
        Assert.True(Same(orthographic, Float4x4.OrthographicRH(80.0f, 40.0f, 0.5f, 300.0f)));
        Assert.True(orthographic.IsOrthographic);
    }

    [Fact]
    public void AnOrthographicPrimaryCameraRendersOrthographicAtTheViewsAspect()
    {
        using Scene scene = new Scene("camera_ortho");
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();
        EntityHandle entity = scene.CreateEntity("top");
        ref CameraComponent camera = ref cameras.Add(entity);
        camera.Projection = CameraProjection.Orthographic;
        camera.OrthoHeight = 20.0f;
        scene.UpdateTransforms();

        ViewCamera view = new ViewCamera();
        Assert.True(RenderExtract.ExtractPrimaryCamera(scene, ref view, 1.5f));
        Assert.True(view.Projection.IsOrthographic);

        // The width is 20 x 1.5.
        Assert.True(IsNear(view.Projection.M[0][0], 2.0f / 30.0f));
        Assert.True(IsNear(view.Projection.M[1][1], 2.0f / 20.0f));
    }

    [Fact]
    public void TheProjectionModeAndTheHeightRoundTripWithTheScene()
    {
        using Scene source = new Scene("camera_written");
        CameraComponentManager sourceCameras = source.AddSystem<CameraComponentManager>();
        ref CameraComponent written = ref sourceCameras.Add(source.CreateEntity("map"));
        written.Projection = CameraProjection.Orthographic;
        written.OrthoHeight = 64.0f;

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, source);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        using Scene loaded = new Scene("camera_read");
        CameraComponentManager cameras = loaded.AddSystem<CameraComponentManager>();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            SceneSerializer.SerializeScene(reader, loaded);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(1u, cameras.ComponentCount);
        ref readonly CameraComponent read = ref cameras.Get(cameras.Owners[0]);
        Assert.Equal(CameraProjection.Orthographic, read.Projection);
        Assert.True(IsNear(read.OrthoHeight, 64.0f));
    }

    /// A record written before the projection existed (version 1, the six lens fields) reads as
    /// the perspective camera it was, the new fields at their defaults.
    [Fact]
    public void AVersionOneRecordReadsAsAPerspectiveCamera()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            float fov = 0.9f;
            float aspect = 1.5f;
            float nearZ = 0.2f;
            float farZ = 500.0f;
            Color clear = new Color(0.1f, 0.2f, 0.3f, 1.0f);
            bool primary = true;
            SerializeValue(writer, "fovYRadians", ref fov);
            SerializeValue(writer, "aspect", ref aspect);
            SerializeValue(writer, "nearZ", ref nearZ);
            SerializeValue(writer, "farZ", ref farZ);
            writer.Key("clearColor");
            Serialize(writer, ref clear);
            SerializeValue(writer, "primary", ref primary);
            uint written = 77;
            SerializeValue(writer, "trailing", ref written);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("camera"), 1)]);
        CameraComponent camera = new CameraComponent
        {
            // The reader must leave the defaults it was given.
            Projection = CameraProjection.Orthographic,
            OrthoHeight = 3.0f,
        };
        camera.Serialize(reader);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.True(IsNear(camera.FovYRadians, 0.9f) && IsNear(camera.FarZ, 500.0f));

        // A version one record carries no projection.
        Assert.Equal(CameraProjection.Orthographic, camera.Projection);
        Assert.True(IsNear(camera.OrthoHeight, 3.0f));

        // Nothing past the six fields was consumed.
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);
        Assert.Equal(77u, trailing);
    }

    /// A version 2 record (the lens fields, the projection and the height) reads its fields
    /// and stops before the target, which it did not have.
    [Fact]
    public void AVersionTwoRecordReadsItsProjectionAndNoTarget()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            CameraComponent camera = new CameraComponent
            {
                Projection = CameraProjection.Orthographic,
                OrthoHeight = 7.0f,
            };
            writer.PushVersionScope([new SerializedDataVersion(TypeId.Of("camera"), 2)]);

            // Written as the version 2 shape: everything up to the height.
            float fov = camera.FovYRadians;
            SerializeValue(writer, "fovYRadians", ref fov);
            SerializeValue(writer, "aspect", ref camera.Aspect);
            SerializeValue(writer, "nearZ", ref camera.NearZ);
            SerializeValue(writer, "farZ", ref camera.FarZ);
            writer.Key("clearColor");
            Serialize(writer, ref camera.ClearColor);
            SerializeValue(writer, "primary", ref camera.Primary);
            writer.Key("projection");
            SerializeEnum(writer, ref camera.Projection);
            SerializeValue(writer, "orthoHeight", ref camera.OrthoHeight);
            writer.PopVersionScope();
            uint written = 77;
            SerializeValue(writer, "trailing", ref written);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("camera"), 2)]);
        CameraComponent read = new CameraComponent();
        read.Serialize(reader);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.Equal(CameraProjection.Orthographic, read.Projection);
        Assert.True(IsNear(read.OrthoHeight, 7.0f));
        Assert.False(read.HasTarget);
        Assert.Equal(1u, read.TargetInterval);
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);
        Assert.Equal(77u, trailing);
    }

    /// The post tonemap blending round trips at the current version, and a version 3 record,
    /// which ends at the target interval, reads as linear blending and leaves what follows it.
    [Fact]
    public void ThePostTonemapBlendingRoundTripsAndAVersionThreeRecordBlendsLinear()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            CameraComponent camera = new CameraComponent
            {
                PostTonemapBlending = PostTonemapBlending.Encoded,
            };
            writer.PushVersionScope([new SerializedDataVersion(TypeId.Of("camera"), 4)]);
            camera.Serialize(writer);
            writer.PopVersionScope();

            // The version 3 shape: everything up to the target interval.
            writer.PushVersionScope([new SerializedDataVersion(TypeId.Of("camera"), 3)]);
            CameraComponent old = new CameraComponent { TargetInterval = 5 };
            float fov = old.FovYRadians;
            SerializeValue(writer, "fovYRadians", ref fov);
            SerializeValue(writer, "aspect", ref old.Aspect);
            SerializeValue(writer, "nearZ", ref old.NearZ);
            SerializeValue(writer, "farZ", ref old.FarZ);
            writer.Key("clearColor");
            Serialize(writer, ref old.ClearColor);
            SerializeValue(writer, "primary", ref old.Primary);
            writer.Key("projection");
            SerializeEnum(writer, ref old.Projection);
            SerializeValue(writer, "orthoHeight", ref old.OrthoHeight);
            SerializeValue(writer, "target", ref old.Target.Id);
            SerializeValue(writer, "targetInterval", ref old.TargetInterval);
            writer.PopVersionScope();
            uint written = 77;
            SerializeValue(writer, "trailing", ref written);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("camera"), 4)]);
        CameraComponent current = new CameraComponent();
        current.Serialize(reader);
        reader.PopVersionScope();
        Assert.Equal(PostTonemapBlending.Encoded, current.PostTonemapBlending);

        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("camera"), 3)]);
        CameraComponent read = new CameraComponent();
        read.Serialize(reader);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.Equal(5u, read.TargetInterval);
        Assert.Equal(PostTonemapBlending.Linear, read.PostTonemapBlending);
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);
        Assert.Equal(77u, trailing);
    }

    /// A view's camera blends encoded when it says so; a host's own camera (an editor page's)
    /// follows the scene's primary camera, and a scene with no camera blends linear.
    [Fact]
    public void AViewBlendsEncodedWhenItsCameraOrTheScenesPrimaryCameraSays()
    {
        using Scene scene = new Scene("blending");
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();
        Assert.False(RenderExtract.BlendsEncoded(scene, EntityHandle.Invalid, true));

        EntityHandle eye = scene.CreateEntity("eye");
        cameras.Add(eye).PostTonemapBlending = PostTonemapBlending.Encoded;
        Assert.True(RenderExtract.BlendsEncoded(scene, eye, false));
        Assert.True(RenderExtract.BlendsEncoded(scene, EntityHandle.Invalid, true));
        Assert.False(RenderExtract.BlendsEncoded(scene, EntityHandle.Invalid, false));

        cameras.Edit(eye).PostTonemapBlending = PostTonemapBlending.Linear;
        Assert.False(RenderExtract.BlendsEncoded(scene, eye, false));
    }

    /// Authored values that cannot be drawn are clamped: NearZ 0, FarZ below NearZ, a field of
    /// view of 0 or a zero aspect each made the projection divide by zero, and every pixel of
    /// the view NaN.
    [Fact]
    public void AuthoredCameraAndLightValuesThatCannotBeDrawnAreClamped()
    {
        CameraComponent camera = new CameraComponent
        {
            NearZ = 0.0f,
        };
        Assert.True(Finite(camera.MakeProjection(1.5f)));
        camera.NearZ = 5.0f;
        camera.FarZ = 1.0f;
        Assert.True(Finite(camera.MakeProjection(1.5f)));
        Assert.True(camera.ClipPlanes.FarZ > camera.ClipPlanes.NearZ);
        camera.FovYRadians = 0.0f;
        Assert.True(Finite(camera.MakeProjection(0.0f)));
        camera.Projection = CameraProjection.Orthographic;
        camera.NearZ = 2.0f;
        camera.FarZ = 2.0f;
        Assert.True(Finite(camera.MakeProjection(1.5f)));

        // A spot whose inner cone is wider than its outer one, with a negative range and
        // intensity.
        LightComponent spot = new LightComponent
        {
            Type = LightType.Spot,
            InnerAngle = 0.9f,
            OuterAngle = 0.3f,
            Range = -4.0f,
            Intensity = -2.0f,
        };
        GpuLight light = RenderExtract.MakeGpuLight(spot, Float4x4.Identity());
        Assert.True(light.InnerCos >= light.OuterCos);
        Assert.True(light.Range >= 0.0f);
        Assert.True(light.Intensity >= 0.0f);
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-4f;

    private static bool Same(Float4x4 a, Float4x4 b)
    {
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                if (!IsNear(a.M[r][c], b.M[r][c]))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool Finite(Float4x4 m)
    {
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                if (!float.IsFinite(m.M[r][c]))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
