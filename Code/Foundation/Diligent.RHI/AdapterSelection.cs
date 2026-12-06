using System.Collections.Generic;

namespace Diligent.RHI;

/// Ordering adapters so the best GPU comes first.
///
/// One place defines the order, so every backend agrees on what element zero means.
public static class AdapterSelection
{
    /// Lower is more preferred.
    public static int PreferenceRank(AdapterType type) => type switch
    {
        AdapterType.DiscreteGpu => 0,
        AdapterType.IntegratedGpu => 1,
        AdapterType.Unknown => 2,
        AdapterType.Cpu => 3,
        _ => 3,
    };

    /// Sorts in place, most preferred first.
    ///
    /// STABLE, so adapters of equal type keep the driver's own order: that order carries the
    /// driver's own preference, and reordering within a type would discard it. An insertion sort
    /// because adapter counts are tiny.
    public static void SortByPreference(List<IAdapter> adapters)
    {
        System.ArgumentNullException.ThrowIfNull(adapters);

        AdapterInfo info = new AdapterInfo();

        int RankOf(IAdapter adapter)
        {
            adapter.GetInfo(info);
            return PreferenceRank(info.Type);
        }

        for (int i = 1; i < adapters.Count; i++)
        {
            IAdapter key = adapters[i];
            int keyRank = RankOf(key);
            int j = i;
            while (j > 0 && RankOf(adapters[j - 1]) > keyRank)
            {
                adapters[j] = adapters[j - 1];
                j--;
            }

            adapters[j] = key;
        }
    }
}
