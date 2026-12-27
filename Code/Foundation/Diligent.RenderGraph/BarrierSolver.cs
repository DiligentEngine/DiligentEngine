using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.RenderGraph;

/// Works out and emits the barriers between passes.
///
/// State is tracked at TWO levels. Per resource handle, which is what a buffer needs and what a
/// texture's convenience answers come from; and per GPU TEXTURE with subresource granularity,
/// which is the source of truth. The texture level is keyed on the texture itself rather than on
/// the handle, so two handles that ended up backed by the same texture, which pooling and aliasing
/// both produce, agree about its state instead of each barriering it out from under the other.
public sealed class BarrierSolver
{
    private const uint AllRemaining = 0xFFFFFFFF;

    private readonly Dictionary<int, ResourceState> m_resourceStates = [];

    /// Keyed by the texture's handle: identity is exactly what this needs, and a handle never
    /// names another texture.
    private readonly Dictionary<TextureHandle, SubresourceStateTracker> m_textureStates = [];

    /// The trackers of the last frame's textures, for this frame's: one made anew per texture per
    /// frame was garbage every frame.
    private readonly List<SubresourceStateTracker> m_freeTrackers = [];
    private readonly List<TextureBarrier> m_textureBarriers = [];
    private readonly List<BufferBarrier> m_bufferBarriers = [];

    /// Starts a frame's tracking from the resource list.
    ///
    /// A persistent resource resumes from what it ended the last frame in; an imported one from
    /// whatever its owner says; and a transient one from UNDEFINED, always, so its first access is
    /// a real transition rather than a silent assumption about a pooled texture's contents.
    public void Reset(ReadOnlySpan<RenderGraphResource?> resources)
    {
        m_resourceStates.Clear();
        foreach (SubresourceStateTracker tracker in m_textureStates.Values)
        {
            m_freeTrackers.Add(tracker);
        }

        m_textureStates.Clear();

        for (int i = 0; i < resources.Length; i++)
        {
            RenderGraphResource? resource = resources[i];
            if (resource == null)
            {
                continue;
            }

            ResourceState initialState = ResourceState.Undefined;
            if ((resource.Lifetime == RGResourceLifetime.Persistent)
                && (resource.PersistentData != null))
            {
                initialState = resource.PersistentData.FirstFrame
                    ? ResourceState.Undefined
                    : resource.PersistentData.LastKnownState;
            }
            else if (resource.Lifetime == RGResourceLifetime.Imported)
            {
                initialState = resource.LastKnownState;
            }

            m_resourceStates[i] = initialState;

            if ((resource.ResourceType != RGResourceType.Texture) || !resource.Texture.IsValid)
            {
                continue;
            }

            if (m_textureStates.TryGetValue(resource.Texture,
                out SubresourceStateTracker? existing))
            {
                // The SAME GPU texture through another handle, so the two unify rather than
                // tracking it twice and disagreeing.
                if ((initialState == ResourceState.Undefined) && existing.IsUniform
                    && (existing.UniformState != ResourceState.Undefined))
                {
                    m_resourceStates[i] = existing.UniformState;
                }
                else if (initialState != ResourceState.Undefined)
                {
                    existing.SetAll(initialState);
                }

                continue;
            }

            SubresourceStateTracker tracker = NewTracker(resource.TotalMipLevels,
                resource.TotalArrayLayers, initialState);

            // A persistent resource that ended the last frame with its subresources disagreeing
            // resumes exactly that, rather than being flattened to one state it was never in.
            if ((resource.Lifetime == RGResourceLifetime.Persistent)
                && (resource.PersistentData != null)
                && !resource.PersistentData.FirstFrame
                && (resource.PersistentData.SubresourceStates.Count > 0))
            {
                tracker.InitFromStates(resource.PersistentData.SubresourceStates, initialState);
            }

            m_textureStates[resource.Texture] = tracker;
        }
    }

