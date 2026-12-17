using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// The per view constants the mesh shaders read.
///
/// These five structs are the GPU LAYOUT CONTRACT: each mirrors a block the shader declares, so a
/// field reordered here and not there silently reads the wrong bytes. The tests pin their sizes for
/// that reason.
[StructLayout(LayoutKind.Sequential)]
public struct MeshViewData
{
    public Float4x4 ViewProj = Float4x4.Identity();

    /// View space depth, which the clustering and the cascade select both read.
    public Float4x4 View = Float4x4.Identity();

    /// World into each cascade's light clip space.
    public CascadeMatrices CascadeViewProj;

    public Float3 CameraPos = new Float3(0, 0, 0);

    /// As a float, mirroring the shader's own declaration.
    public float LightCount = 0.0f;

    public uint LightOffset = 0;
    public int ClusterViewportX = 0;
    public int ClusterViewportY = 0;

    /// Below nought means there is no environment, and the shading falls back to flat ambient.
    public float IblMaxLod = -1.0f;

    public uint ClusterGridX = 0;
    public uint ClusterGridY = 0;
    public uint ClusterSliceCount = 0;
    public uint ClusterTileSize = 0;

    public float ClusterNear = 0.0f;
    public float ClusterFar = 0.0f;
    public float ClusterLogScale = 0.0f;
    public float ClusterLogBias = 0.0f;

    public Float3 Ambient = new Float3(0, 0, 0);
    public float ShadowCascadeCount = 0.0f;

    public Float4 CascadeSplitFar = new Float4(0, 0, 0, 0);
    public Float4 CascadeTexelSize = new Float4(0, 0, 0, 0);

    public float ShadowNormalBias = 0.0f;
    public float ShadowDepthBias = 0.0f;
    public float CascadeLayerBase = 0.0f;
    public uint LocalShadowBase = 0;

    /// Last frame's world into clip, for the motion vectors.
    public Float4x4 PrevViewProj = Float4x4.Identity();

    /// This frame's NDC jitter (TAA).
    public Float2 Jitter = new Float2(0, 0);

    /// Last frame's, which unjitters the motion vectors.
    public Float2 PrevJitter = new Float2(0, 0);

    /// This view's scene's first record in the probe records (scenes' records are concatenated per
    /// frame).
    public uint ProbeBase = 0;

    /// Its reflection probes, the shader's loop bound; nought is none, the global IBL alone.
    public uint ProbeCount = 0;
    public uint ProbePad0 = 0;
    public uint ProbePad1 = 0;

    /// The cascades' far fade width, in world units.
    public float ShadowFarFade = 40.0f;

    /// The shadow map's uv Y sign, which the backend decides.
    public float ShadowUvYSign = 0.0f;
    public float ShadowPad0 = 0.0f;
    public float ShadowPad1 = 0.0f;

    /// The semantic debug view; nought is off.
    public uint DebugMode = 0;
    public uint DebugPad0 = 0;
    public uint DebugPad1 = 0;
    public uint DebugPad2 = 0;

    /// The sky lighting dimmer (diffuse image lighting).
    public float IblDiffuse = 1.0f;

    /// The sky reflection dimmer (specular image lighting).
    public float IblSpecular = 1.0f;

    /// The view's scene clock in seconds: the WIND sway, a surface's Time().
    public float SceneTime = 0.0f;

    /// Last frame's, so the previous position sways with it for the motion vectors.
    public float PrevSceneTime = 0.0f;

    public MeshViewData()
    {
        for (int i = 0; i < ShadowCascades.Count; i++)
        {
            CascadeViewProj[i] = Float4x4.Identity();
        }
    }

    /// The Beef declared `Float4x4[ShadowCascades.Count]` inline; C# needs a named [InlineArray] to
    /// keep it in the struct rather than on the heap, which the layout contract requires.
    [InlineArray(ShadowCascades.Count)]
    public struct CascadeMatrices
    {
        private Float4x4 m_element;
    }
}

