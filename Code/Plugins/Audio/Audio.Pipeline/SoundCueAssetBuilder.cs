using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Pipeline.Core;
using static Diligent.Core.Math;

namespace Diligent.Audio.Pipeline;

/// Cooks the filled slots into the cue's variant table.
public sealed class SoundCueAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(SoundCueAsset);

    public Type ProductType => typeof(Resource.SoundCueSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Two: an empty cue cooks to a valid product with no variants rather than failing, so a draft
    /// re-cooks like anything else.
    public int Version => 2;

    /// A cue with no clip in any slot cooks to a silent product, but is almost always a clip
    /// someone forgot to assign.
    public void Warnings(Asset asset, List<string> outWarnings)
    {
        ArgumentNullException.ThrowIfNull(outWarnings);
        foreach (SoundCueSlot slot in ((SoundCueAsset)asset).Slots)
        {
            if (slot.ClipId != Guid.Empty)
            {
                return;
            }
        }

        outWarnings.Add("sound cue has no clip in any slot");
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        SoundCueAsset cue = (SoundCueAsset)asset;
        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        Resource.SoundCueSource cooked = new Resource.SoundCueSource();
        for (int i = 0; i < cue.Slots.Count; i++)
        {
            SoundCueSlot slot = cue.Slots[i];
            if (slot.ClipId == Guid.Empty)
            {
                continue;
            }

            if (slot.Weight <= 0.0f)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Audio: sound cue slot {i} names a clip but weighs nothing, so it is disabled");
                continue;
            }

            cooked.ClipId.Add(slot.ClipId);
            cooked.Weight.Add(slot.Weight);
        }

        // A cue with NO playable variant cooks to a valid empty product rather than failing. A
        // freshly created draft must never poison a whole cook or an export, and the runtime is
        // built for it: resolving one answers with no variant and every consumer guards that, so it
        // is a silent no-op. The draft state belongs in the editor's own status, not in a failed
        // build.
        cooked.Mode = cue.Mode;
        cooked.PitchMin = Min(cue.PitchMin, cue.PitchMax);
        cooked.PitchMax = Max(cue.PitchMin, cue.PitchMax);
        cooked.VolumeMin = Min(cue.VolumeMin, cue.VolumeMax);
        cooked.VolumeMax = Max(cue.VolumeMin, cue.VolumeMax);
        return context.Output.WriteObject(cooked);
    }
}
