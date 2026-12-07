using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Resource;

namespace Diligent.Scenes.Resource;

/// Prefab payloads from the loaded prefabs of a resource manager: what a runtime spawn and a
/// scene load read, in place of the content database, with Resolver for the prefabs a payload
/// nests.
///
/// Each prefab is its own cached handle, bound when first asked for (synchronously, so a spawn
/// never waits a frame for it), so an edit of an inner prefab reaches every placement of it with
/// no dependency link between the two.
///
/// A payload opened here stays OPEN until its stream is DISPOSED, which is when the spawn reading
/// it has finished. A prefab asked for while it is already open is nesting itself (a bad edit, or
/// two prefabs naming each other), and is refused rather than spawned again; so is a chain of
/// open prefabs MaxDepth deep. Scope one of these around a spawn or a load: the manager is
/// BORROWED, and every stream opened here must be disposed before this goes.
public sealed class PrefabPayloads
{
    /// Deeper than any honest nesting; a chain this deep is a cycle the id check did not see.
    public const int MaxDepth = 16;

    private readonly ResourceManager? m_resources;

    /// The prefabs whose payloads are open, outermost first.
    private readonly List<Guid> m_open = [];

    public PrefabPayloads(ResourceManager? resources)
    {
        m_resources = resources;
        Resolver = Open;
    }

    /// Hands back Open's payloads, for PrefabSpawn and ScenePrefabs: the spawn disposes each
    /// stream when done with it.
    public ScenePrefabs.PayloadResolver Resolver { get; }

    /// How many payloads are open now.
    public int Depth => m_open.Count;

    /// The prefab, bound through the manager when it is not yet; null when it does not load
    /// (an unknown id, a record that is not a prefab, one evicted).
    public PrefabResource? Load(Guid prefabId)
    {
        if ((m_resources == null) || (prefabId == Guid.Empty))
        {
            return null;
        }

        return m_resources.Bind<PrefabResource>(prefabId).Get;
    }

    /// The prefab's payload, open until the stream is disposed; THE CALLER DISPOSES it. Null,
    /// with a warning, when the prefab does not load, is open already (it nests itself), or the
    /// open chain is MaxDepth deep.
    public IStream? Open(Guid prefabId)
    {
        if (!MayOpen(prefabId))
        {
            return null;
        }

        PrefabResource? prefab = Load(prefabId);
        return (prefab == null) ? null : OpenLoaded(prefab);
    }

    /// The payload of a prefab already loaded (a bound reference's), opened as Open does, so
    /// what it nests resolves through Resolver with it counted open. Null as Open's is.
    public IStream? Open(PrefabResource? prefab)
    {
        if ((prefab == null) || !MayOpen(prefab.Id))
        {
            return null;
        }

        return OpenLoaded(prefab);
    }

    /// A stream Open handed out was disposed: its spawn is done with the prefab.
    internal void Closed(Guid prefabId)
    {
        int at = m_open.LastIndexOf(prefabId);
        if (at >= 0)
        {
            m_open.RemoveAt(at);
        }
    }

    /// False, with a warning, when the prefab is open already or the open chain is full.
    private bool MayOpen(Guid prefabId)
    {
        if (m_open.Contains(prefabId))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"PrefabPayloads: prefab {prefabId} nests itself, its nested instance was refused");
            return false;
        }

        if (m_open.Count >= MaxDepth)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"PrefabPayloads: prefab {prefabId} is nested deeper than {MaxDepth}, refused");
            return false;
        }

        return true;
    }

    private PrefabPayloadStream OpenLoaded(PrefabResource prefab)
    {
        PrefabPayloadStream stream = (PrefabPayloadStream)prefab.OpenPayload();
        stream.OpenedIn(this, prefab.Id);
        m_open.Add(prefab.Id);
        return stream;
    }
}
