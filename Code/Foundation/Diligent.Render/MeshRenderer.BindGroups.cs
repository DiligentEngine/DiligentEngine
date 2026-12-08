using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.Render;

/// MeshRenderer: set nought and set three, and the single pixel stand ins that keep both
/// complete on a frame with no caster, no environment and no probe.
public sealed partial class MeshRenderer
{
    /// The set nought group for one view.
    ///
    /// It spans two rings, the view block at a dynamic offset and the whole light list, plus
    /// the shadow maps, the skinning pool, the environment and the probes. PER VIEW SLOTS,
    /// because views of different scenes bind different environments within one frame, and the
    /// slot is keyed by every generation it was built against rather than by any address.
    private bool EnsureViewBindGroup(RenderRecordContext context)
    {
        if (!m_activeShadowView.IsValid)
        {
            m_activeShadowView = m_dummyShadowView;
        }

        if (!m_activeAtlasView.IsValid)
        {
            m_activeAtlasView = m_dummyAtlasView;
        }

        if (!m_activeProbeCube.IsValid)
        {
            m_activeProbeCube = m_dummyProbeCubeView;
        }

        if (!m_activeProbeBuffer.IsValid)
        {
            m_activeProbeBuffer = m_dummyProbeBuffer;
        }

        bool iblActive = context.Ibl.Valid && context.Ibl.ShBuffer.IsValid
            && context.Ibl.PrefilterView.IsValid && context.Ibl.BrdfView.IsValid;
        BufferHandle sh = iblActive ? context.Ibl.ShBuffer : m_dummyShBuffer;
        TextureViewHandle prefilter = iblActive ? context.Ibl.PrefilterView : m_dummyCubeView;
        TextureViewHandle brdf = iblActive ? context.Ibl.BrdfView : m_dummyBrdfView;
        ulong iblGeneration = iblActive ? context.Ibl.Generation : 0;

        int index = (int)context.ViewIndex;
        while (m_viewBindGroups.Count <= index)
        {
            m_viewBindGroups.Add(default);
        }

        ref ViewBindGroupSlot slot = ref CollectionsMarshal.AsSpan(m_viewBindGroups)[index];
        if (slot.Group.IsValid && (slot.ViewGeneration == m_viewRing.Generation)
            && (slot.LightGeneration == m_lightRing.Generation)
            && (slot.Shadow == m_activeShadowView)
            && (slot.ShadowGeneration == m_activeShadowGeneration)
            && (slot.Atlas == m_activeAtlasView)
            && (slot.AtlasGeneration == m_activeAtlasGeneration)
            && (slot.LocalGeneration == m_localShadowRing.Generation)
            && (slot.BoneGeneration == m_boneDeviceGeneration)
            && (slot.IblGeneration == iblGeneration)
            && (slot.Prefilter == prefilter)
            && (slot.ProbeCube == m_activeProbeCube)
            && (slot.ProbeBuffer == m_activeProbeBuffer))
        {
            m_viewBindGroup = slot.Group;
            return true;
        }

        ReleaseBindGroup(slot.Group);
        slot.Group = BindGroupHandle.Invalid;
        m_viewBindGroup = BindGroupHandle.Invalid;

        BufferHandle viewBuffer = m_viewRing.Buffer;
        BufferHandle lightBuffer = m_lightRing.Buffer;
        BufferHandle localBuffer = m_localShadowRing.Buffer;

        // The shading reads the DEVICE mirror, not the staging ring.
        BufferHandle boneBuffer = m_boneDevice;

        if (!viewBuffer.IsValid || !lightBuffer.IsValid || !localBuffer.IsValid
            || !boneBuffer.IsValid || !m_activeShadowView.IsValid || !m_activeAtlasView.IsValid
            || !m_shadowSampler.IsValid || !sh.IsValid || !prefilter.IsValid || !brdf.IsValid
            || !m_envSampler.IsValid)
        {
            return false;
        }

        // The ORDER must match the layout: the view block, the lights, the cascade map, the
        // local atlas, the local entries, the comparison sampler, the skinning pool, the
        // spherical harmonics, the prefiltered cube, the lookup table, the environment sampler,
        // the probe cubes and their records. The buffers bind whole.
        BindGroupEntry[] entries =
        [
            BindGroupEntry.BufferEntry(viewBuffer, 0, (ulong)Unsafe.SizeOf<MeshViewData>()),
            BindGroupEntry.BufferEntry(lightBuffer, 0, m_lightRing.ByteCapacity),
            BindGroupEntry.TextureEntry(m_activeShadowView),
            BindGroupEntry.TextureEntry(m_activeAtlasView),
            BindGroupEntry.BufferEntry(localBuffer, 0, m_localShadowRing.ByteCapacity),
            BindGroupEntry.SamplerEntry(m_shadowSampler),
            BindGroupEntry.BufferEntry(boneBuffer, 0, m_boneDeviceBytes),
            BindGroupEntry.BufferEntry(sh, 0, ShBytes),
            BindGroupEntry.TextureEntry(prefilter),
            BindGroupEntry.TextureEntry(brdf),
            BindGroupEntry.SamplerEntry(m_envSampler),
            BindGroupEntry.TextureEntry(m_activeProbeCube),
            BindGroupEntry.BufferEntry(m_activeProbeBuffer, 0, ProbeBufferBytes),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_viewLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle group))
        {
            return false;
        }