    /// The barriers a pass needs BEFORE it runs.
    public void EmitBarriers(RenderGraphPass pass, ReadOnlySpan<RenderGraphResource?> resources,
        ICommandEncoder encoder)
    {
        ArgumentNullException.ThrowIfNull(pass);

        m_textureBarriers.Clear();
        m_bufferBarriers.Clear();

        foreach (RGResourceAccess access in pass.Accesses)
        {
            if (!access.Handle.IsValid)
            {
                continue;
            }

            int index = (int)access.Handle.Index;
            if (index >= resources.Length)
            {
                continue;
            }

            RenderGraphResource? resource = resources[index];
            if (resource == null)
            {
                continue;
            }

            ResourceState requiredState = access.ToResourceState();

            // A read write access barriers even when the state already matches: the hazard is
            // between the two uses of it, not between two states.
            bool isReadWrite = access.IsRead && access.IsWrite;

            if ((resource.ResourceType == RGResourceType.Texture) && resource.Texture.IsValid)
            {
                if (!m_textureStates.TryGetValue(resource.Texture,
                    out SubresourceStateTracker? tracker))
                {
                    continue;
                }

                EmitTextureBarriers(tracker, resource.Texture, access.Subresource, requiredState,
                    isReadWrite);
                tracker.SetState(access.Subresource, requiredState);
                m_resourceStates[index] = requiredState;
            }
            else if ((resource.ResourceType == RGResourceType.Buffer) && resource.Buffer.IsValid)
            {
                ResourceState currentState = ResourceState.Undefined;
                if (m_resourceStates.TryGetValue(index, out ResourceState stored))
                {
                    currentState = stored;
                }

                if (currentState == requiredState)
                {
                    continue;
                }

                BufferBarrier barrier = new BufferBarrier();
                barrier.Buffer = resource.Buffer;
                barrier.OldState = currentState;
                barrier.NewState = requiredState;
                m_bufferBarriers.Add(barrier);

                m_resourceStates[index] = requiredState;
            }
        }

        FlushBarriers(encoder);
    }

    /// After a pass runs, moves whatever it wrote and was marked readable into a shader read, so a
    /// bind group OUTSIDE the graph can sample it without the caller knowing what state the graph
    /// happened to leave it in.
    public void EmitReadableAfterWriteBarriers(RenderGraphPass pass,
        ReadOnlySpan<RenderGraphResource?> resources, ICommandEncoder encoder)
    {
        ArgumentNullException.ThrowIfNull(pass);

        m_textureBarriers.Clear();
        m_bufferBarriers.Clear();

        foreach (RGResourceAccess access in pass.Accesses)
        {
            if (!access.IsWrite || !access.Handle.IsValid)
            {
                continue;
            }

            int index = (int)access.Handle.Index;
            if (index >= resources.Length)
            {
                continue;
            }

            RenderGraphResource? resource = resources[index];
            if ((resource == null) || !resource.ReadableAfterWrite)
            {
                continue;
            }

            if ((resource.ResourceType != RGResourceType.Texture) || !resource.Texture.IsValid)
            {
                continue;
            }

            if (!m_textureStates.TryGetValue(resource.Texture,
                out SubresourceStateTracker? tracker))
            {
                continue;
            }

            EmitTextureBarriers(tracker, resource.Texture, access.Subresource,
                ResourceState.ShaderRead, false);
            tracker.SetState(access.Subresource, ResourceState.ShaderRead);
            m_resourceStates[index] = ResourceState.ShaderRead;
        }

        FlushBarriers(encoder);
    }

    /// Moves whatever asked for a final state into it, which is how an imported resource is handed
    /// back to its owner in the state that owner expects. Run at the end of the graph for whatever
    /// EmitFinalTransition has not already moved (a no-op for those).
    public void EmitFinalTransitions(ReadOnlySpan<RenderGraphResource?> resources,
        ICommandEncoder encoder)
    {
        m_textureBarriers.Clear();
        m_bufferBarriers.Clear();
        for (int i = 0; i < resources.Length; i++)
        {
            QueueFinalTransition(i, resources[i]);
        }

        FlushBarriers(encoder);
    }

