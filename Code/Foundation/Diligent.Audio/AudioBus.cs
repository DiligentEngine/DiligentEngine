namespace Diligent.Audio;

/// The FIXED bus layout: everything feeds Master, through one of three.
///
/// This enum IS the topology, and it is the addressing model components and saved data use. Named
/// buses are additive on top of it rather than a replacement for it.
public enum AudioBus : byte
{
    Master = 0,

    /// One shots and world sounds.
    Effects = 1,

    /// Streamed music, routed through the graph like everything else rather than around it.
    Music = 2,

    UI = 3,
}

/// The Beef carried this as a member of the enum itself, which C# has no spelling for.
public static class AudioBusCount
{
    public const int Count = 4;
}
