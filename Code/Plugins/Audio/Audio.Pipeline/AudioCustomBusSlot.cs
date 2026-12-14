using Diligent.Core.Serialization;

namespace Diligent.Audio.Pipeline;

/// A named bus the author added, in one of a fixed bank of slots.
///
/// FIXED slots rather than a list, for the same reason the fields above are flat: the generic
/// property page edits them without an array editor. An empty name disables the slot.
[Serialized]
public sealed partial class AudioCustomBusSlot
{
    /// Empty means the slot is unused.
    public string Name = string.Empty;

    /// One of the fixed bus names, matched without case, or another slot's name. Empty means the
    /// master bus.
    public string Parent = string.Empty;

    public AudioBusAuthoring Bus = new AudioBusAuthoring();
}
