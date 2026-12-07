using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Materials;

/// The full render state for a material, and the KEY a pipeline cache hashes on.
///
/// Orthogonal to ShaderFlags on purpose: the flags drive which shader permutation gets compiled,
/// this drives the fixed function state around it. Two materials differing only in blend mode
/// share one compiled shader and need two pipelines; two differing only in a flag need two of
/// each.
///
/// All value types, so it hashes by CONTENT.
///
/// CONSTRUCT IT WITH `new`, never `default`. Nine of its fields have a non-zero default, so a
/// defaulted one is a different pipeline from the one the writer meant: no vertex layout, no
/// culling, depth disabled, no colour target. C# runs a struct's field initialisers only through
/// a constructor, which is why there is an explicit one, as RenderBundleDesc has.
public struct PipelineConfig : IEquatable<PipelineConfig>
{
    // ---- which shader ----

    /// The Beef held a VIEW that "must outlive every use of this config, including its life in a
    /// cache". A C# string is a reference the collector keeps alive, so a config cached for the
    /// life of the program keeps its name alive with it.
    public string ShaderName;

    public ShaderFlags ShaderFlags;

    // ---- vertex input ----

    public VertexLayoutType VertexLayout;
    public uint CustomVertexStride;
    public byte CustomAttributeCount;

    /// An instanced draw: its per instance offsets (MeshDrawOffsets, or MeshPickDrawOffsets in the
    /// pick pass) are a storage buffer in its instance set, read at SV_InstanceID, whose first
    /// component indexes a per instance structured buffer; no vertex stream is added. Pair it with
    /// ShaderFlags.Instanced, which is the permutation that reads them.
    public bool Instanced;

    // ---- primitive assembly ----

    public PrimitiveTopology Topology;
    public CullModeConfig CullMode;

    /// Counter clockwise, which is what a front face is after the Y flip in the projection.
    public FrontFace FrontFace;

    public FillMode FillMode;

    // ---- blend ----

    public BlendMode BlendMode;
    public ColorWriteMask ColorWriteMask;

    // ---- depth and stencil ----

    public DepthMode DepthMode;

    /// The engine's depth convention.
    public CompareFunction DepthCompare;

    public TextureFormat DepthFormat;
    public short DepthBias;
    public float DepthBiasSlopeScale;

    // ---- render targets ----

    public ColorFormatArray ColorFormats;
    public byte ColorTargetCount;
    public byte SampleCount;

    // ---- flags ----

    public bool DepthOnly;

    /// Whether the draw writes the G buffer's auxiliary targets, the normal and velocity in slots
    /// one and up.
    ///
    /// FALSE for a blended draw: it would otherwise clobber the opaque G buffer it is blending
    /// over. Such a draw still BINDS every target, because the render pass says so, but with the
    /// auxiliary write masks off.
    public bool WriteAuxTargets;

    /// Clamp depth instead of clipping at the near and far planes, where the device can (a shadow
    /// map: a caster between the light and the fitted volume still casts).
    public bool DepthClamp;

    public PipelineConfig()
    {
        ShaderName = string.Empty;
        VertexLayout = VertexLayoutType.Mesh;
        Topology = PrimitiveTopology.TriangleList;
        CullMode = CullModeConfig.Back;
        FrontFace = FrontFace.CCW;
        FillMode = FillMode.Solid;
        BlendMode = BlendMode.Opaque;
        ColorWriteMask = ColorWriteMask.All;
        DepthMode = DepthMode.ReadWrite;
        DepthCompare = Depth.Nearer;
        DepthFormat = TextureFormat.Depth32Float;
        ColorFormats[0] = TextureFormat.BGRA8Unorm;
        ColorTargetCount = 1;
        SampleCount = 1;
        WriteAuxTargets = true;
    }

    /// The content hash: the name's bytes folded with the rest of the state.
    ///
    /// A ULONG, and not GetHashCode: this is the pipeline cache's key, and 64 bits of it. The
    /// 32 bit GetHashCode below is derived from it so the two can never disagree about which
    /// configs are the same.
    public readonly ulong ContentHash
    {
        get
        {
            ulong hash = Hashing.HashBytes(System.Text.Encoding.UTF8.GetBytes(ShaderName));

            // Unchecked throughout: this folds arbitrary content and MUST be allowed to wrap.
            // Trapping arithmetic here would take the pipeline cache down on a hash.
            void Mix(ulong value) => hash = unchecked((hash * 31) + value);

            Mix((ulong)ShaderFlags);
            Mix((ulong)VertexLayout);
            Mix(CustomVertexStride);
            Mix(CustomAttributeCount);
            Mix(Instanced ? 1UL : 0UL);
            Mix((ulong)Topology);
            Mix((ulong)CullMode);
            Mix((ulong)FrontFace);
            Mix((ulong)FillMode);
            Mix((ulong)BlendMode);
            Mix((ulong)ColorWriteMask);
            Mix((ulong)DepthMode);
            Mix((ulong)DepthCompare);
            Mix((ulong)DepthFormat);
            Mix((ulong)(ushort)DepthBias);

            // Compared by ==, so hashed too: a shadow caster and the camera prepass differ only
            // here.
            Mix(BitConverter.SingleToUInt32Bits(DepthBiasSlopeScale));

            for (int i = 0; (i < ColorTargetCount) && (i < RhiLimits.MaxColorAttachments); i++)
            {
                Mix((ulong)ColorFormats[i]);
            }

            Mix(ColorTargetCount);
            Mix(SampleCount);
            Mix(DepthOnly ? 1UL : 0UL);
            Mix(WriteAuxTargets ? 1UL : 0UL);
            Mix(DepthClamp ? 1UL : 0UL);
            return hash;
        }
    }