    /// Moves one imported resource into its final state now, right after its last pass: a later
    /// view of the same frame may sample it without declaring it (a render texture a camera drew,
    /// shown by a sprite or a UI image in the next view).
    public void EmitFinalTransition(int index, ReadOnlySpan<RenderGraphResource?> resources,
        ICommandEncoder encoder)
    {
        if ((index < 0) || (index >= resources.Length))
        {
            return;
        }

        m_textureBarriers.Clear();
        m_bufferBarriers.Clear();
        QueueFinalTransition(index, resources[index]);
        FlushBarriers(encoder);
    }

    /// Writes what was tracked back onto the resources, so the next frame resumes rather than
    /// rediscovering.
    public void UpdatePersistentStates(ReadOnlySpan<RenderGraphResource?> resources)
    {
        for (int i = 0; i < resources.Length; i++)
        {
            RenderGraphResource? resource = resources[i];
            if (resource == null)
            {
                continue;
            }

            if ((resource.ResourceType == RGResourceType.Texture) && resource.Texture.IsValid)
            {
                if (!m_textureStates.TryGetValue(resource.Texture,
                    out SubresourceStateTracker? tracker))
                {
                    continue;
                }

                if (tracker.IsUniform)
                {
                    resource.LastKnownState = tracker.UniformState;
                    if (resource.PersistentData != null)
                    {
                        resource.PersistentData.LastKnownState = tracker.UniformState;
                        resource.PersistentData.FirstFrame = false;
                        resource.PersistentData.SubresourceStates.Clear();
                    }

                    continue;
                }

                // Diverged, so the single state is only the first subresource's and the whole
                // picture has to be carried over.
                resource.LastKnownState = tracker.GetState(0, 0);
                if (resource.PersistentData != null)
                {
                    resource.PersistentData.LastKnownState = tracker.GetState(0, 0);
                    resource.PersistentData.FirstFrame = false;
                    tracker.CopyStates(resource.PersistentData.SubresourceStates);
                }
            }
            else if (m_resourceStates.TryGetValue(i, out ResourceState state))
            {
                resource.LastKnownState = state;
                if (resource.PersistentData != null)
                {
                    resource.PersistentData.LastKnownState = state;
                    resource.PersistentData.FirstFrame = false;
                }
            }
        }
    }

    public ResourceState GetState(int resourceIndex)
    {
        if (m_resourceStates.TryGetValue(resourceIndex, out ResourceState state))
        {
            return state;
        }

        return ResourceState.Undefined;
    }

    public ResourceState GetTextureState(TextureHandle texture)
    {
        if (!texture.IsValid)
        {
            return ResourceState.Undefined;
        }

        if (m_textureStates.TryGetValue(texture, out SubresourceStateTracker? tracker))
        {
            return tracker.IsUniform ? tracker.UniformState : tracker.GetState(0, 0);
        }

        return ResourceState.Undefined;
    }

    /// A tracker for a texture this frame: one the last frame let go, started anew, or a fresh one.
    private SubresourceStateTracker NewTracker(uint mipCount, uint layerCount,
        ResourceState initialState)
    {
        if (m_freeTrackers.Count == 0)
        {
            return new SubresourceStateTracker(mipCount, layerCount, initialState);
        }

        SubresourceStateTracker tracker = m_freeTrackers[^1];
        m_freeTrackers.RemoveAt(m_freeTrackers.Count - 1);
        tracker.Begin(mipCount, layerCount, initialState);
        return tracker;
    }

    /// The tracker itself, for a caller that needs the whole subresource picture. BORROWED, and
    /// only until the next Reset, which uses it again for another texture.
    public SubresourceStateTracker? GetTextureTracker(TextureHandle texture)
    {
        if (!texture.IsValid)
        {
            return null;
        }

        if (m_textureStates.TryGetValue(texture, out SubresourceStateTracker? tracker))
        {
            return tracker;
        }

        return null;
    }

