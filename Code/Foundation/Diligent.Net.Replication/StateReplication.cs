using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Scenes;

namespace Diligent.Net.Replication;

/// Server authoritative state replication.
///
/// The FULL snapshot, being every networked entity's every replicated component, is the primitive
/// that per peer delta, late join and relevancy all build on.
///
/// A snapshot is: VarU32 entityCount, then per entity { U32 networkId, U8 flags, [Guid prefab and
/// VarU32 owner if spawn], VarU32 componentCount, then per component { string SerializationTypeId,
/// VarU32 blobBytes, blob } }. The per component length prefix is what lets a peer that lacks a
/// component type SKIP it rather than desync its reader, which is what makes the format forward
/// compatible.
///
/// A COMPONENT IS REACHED AS A BOX throughout, where the Beef took its address out of the pool:
/// the same answer the property animation resolver reached, and for the same reason.
public sealed class StateReplication : IReplicationModel
{
    /// The server side monotonic allocator. Nought stays "unassigned".
    private readonly Dictionary<uint, EntityHandle> m_netIdToEntity = [];
    private readonly Dictionary<uint, Dictionary<uint, EntityBaseline>> m_peerBaselines = [];

    /// The scene's networked entities as loaded: every peer has them.
    private readonly List<uint> m_authoredIds = [];

    private uint m_nextNetworkId;

    /// The client's prefab spawn seam: resolve a network spawned prefab into a local entity. Unset,
    /// or a nil prefab id, creates a bare entity instead: enough to round trip state, but with no
    /// prefab structure or visuals.
    ///
    /// The Beef TOOK OWNERSHIP of the delegate and deleted the one it replaced. A C# delegate is
    /// collected, so setting another simply drops the old one.
    private Func<Scene, Guid, NetworkId, EntityHandle>? m_spawnHandler;

    /// Per peer relevancy: true if the id should be replicated to that peer.
    ///
    /// Fog of war is SECURITY, not only bandwidth. Unset means everything is relevant to everyone.
    /// When an entity leaves a peer's relevance its next delta actively REMOVES it on that client,
    /// so hidden state cannot be read out of the client's memory: the server never sends what a
    /// peer may not see.
    private Func<uint, NetworkId, EntityHandle, bool>? m_relevance;

    /// SetRelevanceRadius; nought is off.
    private float m_relevanceRadius;

    /// Whether a spawn handler is installed. The network controller re-applies its injected
    /// resolver to each fresh endpoint, and this lets that wiring be asserted.
    public bool HasSpawnHandler => m_spawnHandler != null;

    public float RelevanceRadius => m_relevanceRadius;

    public int NetworkedCount => m_netIdToEntity.Count;

    public void SetSpawnHandler(Func<Scene, Guid, NetworkId, EntityHandle>? handler) =>
        m_spawnHandler = handler;

    /// The built-in relevance, off until a game turns it on: a peer is sent the entities within
    /// radius of the entity it owns (its own always), and everything when it owns none. Nought
    /// turns it off. A hook set with SetRelevance replaces it.
    public void SetRelevanceRadius(float radius) =>
        m_relevanceRadius = (radius > 0.0f) ? radius : 0.0f;

    public void SetRelevance(Func<uint, NetworkId, EntityHandle, bool>? relevance) =>
        m_relevance = relevance;

    /// The local entity for a NetworkId, or an invalid handle.
    public EntityHandle FindEntity(NetworkId id) =>
        m_netIdToEntity.TryGetValue(id.Value, out EntityHandle entity)
            ? entity
            : EntityHandle.Invalid;

    // ---- Identity ----

