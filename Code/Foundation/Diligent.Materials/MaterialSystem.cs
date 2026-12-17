using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.Materials;

/// Owns the GPU side of material instances, and INFERS the bind group layout from a material's
/// declared properties.
///
/// That inference is the whole idea. Uniforms become one buffer at binding zero; each texture and
/// each sampler becomes an entry of its own. A new material with a custom shader therefore needs
/// no renderer change: it declares what it has and the layout follows.
///
/// Layouts are cached by content, so materials sharing a property shape share one layout. Buffers
/// and bind groups are built lazily, when a draw prepares a dirty instance (PrepareInstance), so a
/// frame costs what it draws and what changed of it.
///
/// DISPOSE IT. The Beef shut down in a destructor; a C# finalizer runs on another thread and may
/// not touch other managed objects, and this one has a device to talk to, so the teardown is
/// Dispose and its owner calls it.
public sealed class MaterialSystem : IMaterialInstanceSink, IDisposable
{
    /// The binding the first effect group's buffer takes in the material's set (b1:
    /// ShaderProperties.EffectRegister).
    private const uint FirstEffectBinding = 1;

    /// The most constants a material of a texture group may have.
    private const uint UnreadUniformBytes = 16384;

    private readonly Dictionary<ulong, BindGroupLayoutHandle> m_layoutCache = [];
    private readonly Dictionary<ulong, SamplerHandle> m_samplerCache = [];
    private readonly Dictionary<MaterialInstance, BufferHandle> m_uniformBuffers = [];

    /// Each instance's effect group buffers, by group index (invalid for a group without
    /// uniforms).
    private readonly Dictionary<MaterialInstance, List<BufferHandle>> m_effectBuffers = [];

    private readonly Dictionary<MaterialInstance, BindGroupHandle> m_bindGroups = [];

    /// The texture groups (PrepareTextureGroup), by their textures and samplers, and each
    /// instance's.
    private readonly Dictionary<ulong, TextureGroup> m_textureGroups = [];
    private readonly Dictionary<MaterialInstance, ulong> m_textureGroupOf = [];

    /// PrepareTextureGroup's scratch: a group's entries, and what tells it from another.
    private readonly List<BindGroupEntry> m_entries = [];
    private readonly List<ulong> m_identity = [];

    /// Bound where a texture group's layout has a constant buffer no shader reads.
    private BufferHandle m_unreadUniforms;

    private IDevice? m_device;
    private IQueue? m_queue;
    private SamplerHandle m_defaultSampler;

    private TextureHandle m_whiteTexture;
    private TextureViewHandle m_whiteView;
    private TextureHandle m_normalTexture;
    private TextureViewHandle m_normalView;
    private TextureHandle m_blackTexture;
    private TextureViewHandle m_blackView;

    /// An unbound TextureCube slot's: its layout entry wants a cube view, and the 2D white texture
    /// there made a bind group no backend accepts.
    private TextureHandle m_whiteCubeTexture;
    private TextureViewHandle m_whiteCubeView;

    public IDevice? Device => m_device;

    public SamplerHandle DefaultSampler => m_defaultSampler;

    /// White, because albedo, metallic-roughness and occlusion all MULTIPLY: white is the identity
    /// for an unbound slot.
    public TextureViewHandle WhiteTexture => m_whiteView;

    /// Flat normal: (0.5, 0.5, 1) decodes to the geometric normal.
    public TextureViewHandle NormalTexture => m_normalView;

    /// Black: no unbound slot binds it (an emissive map's neutral is white); a stand in for a
    /// texture that should read nought.
    public TextureViewHandle BlackTexture => m_blackView;

    /// Binds to a device and creates the fallback resources an unbound texture slot needs.
    public Result Initialize(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_queue = device.GetQueue(QueueType.Graphics);
        if (m_queue == null)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        return CreateDefaultResources();
    }