/// One element of the per instance structured buffer.
[StructLayout(LayoutKind.Sequential)]
public struct MeshInstanceData
{
    public Float4x4 World = Float4x4.Identity();
    public Float4x4 PrevWorld = Float4x4.Identity();
    public Color Tint = new Color(1, 1, 1, 1);

    public MeshInstanceData()
    {
    }

    public MeshInstanceData(Float4x4 world, Float4x4 prevWorld, Color tint)
    {
        World = world;
        PrevWorld = prevWorld;
        Tint = tint;
    }
}

/// An instanced draw's set, cbuffer InstanceSet (instance_fade.hlsli), bound in set one beside the
/// instances in the forward, shadow and pick passes: its distance fade's window (an end at or below
/// nought is none), its instance count (each instance's rank in the fade is (index + 0.5) over it),
/// and the entity an instanced set picks as (index plus one and generation; nought is each
/// instance's own id). An instanced set's instances share their draw offsets with every other set,
/// so its material's row in the material table is here (the row plus one; nought is each
/// instance's own).
[StructLayout(LayoutKind.Sequential)]
public struct MeshInstanceSetData
{
    public float FadeStart = 0.0f;
    public float FadeEnd = 0.0f;
    public uint InstanceCount = 1;
    public uint MaterialRow = 0;
    public uint PickIndex = 0;
    public uint PickGeneration = 0;
    public uint Pad1 = 0;
    public uint Pad2 = 0;

    public MeshInstanceSetData()
    {
    }
}

/// The uint4 an instanced draw reads per instance from its DrawOffsets storage buffer (set one,
/// binding two, at SV_InstanceID), one entry per instance, in two layouts by pass. This is the
/// forward's and the shadow depth's (forward_vs and shadow_depth_vs.hlsli): written by their
/// instanced fills, the shared MultiMesh ramp and a skinned set's per instance offsets. The fade is
/// a float whose bits travel in the uint4's w; the shader reads it with asfloat. A depth fill
/// writes nought (a faded run is never prepassed, so the forward reuses only solid ranges).
///
/// Each draw's run is bound at its own dynamic offset and every instanced draw starts at instance
/// nought, where SV_InstanceID counts from nought on every backend.
[StructLayout(LayoutKind.Sequential)]
public struct MeshDrawOffsets
{
    /// Into the draw's Instances[].
    public uint InstanceIndex = 0;

    /// The instance's first bone matrix (skinned); nought otherwise.
    public uint BoneBase = 0;

    /// Last frame's bone base, for the motion vectors.
    public uint PrevBoneBase = 0;

    /// The screen door fade, nought being solid (the forward pass's DITHER variant).
    public float Fade = 0.0f;

    public MeshDrawOffsets()
    {
    }

    public MeshDrawOffsets(uint instanceIndex, uint boneBase, uint prevBoneBase, float fade)
    {
        InstanceIndex = instanceIndex;
        BoneBase = boneBase;
        PrevBoneBase = prevBoneBase;
        Fade = fade;
    }
}

/// A forward draw's per instance entry where its material's constants are in the material table (the
/// MATERIAL_TABLE variant): the last lane holds the material's first row in the low 22 bits and the
/// screen door fade above it, in 1023 steps. The same sixteen bytes as MeshDrawOffsets.
[StructLayout(LayoutKind.Sequential)]
public struct MeshTableDrawOffsets
{
    public const int RowBits = 22;
    public const uint MaxRows = 1u << RowBits;
    public const uint FadeSteps = (1u << (32 - RowBits)) - 1;

    /// Into the draw's Instances[].
    public uint InstanceIndex;

    /// The instance's first bone matrix (skinned); nought otherwise.
    public uint BoneBase;

    /// Last frame's bone base, for the motion vectors.
    public uint PrevBoneBase;

    /// The material's row and the fade (Pack).
    public uint Material;

    public MeshTableDrawOffsets(MeshDrawOffsets run, uint row)
    {
        InstanceIndex = run.InstanceIndex;
        BoneBase = run.BoneBase;
        PrevBoneBase = run.PrevBoneBase;
        Material = Pack(row, run.Fade);
    }

