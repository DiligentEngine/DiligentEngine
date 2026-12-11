using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.PropertyAnimation.Resource;

namespace Diligent.PropertyAnimation.Pipeline;

/// The authored clip.
///
/// The source IS the cooked wire, edited in place by the clip page, so the builder writes it through
/// unchanged. Clips are authored in the editor and have no OS file importer, which is why the file
/// name a plain asset carries goes unused here.
///
/// Describes ITSELF rather than carrying the generator's mark, for its legacy reader: version 0,
/// stored before a track's target had a source, keeps every target under `trackComponent` as a
/// component's name, which a keyed backend (the source assets' text) can tell by the missing
/// envelope.
[DisplayName("Property Animation Clip")]
public sealed class PropertyAnimationClipAsset : Asset, ISerializable
{
    /// One (2026-11-30): each track's target has a source (`trackSource`, `trackTarget`).
    public const uint DataVersion = 1;

    public static readonly ulong TypeId = Core.Serialization.TypeId.Of(
        "Diligent.PropertyAnimation.Pipeline.PropertyAnimationClipAsset");

    public PropertyAnimationClipSource Source { get; } = new PropertyAnimationClipSource();

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        VersionedPayload.Begin(ar, TypeId, DataVersion, 0, true);
        if (ar.IsPayloadOk)
        {
            ar.Key("fileName");
            FileName.Serialize(ar);
            ar.Key("source");
            Source.SerializeFields(ar, (ar.Mode == SerializeMode.Read) && (ar.Version < 1));
        }

        VersionedPayload.End(ar);
        ar.EndObject();
    }
}
