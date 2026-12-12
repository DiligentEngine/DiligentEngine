using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Generic.Tests;

/// Every field kind the form scans, in one object: the scalars, a text, a guid, an unkeyed scalar
/// array, a blob, a value-conditional field (gated on HasExtra) and a version-gated one (behind
/// the type's data version). Hand written rather than generated, because what is under test is
/// what a Serialize DOES, branches and all.
///
/// The kind its page names.
[DisplayName("Form Probe")]
public sealed class FormProbeAsset : ISerializable
{
    public const ulong TypeId = 0x7A3F19C2D4B8E601UL;

    public const uint DataVersion = 2;

    public float Friction = 0.5f;

    public int Group = 3;

    public bool Enabled = true;

    public string Note = "hello";

    public Guid Mesh = new Guid(0xAB, 0x12, 0x34, [0, 0, 0, 0, 0, 0, 0, 0]);

    /// An unkeyed scalar array.
    public List<float> Weights { get; } = [];

    /// The Beef's was a `uint8[4]` field, which C# has no counterpart for in a class: a
    /// four-element array, whose Length is what the blob writes.
    public byte[] Blob { get; } = [1, 2, 3, 4];

    /// Gates Extra below, the value-conditional shape.
    public bool HasExtra;

    public float Extra = 9.0f;

    /// Behind Version >= 2, the type's data version.
    public float Gated = 7.0f;

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        VersionedPayload.Begin(ar, TypeId, DataVersion);
        SerializeValue(ar, "friction", ref Friction);
        SerializeValue(ar, "group", ref Group);
        SerializeValue(ar, "enabled", ref Enabled);
        Serializing.Serialize(ar, "note", ref Note);
        SerializeValue(ar, "mesh", ref Mesh);
        ar.Key("weights");
        SerializeList(ar, Weights);
        ar.Key("blob");
        ar.Blob(Blob);
        SerializeValue(ar, "hasExtra", ref HasExtra);
        if (HasExtra)
        {
            SerializeValue(ar, "extra", ref Extra);
        }

        if (ar.Version >= 2)
        {
            SerializeValue(ar, "gated", ref Gated);
        }

        VersionedPayload.End(ar);
    }
}
