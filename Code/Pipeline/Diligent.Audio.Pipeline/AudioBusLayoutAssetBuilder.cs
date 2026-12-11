using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Pipeline.Core;
using static Diligent.Core.Math;

namespace Diligent.Audio.Pipeline;

/// Folds the flat authored mixer into the wire's generic effect chain.
public sealed class AudioBusLayoutAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(AudioBusLayoutAsset);

    public Type ProductType => typeof(Resource.AudioBusLayoutSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Two, for the custom buses.
    public int Version => 2;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        AudioBusLayoutAsset authored = (AudioBusLayoutAsset)asset;
        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        string name = authored.FileName.Value;
        AudioBusLayout layout = new AudioBusLayout();

        FoldBus(authored.Master, name, layout[AudioBus.Master]);
        FoldBus(authored.Effects, name, layout[AudioBus.Effects]);
        FoldBus(authored.Music, name, layout[AudioBus.Music]);
        FoldBus(authored.UI, name, layout[AudioBus.UI]);

        // The custom slots. A slot shadowing a fixed bus, or repeating another slot's name, is
        // SKIPPED with a warning: the mixer still works, minus one bus the author can see is
        // missing.
        foreach (AudioCustomBusSlot slot in authored.Custom)
        {
            if (slot.Name.Length == 0)
            {
                continue;
            }

            if (AudioBusNames.TryParse(slot.Name, out _))
            {
                string slotName = slot.Name;
                GlobalLogger.Log(LogLevel.Warning,
                    $"Audio: the bus layout '{name}' has a custom bus '{slotName}' shadowing a fixed one, so the slot is skipped");
                continue;
            }

            bool duplicate = false;
            foreach (AudioNamedBus existing in layout.CustomBuses)
            {
                if (existing.Name == slot.Name)
                {
                    duplicate = true;
                    break;
                }
            }

            if (duplicate)
            {
                string slotName = slot.Name;
                GlobalLogger.Log(LogLevel.Warning,
                    $"Audio: the bus layout '{name}' repeats the custom bus '{slotName}', so the slot is skipped");
                continue;
            }

            AudioNamedBus named = new AudioNamedBus
            {
                Name = slot.Name,
                Parent = slot.Parent,
            };
            FoldBus(slot.Bus, name, named.Settings);
            layout.CustomBuses.Add(named);
        }

        // A parent CYCLE is a broken mixer and FAILS the cook, unlike an unknown parent, which only
        // warns at apply and falls back to the master bus. A cycle has no fallback: every bus in it
        // waits on another.
        Result cycles = HasParentCycle(layout, name);
        if (!cycles.IsOk)
        {
            return cycles;
        }

        Resource.AudioBusLayoutSource cooked = new Resource.AudioBusLayoutSource();
        Resource.AudioBusLayoutSource.FromLayout(layout, cooked);
        return context.Output.WriteObject(cooked);
    }

    /// The flat editor fields into the generic chain, in a fixed order so the same authoring always
    /// produces the same wire.
    private static void FoldBus(AudioBusAuthoring bus, string assetName,
        AudioBusSettings outSettings)
    {
        outSettings.Volume = Clamp(bus.Volume, 0.0f, 4.0f);
        outSettings.Muted = bus.Muted;

        if (bus.LowpassHz > 0.0f)
        {
            outSettings.Effects.Add(new AudioBusEffectDesc
            {
                Kind = AudioBusEffectKind.Lowpass,
                FrequencyHz = bus.LowpassHz,
            });
        }

        if (bus.HighpassHz > 0.0f)
        {
            outSettings.Effects.Add(new AudioBusEffectDesc
            {
                Kind = AudioBusEffectKind.Highpass,
                FrequencyHz = bus.HighpassHz,
            });
        }

        if (bus.DelaySeconds > 0.0f)
        {
            if (bus.DelayDecay >= 1.0f)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Audio: the bus layout '{assetName}' asks for a delay decay of one or more, which self oscillates, so it is clamped");
            }

            outSettings.Effects.Add(new AudioBusEffectDesc
            {
                Kind = AudioBusEffectKind.Delay,
                DelaySeconds = bus.DelaySeconds,
                DelayDecay = Clamp(bus.DelayDecay, 0.0f, 0.99f),
            });
        }

        if (bus.ReverbWet > 0.0f)
        {
            outSettings.Effects.Add(new AudioBusEffectDesc
            {
                Kind = AudioBusEffectKind.Reverb,
                RoomSize = Clamp(bus.ReverbRoomSize, 0.0f, 1.0f),
                Damping = Clamp(bus.ReverbDamping, 0.0f, 1.0f),
                WetLevel = Clamp(bus.ReverbWet, 0.0f, 1.0f),
            });
        }
    }

    private static Result HasParentCycle(AudioBusLayout layout, string assetName)
    {
        for (int i = 0; i < layout.CustomBuses.Count; i++)
        {
            int cursor = i;
            int steps = 0;
            while (true)
            {
                string parent = layout.CustomBuses[cursor].Parent;
                if ((parent.Length == 0) || AudioBusNames.TryParse(parent, out _))
                {
                    // It reached a fixed bus, so this chain terminates.
                    break;
                }

                bool found = false;
                for (int j = 0; j < layout.CustomBuses.Count; j++)
                {
                    if (layout.CustomBuses[j].Name == parent)
                    {
                        cursor = j;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    // An unknown parent, which is warned about at apply rather than here.
                    break;
                }

                if ((cursor == i) || (++steps > layout.CustomBuses.Count))
                {
                    string busName = layout.CustomBuses[i].Name;
                    GlobalLogger.Log(LogLevel.Error,
                        $"Audio: the bus layout '{assetName}' has the custom bus '{busName}' in a parent cycle, so the cook failed");
                    return Result.Fail(ErrorCode.InvalidArgument);
                }
            }
        }

        return Result.Ok;
    }
}