    /// Brings the instance's uniform buffer up to date and hands it back, or invalid when the
    /// material declares no uniforms.
    ///
    /// Exists so a renderer with its own fixed bind group layout can still source packed uniform
    /// data from here rather than duplicating the packing.
    public BufferHandle EnsureUniformBuffer(MaterialInstance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        Material material = instance.Material;
        if (material.UniformDataSize == 0)
        {
            return BufferHandle.Invalid;
        }

        instance.SetSink(this);

        if (instance.IsUniformDirty)
        {
            if (!UpdateUniformBuffer(instance))
            {
                return BufferHandle.Invalid;
            }

            instance.ClearUniformDirty();
        }

        return m_uniformBuffers.TryGetValue(instance, out BufferHandle buffer)
            ? buffer
            : BufferHandle.Invalid;
    }

    /// The layout inferred from the material's properties, cached by content so two materials with
    /// the same property shape share one.
    public BindGroupLayoutHandle GetOrCreateLayout(Material material)
    {
        ArgumentNullException.ThrowIfNull(material);

        ulong hash = ComputeLayoutHash(material);
        if (m_layoutCache.TryGetValue(hash, out BindGroupLayoutHandle cached))
        {
            return cached;
        }

        List<BindGroupLayoutEntry> entries = [];

        bool hasUniforms = false;
        foreach (MaterialPropertyDef property in material.Properties)
        {
            if (property.IsUniform)
            {
                hasUniforms = true;
                break;
            }
        }

        // The vertex stage too: a surface shader's Vertex() reads its material's properties.
        if (hasUniforms && (material.UniformDataSize > 0))
        {
            entries.Add(BindGroupLayoutEntry.UniformBuffer(0,
                ShaderStage.Vertex | ShaderStage.Fragment));
        }

        // Each effect group's buffer, right after the material's (the bind group pushes them at
        // the same positions: WebGPU matches entries by position). An effect block binds at b1 of
        // the material's set; the engine declares one effect per flag and its shaders one (Wind),
        // so a second group would take b2, which no shader declares until effects get registers
        // of their own. Vertex: the effects are vertex effects (the sway).
        uint effectBinding = FirstEffectBinding;
        foreach (MaterialEffectGroup group in material.EffectGroups)
        {
            if (group.UniformSize > 0)
            {
                entries.Add(BindGroupLayoutEntry.UniformBuffer(effectBinding++,
                    ShaderStage.Vertex));
            }
        }

        // Textures and samplers number SEPARATELY: the two occupy different binding spaces on the
        // backends that separate them, and one shared counter would leave holes.
        uint textureBinding = 0;
        uint samplerBinding = 0;
        foreach (MaterialPropertyDef property in material.Properties)
        {
            switch (property.Type)
            {
                case MaterialPropertyType.Texture2D:
                    entries.Add(BindGroupLayoutEntry.SampledTexture(textureBinding++,
                        ShaderStage.Fragment));
                    break;

                case MaterialPropertyType.TextureCube:
                    entries.Add(BindGroupLayoutEntry.SampledTexture(textureBinding++,
                        ShaderStage.Fragment, TextureViewDimension.TextureCube));
                    break;

                case MaterialPropertyType.Sampler:
                    entries.Add(BindGroupLayoutEntry.Sampler(samplerBinding++,
                        ShaderStage.Fragment));
                    break;

                default:

                    // A scalar lives in the uniform buffer, which already has its entry.
                    break;
            }
        }

        // A material declaring nothing at all has no layout to make, which is not a failure: it
        // simply binds nothing.
        if ((entries.Count == 0) || (m_device == null))
        {
            return BindGroupLayoutHandle.Invalid;
        }

        BindGroupLayoutDesc desc = new BindGroupLayoutDesc { Entries = entries.ToArray() };
        if (!m_device.CreateBindGroupLayout(desc).TryGetValue(out BindGroupLayoutHandle layout))
        {
            return BindGroupLayoutHandle.Invalid;
        }

        m_layoutCache[hash] = layout;
        return layout;
    }