    public static uint Pack(uint row, float fade) =>
        row | ((uint)((System.Math.Clamp(fade, 0.0f, 1.0f) * FadeSteps) + 0.5f) << RowBits);
}

/// A depth prepass's or a shadow's per instance entry under MATERIAL_TABLE (shadow_depth_vs.hlsli),
/// which reads neither the previous bones nor the fade. The same sixteen bytes as MeshDrawOffsets.
[StructLayout(LayoutKind.Sequential)]
public struct MeshDepthTableDrawOffsets
{
    /// Into the draw's Instances[].
    public uint InstanceIndex;

    /// The instance's first bone matrix (skinned); nought otherwise.
    public uint BoneBase;

    /// What the built-in program tests a cut-out's albedo alpha against.
    public float Cutoff;

    public uint MaterialRow;

    public MeshDepthTableDrawOffsets(MergedInstance run, float cutoff, uint materialRow)
    {
        InstanceIndex = run[0];
        BoneBase = run[1];
        Cutoff = cutoff;
        MaterialRow = materialRow;
    }
}

/// The pick pass's per instance entry (DrawOffsets in pick_ids_vs.hlsli): the instance and bone
/// base, then the entity's id. Its instanced fill writes them per draw; a MultiMesh set's pick draw
/// binds the pick part of the ramp or of the set's offsets, whose ids are nought (the set picks as
/// its InstanceSet's entity). The same sixteen bytes as MeshDrawOffsets: both passes' entries share
/// one ring's stride, and one buffer holds a set's two parts.
[StructLayout(LayoutKind.Sequential)]
public struct MeshPickDrawOffsets
{
    /// Into the draw's Instances[].
    public uint InstanceIndex = 0;

    /// The instance's first bone matrix (skinned); nought otherwise.
    public uint BoneBase = 0;

    /// The entity's generation.
    public uint PickGeneration = 0;

    /// The entity's index plus one, nought being nothing.
    public uint PickIndex = 0;

    public MeshPickDrawOffsets()
    {
    }

    public MeshPickDrawOffsets(uint instanceIndex, uint boneBase, uint pickGeneration,
        uint pickIndex)
    {
        InstanceIndex = instanceIndex;
        BoneBase = boneBase;
        PickGeneration = pickGeneration;
        PickIndex = pickIndex;
    }
}

/// The depth only pass's constants: the light's matrix, the camera a faded set fades from, and the
/// scene clock.
[StructLayout(LayoutKind.Sequential)]
public struct MeshShadowViewData
{
    public Float4x4 LightViewProj = Float4x4.Identity();

    /// The CAMERA's position: an instance fade is by camera distance, not the light's.
    public Float3 Camera = new Float3(0, 0, 0);

    /// One when the pass couples to a camera, so a faded set fades; a pass with none draws every
    /// instance.
    public uint FadeFromCamera = 0;

    /// The scene clock in seconds: the WIND sway, a surface's Time().
    public float SceneTime = 0.0f;
    public float Pad0 = 0.0f;
    public float Pad1 = 0.0f;
    public float Pad2 = 0.0f;

    public MeshShadowViewData()
    {
    }

    public MeshShadowViewData(Float4x4 lightViewProj) => LightViewProj = lightViewProj;
}

/// The pick pass's set nought view, the PickView block of pick_ids.vs: the cropped world to clip,
/// the scene clock and the camera the instance fade measures from. An instanced set's own id is its
/// InstanceSet's. Shares the shadow view ring's slots.
[StructLayout(LayoutKind.Sequential)]
public struct MeshPickViewData
{
    public Float4x4 ViewProj = Float4x4.Identity();

    /// The scene clock in seconds: the WIND sway (the pick follows the swayed card), a surface's
    /// Time().
    public float SceneTime = 0.0f;
    public float Pad0 = 0.0f;
    public float Pad1 = 0.0f;
    public float Pad2 = 0.0f;

    /// The camera's position, the instance fade's distance.
    public Float3 Camera = new Float3(0, 0, 0);
    public float Pad3 = 0.0f;

    public MeshPickViewData()
    {
    }
}
