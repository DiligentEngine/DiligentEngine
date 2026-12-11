using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Sequencing.Resource;

namespace Diligent.Sequencing.Pipeline;

/// The authored sequence.
///
/// The source IS the cooked form, edited in place by the editor, so the builder writes it through
/// unchanged: the asset carries nothing only the editor needs yet.
///
/// Describes ITSELF rather than carrying the generator's mark, for its legacy reader: version 0,
/// stored before a property track's target had a source, keeps each target under `component` as a
/// component's name, which a keyed backend (the source assets' text) can tell by the missing
/// envelope.
[DisplayName("Sequence")]
public sealed class SequenceAsset : Asset, ISerializable
{
    /// One (2026-11-30): a property track's target has a source (`source`, `target`).
    public const uint DataVersion = 1;

    public static readonly ulong TypeId =
        Core.Serialization.TypeId.Of("Diligent.Sequencing.Pipeline.SequenceAsset");

    public SequenceSource Source { get; } = new SequenceSource();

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
            Source.Sequence.Serialize(ar, (ar.Mode == SerializeMode.Read) && (ar.Version < 1));
        }

        VersionedPayload.End(ar);
        ar.EndObject();
    }
}

/// Cooks the authored sequence into its product, written verbatim: the runtime factory reads it back
/// into the sequence every play shares.
public sealed class SequenceAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(SequenceAsset);

    public Type ProductType => typeof(SequenceSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Two, since a property track's target has a source.
    public int Version => 2;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        SequenceAsset authored = (SequenceAsset)asset;
        return context.Output.WriteObject(authored.Source);
    }
}

/// The sequence domain's New Asset creator: an empty sequence, in the picked group or the root.
public static class SequenceCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("Sequence", "Animation", typeof(SequenceAsset),
            context => CreateSequence(context.Target, context.Name)));
    }

    /// An empty sequence in `target`, named `requestedName` made unique ("Sequence" when empty).
    public static Instance? CreateSequence(Group? target, string requestedName)
    {
        if (target == null)
        {
            return null;
        }

        return AssetCreator.CreateWritten(target,
            string.IsNullOrEmpty(requestedName) ? "Sequence" : requestedName,
            typeof(SequenceAsset), new SequenceAsset());
    }
}

/// Registration for the sequence authoring types.
///
/// Without it an instance writes its asset fine and reads it back as null, which looks like a
/// missing file rather than a missing call.
public static class SequencePipeline
{
    /// Hand written rather than generated: the asset describes ITSELF (its legacy reader), so a
    /// field walk would never see it.
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(SequenceAsset.TypeId, () => new SequenceAsset());
    }
}