    /// Rebuilds whatever is dirty and hands back the instance's bind group, ready to bind.
    ///
    /// layout lets a renderer impose its own; without one the inferred layout is used.
    public BindGroupHandle PrepareInstance(MaterialInstance instance,
        BindGroupLayoutHandle layout = default)
    {
        ArgumentNullException.ThrowIfNull(instance);

        Material material = instance.Material;
        instance.SetSink(this);

        BindGroupLayoutHandle bindGroupLayout = layout.IsValid
            ? layout
            : GetOrCreateLayout(material);
        if (!bindGroupLayout.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        if (instance.IsUniformDirty && HasUniformBuffers(material))
        {
            if (!UpdateUniformBuffer(instance))
            {
                return BindGroupHandle.Invalid;
            }

            instance.ClearUniformDirty();
        }

        instance.SetBindGroupLayout(bindGroupLayout);

        if (instance.IsBindGroupDirty)
        {
            if (!UpdateBindGroup(instance, bindGroupLayout))
            {
                return BindGroupHandle.Invalid;
            }

            instance.ClearBindGroupDirty();
        }

        return m_bindGroups.TryGetValue(instance, out BindGroupHandle group)
            ? group
            : BindGroupHandle.Invalid;
    }

    public BindGroupHandle GetBindGroup(MaterialInstance instance) =>
        m_bindGroups.TryGetValue(instance, out BindGroupHandle group)
            ? group
            : BindGroupHandle.Invalid;

    /// A bind group over the instance's textures and samplers alone, one for every instance with the
    /// same ones: for a shader that reads its constants elsewhere (ShaderFlags.MaterialTable), so
    /// materials that differ only by them bind the same group. It has the material's own layout, its
    /// constant buffers' places filled by one buffer nothing reads. Kept until the last instance that
    /// uses it changes its textures or goes. Invalid when it could not be made.
    public BindGroupHandle PrepareTextureGroup(MaterialInstance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        Material material = instance.Material;
        BindGroupLayoutHandle layout = GetOrCreateLayout(material);
        if (!layout.IsValid || (material.UniformDataSize > UnreadUniformBytes)
            || !EnsureUnreadUniforms())
        {
            return BindGroupHandle.Invalid;
        }

        instance.SetSink(this);
        m_entries.Clear();
        m_identity.Clear();
        m_identity.Add(layout.Key);
        if (!GatherEntries(instance, m_entries, m_identity))
        {
            return BindGroupHandle.Invalid;
        }

        ReadOnlySpan<ulong> identity = CollectionsMarshal.AsSpan(m_identity);
        ulong key = Hashing.HashBytes(MemoryMarshal.AsBytes(identity));
        if (m_textureGroupOf.TryGetValue(instance, out ulong held))
        {
            if (held == key)
            {
                return m_textureGroups[key].Group;
            }

            ReleaseTextureGroup(instance);
        }

        if (!m_textureGroups.TryGetValue(key, out TextureGroup? group))
        {
            BindGroupDesc desc = new BindGroupDesc
            {
                Layout = layout,
                Entries = m_entries.ToArray(),
            };

            if (!m_device!.CreateBindGroup(desc).TryGetValue(out BindGroupHandle created))
            {
                return BindGroupHandle.Invalid;
            }

            group = new TextureGroup(created, identity.ToArray());
            m_textureGroups[key] = group;
        }
        else if (!identity.SequenceEqual(group.Identity))
        {
            // Other textures hashed here: the instance draws with its own group.
            return BindGroupHandle.Invalid;
        }

        group.Users++;
        m_textureGroupOf[instance] = key;
        return group.Group;
    }

    /// How many texture groups are kept (tests, measurements).
    public int TextureGroupCount => m_textureGroups.Count;

    /// The instance's values as its buffers would hold them (colours linear), in whole sixteen byte
    /// rows: its effect groups', the first group last, then its own constants, so a shader finds
    /// both from where the constants begin (ShaderProperties.GenerateEffectDeclaration). Answers
    /// that place, in rows.
    public static uint EncodeConstants(MaterialInstance instance, List<byte> outConstants)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(outConstants);

        Material material = instance.Material;
        ReadOnlySpan<MaterialEffectGroup> groups = material.EffectGroups;
        uint own = 0;
        foreach (MaterialEffectGroup group in groups)
        {
            // A whole row already.
            own += group.UniformSize;
        }

        CollectionsMarshal.SetCount(outConstants,
            (int)(own + ((material.UniformDataSize + 15u) & ~15u)));
        Span<byte> constants = CollectionsMarshal.AsSpan(outConstants);
        constants.Clear();
        uint at = own;
        for (int g = 0; g < groups.Length; g++)
        {
            at -= groups[g].UniformSize;
            Span<byte> values = instance.EffectData(g);
            if ((values.Length != 0) && (values.Length <= groups[g].UniformSize))
            {
                MaterialUniforms.EncodeForGpu(
                    CollectionsMarshal.AsSpan((List<MaterialPropertyDef>)groups[g].Properties),
                    values,
                    constants.Slice((int)at, (int)groups[g].UniformSize));
            }
        }

        if (instance.UniformData.Length != 0)
        {
            MaterialUniforms.EncodeForGpu(material.Properties, instance.UniformData,
                constants[(int)own..]);
        }

        return own / 16;
    }

