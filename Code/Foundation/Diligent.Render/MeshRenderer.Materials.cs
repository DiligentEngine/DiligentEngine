using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Materials;
using Diligent.RHI;

namespace Diligent.Render;

/// MeshRenderer: the material instances it keeps, the per entity override instances, and the
/// release paths that let a frame in flight finish with what it has bound.
public sealed partial class MeshRenderer
{
    /// The threshold the built in shadow and pick programs test a cut-out's albedo alpha against
    /// (GpuCutoutPush). The forward cuts out where albedo alpha times base colour alpha falls
    /// below AlphaCutoff, so the albedo alone is tested against AlphaCutoff over the base alpha;
    /// a clear base colour cuts out everything.
    public static float CutoutThreshold(MaterialInstance instance)
    {
        float cutoff = System.Math.Clamp(UniformFloat(instance, "AlphaCutoff", 0, 0.5f), 0.0f,
            1.0f);
        float baseAlpha = System.Math.Clamp(UniformFloat(instance, "BaseColor", 3, 1.0f), 0.0f,
            1.0f);
        return (baseAlpha > 0.0f) ? System.Math.Min(cutoff / baseAlpha, 2.0f) : 2.0f;
    }

    /// A float of an instance's uniform block, by property name, or `fallback` where the
    /// material has no such property (a custom shader that declares none).
    private static float UniformFloat(MaterialInstance instance, string name, int component,
        float fallback)
    {
        ArgumentNullException.ThrowIfNull(instance);

        Material material = instance.Material;
        if (material == null)
        {
            return fallback;
        }

        if (!material.FindProperty(name, out MaterialPropertyDef property) || !property.IsUniform)
        {
            return fallback;
        }

        Span<byte> values = instance.UniformData;
        int at = (int)property.Offset + (component * sizeof(float));
        if ((((component + 1) * sizeof(float)) > (int)property.Size)
            || ((at + sizeof(float)) > values.Length))
        {
            return fallback;
        }

        return MemoryMarshal.Read<float>(values[at..]);
    }

    /// The instance this renderer keeps for a material, created on first sight. It carries the
    /// per use overrides and its group is cached by the material system.
    private MaterialInstance InstanceFor(Material material)
    {
        if (m_instances.TryGetValue(material.Uid, out InstanceEntry existing))
        {
            existing.LastFrame = m_frameClock;
            m_instances[material.Uid] = existing;
            return existing.Instance;
        }

        MaterialInstance instance = new MaterialInstance(material);
        m_instances[material.Uid] = new InstanceEntry
        {
            Instance = instance,
            LastFrame = m_frameClock,
        };

        return instance;
    }

    /// The instance a mesh with material overrides draws `slot` with: one of its own per
    /// (entity, slot), its overrides applied again over the material's values whenever their
    /// version changes; the shared instance when none of its overrides is for `slot`.
    private MaterialInstance InstanceFor(MeshRenderData md, uint slot, Material material)
    {
        ReadOnlySpan<MaterialPropertyOverride> overrides = md.Overrides.Span;
        bool overridden = false;
        for (int i = 0; (i < overrides.Length) && !overridden; i++)
        {
            overridden = overrides[i].Slot == slot;
        }

        if (!overridden)
        {
            return InstanceFor(material);
        }

        ulong key = OverrideKey(md.Scene, md.EntityId, slot);
        if (m_overrideInstances.TryGetValue(key, out OverrideInstance entry)
            && ((entry.Scene != md.Scene) || (entry.EntityId != md.EntityId)
                || (entry.Slot != slot) || (entry.MaterialUid != material.Uid)))
        {
            // Another mesh mixed to this key, or the slot's material changed: start over with
            // the new one.
            ReleaseInstance(entry.Instance);
            _ = m_overrideInstances.Remove(key);
        }

        if (!m_overrideInstances.TryGetValue(key, out entry))
        {
            entry = new OverrideInstance
            {
                Scene = md.Scene,
                EntityId = md.EntityId,
                Slot = slot,
                MaterialUid = material.Uid,
                Instance = new MaterialInstance(material),
            };
        }

        entry.LastFrame = m_frameClock;
        if (!entry.Applied || (entry.Version != md.OverrideVersion))
        {
            // Back to the material's own values, then this slot's overrides over them. A name
            // `Effect.Property` (`Wind.Strength`) reaches the material's effect group: the
            // instance's setters route it there. This instance is the forward pass's alone: the
            // shadow and pick passes draw with the shared material's (MeshRenderData.Overrides),
            // and the variant follows the shared material's gate (MaterialEffectFlags), so an
            // override changes how an active effect moves the visible mesh, not whether it is on.
            MaterialInstance instance = entry.Instance!;
            foreach (MaterialPropertyDef def in material.Properties)
            {
                if (def.IsUniform)
                {
                    instance.ResetProperty(def.Name);
                }
            }

            instance.ResetEffects();
            foreach (MaterialPropertyOverride o in overrides)
            {
                if ((o.Slot != slot) || (o.Name == null))
                {
                    continue;
                }

                if (o.Size == sizeof(float))
                {
                    instance.SetFloat(o.Name, o.Value.X);
                }
                else
                {
                    instance.SetFloat4(o.Name, o.Value);
                }
            }

            entry.Version = md.OverrideVersion;
            entry.Applied = true;
        }

        // The entry is a STRUCT: the dictionary takes the changed copy back, where the Beef
        // held a pointer into its own storage and wrote through it.
        m_overrideInstances[key] = entry;
        return entry.Instance!;
    }