    /// Only the ACTIVE colour formats are compared, because the ones past the target count are
    /// never read and two configs that differ only there describe the same pipeline.
    public readonly bool Equals(PipelineConfig other)
    {
        if (!string.Equals(ShaderName, other.ShaderName, StringComparison.Ordinal)
            || (ShaderFlags != other.ShaderFlags)
            || (VertexLayout != other.VertexLayout)
            || (CustomVertexStride != other.CustomVertexStride)
            || (CustomAttributeCount != other.CustomAttributeCount)
            || (Instanced != other.Instanced)
            || (Topology != other.Topology) || (CullMode != other.CullMode)
            || (FrontFace != other.FrontFace) || (FillMode != other.FillMode)
            || (BlendMode != other.BlendMode) || (ColorWriteMask != other.ColorWriteMask)
            || (DepthMode != other.DepthMode) || (DepthCompare != other.DepthCompare)
            || (DepthFormat != other.DepthFormat) || (DepthBias != other.DepthBias)
            || !DepthBiasSlopeScale.Equals(other.DepthBiasSlopeScale)
            || (ColorTargetCount != other.ColorTargetCount)
            || (SampleCount != other.SampleCount)
            || (DepthOnly != other.DepthOnly)
            || (WriteAuxTargets != other.WriteAuxTargets)
            || (DepthClamp != other.DepthClamp))
        {
            return false;
        }

        for (int i = 0; (i < ColorTargetCount) && (i < RhiLimits.MaxColorAttachments); i++)
        {
            if (ColorFormats[i] != other.ColorFormats[i])
            {
                return false;
            }
        }

        return true;
    }

    public override readonly bool Equals(object? obj) =>
        (obj is PipelineConfig other) && Equals(other);

    /// Folded down from ContentHash, so the 32 bit and 64 bit answers agree about which configs
    /// are the same one.
    public override readonly int GetHashCode()
    {
        ulong hash = ContentHash;
        return unchecked((int)(hash ^ (hash >> 32)));
    }

    public static bool operator ==(PipelineConfig a, PipelineConfig b) => a.Equals(b);

    public static bool operator !=(PipelineConfig a, PipelineConfig b) => !a.Equals(b);

    // ---- presets ----

    public static PipelineConfig ForOpaqueMesh(string shader, ShaderFlags flags = ShaderFlags.None)
    {
        PipelineConfig config = new PipelineConfig
        {
            ShaderName = shader,
            ShaderFlags = flags,
            VertexLayout = VertexLayoutType.Mesh,
            BlendMode = BlendMode.Opaque,
            DepthMode = DepthMode.ReadWrite,
        };

        return config;
    }

    /// Depth READ ONLY, because a transparent draw must not occlude what blends after it.
    public static PipelineConfig ForTransparentMesh(string shader,
        ShaderFlags flags = ShaderFlags.None)
    {
        PipelineConfig config = new PipelineConfig
        {
            ShaderName = shader,
            ShaderFlags = flags,
            VertexLayout = VertexLayoutType.Mesh,
            BlendMode = BlendMode.AlphaBlend,
            DepthMode = DepthMode.ReadOnly,
        };

        return config;
    }

    /// LessEqual and front face culling: a skybox is drawn at the far plane, from inside.
    public static PipelineConfig ForSkybox(string shader)
    {
        PipelineConfig config = new PipelineConfig
        {
            ShaderName = shader,
            VertexLayout = VertexLayoutType.PositionOnly,
            DepthMode = DepthMode.ReadOnly,

            // At the far plane: only a cleared pixel.
            DepthCompare = Depth.NearerOrEqual,
            CullMode = CullModeConfig.Front,
        };

        return config;
    }

    public static PipelineConfig ForSprites(string shader)
    {
        PipelineConfig config = new PipelineConfig
        {
            ShaderName = shader,
            VertexLayout = VertexLayoutType.PositionUVColor,
            BlendMode = BlendMode.AlphaBlend,
            DepthMode = DepthMode.ReadOnly,
            CullMode = CullModeConfig.None,
        };

        return config;
    }

    /// No vertex input at all: the vertex stage generates the triangle from its index.
    public static PipelineConfig ForFullscreen(string shader)
    {
        PipelineConfig config = new PipelineConfig
        {
            ShaderName = shader,
            VertexLayout = VertexLayoutType.None,
            DepthMode = DepthMode.Disabled,
            CullMode = CullModeConfig.None,
        };

        return config;
    }
}