    // ---- IMaterialInstanceSink ----

    /// Frees the instance's GPU resources IMMEDIATELY.
    ///
    /// Anything that in flight frames may still be binding must have had both its bind group and
    /// its uniform buffer detached for deferred retirement before it dies. Destroying only the
    /// bind group is not enough: the buffer's memory is still in use, which a validating backend
    /// reports on every material hot reload.
    public void ReleaseInstance(MaterialInstance instance)
    {
        if ((instance == null) || (m_device == null))
        {
            return;
        }

        ReleaseTextureGroup(instance);
        if (m_bindGroups.Remove(instance, out BindGroupHandle group))
        {
            m_device.DestroyBindGroup(ref group);
        }

        if (m_uniformBuffers.Remove(instance, out BufferHandle buffer))
        {
            m_device.DestroyBuffer(ref buffer);
        }

        if (m_effectBuffers.Remove(instance, out List<BufferHandle>? buffers))
        {
            for (int i = 0; i < buffers.Count; i++)
            {
                BufferHandle effectBuffer = buffers[i];
                if (effectBuffer.IsValid)
                {
                    m_device.DestroyBuffer(ref effectBuffer);
                }
            }
        }
    }

    /// Hands the instance's effect buffers to the caller (removed from the system) WITHOUT
    /// destroying them, appended to outBuffers: DetachUniformBuffer's twin for the effect groups'
    /// buffers, retired the same way.
    public void DetachEffectBuffers(MaterialInstance instance, List<BufferHandle> outBuffers)
    {
        ArgumentNullException.ThrowIfNull(outBuffers);

        if (instance == null)
        {
            return;
        }

        if (m_effectBuffers.Remove(instance, out List<BufferHandle>? buffers))
        {
            foreach (BufferHandle effectBuffer in buffers)
            {
                if (effectBuffer.IsValid)
                {
                    outBuffers.Add(effectBuffer);
                }
            }
        }
    }

    /// Hands the instance's uniform buffer to the caller WITHOUT destroying it, so the caller can
    /// retire it on its own schedule. The twin of DetachBindGroup, and both are needed together.
    public BufferHandle DetachUniformBuffer(MaterialInstance instance)
    {
        if (instance == null)
        {
            return BufferHandle.Invalid;
        }

        return m_uniformBuffers.Remove(instance, out BufferHandle buffer)
            ? buffer
            : BufferHandle.Invalid;
    }

    public BindGroupHandle DetachBindGroup(MaterialInstance instance)
    {
        if (instance == null)
        {
            return BindGroupHandle.Invalid;
        }

        return m_bindGroups.Remove(instance, out BindGroupHandle group)
            ? group
            : BindGroupHandle.Invalid;
    }

    /// A sampler cache keyed on the combination, so a thousand materials wanting repeat and linear
    /// share one sampler.
    public SamplerHandle GetOrCreateSampler(AddressMode addressU, AddressMode addressV,
        FilterMode minFilter = FilterMode.Linear, FilterMode magFilter = FilterMode.Linear,
        MipmapFilterMode mipmapFilter = MipmapFilterMode.Linear)
    {
        ulong key = (ulong)addressU | ((ulong)addressV << 4) | ((ulong)minFilter << 8)
            | ((ulong)magFilter << 12) | ((ulong)mipmapFilter << 16);

        if (m_samplerCache.TryGetValue(key, out SamplerHandle cached))
        {
            return cached;
        }

        if (m_device == null)
        {
            return m_defaultSampler;
        }

        SamplerDesc desc = new SamplerDesc
        {
            AddressU = addressU,
            AddressV = addressV,
            AddressW = AddressMode.Repeat,
            MinFilter = minFilter,
            MagFilter = magFilter,
            MipmapFilter = mipmapFilter,
        };

        // A device that cannot make one is not worth failing a draw over: the default sampler is
        // wrong rather than absent, and absent is a black screen.
        if (!m_device.CreateSampler(desc).TryGetValue(out SamplerHandle sampler))
        {
            return m_defaultSampler;
        }

        m_samplerCache[key] = sampler;
        return sampler;
    }

