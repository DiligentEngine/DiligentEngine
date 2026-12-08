using System;
using System.Runtime.CompilerServices;
using Diligent.Materials;
using Diligent.RHI;
using Diligent.Shaders;
using ShaderStage = Diligent.RHI.ShaderStage;

namespace Diligent.Render;

/// MeshRenderer: what pipeline each draw takes, and the pipeline layouts it is built against.
public sealed partial class MeshRenderer
{
    /// The built-in program, or the material's own when its shader has one for this pass (it
    /// moves its vertices, or cuts out with its own alpha): drawn with it, over the material's
    /// set two it was generated for. One choice for the instanced and MultiMesh casters.
    /// The config names the material's program by reference: the material outlives the draw.
    public static DepthLikeChoice DepthLikeFor(RenderRecordContext context, Material? material,
        bool pick)
    {
        // A masked caster casts a HOLEY shadow through the alpha test, which needs its material.
        bool masked = (material != null) && (material.Pipeline.BlendMode == BlendMode.Masked);

        // An active effect's caster needs set two as well: the effect's block is in the material's
        // set (b1).
        ShaderFlags effects = MaterialEffectFlags(material);
        DepthLikeChoice choice = new DepthLikeChoice
        {
            Config = pick ? PickConfigFor(context, masked, effects)
                : ShadowConfigFor(context, masked, effects),
        };

        string? own = (material == null) ? null
            : (pick ? material.PickShaderName : material.DepthShaderName);
        if (!string.IsNullOrEmpty(own))
        {
            choice.Config.ShaderName = own;
        }

        // The material's faces, in every depth like pass: a two sided card casts its shadow and
        // fills the prepass from both sides, and picks from both, as the forward draws it.
        if (material != null)
        {
            choice.Config.CullMode = material.Pipeline.CullMode;
        }

        choice.MaterialSet = masked || (effects != ShaderFlags.None) || !string.IsNullOrEmpty(own);
        return choice;
    }

    /// A submesh's pipeline: its slot material's when that differs from the mesh's and draws in
    /// the same pass (the same colour targets), or always for an item of a mesh split by
    /// category (CategorySlots: every slot it draws is of its pass), with the mesh's skinning;
    /// else the mesh's own. A slot drawing with the mesh's program bound the slot's material
    /// group to a layout it was not made for: a custom shader on any slot but the first drew
    /// wrongly or, on WebGPU, not at all.
    public static PipelineConfig SlotConfigFor(MeshRenderData md, PipelineConfig meshConfig,
        Material? slot, RenderRecordContext context)
    {
        ArgumentNullException.ThrowIfNull(md);

        if ((slot == null) || ReferenceEquals(slot, md.Material))
        {
            return meshConfig;
        }

        PipelineConfig config = ConfigFor(md, slot, context);

        // A slot of another blend class (a transparent slot on an opaque mesh) belongs to another
        // pass, whose targets this one does not have: it keeps the mesh's pipeline. An item of a
        // mesh split by category draws its own pass's slots alone, each with its own pipeline.
        if (!md.CategorySlots && (config.ColorTargetCount != meshConfig.ColorTargetCount))
        {
            return meshConfig;
        }

        if (meshConfig.VertexLayout == VertexLayoutType.SkinnedMesh)
        {
            config.VertexLayout = VertexLayoutType.SkinnedMesh;
            config.ShaderFlags |= ShaderFlags.Skinned;
        }

        return config;
    }

