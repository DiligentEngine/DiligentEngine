namespace Diligent.Engine.Render;

using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Textures.Resource;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

/// A camera's near and far planes as the renderer draws with them.
public struct CameraClipPlanes
{
    public float NearZ = 0.1f;
    public float FarZ = 1000.0f;

    public CameraClipPlanes()
    {
    }
}

/// A camera frustum on an entity.
///
/// These fields are the PROJECTION only: the view transform is the inverse of the entity's
/// world matrix, so moving the entity moves the camera and nothing here has to say so.
[SerializableComponent("camera", 4, 1)]
[Reflect]
[DisplayName("Camera")]
[Category("Rendering")]
[Description("Views the scene from the entity, in perspective or orthographic, onto the screen or a render texture.")]
public struct CameraComponent : ISerializable, IComponentResources
{
    /// A field of view inside (0, pi): 0 and pi have no finite tangent.
    private const float MinFov = 1.0e-3f;

    private const float MinNear = 1.0e-3f;
    private const float MinDepth = 1.0e-3f;

    /// The mode first: the inspector shows only the fields of the chosen projection.
    public CameraProjection Projection = CameraProjection.Perspective;

    /// Sixty degrees.
    [DisplayName("Field Of View")]
    [VisibleWhen("Projection=0")]
    [Description("Vertical field of view (radians)")]
    [Range(0.1f, 3.04f, 0.01f)]
    public float FovYRadians = 1.04719755f;

    public float Aspect = 16.0f / 9.0f;

    public float NearZ = 0.1f;

    public float FarZ = 1000.0f;

    /// The backdrop this view clears to, per camera. Cornflower is the sentinel.
    public Color ClearColor = new Color(0.392f, 0.584f, 0.929f, 1.0f);

    /// Marks the camera the renderer uses.
    public bool Primary = true;

    /// Orthographic: the world space height the view spans; the width follows the aspect.
    [Description("Orthographic: the world-space height the view spans")]
    [VisibleWhen("Projection=1")]
    public float OrthoHeight = 10.0f;

    /// A render texture to draw into instead of the screen, every TargetInterval frames; a
    /// camera with one is never the screen camera, Primary or not. A texture made at run time
    /// is assigned straight to the Ref and is never saved.
    [Description("A render texture to draw into instead of the screen")]
    public Ref<Texture> Target = new Ref<Texture>(Guid.Empty);

    [Description("Render the target every Nth frame (1 = every frame)")]
    [Range(1.0f, 60.0f, 1.0f)]
    public uint TargetInterval = 1;

    /// How what this camera draws after the tone map blends: in linear light, or on the stored
    /// (sRGB encoded) values, as a browser does. A render texture target blends linear.
    [DisplayName("Post Tonemap Blending")]
    [Description("How world interface, sprites and particles drawn after the tone map blend: in linear light, or on encoded values as a browser does")]
    public PostTonemapBlending PostTonemapBlending = PostTonemapBlending.Linear;

    public CameraComponent()
    {
    }

    public readonly bool HasTarget => (Target.Id != Guid.Empty) || (Target.Get != null);

    /// The clip planes as drawn: a perspective near plane in front of the eye, and a far plane
    /// past the near one. Authored values are not trusted (an inspector or a script can set NearZ 0
    /// or FarZ below NearZ), and either would make the projection divide by zero.
    public readonly CameraClipPlanes ClipPlanes
    {
        get
        {
            CameraClipPlanes planes = new CameraClipPlanes
            {
                NearZ = float.IsFinite(NearZ) ? NearZ : 0.1f,
            };
            if (Projection != CameraProjection.Orthographic)
            {
                planes.NearZ = Max(planes.NearZ, MinNear);
            }

            planes.FarZ = float.IsFinite(FarZ) ? FarZ : planes.NearZ + 1000.0f;
            planes.FarZ = Max(planes.FarZ, planes.NearZ + MinDepth);
            return planes;
        }
    }

    public void ResolveResources(ResourceManager manager) => Target.Bind(manager);

    /// The projection matrix at `aspect` (width over height). The one place a camera's fields
    /// become a matrix: the renderer's camera pick, the editor's camera preview and the camera
    /// gizmo all build through it, so the preview frames what the game draws.
    public readonly Float4x4 MakeProjection(float aspect)
    {
        CameraClipPlanes planes = ClipPlanes;
        float safeAspect = (float.IsFinite(aspect) && (aspect > 0.0f)) ? aspect : 1.0f;
        if (Projection == CameraProjection.Orthographic)
        {
            float height = float.IsFinite(OrthoHeight) ? Max(OrthoHeight, 1.0e-4f) : 10.0f;
            return Float4x4.OrthographicRH(height * safeAspect, height, planes.NearZ, planes.FarZ);
        }

        float fov = float.IsFinite(FovYRadians)
            ? Clamp(FovYRadians, MinFov, Pi - MinFov)
            : 1.04719755f;
        return Float4x4.PerspectiveFovRH(fov, safeAspect, planes.NearZ, planes.FarZ);
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "fovYRadians", ref FovYRadians);
        SerializeValue(ar, "aspect", ref Aspect);
        SerializeValue(ar, "nearZ", ref NearZ);
        SerializeValue(ar, "farZ", ref FarZ);
        ar.Key("clearColor");
        Serializing.Serialize(ar, ref ClearColor);
        SerializeValue(ar, "primary", ref Primary);

        // Version 1 had no projection: a perspective camera, read as one. Version 2 appends the
        // mode and the orthographic height, version 3 the target, version 4 the post tonemap
        // blending; the scene re-saves as the current version.
        if ((ar.Mode == SerializeMode.Read) && (ar.Version == 1))
        {
            return;
        }

        ar.Key("projection");
        SerializeEnum(ar, ref Projection);
        SerializeValue(ar, "orthoHeight", ref OrthoHeight);
        if ((ar.Mode == SerializeMode.Read) && (ar.Version == 2))
        {
            return;
        }

        SerializeValue(ar, "target", ref Target.Id);
        SerializeValue(ar, "targetInterval", ref TargetInterval);
        if ((ar.Mode == SerializeMode.Read) && (ar.Version == 3))
        {
            return;
        }

        ar.Key("postTonemapBlending");
        SerializeEnum(ar, ref PostTonemapBlending);
    }
}
