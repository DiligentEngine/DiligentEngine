namespace Diligent.Engine.Render;

/// THE ordered scene pass multisampling levels, and the mapping between an index and a sample
/// count.
///
/// The single source of truth for both: add a level here, raise the device ceiling, and every
/// menu and every conversion picks it up, because nothing else writes the list down. The device
/// still clamps at runtime, so a level the hardware cannot do is simply not offered rather than
/// failing.
public static class MsaaLevels
{
    /// A read only array where the Beef had a fixed `MsaaLevel[3]`: the list is a constant, and
    /// nothing may append to it.
    public static readonly MsaaLevel[] All =
    [
        new MsaaLevel(1, "Off"),
        new MsaaLevel(2, "2x"),
        new MsaaLevel(4, "4x"),
    ];

    public static uint Count => (uint)All.Length;

    /// The highest level whose count does not exceed `samples`, so a stored four selects the four
    /// times level and a stored three selects two times rather than nothing.
    public static int IndexForSamples(uint samples)
    {
        int index = 0;
        for (uint i = 0; i < Count; i++)
        {
            if (samples >= All[i].Samples)
            {
                index = (int)i;
            }
        }

        return index;
    }

    /// One sample, meaning off, for an index that is not a level.
    public static uint SamplesForIndex(int index) =>
        ((index >= 0) && (index < (int)Count)) ? All[index].Samples : 1;
}
