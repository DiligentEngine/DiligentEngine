using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Pipeline.Importer;

namespace Diligent.Audio.Pipeline;

/// What the importer reads of a sound before it is imported (on a worker), so the import window can
/// say what each setting will do to it.
public sealed class AudioFileFacts
{
    public AudioClipMetadata Metadata;

    public int SizeBytes;

    /// What the trim keeps.
    public int AudibleFrames;

    /// The loudest sample's magnitude, of 32767.
    public int Peak;

    /// A WAV's own loop points, which loop it whatever the setting.
    public bool LoopPoints;
}

/// Imports a dropped audio file.
public sealed class AudioFileImporter : IFileImporter
{
    private const string AudioAssetType = "Diligent.Audio.Pipeline.AudioClipAsset";

    public string Label => "Audio";

    /// Reads the sound's facts on a worker: what the settings' notes say (DescribeSetting). Import
    /// reads the file again; it needs none of this.
    public bool WantsWorkerPrepare => true;

    public bool Accepts(string extension) => extension switch
    {
        "wav" or "ogg" or "mp3" or "flac" => true,
        _ => false,
    };

    public ImportOptions? CreateOptions() => new AudioImportOptions();

    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan) => ImportPaths.SingleAssetPlan(sourcePath, outPlan);

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan) =>
        ImportPaths.SingleAssetStoredSelection(group, sourcePath, AudioAssetType, outPlan);

    public string AssetTypeName(string sourcePath) => AudioAssetType;

    public object? PrepareOnWorker(string sourcePath)
    {
        List<byte> bytes = [];
        if (!FileSystem.ReadFile(sourcePath, bytes).IsOk)
        {
            return null;
        }

        List<short> samples = [];
        AudioFileFacts facts = new AudioFileFacts();
        if (!AudioCodec.DecodeToPcm16(CollectionsMarshal.AsSpan(bytes), 0, samples,
                out AudioClipMetadata metadata))
        {
            return null;
        }

        facts.Metadata = metadata;
        facts.SizeBytes = bytes.Count;
        facts.AudibleFrames = AudioEdits.AudibleFrames(CollectionsMarshal.AsSpan(samples),
            metadata.Channels, metadata.SampleRate);
        facts.Peak = AudioEdits.Peak(CollectionsMarshal.AsSpan(samples));
        facts.LoopPoints = (ImportPaths.ExtensionLower(sourcePath) == "wav")
            && AudioImportHeuristics.ParseWavSampleLoop(CollectionsMarshal.AsSpan(bytes), out _,
                out _);
        return facts;
    }

    /// What each setting does to this sound, from its facts: Stream and Loop when the sound does it
    /// anyway, Force mono on a mono sound, how much the trim cuts, how far Normalize moves its peak.
    public void DescribeSetting(string sourcePath, ImportOptions? options, object? prepared,
        FieldAccessor setting, out string outEffect, out string outReason)
    {
        ArgumentNullException.ThrowIfNull(setting);

        outEffect = string.Empty;
        outReason = string.Empty;
        if (prepared is not AudioFileFacts facts)
        {
            return;
        }

        AudioClipMetadata metadata = facts.Metadata;
        switch (setting.Name)
        {
            case "Stream":
                if (AudioImportHeuristics.ShouldStreamByDefault(metadata.DurationSeconds,
                        facts.SizeBytes))
                {
                    outReason = "It streams anyway: it is over 10 s or 2 MB";
                }

                break;
            case "ForceMono":
                if (metadata.Channels == 1)
                {
                    outReason = "It is mono already";
                }

                break;
            case "Loop":
                if (facts.LoopPoints)
                {
                    outReason = "It loops anyway, by its own loop points";
                }

                break;
            case "TrimTrailingSilence":
                int cut = (metadata.FrameCount > (ulong)facts.AudibleFrames)
                    ? (int)metadata.FrameCount - facts.AudibleFrames
                    : 0;
                if ((cut == 0) || (metadata.SampleRate == 0))
                {
                    outReason = "It has no silent tail";
                }
                else
                {
                    double seconds = (double)cut / metadata.SampleRate;
                    outEffect = string.Format(CultureInfo.InvariantCulture,
                        "Cuts {0:F2} s from the end", seconds);
                }

                break;
            case "Normalize":
                if (facts.Peak == 0)
                {
                    outReason = "It is silent";
                }
                else
                {
                    float gain = 20.0f * MathF.Log10(AudioEdits.NormalizeTarget / facts.Peak);
                    outEffect = string.Format(CultureInfo.InvariantCulture, "{0}{1:F1} dB",
                        (gain >= 0.0f) ? "+" : string.Empty, gain);
                }

                break;
            default:
                break;
        }
    }

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        List<byte> bytes = [];
        Result read = FileSystem.ReadFile(sourcePath, bytes);
        if (!read.IsOk)
        {
            return Result<Instance>.Fail(read.Error);
        }

        // Probed BEFORE anything is copied, so an undecodable file is refused rather than staged
        // into the project and left to fail at cook.
        if (!AudioCodec.Probe(CollectionsMarshal.AsSpan(bytes), out AudioClipMetadata metadata))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Audio: '{sourcePath}' is not decodable, so the import was refused");
            return Result<Instance>.Fail(ErrorCode.InvalidArgument);
        }

        // The name claimed by the clash rule, the file copied in beside any other's.
        Result<Instance> claimed = ImportPaths.ClaimSingleAsset(context, group, options,
            sourcePath, AudioAssetType, out string fileName);
        if (!claimed.IsOk)
        {
            return claimed;
        }

        Instance instance = claimed.Value;

        AudioImportOptions? audioOptions = options as AudioImportOptions;
        AudioClipAsset asset = new AudioClipAsset
        {
            Stream = ((audioOptions != null) && audioOptions.Stream)
                || AudioImportHeuristics.ShouldStreamByDefault(metadata.DurationSeconds,
                    bytes.Count),
        };
        asset.FileName.Set(fileName);
        if (audioOptions != null)
        {
            asset.ForceMono = audioOptions.ForceMono;
            asset.Loop = audioOptions.Loop;
            asset.TrimTrailingSilence = audioOptions.TrimTrailingSilence;
            asset.Normalize = audioOptions.Normalize;
        }

        // An AUTHORED loop wins over the checkbox: the author already said where it loops in
        // whatever editor wrote the file.
        if ((ImportPaths.ExtensionLower(sourcePath) == "wav")
            && AudioImportHeuristics.ParseWavSampleLoop(CollectionsMarshal.AsSpan(bytes),
                out ulong loopStart, out ulong loopEnd))
        {
            asset.Loop = true;
            asset.LoopStartFrame = loopStart;
            asset.LoopEndFrame = loopEnd;
        }

        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }
}