    /// The forward configuration of `material` (null: the default opaque one) for one item: a
    /// slot draws with its own program over the item's per draw state (its fade).
    public static PipelineConfig ConfigFor(MeshRenderData md, Material? material,
        RenderRecordContext context)
    {
        ArgumentNullException.ThrowIfNull(md);

        PipelineConfig config = (material != null)
            ? material.Pipeline
            : PipelineConfig.ForOpaqueMesh("forward");

        config.DepthFormat = context.DepthFormat;

        // The opaque pass records at the view's sample count and the blended one at a single
        // sample, so the pipeline matches the attachments of the pass it is recorded into.
        config.SampleCount = context.SampleCount;
        config.Instanced = true;
        config.ShaderFlags |= ShaderFlags.Instanced;

        // Its active effects (the Wind group sways it).
        config.ShaderFlags |= MaterialEffectFlags(material);

        // The screen door fade (a cutaway).
        if (md.Fade > 0.0f)
        {
            config.ShaderFlags |= ShaderFlags.Dither;
        }

        // Opaque and masked draws write the whole set of targets: the shaded colour, then the
        // view space normal, the motion vector, the roughness and metallic the reflections read,
        // and the diffuse albedo screen space GI tints its bounce by. A blended draw writes colour
        // alone, its pass having only that.
        bool gbuffer = (config.BlendMode == BlendMode.Opaque)
            || (config.BlendMode == BlendMode.Masked);
        if (gbuffer)
        {
            config.ColorTargetCount = 5;
            config.ColorFormats[1] = RenderFormats.GNormal;
            config.ColorFormats[2] = RenderFormats.GVelocity;
            config.ColorFormats[3] = RenderFormats.GMaterial;
            config.ColorFormats[4] = RenderFormats.GAlbedo;
            config.ShaderFlags |= ShaderFlags.GBuffer;

            // An equal depth fragment from the prepass must PASS, so each opaque pixel is
            // shaded exactly once.
            config.DepthCompare = Depth.NearerOrEqual;
            if (config.BlendMode == BlendMode.Masked)
            {
                config.ShaderFlags |= ShaderFlags.AlphaTest;
            }
        }
        else
        {
            config.ColorTargetCount = 1;
            config.DepthMode = TransparentPassDepth(config.DepthMode);
        }

        // Motion vectors: written by the G-buffer pass alone, and read only by the view's
        // temporal effects (TAA, temporal SSR, SSGI). Without a reader the vertex stage passes
        // on no clip positions for them, which every triangle's setup would pay for. A shader
        // whose stages do not declare NO_MOTION keeps its motion.
        if (!gbuffer || !context.NeedsMotion)
        {
            config.ShaderFlags |= ShaderFlags.NoMotion;
        }

        return config;
    }

    /// The depth a blended material's pipeline uses in the transparent pass, which reads the
    /// depth buffer but never writes it (its bundle is depth read only): a writing mode becomes
    /// ReadOnly. A material authored as data (a blend mode set, the depth left at its ReadWrite
    /// default) carried a pipeline WebGPU refused inside the pass; Vulkan did not check.
    public static DepthMode TransparentPassDepth(DepthMode mode) =>
        ((mode == DepthMode.ReadWrite) || (mode == DepthMode.WriteOnly))
            ? DepthMode.ReadOnly : mode;

    /// The forward configuration for one item, taken from its material and specialised for the
    /// pass it is drawing into.
    private static PipelineConfig ConfigFor(MeshRenderData md, RenderRecordContext context) =>
        ConfigFor(md, md.Material, context);

    /// The depth only configuration for a shadow pass.
    private static PipelineConfig ShadowConfigFor(RenderRecordContext context, bool masked = false,
        ShaderFlags effects = ShaderFlags.None)
    {
        PipelineConfig config = new PipelineConfig
        {
            ShaderName = "shadow_depth",
        };

        // The caster sways with the card it casts from: it moves as the mesh does (a swaying
        // card's shadow and pick).
        config.ShaderFlags |= effects;
        config.VertexLayout = VertexLayoutType.Mesh;
        config.Instanced = true;
        config.ShaderFlags |= ShaderFlags.Instanced;

        // A masked caster runs the alpha test fragment so its shadow has holes; an opaque one
        // stays vertex only, with no fragment stage at all.
        config.DepthOnly = !masked;
        config.ColorTargetCount = 0;
        if (masked)
        {
            config.ShaderFlags |= ShaderFlags.AlphaTest;
        }

        config.DepthFormat = context.DepthFormat;

        // ONLY the camera depth prepass is multisampled, its depth having to match the forward's
        // for the early rejection to work. A shadow map pass stays single sampled.
        config.SampleCount = context.DepthPrepass ? context.SampleCount : (byte)1;
        config.DepthMode = DepthMode.ReadWrite;
        config.DepthCompare = Depth.Nearer;

        // FRONT faces into the shadow map. That is the conventional default and gives flat and
        // architectural casters tight contacts. A curved caster keeps a small grazing gap
        // inherent to shadow maps; the general fix is a contact shadow pass, not a cull mode
        // change, which only moves the gap onto the flat casters that are far more common. A
        // material's own cull mode replaces it (DepthLikeFor): a two sided one casts from both.
        config.CullMode = CullModeConfig.Back;

        // A constant offset and a slope scaled term, applied in the map's own depth space, so
        // it adds little visible gap where a positional offset would. It pairs with the
        // receiver side normal offset in the shading.
        //
        // The camera prepass must NOT bias: its depth has to equal the forward's exactly, or
        // the equal depth test rejects the very fragments it was meant to accept.
        if (!context.DepthPrepass)
        {
            // The bias pushes casters AWAY from the light; its sign follows the depth convention.
            config.DepthBias = (short)Depth.BiasAwayFromViewer(50);
            config.DepthBiasSlopeScale = Depth.SlopeBiasAwayFromViewer(1.5f);

            // The cascade fit bounds the receivers the camera sees; a tall caster toward the light
            // reaches past its near plane and was clipped away, its shadow with it. Clamped, it
            // lands on the near plane and still occludes everything behind it. Only a directional
            // cascade's pass clamps: a spot's or point's would clamp its own lamp's housing.
            config.DepthClamp = context.ClampShadowCasters;
        }

        return config;
    }