        slot.Group = group;
        slot.ViewGeneration = m_viewRing.Generation;
        slot.LightGeneration = m_lightRing.Generation;
        slot.Shadow = m_activeShadowView;
        slot.ShadowGeneration = m_activeShadowGeneration;
        slot.Atlas = m_activeAtlasView;
        slot.AtlasGeneration = m_activeAtlasGeneration;
        slot.LocalGeneration = m_localShadowRing.Generation;
        slot.BoneGeneration = m_boneDeviceGeneration;
        slot.IblGeneration = iblGeneration;
        slot.Prefilter = prefilter;
        slot.ProbeCube = m_activeProbeCube;
        slot.ProbeBuffer = m_activeProbeBuffer;
        m_viewBindGroup = group;
        return true;
    }

    private bool EnsureShadowViewBindGroup()
    {
        if (m_shadowViewBindGroup.IsValid
            && (m_shadowViewBindGroupGeneration == m_shadowViewRing.Generation)
            && (m_shadowViewBindGroupBoneGeneration == m_boneDeviceGeneration))
        {
            return true;
        }

        ReleaseBindGroup(m_shadowViewBindGroup);
        m_shadowViewBindGroup = BindGroupHandle.Invalid;

        BufferHandle buffer = m_shadowViewRing.Buffer;
        BufferHandle boneBuffer = m_boneDevice;
        if (!buffer.IsValid || !boneBuffer.IsValid)
        {
            return false;
        }

        // The range is the larger of the two layouts that read this slot: the shadow view (80)
        // and the pick pass's view (80). WebGPU validates the bound size against the shader's
        // declared block, so the range must cover both; the slot has room.
        BindGroupEntry[] entries =
        [
            BindGroupEntry.BufferEntry(buffer, 0,
                (ulong)System.Math.Max(Unsafe.SizeOf<MeshPickViewData>(),
                    Unsafe.SizeOf<MeshShadowViewData>())),
            BindGroupEntry.BufferEntry(boneBuffer, 0, m_boneDeviceBytes),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_shadowViewLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle group))
        {
            return false;
        }

        m_shadowViewBindGroup = group;
        m_shadowViewBindGroupGeneration = m_shadowViewRing.Generation;
        m_shadowViewBindGroupBoneGeneration = m_boneDeviceGeneration;
        return true;
    }

    /// The comparison sampler and the single pixel stand ins bound when no caster exists, so
    /// the descriptor set is always complete.
    private Result CreateShadowResources()
    {
        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            MipmapFilter = MipmapFilterMode.Nearest,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,

            // Lit when the receiver is at or nearer than the occluder.
            Compare = Depth.NearerOrEqual,
            Label = "mesh.shadowSampler",
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out m_shadowSampler))
        {
            return ErrorCode.Unknown;
        }

        TextureDesc shadowDesc = new TextureDesc
        {
            Format = TextureFormat.Depth32Float,
            Width = 1,
            Height = 1,
            ArrayLayerCount = 1,
            Usage = TextureUsage.DepthStencil | TextureUsage.Sampled,
            Label = "mesh.dummyShadow",
        };

        if (!m_device.CreateTexture(shadowDesc).TryGetValue(out m_dummyShadowTexture))
        {
            return ErrorCode.Unknown;
        }

        // An ARRAY view of one layer, matching the shader's array shadow binding.
        TextureViewDesc shadowViewDesc = new TextureViewDesc
        {
            Format = TextureFormat.Depth32Float,
            Aspect = TextureAspect.DepthOnly,
            Dimension = TextureViewDimension.Texture2DArray,
            ArrayLayerCount = 1,
        };

        if (!m_device.CreateTextureView(m_dummyShadowTexture, shadowViewDesc)
            .TryGetValue(out m_dummyShadowView))
        {
            return ErrorCode.Unknown;
        }

        m_activeShadowView = m_dummyShadowView;

        TextureDesc atlasDesc = new TextureDesc
        {
            Format = TextureFormat.Depth32Float,
            Width = 1,
            Height = 1,
            ArrayLayerCount = 2,
            Usage = TextureUsage.DepthStencil | TextureUsage.Sampled,
            Label = "mesh.dummyAtlas",
        };

        if (!m_device.CreateTexture(atlasDesc).TryGetValue(out m_dummyAtlasTexture))
        {
            return ErrorCode.Unknown;
        }

        TextureViewDesc atlasViewDesc = new TextureViewDesc
        {
            Format = TextureFormat.Depth32Float,
            Aspect = TextureAspect.DepthOnly,
            Dimension = TextureViewDimension.Texture2DArray,
            ArrayLayerCount = 2,
        };

        if (!m_device.CreateTextureView(m_dummyAtlasTexture, atlasViewDesc)
            .TryGetValue(out m_dummyAtlasView))
        {
            return ErrorCode.Unknown;
        }

        m_activeAtlasView = m_dummyAtlasView;

        // The environment's stand ins: zeroed coefficients, so no ambient at all, a single
        // pixel black cube, and a single pixel lookup table. The colour ones are transitioned
        // with the depth ones the first time the encoder is held.
        SamplerDesc envSamplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            MipmapFilter = MipmapFilterMode.Linear,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
            Label = "mesh.envSampler",
        };

        if (!m_device.CreateSampler(envSamplerDesc).TryGetValue(out m_envSampler))
        {
            return ErrorCode.Unknown;
        }

        BufferDesc shDesc = new BufferDesc
        {
            Size = ShBytes,
            Usage = BufferUsage.Storage,
            Memory = MemoryLocation.GpuOnly,
            Label = "mesh.dummySH",
        };

        if (!m_device.CreateBuffer(shDesc).TryGetValue(out m_dummyShBuffer))
        {
            return ErrorCode.Unknown;
        }

        TextureDesc cubeDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA16Float,
            Width = 1,
            Height = 1,
            ArrayLayerCount = 6,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "mesh.dummyCube",
        };

        if (!m_device.CreateTexture(cubeDesc).TryGetValue(out m_dummyCube))
        {
            return ErrorCode.Unknown;
        }

        TextureViewDesc cubeViewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA16Float,
            Dimension = TextureViewDimension.TextureCube,
            ArrayLayerCount = 6,
        };

        if (!m_device.CreateTextureView(m_dummyCube, cubeViewDesc)
            .TryGetValue(out m_dummyCubeView))
        {
            return ErrorCode.Unknown;
        }

        TextureDesc brdfDesc = new TextureDesc
        {
            Format = TextureFormat.RG16Float,
            Width = 1,
            Height = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "mesh.dummyBRDF",
        };

        if (!m_device.CreateTexture(brdfDesc).TryGetValue(out m_dummyBrdf))
        {
            return ErrorCode.Unknown;
        }

        TextureViewDesc brdfViewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RG16Float,
            Dimension = TextureViewDimension.Texture2D,
        };

        if (!m_device.CreateTextureView(m_dummyBrdf, brdfViewDesc)
            .TryGetValue(out m_dummyBrdfView))
        {
            return ErrorCode.Unknown;
        }

        // One cube's worth of layers, bound when no probe is active. The count being nought,
        // the shading stays on the global environment and the content never matters.
        TextureDesc probeCubeDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA16Float,
            Width = 1,
            Height = 1,
            ArrayLayerCount = 6,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "mesh.dummyProbeCube",
        };

        if (!m_device.CreateTexture(probeCubeDesc).TryGetValue(out m_dummyProbeCube))
        {
            return ErrorCode.Unknown;
        }

        TextureViewDesc probeCubeViewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA16Float,
            Dimension = TextureViewDimension.TextureCubeArray,
            ArrayLayerCount = 6,
        };

        if (!m_device.CreateTextureView(m_dummyProbeCube, probeCubeViewDesc)
            .TryGetValue(out m_dummyProbeCubeView))
        {
            return ErrorCode.Unknown;
        }

        BufferDesc probeBufferDesc = new BufferDesc
        {
            Size = ProbeBufferBytes,
            Usage = BufferUsage.Storage,
            Memory = MemoryLocation.GpuOnly,
            Label = "mesh.dummyProbeBuf",
        };

        if (!m_device.CreateBuffer(probeBufferDesc).TryGetValue(out m_dummyProbeBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_activeProbeCube = m_dummyProbeCubeView;
        m_activeProbeBuffer = m_dummyProbeBuffer;
        return Result.Ok;
    }

    /// Tiny placeholder cluster buffers and a group over them, bound when the clustering is
    /// unavailable. The shader's own zero grid path never reads them, but the set must be bound.
    private unsafe Result CreateDummyClusters()
    {
        BufferDesc offsetsDesc = new BufferDesc
        {
            Size = sizeof(uint) * 2,
            Usage = BufferUsage.Storage | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
            Label = "cluster.dummyOffsets",
        };

        if (!m_device.CreateBuffer(offsetsDesc).TryGetValue(out m_dummyClusterOffsets))
        {
            return ErrorCode.Unknown;
        }

        BufferDesc indicesDesc = new BufferDesc
        {
            Size = sizeof(uint),
            Usage = BufferUsage.Storage | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
            Label = "cluster.dummyIndices",
        };

        if (!m_device.CreateBuffer(indicesDesc).TryGetValue(out m_dummyClusterIndices))
        {
            return ErrorCode.Unknown;
        }

        // ZERO THEM. A device local buffer's contents are undefined on some backends, and the
        // shading reads the second component of an offset as a LOOP COUNT: garbage there is an
        // endless loop on the GPU and a reset device.
        IQueue queue = m_device.GetQueue(QueueType.Graphics, 0);
        if (queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            Span<uint> zeros = [0, 0];
            batch.WriteBuffer(m_dummyClusterOffsets, 0, MemoryMarshal.AsBytes(zeros));
            batch.WriteBuffer(m_dummyClusterIndices, 0, MemoryMarshal.AsBytes(zeros[..1]));
            _ = batch.Submit();
            queue.DestroyTransferBatch(ref batch);
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.BufferEntry(m_dummyClusterOffsets, 0, sizeof(uint) * 2),
            BindGroupEntry.BufferEntry(m_dummyClusterIndices, 0, sizeof(uint)),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_clusterLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out m_dummyClusterBindGroup))
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    /// The set three group for one view and frame slot.
    ///
    /// It is rebuilt when the buffers' VERSION changes rather than when their addresses do: a
    /// freed buffer's address is reused by the new allocation, so a cache keyed on the address
    /// would keep pointing at a destroyed one.
    private BindGroupHandle EnsureClusterBindGroup(uint viewIndex, uint frameIndex,
        BufferHandle offsets, BufferHandle indices, uint version)
    {
        if (!offsets.IsValid || !indices.IsValid)
        {
            return m_dummyClusterBindGroup;
        }

        ref ClusterSlot slot = ref m_clusterSlots.At(viewIndex, frameIndex);
        if (slot.Group.IsValid && (slot.Offsets == offsets) && (slot.Version == version))
        {
            return slot.Group;
        }

        if (slot.Group.IsValid)
        {
            m_device.DestroyBindGroup(ref slot.Group);
        }

        BufferDesc? offsetsDesc = m_device.Describe(offsets);
        BufferDesc? indicesDesc = m_device.Describe(indices);
        if ((offsetsDesc == null) || (indicesDesc == null))
        {
            return m_dummyClusterBindGroup;
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.BufferEntry(offsets, 0, offsetsDesc.Value.Size),
            BindGroupEntry.BufferEntry(indices, 0, indicesDesc.Value.Size),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_clusterLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle group))
        {
            return m_dummyClusterBindGroup;
        }

        slot.Group = group;
        slot.Offsets = offsets;
        slot.Version = version;
        return group;
    }
}
