using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// The authored effect.
///
/// Embedded rather than imported: there is no external source file the way an imported texture
/// has one, so the file name a plain asset carries goes unused. This is a DISTINCT type from
/// the cooked resource, and the builder is what turns one into the other.
///
/// Describes ITSELF rather than carrying [Serialized], for the same reason the cooked
/// resource does: the effect is a graph of polymorphic modules, and only the effect
/// serializer knows how to rebuild them.
[DisplayName("Particle Effect")]
public sealed class ParticleEffectAsset : Asset, ISerializable
{
    public static readonly ulong TypeId =
        Diligent.Core.Serialization.TypeId.Of("Particles.ParticleEffectAsset");

    /// The effect's layout (ParticleEffectSerialization.Layout): an asset reads in the one it
    /// was written in. Version 0 was stored before the asset had an envelope of its own, which
    /// a keyed backend (the source assets' text) can tell.
    public const uint DataVersion = ParticleEffectSerialization.Layout;

    /// The edit time texture reference for each system, as an asset PATH, which is a SOFT
    /// reference. The build resolves each to the cooked texture's identity. Empty means
    /// untextured.
    private readonly List<string> m_systemTexturePaths = [];

    public ParticleEffect Effect { get; } = new ParticleEffect();

    public void SetSystemTexturePath(int systemIndex, string path)
    {
        if (systemIndex < 0)
        {
            return;
        }

        while (m_systemTexturePaths.Count <= systemIndex)
        {
            m_systemTexturePaths.Add(string.Empty);
        }

        m_systemTexturePaths[systemIndex] = path;
    }

    public string SystemTexturePath(int systemIndex) =>
        ((systemIndex >= 0) && (systemIndex < m_systemTexturePaths.Count))
            ? m_systemTexturePaths[systemIndex]
            : string.Empty;

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        VersionedPayload.Begin(ar, TypeId, DataVersion, 0, true);
        if (ar.IsPayloadOk)
        {
            ar.Key("fileName");
            FileName.Serialize(ar);

            ParticleEffectSerialization.SerializeEffect(ar, Effect,
                (ar.Mode == SerializeMode.Read) ? ar.Version : DataVersion);
            ar.Key("texturePaths");
            SerializeList(ar, m_systemTexturePaths);
        }

        VersionedPayload.End(ar);
        ar.EndObject();
    }
}