    /// Server: give an entity a NetworkId, adding the NetworkComponent if absent. A re registered
    /// entity KEEPS its id. prefab records the source prefab so a client can network spawn it;
    /// owner is whose it is (nought the host, else a client's PeerId).
    public NetworkId AssignNetworkId(Scene scene, EntityHandle entity, Guid prefab = default,
        uint owner = 0)
    {
        ArgumentNullException.ThrowIfNull(scene);

        NetworkComponentManager? manager = scene.GetSystem<NetworkComponentManager>();
        if (manager == null)
        {
            return NetworkId.Invalid;
        }

        ref NetworkComponent component = ref manager.Edit(entity);
        if (Unsafe.IsNullRef(ref component))
        {
            component = ref manager.Add(entity);
        }

        if (!component.Id.IsValid)
        {
            component.Id = new NetworkId(++m_nextNetworkId);
        }

        if (prefab != Guid.Empty)
        {
            component.Prefab = prefab;
        }

        component.Owner = owner;

        m_netIdToEntity[component.Id.Value] = entity;
        return component.Id;
    }

    /// Server: give every authored networked entity a NetworkId derived from its authored Guid,
    /// and register the mapping.
    ///
    /// A designer just adds a NetworkComponent in the editor and the server replicates the entity
    /// on start, with no hand authored ids. Idempotent.
    public void AssignSceneNetworkIds(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        NetworkComponentManager? manager = scene.GetSystem<NetworkComponentManager>();

        // Safe during the walk: only existing components are mutated, so the pool does not change
        // shape underneath it.
        manager?.ForEachEdit((ref NetworkComponent component, EntityHandle entity) =>
        {
            if (!component.Id.IsValid)
            {
                component.Id = AuthoredId(scene, entity);
            }

            m_netIdToEntity[component.Id.Value] = entity;
            if (!m_authoredIds.Contains(component.Id.Value))
            {
                m_authoredIds.Add(component.Id.Value);
            }

            // Keep freshly minted ids clear of the derived ones.
            if (component.Id.Value > m_nextNetworkId)
            {
                m_nextNetworkId = component.Id.Value;
            }
        });
    }

    /// The id an authored entity gets from its Guid; the next free one when another entity holds it
    /// (said each time). Two Guids can hash to one 32-bit id, and replication would drive one
    /// entity from the other's state. Both peers agree on which takes the next: they load the same
    /// scene, so its networked entities come in the same order on each.
    public NetworkId AuthoredId(Scene scene, EntityHandle entity)
    {
        ArgumentNullException.ThrowIfNull(scene);

        NetworkId id = ReplicationWire.DeterministicNetworkId(scene.GetEntityId(entity));
        while (true)
        {
            if (!m_netIdToEntity.TryGetValue(id.Value, out EntityHandle holder)
                || (holder == entity) || !scene.IsValid(holder))
            {
                return id;
            }

            string held = scene.GetEntityName(holder);
            string taking = scene.GetEntityName(entity);
            GlobalLogger.Log(LogLevel.Warning,
                $"Net: the network ids of '{held}' and '{taking}' collide; '{taking}' takes the next free one");
            id = new NetworkId((id.Value == 0xFFFFFFFF) ? 1 : id.Value + 1);
        }
    }

    /// Forgets the scene replicated so far: its id map, every peer's baseline and its authored set.
    /// Another scene's entities reuse those ids (authored ids come from Guids, minted ones from the
    /// counter), so kept, an old id would find a destroyed entity's handle and a peer's baseline
    /// would hold entities it never had in this scene.
    public void ResetScene()
    {
        m_netIdToEntity.Clear();
        m_peerBaselines.Clear();
        m_authoredIds.Clear();
    }

    /// Client: compute the SAME Guid derived id the server did, so incoming replication UPDATES the
    /// client's own authored entity instead of creating a duplicate beside it.
    public void RegisterAuthoredEntities(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        NetworkComponentManager? manager = scene.GetSystem<NetworkComponentManager>();
        manager?.ForEachEdit((ref NetworkComponent component, EntityHandle entity) =>
        {
            if (!component.Id.IsValid)
            {
                component.Id = AuthoredId(scene, entity);
            }

            m_netIdToEntity[component.Id.Value] = entity;
        });
    }

    // ---- Capture ----

