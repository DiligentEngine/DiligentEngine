namespace Diligent.Core.Tests;

/// An argument that counts how often a log message reached for it and how often it was asked to
/// render itself.
///
/// This is how a test can tell that a filtered-out log never formatted its message. In the Beef
/// the probe reached Log as an argument either way, and only a message that was actually built
/// asked it for its text, so one count was enough. Here the hole is not evaluated at all when the
/// level is off, which is the stronger claim, so <see cref="Reads"/> counts the reach and
/// <see cref="Renders"/> the formatting.
///
/// The counts are per instance where the Beef's were static: test classes run in parallel here,
/// and two of them use this.
internal sealed class FormatProbe
{
    public int Reads { get; private set; }

    public int Renders { get; private set; }

    /// Reading this is what an interpolation hole does. It counts the read and hands back the
    /// probe, which the handler then asks for its text.
    public FormatProbe Value
    {
        get
        {
            Reads++;
            return this;
        }
    }

    public override string ToString()
    {
        Renders++;
        return "probe";
    }
}