    public void Dispose() => Shutdown();

    // ---- internals ----

    private Result CreateDefaultResources()
    {
        if (m_device == null)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        // REPEAT, which is the glTF default and what assets actually rely on: a model whose V
        // coordinates run past one has the whole texture smeared into its edge rows under clamp. A
        // material wanting clamp asks for it per sampler.
        SamplerDesc samplerDesc = new SamplerDesc
        {
            AddressU = AddressMode.Repeat,
            AddressV = AddressMode.Repeat,
            AddressW = AddressMode.Repeat,
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_defaultSampler = sampler;

        if (!CreateTexture1x1(new Color32(255, 255, 255, 255), out m_whiteTexture,
                out m_whiteView)
            || !CreateTexture1x1(new Color32(128, 128, 255, 255), out m_normalTexture,
                out m_normalView)
            || !CreateTexture1x1(new Color32(0, 0, 0, 255), out m_blackTexture, out m_blackView)
            || !CreateTexture1x1(new Color32(255, 255, 255, 255), out m_whiteCubeTexture,
                out m_whiteCubeView, true))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        return Result.Ok;
    }

    /// A 1x1 texture of one colour; cube makes it six layers seen as a cube.
    private bool CreateTexture1x1(Color32 color, out TextureHandle outTexture,
        out TextureViewHandle outView, bool cube = false)
    {
        outTexture = TextureHandle.Invalid;
        outView = TextureViewHandle.Invalid;
        if ((m_device == null) || (m_queue == null))
        {
            return false;
        }

        uint layers = cube ? 6u : 1u;

        TextureDesc desc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = TextureFormat.RGBA8Unorm,
            Width = 1,
            Height = 1,
            ArrayLayerCount = layers,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = cube ? "1x1.cube" : "1x1",
        };

        if (!m_device.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return false;
        }

        outTexture = texture;

        byte[] pixel = [color.R, color.G, color.B, color.A];
        if (m_queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch)
            && (batch != null))
        {
            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = 4,
                RowsPerImage = 1,
            };

            for (uint layer = 0; layer < layers; layer++)
            {
                batch.WriteTexture(texture, pixel, layout, new Extent3D(1, 1, 1), 0, layer);
            }