    [RequiresUnreferencedCode("Replication reads components by reflection; see open question 6.")]
    public void CaptureSnapshot(Scene scene, BitWriter outWriter)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outWriter);

        NetworkComponentManager? manager = scene.GetSystem<NetworkComponentManager>();
        if (manager == null)
        {
            outWriter.WriteVarU32(0);
            return;
        }

        List<uint> ids = [];
        List<Guid> prefabs = [];
        List<uint> owners = [];
        List<EntityHandle> handles = [];
        manager.ForEach((ref NetworkComponent component, EntityHandle entity) =>
        {
            if (!component.Id.IsValid)
            {
                return;
            }

            ids.Add(component.Id.Value);
            prefabs.Add(component.Prefab);
            owners.Add(component.Owner);
            handles.Add(entity);
        });

        outWriter.WriteVarU32((uint)ids.Count);
        List<ComponentManagerBase> replicating = [];

        for (int i = 0; i < ids.Count; i++)
        {
            EntityHandle entity = handles[i];
            outWriter.WriteU32(ids[i]);

            // A full snapshot is "everything, as a spawn": a late joining client reconstructs each
            // entity from its prefab id, then applies the state on top.
            outWriter.WriteU8(ReplicationWire.FlagSpawn);
            ReplicationWire.WriteGuid(outWriter, prefabs[i]);
            outWriter.WriteVarU32(owners[i]);

            replicating.Clear();
            CollectReplicatingManagers(scene, entity, replicating);

            // Each component's state first, so the count says how many really contribute.
            List<byte[]> blobs = [];
            List<string> typeIds = [];
            foreach (ComponentManagerBase componentManager in replicating)
            {
                List<byte> state = [];
                if (!CaptureComponentState(componentManager, entity, state))
                {
                    continue;
                }

                blobs.Add([.. state]);
                typeIds.Add(componentManager.SerializationTypeId);
            }

            outWriter.WriteVarU32((uint)blobs.Count);
            for (int c = 0; c < blobs.Count; c++)
            {
                // Length prefixed so a peer lacking the type can skip the blob whole.
                ReplicationWire.WriteString(outWriter, typeIds[c]);
                outWriter.WriteVarU32((uint)blobs[c].Length);
                outWriter.WriteBytes(blobs[c]);
            }
        }
    }

    /// Server: write the DELTA for one peer, being only what changed since that peer's last delta
    /// plus what was removed. Returns the entry count, nought meaning nothing changed.
    ///
    /// The baseline is "what was last sent to this peer", so this rides RELIABLE ORDERED delivery.
    /// Send the output reliably or the baseline diverges from what the peer holds.
    [RequiresUnreferencedCode("Replication reads components by reflection; see open question 6.")]
    public int CaptureDelta(Scene scene, uint peerId, BitWriter outWriter)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outWriter);

        NetworkComponentManager? manager = scene.GetSystem<NetworkComponentManager>();
        if (manager == null)
        {
            outWriter.WriteVarU32(0);
            return 0;
        }

        if (!m_peerBaselines.TryGetValue(peerId,
            out Dictionary<uint, EntityBaseline>? baseline))
        {
            // A joining peer loaded the scene as authored: every authored entity is one it has, so
            // one destroyed before it joined goes out as a removal rather than staying on it.
            baseline = [];
            foreach (uint id in m_authoredIds)
            {
                baseline[id] = new EntityBaseline { FromScene = true };
            }

            m_peerBaselines[peerId] = baseline;
        }

        List<DeltaEntry> entries = [];
        Dictionary<uint, EntityBaseline> nextBaseline = [];

        // Every present networked id, so a despawn can be told from an irrelevancy.
        HashSet<uint> present = [];

        // The built-in relevance, when it is on and no hook replaces it: measured from the first
        // entity this peer owns. A peer that owns none sees everything.
        bool byDistance = false;
        Float3 viewer = new Float3(0, 0, 0);
        if ((m_relevance == null) && (m_relevanceRadius > 0.0f))
        {
            manager.ForEach((ref NetworkComponent component, EntityHandle entity) =>
            {
                if (!byDistance && component.Id.IsValid && (component.Owner == peerId))
                {
                    viewer = scene.GetWorldPosition(entity);
                    byDistance = true;
                }
            });
        }

        float reachSq = m_relevanceRadius * m_relevanceRadius;

        manager.ForEach((ref NetworkComponent component, EntityHandle entity) =>
        {
            if (!component.Id.IsValid)
            {
                return;
            }

            uint networkId = component.Id.Value;
            _ = present.Add(networkId);
            _ = baseline.TryGetValue(networkId, out EntityBaseline? previous);

            // Relevancy: an irrelevant entity is NEVER sent, and if the peer currently holds it,
            // it is REMOVED. Leaving it in place would leave hidden state in a client's memory for
            // anyone willing to read it.
            bool relevant = true;
            if (m_relevance != null)
            {
                relevant = m_relevance(peerId, component.Id, entity);
            }
            else if (byDistance && (component.Owner != peerId))
            {
                Float3 d = scene.GetWorldPosition(entity) - viewer;
                relevant = ((d.X * d.X) + (d.Y * d.Y) + (d.Z * d.Z)) <= reachSq;
            }

            if (!relevant)
            {
                if (previous != null)
                {
                    entries.Add(new DeltaEntry(networkId, true, false, default));
                }

                // Deliberately NOT added to the next baseline: the peer must not know it.
                return;
            }

            // New to the peer (a spawn), or held from its scene but never sent: its first state,
            // as a spawn record so its owner goes too.
            bool first = (previous == null) || previous.FromScene;
            DeltaEntry entry = new DeltaEntry(networkId, false, first, component.Prefab,
                component.Owner);
            EntityBaseline nextEntity = new EntityBaseline();

            List<ComponentManagerBase> replicating = [];
            CollectReplicatingManagers(scene, entity, replicating);

            List<byte> state = [];
            foreach (ComponentManagerBase componentManager in replicating)
            {
                if (!CaptureComponentState(componentManager, entity, state))
                {
                    continue;
                }

                byte[] blob = [.. state];
                string typeId = componentManager.SerializationTypeId;
                uint typeHash = ReplicationWire.HashTypeId(typeId);

                byte[]? sent = null;
                if (previous != null)
                {
                    foreach (ComponentBaseline record in previous.Components)
                    {
                        if (record.TypeHash == typeHash)
                        {
                            sent = record.Blob;
                            break;
                        }
                    }
                }

                // Changed if the component is new to this peer, or its bytes differ from what was
                // last sent.
                if ((sent == null) || !sent.AsSpan().SequenceEqual(blob))
                {
                    entry.Add(typeId, blob);
                }

                nextEntity.Components.Add(new ComponentBaseline(typeHash, blob));
            }

            // A new entity is a spawn even with nothing changed, because the peer has never heard
            // of it.
            if (first || (entry.Components.Count != 0))
            {
                entries.Add(entry);
            }

            nextBaseline[networkId] = nextEntity;
        });

        // True despawns: baseline entities no longer PRESENT in the scene. A relevance removal was
        // already emitted above and its entity is still present, so it is not repeated.
        foreach (uint id in baseline.Keys)
        {
            if (!present.Contains(id))
            {
                entries.Add(new DeltaEntry(id, true, false, default));
            }
        }

        outWriter.WriteVarU32((uint)entries.Count);
        foreach (DeltaEntry entry in entries)
        {
            outWriter.WriteU32(entry.Id);
            byte flags = 0;
            if (entry.Removed)
            {
                flags |= ReplicationWire.FlagRemoved;
            }

            if (entry.Spawn)
            {
                flags |= ReplicationWire.FlagSpawn;
            }

            outWriter.WriteU8(flags);

            if (entry.Removed)
            {
                continue;
            }

            if (entry.Spawn)
            {
                ReplicationWire.WriteGuid(outWriter, entry.Prefab);
                outWriter.WriteVarU32(entry.Owner);
            }

            outWriter.WriteVarU32((uint)entry.Components.Count);
            foreach (DeltaComponent record in entry.Components)
            {
                ReplicationWire.WriteString(outWriter, record.TypeId);
                outWriter.WriteVarU32((uint)record.Blob.Length);
                outWriter.WriteBytes(record.Blob);
            }
        }

        // Commit last sent. Reliable ordered delivery is what makes this safe to assume.
        m_peerBaselines[peerId] = nextBaseline;

        return entries.Count;
    }

    /// Drops a peer's baseline on disconnect. Its next CaptureDelta re-sends everything as new.
    public void ForgetPeer(uint peerId) => m_peerBaselines.Remove(peerId);

    // ---- Apply ----

    /// Both the full snapshot and the per peer delta share the entry payload. The only difference
    /// is what the CAPTURE side emits, all-spawn-and-full against changed-only, so apply is one
    /// path.
    [RequiresUnreferencedCode("Replication writes components by reflection; see open question 6.")]
    public void ApplySnapshot(Scene scene, BitReader reader) =>
        ApplyEntries(scene, reader, null, 0.0);

    [RequiresUnreferencedCode("Replication writes components by reflection; see open question 6.")]
    public void ApplyDelta(Scene scene, BitReader reader) =>
        ApplyEntries(scene, reader, null, 0.0);

    /// As ApplyDelta, but also RECORDS each applied interpolatable component at timestampMs, being
    /// the server's capture time, for smooth playback. Components with no interpolatable field are
    /// applied directly rather than buffered.
    [RequiresUnreferencedCode("Replication writes components by reflection; see open question 6.")]
    public void ApplyDelta(Scene scene, BitReader reader, InterpolationBuffer interpolation,
        double timestampMs) => ApplyEntries(scene, reader, interpolation, timestampMs);

    /// Client, per render frame: write each networked interpolatable component's value at
    /// renderTimeMs, being synced network time minus the interpolation delay, from the buffer onto
    /// the live scene.
    ///
    /// STATIC, where the Beef had it on the instance: it reads nothing of the model's own state,
    /// the buffer and the scene being handed in, and the analyzer is right that saying so is
    /// better than implying a dependency that is not there.
    [RequiresUnreferencedCode("Replication writes components by reflection; see open question 6.")]
    public static void SampleInterpolation(Scene scene, InterpolationBuffer interpolation,
        double renderTimeMs)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(interpolation);

        NetworkComponentManager? manager = scene.GetSystem<NetworkComponentManager>();
        manager?.ForEach((ref NetworkComponent component, EntityHandle entity) =>
        {
            // Inactive: no sampling, because the state is frozen.
            if (!component.Id.IsValid || !scene.IsEffectivelyActive(entity))
            {
                return;
            }

            NetworkId id = component.Id;
            scene.ForEachManager(componentManager =>
            {
                if (!componentManager.IsSerializable
                    || string.IsNullOrEmpty(componentManager.SerializationTypeId))
                {
                    return;
                }

                if (!componentManager.HasComponent(entity))
                {
                    return;
                }

                if (!ReplicatedLayout.HasInterpolatableField(componentManager.ComponentType))
                {
                    return;
                }

                object? box = componentManager.GetComponentBoxed(entity);
                if (box == null)
                {
                    return;
                }

                if (interpolation.Sample(id,
                    ReplicationWire.HashTypeId(componentManager.SerializationTypeId),
                    renderTimeMs, componentManager.ComponentType, box))
                {
                    _ = componentManager.SetComponentBoxed(entity, box);
                }
            });
        });
    }

    /// The entity's serializable component pools that carry replicated fields. A pool with no wire
    /// tag is skipped: a record a peer cannot name is a record it cannot route.
    [RequiresUnreferencedCode("Harvests a component's fields by reflection; see open question 6.")]
    private static void CollectReplicatingManagers(Scene scene, EntityHandle entity,
        List<ComponentManagerBase> outManagers)
    {
        scene.ForEachManager(manager =>
        {
            if (!manager.IsSerializable || string.IsNullOrEmpty(manager.SerializationTypeId))
            {
                return;
            }

            if (!manager.HasComponent(entity))
            {
                return;
            }

            if ((manager.AsReplicatedStateSource == null)
                && ReplicatedLayout.Fields(manager.ComponentType).IsEmpty)
            {
                return;
            }

            outManagers.Add(manager);
        });
    }

    /// One component's networked state for the entity, as the bytes the wire carries: what a
    /// manager with state of its own writes (IReplicatedStateSource), else its reflected fields
    /// marked replicated. False when it contributes nothing.
    [RequiresUnreferencedCode("Reads a component's fields by reflection; see open question 6.")]
    private static bool CaptureComponentState(ComponentManagerBase manager, EntityHandle entity,
        List<byte> outState)
    {
        outState.Clear();
        IReplicatedStateSource? source = manager.AsReplicatedStateSource;
        if (source != null)
        {
            return source.WriteReplicatedState(entity, outState);
        }

        BitWriter fields = new BitWriter();
        _ = FieldCodec.WriteState(fields, manager.ComponentType,
            manager.GetComponentBoxed(entity));
        outState.AddRange(fields.Data);
        return true;
    }

    [RequiresUnreferencedCode("Replication writes components by reflection; see open question 6.")]
    private void ApplyEntries(Scene scene, BitReader reader, InterpolationBuffer? interpolation,
        double timestampMs)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(reader);

        uint entryCount = reader.ReadVarU32();
        for (uint i = 0; (i < entryCount) && reader.Ok; i++)
        {
            uint networkId = reader.ReadU32();
            byte flags = reader.ReadU8();
            if (!reader.Ok)
            {
                break;
            }

            if ((flags & ReplicationWire.FlagRemoved) != 0)
            {
                if (m_netIdToEntity.TryGetValue(networkId, out EntityHandle handle)
                    && scene.IsValid(handle))
                {
                    scene.DestroyEntity(handle);
                }

                _ = m_netIdToEntity.Remove(networkId);
                interpolation?.Forget(new NetworkId(networkId));
                continue;
            }

            bool spawn = (flags & ReplicationWire.FlagSpawn) != 0;

            // The spawn record: the prefab, then the owner.
            Guid prefab = spawn ? ReplicationWire.ReadGuid(reader) : default;
            uint owner = spawn ? reader.ReadVarU32() : 0;
            if (!reader.Ok)
            {
                break;
            }

            EntityHandle entity = FindOrCreateEntity(scene, networkId, prefab, owner, spawn);
            uint componentCount = reader.ReadVarU32();
            ApplyComponentRecords(scene, entity, new NetworkId(networkId), componentCount, reader,
                interpolation, timestampMs);
        }
    }

    [RequiresUnreferencedCode("Replication writes components by reflection; see open question 6.")]
    private static void ApplyComponentRecords(Scene scene, EntityHandle entity, NetworkId id, uint count,
        BitReader reader, InterpolationBuffer? interpolation, double timestampMs)
    {
        for (uint i = 0; (i < count) && reader.Ok; i++)
        {
            string typeId = ReplicationWire.ReadString(reader);

            // Checked against the packet before the blob is sized from it: a record of a few bytes
            // claiming a 4 GB blob made a client allocate it.
            uint blobBytes = reader.ReadByteCount();
            byte[] blob = new byte[blobBytes];
            if (blobBytes > 0)
            {
                reader.ReadBytes(blob);
            }

            if (!reader.Ok)
            {
                break;
            }

            ComponentManagerBase? manager = scene.FindManagerBySerializationId(typeId);

            // Unknown on this peer. The blob has already been consumed, so the reader stays
            // aligned and the rest of the entry still applies.
            if (manager == null)
            {
                continue;
            }

            IReplicatedStateSource? source = manager.AsReplicatedStateSource;
            if (source != null)
            {
                // Its own state in its own format: only for an entity that has the component (the
                // prefab spawn brought it; a bare entity has nothing for it to apply to).
                if (manager.HasComponent(entity))
                {
                    source.ReadReplicatedState(entity, blob);
                }

                continue;
            }

            if (!manager.HasComponent(entity))
            {
                _ = manager.AddDefaultComponent(entity);
            }

            object? box = manager.GetComponentBoxed(entity);
            if (box == null)
            {
                continue;
            }

            BitReader fields = new BitReader(blob);
            _ = FieldCodec.ReadState(fields, manager.ComponentType, box);
            _ = manager.SetComponentBoxed(entity, box);

            // Buffered for smooth playback only when there is something to smooth; the rest stay
            // directly applied.
            if ((interpolation != null)
                && ReplicatedLayout.HasInterpolatableField(manager.ComponentType))
            {
                // A FRESH box, so the timeline holds a copy nothing else writes to.
                object? sample = manager.GetComponentBoxed(entity);
                interpolation.Record(id, ReplicationWire.HashTypeId(typeId), timestampMs, sample);
            }
        }
    }

    /// Client: the entity for this id. The first sight of a spawn record carrying a prefab id
    /// routes through the spawn handler; otherwise a bare tagged entity is created.
    private EntityHandle FindOrCreateEntity(Scene scene, uint networkId, Guid prefab, uint owner,
        bool spawn)
    {
        NetworkComponentManager? manager = scene.GetSystem<NetworkComponentManager>();

        if (m_netIdToEntity.TryGetValue(networkId, out EntityHandle found)
            && scene.IsValid(found))
        {
            // A spawn record names whose it is; a later update carries none.
            if (spawn && (manager != null))
            {
                ref NetworkComponent held = ref manager.Edit(found);
                if (!Unsafe.IsNullRef(ref held))
                {
                    held.Owner = owner;
                }
            }

            return found;
        }

        EntityHandle entity = EntityHandle.Invalid;
        if (spawn && (prefab != Guid.Empty) && (m_spawnHandler != null))
        {
            entity = m_spawnHandler(scene, prefab, new NetworkId(networkId));
        }

        if (!scene.IsValid(entity))
        {
            entity = scene.CreateEntity();
        }

        if (manager != null)
        {
            ref NetworkComponent component = ref manager.Edit(entity);
            if (Unsafe.IsNullRef(ref component))
            {
                component = ref manager.Add(entity);
            }

            component.Id = new NetworkId(networkId);

            // The client's view: the server owns this entity.
            component.Authority = NetworkAuthority.Server;
            component.Prefab = prefab;
            component.Owner = owner;
        }

        m_netIdToEntity[networkId] = entity;
        return entity;
    }

    /// One component's last sent bytes for a peer.
    private sealed class ComponentBaseline
    {
        public ComponentBaseline(uint typeHash, byte[] blob)
        {
            TypeHash = typeHash;
            Blob = blob;
        }

        public uint TypeHash { get; }

        public byte[] Blob { get; }
    }

    private sealed class EntityBaseline
    {
        public List<ComponentBaseline> Components { get; } = [];

        /// The peer has it from the scene it loaded, not from anything sent: its state was never
        /// sent, and its absence from the scene is a removal to send.
        public bool FromScene { get; init; }
    }

    /// One component's changed bytes, waiting to be written.
    private sealed class DeltaComponent
    {
        public DeltaComponent(string typeId, byte[] blob)
        {
            TypeId = typeId;
            Blob = blob;
        }

        public string TypeId { get; }

        public byte[] Blob { get; }
    }

    /// One entity's delta: a change, a spawn, or a removal.
    private sealed class DeltaEntry
    {
        public DeltaEntry(uint id, bool removed, bool spawn, Guid prefab, uint owner = 0)
        {
            Id = id;
            Removed = removed;
            Spawn = spawn;
            Prefab = prefab;
            Owner = owner;
        }

        public uint Id { get; }

        public bool Removed { get; }

        public bool Spawn { get; }

        public Guid Prefab { get; }

        public uint Owner { get; }

        public List<DeltaComponent> Components { get; } = [];

        public void Add(string typeId, byte[] blob) =>
            Components.Add(new DeltaComponent(typeId, blob));
    }
}