    /// The pick id configuration: the depth only layouts with the pick_ids fragment writing the
    /// RG32Uint id target, single sampled, no bias, a masked material alpha tested. Callers
    /// override the cull mode from the material.
    private static PipelineConfig PickConfigFor(RenderRecordContext context, bool masked,
        ShaderFlags effects = ShaderFlags.None)
    {
        PipelineConfig config = new PipelineConfig
        {
            ShaderName = "pick_ids",
        };

        // The pick follows the swayed card: it moves as the mesh does.
        config.ShaderFlags |= effects;
        config.VertexLayout = VertexLayoutType.Mesh;
        config.Instanced = true;
        config.ShaderFlags |= ShaderFlags.Instanced;

        // A cutout is not a pickable hole.
        if (masked)
        {
            config.ShaderFlags |= ShaderFlags.AlphaTest;
        }

        // The id writing fragment, into one integer target: no blend.
        config.DepthOnly = false;
        config.ColorTargetCount = 1;
        config.ColorFormats[0] = context.ColorFormat;
        config.BlendMode = BlendMode.Opaque;
        config.ColorWriteMask = ColorWriteMask.All;
        config.DepthFormat = context.DepthFormat;
        config.SampleCount = 1;
        config.DepthMode = DepthMode.ReadWrite;

        // The nearest surface owns the texel.
        config.DepthCompare = Depth.Nearer;
        config.CullMode = CullModeConfig.Back;
        return config;
    }

    private PipelineLayoutHandle MakePipelineLayout2(BindGroupLayoutHandle set0,
        BindGroupLayoutHandle set1)
    {
        BindGroupLayoutHandle[] layouts = [set0, set1];
        PipelineLayoutDesc desc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        return m_device.CreatePipelineLayout(desc).TryGetValue(out PipelineLayoutHandle layout)
            ? layout : PipelineLayoutHandle.Invalid;
    }

    private PipelineLayoutHandle MakePipelineLayout4(BindGroupLayoutHandle set0,
        BindGroupLayoutHandle set1, BindGroupLayoutHandle set2, BindGroupLayoutHandle set3)
    {
        BindGroupLayoutHandle[] layouts = [set0, set1, set2, set3];
        PipelineLayoutDesc desc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        return m_device.CreatePipelineLayout(desc).TryGetValue(out PipelineLayoutHandle layout)
            ? layout : PipelineLayoutHandle.Invalid;
    }

    /// The forward layout for a material's set layout: the view, the instances, the material,
    /// then the clusters.
    private PipelineLayoutHandle GetOrCreatePipelineLayout(BindGroupLayoutHandle set2)
    {
        ulong key = set2.Key;
        if (m_pipelineLayouts.TryGetValue(key, out PipelineLayoutHandle cached))
        {
            return cached;
        }

        PipelineLayoutHandle layout = MakePipelineLayout4(m_viewLayout, m_instanceLayout, set2,
            m_clusterLayout);
        if (!layout.IsValid)
        {
            return PipelineLayoutHandle.Invalid;
        }

        m_pipelineLayouts[key] = layout;
        return layout;
    }

    /// The masked caster's layout: the light's view, the instances, and the material the alpha
    /// test samples.
    private PipelineLayoutHandle GetOrCreateShadowMaskedLayout(BindGroupLayoutHandle set2)
    {
        ulong key = set2.Key;
        if (m_shadowMaskedLayouts.TryGetValue(key, out PipelineLayoutHandle cached))
        {
            return cached;
        }

        // The built in programs' cut-out threshold (GpuCutoutPush) is the fragment's push block;
        // a material's own program ignores it.
        BindGroupLayoutHandle[] layouts = [m_shadowViewLayout, m_instanceLayout, set2];
        PushConstantRange[] cutout =
        [
            new PushConstantRange
            {
                Stages = ShaderStage.Fragment,
                Offset = 0,
                Size = (uint)Unsafe.SizeOf<GpuCutoutPush>(),
            },
        ];

        PipelineLayoutDesc desc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
            PushConstantRanges = cutout,
        };

        if (!m_device.CreatePipelineLayout(desc).TryGetValue(out PipelineLayoutHandle layout))
        {
            return PipelineLayoutHandle.Invalid;
        }

        m_shadowMaskedLayouts[key] = layout;
        return layout;
    }

    /// The depth like pipeline (the depth prepass and shadows, or the pick) for a draw of
    /// `material`, and whether the draw binds the material's set two.
    public struct DepthLikeChoice
    {
        public PipelineConfig Config;

        /// A masked cut-out, an active effect (its block is in the material's set), or the
        /// material's own program.
        public bool MaterialSet;
    }
}