    /// An override instance's key: the scene, the entity and the slot mixed into one, the
    /// entry's own fields telling a collision apart.
    private static ulong OverrideKey(ulong scene, ulong entityId, uint slot)
    {
        Span<ulong> identity = [scene, entityId, slot];
        return Hashing.HashBytes(MemoryMarshal.AsBytes(identity));
    }

    /// Releases an instance's group and uniform buffer (the device keeps them while frames in
    /// flight bind them), and drops the instance.
    private void ReleaseInstance(MaterialInstance? instance)
    {
        if (instance == null)
        {
            return;
        }

        m_materialTable.Forget(instance, m_frameClock);
        ReleaseBindGroup(m_materials.DetachBindGroup(instance));
        ReleaseBuffer(m_materials.DetachUniformBuffer(instance));
        ReleaseEffectBuffers(instance);
        instance.Dispose();
    }

    /// Drops the override instances no draw has used for longer than the frames in flight:
    /// the overrides were cleared, or the entity has gone.
    private void PruneOverrideInstances()
    {
        if (m_overrideInstances.Count == 0)
        {
            return;
        }

        List<ulong> stale = [];
        foreach (KeyValuePair<ulong, OverrideInstance> pair in m_overrideInstances)
        {
            if ((m_frameClock - pair.Value.LastFrame) > m_framesInFlight + 1)
            {
                stale.Add(pair.Key);
            }
        }

        foreach (ulong key in stale)
        {
            ReleaseInstance(m_overrideInstances[key].Instance);
            _ = m_overrideInstances.Remove(key);
        }
    }

    /// Drops the instances of materials nothing has drawn for a long while.
    ///
    /// A material here is BORROWED and not reference counted, so there is no moment at which
    /// the renderer is told one has gone. Ageing them out is what keeps a group from holding
    /// destroyed texture views alive forever after a hot reload; the cost of a wrong guess is
    /// rebuilding a group, not a fault.
    private void PruneStaleMaterialInstances()
    {
        if (m_instances.Count == 0)
        {
            return;
        }

        List<ulong> stale = [];
        foreach (KeyValuePair<ulong, InstanceEntry> pair in m_instances)
        {
            if ((m_frameClock - pair.Value.LastFrame) > InstanceEvictFrames)
            {
                stale.Add(pair.Key);
            }
        }

        foreach (ulong key in stale)
        {
            InstanceEntry entry = m_instances[key];

            // The group may still be bound by a frame in flight: the device keeps it, and the
            // buffer with it, until it is done.
            m_materialTable.Forget(entry.Instance, m_frameClock);
            ReleaseBindGroup(m_materials.DetachBindGroup(entry.Instance));
            ReleaseBuffer(m_materials.DetachUniformBuffer(entry.Instance));
            ReleaseEffectBuffers(entry.Instance);
            _ = m_instances.Remove(key);
            entry.Instance.Dispose();
        }
    }

    /// Destroys a replaced group, which the device keeps while a frame in flight uses it.
    private void ReleaseBindGroup(BindGroupHandle group)
    {
        if (group.IsValid)
        {
            m_device.DestroyBindGroup(ref group);
        }
    }

    /// Releases an instance's effect group buffers (MaterialSystem.DetachEffectBuffers).
    private void ReleaseEffectBuffers(MaterialInstance instance)
    {
        List<BufferHandle> buffers = [];
        m_materials.DetachEffectBuffers(instance, buffers);
        foreach (BufferHandle buffer in buffers)
        {
            ReleaseBuffer(buffer);
        }
    }

    /// Destroys a released buffer, which the device keeps while a frame in flight uses it.
    private void ReleaseBuffer(BufferHandle buffer)
    {
        if (buffer.IsValid)
        {
            m_device.DestroyBuffer(ref buffer);
        }
    }
}
