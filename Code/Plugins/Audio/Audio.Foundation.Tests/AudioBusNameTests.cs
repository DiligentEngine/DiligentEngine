using Xunit;

namespace Diligent.Audio.Tests;

/// Naming the fixed buses, which is the seam three readers share: applying a layout, validating a
/// cooked one, and addressing a bus by string.
public sealed class AudioBusNameTests
{
    [Fact]
    public void EachFixedBusResolvesFromItsName()
    {
        Assert.True(AudioBusNames.TryParse("Master", out AudioBus master));
        Assert.Equal(AudioBus.Master, master);
        Assert.True(AudioBusNames.TryParse("Effects", out AudioBus effects));
        Assert.Equal(AudioBus.Effects, effects);
        Assert.True(AudioBusNames.TryParse("Music", out AudioBus music));
        Assert.Equal(AudioBus.Music, music);
        Assert.True(AudioBusNames.TryParse("UI", out AudioBus ui));
        Assert.Equal(AudioBus.UI, ui);
    }

    /// CASE INSENSITIVE, because authored data spells them however it likes and a bus that
    /// silently fails to resolve routes the sound somewhere else entirely.
    [Fact]
    public void TheCaseDoesNotMatter()
    {
        Assert.True(AudioBusNames.TryParse("effects", out AudioBus lower));
        Assert.Equal(AudioBus.Effects, lower);
        Assert.True(AudioBusNames.TryParse("EFFECTS", out AudioBus upper));
        Assert.Equal(AudioBus.Effects, upper);
        Assert.True(AudioBusNames.TryParse("EfFeCtS", out AudioBus mixed));
        Assert.Equal(AudioBus.Effects, mixed);
    }

    /// Anything else is NOT a fixed bus, which is what tells a caller to look among the named ones
    /// instead of routing to Master by accident.
    [Fact]
    public void AnythingElseIsNotAFixedBus()
    {
        Assert.False(AudioBusNames.TryParse("", out _));
        Assert.False(AudioBusNames.TryParse("Ambience", out _));

        // A prefix of a real name is not that name.
        Assert.False(AudioBusNames.TryParse("mus", out _));

        // Nor is a name with something after it.
        Assert.False(AudioBusNames.TryParse("musicbox", out _));
    }

    /// The name and the bus round trip, so a layout written out and read back addresses the same
    /// bus.
    [Fact]
    public void ANameAndItsBusRoundTrip()
    {
        AudioBus[] buses = [AudioBus.Master, AudioBus.Effects, AudioBus.Music, AudioBus.UI];
        foreach (AudioBus bus in buses)
        {
            Assert.True(AudioBusNames.TryParse(AudioBusNames.NameOf(bus), out AudioBus parsed));
            Assert.Equal(bus, parsed);
        }
    }
}