    private void QueueFinalTransition(int index, RenderGraphResource? resource)
    {
        if ((resource == null) || (resource.FinalState == null) || !resource.Texture.IsValid)
        {
            return;
        }

        if (!m_textureStates.TryGetValue(resource.Texture,
            out SubresourceStateTracker? tracker))
        {
            return;
        }

        ResourceState finalState = resource.FinalState.Value;
        EmitTextureBarriers(tracker, resource.Texture, RGSubresourceRange.All, finalState, false);
        tracker.SetAll(finalState);
        m_resourceStates[index] = finalState;
    }

    /// One barrier for the whole range while the tracker is uniform, and one per subresource once
    /// it is not: a uniform texture is the common case, and splitting it would emit dozens of
    /// identical barriers for a mip chain nothing has touched separately.
    private void EmitTextureBarriers(SubresourceStateTracker tracker, TextureHandle texture,
        RGSubresourceRange subresource, ResourceState requiredState, bool accessIsReadWrite)
    {
        uint totalMips = tracker.MipCount;
        uint totalLayers = tracker.LayerCount;

        if (tracker.IsUniform)
        {
            ResourceState currentState = tracker.UniformState;
            if ((currentState == requiredState) && !accessIsReadWrite)
            {
                return;
            }

            TextureBarrier barrier = new TextureBarrier();
            barrier.Texture = texture;
            barrier.OldState = currentState;
            barrier.NewState = requiredState;
            if (!subresource.IsAll)
            {
                barrier.BaseMipLevel = subresource.BaseMipLevel;
                barrier.MipLevelCount = (subresource.MipLevelCount == 0)
                    ? AllRemaining : subresource.MipLevelCount;
                barrier.BaseArrayLayer = subresource.BaseArrayLayer;
                barrier.ArrayLayerCount = (subresource.ArrayLayerCount == 0)
                    ? AllRemaining : subresource.ArrayLayerCount;
            }

            m_textureBarriers.Add(barrier);
            return;
        }

        uint baseMip = subresource.BaseMipLevel;
        uint mipEnd = (subresource.MipLevelCount == 0)
            ? totalMips : Base.Min(baseMip + subresource.MipLevelCount, totalMips);
        uint baseLayer = subresource.BaseArrayLayer;
        uint layerEnd = (subresource.ArrayLayerCount == 0)
            ? totalLayers : Base.Min(baseLayer + subresource.ArrayLayerCount, totalLayers);

        for (uint layer = baseLayer; layer < layerEnd; layer++)
        {
            for (uint mip = baseMip; mip < mipEnd; mip++)
            {
                ResourceState currentState = tracker.GetState(mip, layer);
                if ((currentState == requiredState) && !accessIsReadWrite)
                {
                    continue;
                }

                TextureBarrier barrier = new TextureBarrier();
                barrier.Texture = texture;
                barrier.OldState = currentState;
                barrier.NewState = requiredState;
                barrier.BaseMipLevel = mip;
                barrier.MipLevelCount = 1;
                barrier.BaseArrayLayer = layer;
                barrier.ArrayLayerCount = 1;
                m_textureBarriers.Add(barrier);
            }
        }
    }

    /// ONE group per emit point, because a barrier is a pipeline stall and several groups where one
    /// would do stalls several times.
    private void FlushBarriers(ICommandEncoder encoder)
    {
        if ((m_textureBarriers.Count == 0) && (m_bufferBarriers.Count == 0))
        {
            return;
        }

        // Spans over the lists' own storage, which is what the Beef's Ptr and Count were.
        scoped BarrierGroup group = new BarrierGroup();
        if (m_textureBarriers.Count > 0)
        {
            group.TextureBarriers = CollectionsMarshal.AsSpan(m_textureBarriers);
        }

        if (m_bufferBarriers.Count > 0)
        {
            group.BufferBarriers = CollectionsMarshal.AsSpan(m_bufferBarriers);
        }

        encoder.Barrier(group);
    }
}
