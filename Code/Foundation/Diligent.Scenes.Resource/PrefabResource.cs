using System;
using Diligent.Core.IO;

namespace Diligent.Scenes.Resource;

/// A prefab loaded for spawning: what a reference to a prefab binds to, built by PrefabFactory
/// from the PrefabDocument record and its scene stream.
///
/// A runtime type of its own: the editor's document stays the authoring record, and nothing at
/// run time holds one. It keeps the payload's bytes (the stream as stored, text or binary), so a
/// spawn reads no disk and parses no envelope; a spawn still assigns fresh ids and records its
/// baseline, so the bytes are what it reads. They are reached only through OpenPayload, so a
/// parsed form can replace them later without changing a caller.
public sealed class PrefabResource
{
    private readonly byte[] m_payload;

    /// TAKES OWNERSHIP of <paramref name="payload"/>, as the Beef's did: nothing copies it, and
    /// every stream over it borrows these bytes.
    public PrefabResource(Guid id, string name, byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        Id = id;
        Name = name;
        m_payload = payload;

        PrefabPayloadStream probe = new PrefabPayloadStream(m_payload);
        Encoding = SceneStreamFormat.DetectEncoding(probe);
    }

    /// The prefab's content identity.
    public Guid Id { get; }

    /// Its record's name.
    public string Name { get; }

    /// Whether the payload is the binary wire or the text a source holds.
    public SceneStreamEncoding Encoding { get; }

    /// The payload's size in bytes: what this prefab holds in memory.
    public int PayloadSize => m_payload.Length;

    /// A read-only stream over the payload, from its start. THE CALLER DISPOSES the stream; it
    /// borrows the bytes, so it is spent before this resource goes.
    public IStream OpenPayload() => new PrefabPayloadStream(m_payload);
}
