namespace Diligent.Render;

/// How a reflection probe's captured cubemap refreshes.
public enum ProbeUpdateMode : uint
{
    /// Captured once and fully prefiltered, then cached until the probe moves or is invalidated.
    Static = 0,

    /// Recaptured on a round robin, with a cheaper prefilter.
    Realtime = 1,

    /// Only when asked.
    Manual = 2,
}