            _ = batch.Submit();
            m_queue.DestroyTransferBatch(ref batch);
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Dimension = cube ? TextureViewDimension.TextureCube : TextureViewDimension.Texture2D,
            ArrayLayerCount = layers,
        };

        if (!m_device.CreateTextureView(texture, viewDesc).TryGetValue(out TextureViewHandle view))
        {
            return false;
        }

        outView = view;
        return true;
    }

    /// Whether the material has a uniform buffer of any kind: its own or an effect group's.
    private static bool HasUniformBuffers(Material material)
    {
        if (material.UniformDataSize > 0)
        {
            return true;
        }

        foreach (MaterialEffectGroup group in material.EffectGroups)
        {
            if (group.UniformSize > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// The instance's effect group buffers, created on first use and written from its values.
    private bool UpdateEffectBuffers(MaterialInstance instance)
    {
        Material material = instance.Material;
        if (material.EffectGroupCount == 0)
        {
            return true;
        }

        if (m_device == null)
        {
            return false;
        }

        if (!m_effectBuffers.TryGetValue(instance, out List<BufferHandle>? buffers))
        {
            buffers = [];
            m_effectBuffers[instance] = buffers;
        }

        while (buffers.Count < material.EffectGroupCount)
        {
            buffers.Add(BufferHandle.Invalid);
        }

        for (int g = 0; g < material.EffectGroupCount; g++)
        {
            MaterialEffectGroup group = material.GetEffectGroup(g);
            if (group.UniformSize == 0)
            {
                continue;
            }

            if (!buffers[g].IsValid)
            {
                BufferDesc desc = new BufferDesc
                {
                    // A whole row already (Material.SetEffectGroup).
                    Size = group.UniformSize,
                    Usage = BufferUsage.Uniform,
                    Memory = MemoryLocation.CpuToGpu,
                    Label = "material-effect-uniforms",
                };

                if (!m_device.CreateBuffer(desc).TryGetValue(out BufferHandle created))
                {
                    return false;
                }

                buffers[g] = created;
            }

            Span<byte> data = instance.EffectData(g);
            if ((data.Length > 0) && (data.Length <= (int)group.UniformSize))
            {
                WriteMapped(buffers[g], (int)group.UniformSize, gpu =>
                    MaterialUniforms.EncodeForGpu(
                        CollectionsMarshal.AsSpan((List<MaterialPropertyDef>)group.Properties),
                        instance.EffectData(g), gpu));
            }
        }

        return true;
    }

    private bool UpdateUniformBuffer(MaterialInstance instance)
    {
        Material material = instance.Material;
        if (!UpdateEffectBuffers(instance))
        {
            return false;
        }

        if (material.UniformDataSize == 0)
        {
            return true;
        }

        if (m_device == null)
        {
            return false;
        }

        if (!m_uniformBuffers.TryGetValue(instance, out BufferHandle buffer))
        {
            BufferDesc desc = new BufferDesc
            {
                // Rounded to sixteen: a constant buffer is padded to a sixteen byte multiple on
                // every API, and the BOUND RANGE has to cover that even when the declared
                // properties sum to less. A float4 plus two floats is twenty four bytes of data
                // in a thirty two byte buffer.
                Size = (material.UniformDataSize + 15ul) & ~15ul,
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,

                // LABELLED, because these are handed out by DetachUniformBuffer for a caller to
                // retire later: one that goes astray is an anonymous small allocation in a leak
                // report, with nothing on it to say where it came from.
                Label = "material-uniforms",
            };

            if (!m_device.CreateBuffer(desc).TryGetValue(out BufferHandle created))
            {
                return false;
            }

            buffer = created;
            m_uniformBuffers[instance] = buffer;
        }

        if (instance.UniformData.Length == 0)
        {
            return true;
        }

        // The authored colours decoded on the way (sRGB to linear).
        int size = (int)((material.UniformDataSize + 15u) & ~15u);
        WriteMapped(buffer, size, gpu =>
            MaterialUniforms.EncodeForGpu(material.Properties, instance.UniformData, gpu));
        return true;
    }

    /// Maps a buffer, hands the mapped bytes to write as a SPAN, and unmaps.
    ///
    /// The Beef passed the raw `uint8*` straight into EncodeForGpu, which then trusted the caller
    /// that it was big enough. A span carries its length, so the copy inside is bounded by the
    /// buffer's real size rather than by a promise.
    private void WriteMapped(BufferHandle buffer, int size, Action<Span<byte>> write)
    {
        if (m_device == null)
        {
            return;
        }

        unsafe
        {
            void* mapped = m_device.Map(buffer);
            if (mapped == null)
            {
                return;
            }

            write(new Span<byte>(mapped, size));
            m_device.Unmap(buffer);
        }
    }

    /// The instance's bind group entries, in its layout's order. With an `identity` they are a
    /// texture group's: the constant buffers are the unread one, and `identity` takes every texture's
    /// and sampler's handle.
    private bool GatherEntries(MaterialInstance instance, List<BindGroupEntry> entries,
        List<ulong>? identity)
    {
        Material material = instance.Material;
        bool textureGroup = identity != null;
        if (textureGroup)
        {
            if (material.UniformDataSize > 0)
            {
                entries.Add(BindGroupEntry.BufferEntry(m_unreadUniforms, 0,
                    material.UniformDataSize));
            }
        }
        else if (m_uniformBuffers.TryGetValue(instance, out BufferHandle buffer))
        {
            entries.Add(BindGroupEntry.BufferEntry(buffer, 0, material.UniformDataSize));
        }

        // The effect groups' buffers, in the layout's order (GetOrCreateLayout).
        if (material.EffectGroupCount > 0)
        {
            _ = m_effectBuffers.TryGetValue(instance, out List<BufferHandle>? buffers);
            for (int g = 0; g < material.EffectGroupCount; g++)
            {
                MaterialEffectGroup group = material.GetEffectGroup(g);
                if (group.UniformSize == 0)
                {
                    continue;
                }

                if (textureGroup)
                {
                    if (group.UniformSize > UnreadUniformBytes)
                    {
                        return false;
                    }

                    entries.Add(BindGroupEntry.BufferEntry(m_unreadUniforms, 0,
                        group.UniformSize));
                    continue;
                }

                if ((buffers == null) || (g >= buffers.Count) || !buffers[g].IsValid)
                {
                    // Never written: the layout's entry would go unfilled.
                    return false;
                }

                entries.Add(BindGroupEntry.BufferEntry(buffers[g], 0, group.UniformSize));
            }
        }

        for (int index = 0; index < material.PropertyCount; index++)
        {
            MaterialPropertyDef property = material.GetProperty(index);

            if (property.IsTexture)
            {
                TextureViewHandle view = instance.GetTexture(index);
                if (!view.IsValid)
                {
                    view = (property.Type == MaterialPropertyType.TextureCube)
                        ? m_whiteCubeView
                        : NeutralTextureFor(property.Name);
                }

                if (view.IsValid)
                {
                    entries.Add(BindGroupEntry.TextureEntry(view));
                    identity?.Add(view.Key);
                }
            }
            else if (property.IsSampler)
            {
                SamplerHandle sampler = instance.GetSampler(index);
                if (!sampler.IsValid)
                {
                    sampler = GetOrCreateSampler(material.SamplerU, material.SamplerV);
                }

                if (!sampler.IsValid)
                {
                    sampler = m_defaultSampler;
                }

                if (sampler.IsValid)
                {
                    entries.Add(BindGroupEntry.SamplerEntry(sampler));
                    identity?.Add(sampler.Key);
                }
            }
        }

        return entries.Count != 0;
    }

    private bool EnsureUnreadUniforms()
    {
        if (m_unreadUniforms.IsValid)
        {
            return true;
        }

        BufferDesc desc = new BufferDesc
        {
            Size = UnreadUniformBytes,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
            Label = "material.unread",
        };

        return (m_device != null)
            && m_device.CreateBuffer(desc).TryGetValue(out m_unreadUniforms);
    }

    /// Lets go of the instance's texture group, destroyed with its last user.
    private void ReleaseTextureGroup(MaterialInstance instance)
    {
        if (!m_textureGroupOf.Remove(instance, out ulong key)
            || !m_textureGroups.TryGetValue(key, out TextureGroup? group))
        {
            return;
        }

        if (--group.Users == 0)
        {
            // The device keeps it for the frames in flight.
            BindGroupHandle doomed = group.Group;
            m_device!.DestroyBindGroup(ref doomed);
            _ = m_textureGroups.Remove(key);
        }
    }

    private bool UpdateBindGroup(MaterialInstance instance, BindGroupLayoutHandle layout)
    {
        List<BindGroupEntry> entries = [];
        if ((m_device == null) || !GatherEntries(instance, entries, null))
        {
            return false;
        }

        if (m_bindGroups.Remove(instance, out BindGroupHandle old))
        {
            // An in flight frame may still be binding the group being replaced: the device keeps
            // it until that frame has run.
            m_device.DestroyBindGroup(ref old);
        }

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = layout,
            Entries = entries.ToArray(),
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle created))
        {
            return false;
        }

        m_bindGroups[instance] = created;
        return true;
    }

    /// What an unbound texture slot binds instead, chosen by INTENT rather than by convenience: a
    /// normal map must decode to the geometric normal, and everything else multiplies its factor
    /// so white is identity. An emissive map too (glTF: emission is factor times texture, the
    /// texture white when absent): a glow authored as a colour alone shows, and a material that
    /// does not glow has a black EmissiveColor.
    ///
    /// Matched on a substring that skips the first letter, so "NormalMap" and "normalMap" both hit
    /// without a case fold.
    private TextureViewHandle NeutralTextureFor(string name) =>
        name.Contains("ormal", StringComparison.Ordinal) ? m_normalView : m_whiteView;

    private static ulong ComputeLayoutHash(Material material)
    {
        ulong hash = 17UL;

        // Unchecked, because this folds content and MUST be allowed to wrap.
        hash = unchecked((hash * 31) + material.UniformDataSize);
        foreach (MaterialPropertyDef property in material.Properties)
        {
            hash = unchecked((hash * 31) + (ulong)property.Type);
            hash = unchecked((hash * 31) + property.Binding);
        }

        // Each effect group adds a binding: a material with one is another layout.
        ulong effectBindings = 0;
        foreach (MaterialEffectGroup group in material.EffectGroups)
        {
            effectBindings += (group.UniformSize > 0) ? 1ul : 0ul;
        }

        return unchecked((hash * 31) + 0x9E37 + effectBindings);
    }

    private void Shutdown()
    {
        if (m_device == null)
        {
            return;
        }

        foreach (BindGroupHandle entry in m_bindGroups.Values)
        {
            BindGroupHandle doomed = entry;
            m_device.DestroyBindGroup(ref doomed);
        }

        foreach (BufferHandle entry in m_uniformBuffers.Values)
        {
            BufferHandle buffer = entry;
            m_device.DestroyBuffer(ref buffer);
        }

        foreach (List<BufferHandle> list in m_effectBuffers.Values)
        {
            foreach (BufferHandle entry in list)
            {
                BufferHandle effectBuffer = entry;
                if (effectBuffer.IsValid)
                {
                    m_device.DestroyBuffer(ref effectBuffer);
                }
            }
        }

        foreach (BindGroupLayoutHandle entry in m_layoutCache.Values)
        {
            BindGroupLayoutHandle layout = entry;
            m_device.DestroyBindGroupLayout(ref layout);
        }

        foreach (SamplerHandle entry in m_samplerCache.Values)
        {
            SamplerHandle sampler = entry;
            m_device.DestroySampler(ref sampler);
        }

        foreach (TextureGroup entry in m_textureGroups.Values)
        {
            BindGroupHandle doomed = entry.Group;
            m_device.DestroyBindGroup(ref doomed);
        }

        if (m_unreadUniforms.IsValid)
        {
            m_device.DestroyBuffer(ref m_unreadUniforms);
        }

        m_textureGroups.Clear();
        m_textureGroupOf.Clear();
        m_effectBuffers.Clear();
        m_bindGroups.Clear();
        m_uniformBuffers.Clear();
        m_layoutCache.Clear();
        m_samplerCache.Clear();

        // Views before their textures: a view refers to one, and a validating backend objects to
        // outliving it.
        if (m_whiteView.IsValid)
        {
            m_device.DestroyTextureView(ref m_whiteView);
        }

        if (m_normalView.IsValid)
        {
            m_device.DestroyTextureView(ref m_normalView);
        }

        if (m_blackView.IsValid)
        {
            m_device.DestroyTextureView(ref m_blackView);
        }

        if (m_whiteCubeView.IsValid)
        {
            m_device.DestroyTextureView(ref m_whiteCubeView);
        }

        if (m_whiteTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_whiteTexture);
        }

        if (m_normalTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_normalTexture);
        }

        if (m_blackTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_blackTexture);
        }

        if (m_whiteCubeTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_whiteCubeTexture);
        }

        if (m_defaultSampler.IsValid)
        {
            m_device.DestroySampler(ref m_defaultSampler);
        }

        m_device = null;
        m_queue = null;
    }

    /// A bind group shared by every instance with the same textures and samplers.
    private sealed class TextureGroup
    {
        public TextureGroup(BindGroupHandle group, ulong[] identity)
        {
            Group = group;
            Identity = identity;
        }

        public BindGroupHandle Group { get; }

        /// The layout's, textures' and samplers' handles.
        public ulong[] Identity { get; }

        public uint Users { get; set; }
    }
}
