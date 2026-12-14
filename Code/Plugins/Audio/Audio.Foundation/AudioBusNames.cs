using System;

namespace Diligent.Audio;

/// Naming the fixed buses.
public static class AudioBusNames
{
    /// The fixed bus a name means, ASCII case insensitively. False when it is not one of the four,
    /// which is what tells a caller to look among the named buses instead.
    ///
    /// The SHARED seam between applying a layout, validating a cooked one, and addressing a bus by
    /// string: three readings of the same name would drift apart.
    public static bool TryParse(ReadOnlySpan<char> name, out AudioBus bus)
    {
        bus = AudioBus.Master;

        if (Equals(name, "master"))
        {
            return true;
        }

        if (Equals(name, "effects"))
        {
            bus = AudioBus.Effects;
            return true;
        }

        if (Equals(name, "music"))
        {
            bus = AudioBus.Music;
            return true;
        }

        if (Equals(name, "ui"))
        {
            bus = AudioBus.UI;
            return true;
        }

        return false;
    }

    /// A fixed bus's canonical name.
    public static ReadOnlySpan<char> NameOf(AudioBus bus) => bus switch
    {
        AudioBus.Master => "Master",
        AudioBus.Effects => "Effects",
        AudioBus.Music => "Music",
        AudioBus.UI => "UI",

        // The Beef's switch was exhaustive with no default arm, which its compiler enforced. C#
        // has no equivalent, because an enum variable may hold a value that was never declared, so
        // the arm answers the empty name rather than inventing one of the four.
        _ => default,
    };

    /// The lower case comparison, against an already lower case literal.
    ///
    /// ASCII by hand rather than through a culture aware comparison: a bus name is content, and a
    /// Turkish locale lower casing the I in "ui" would stop a saved layout resolving.
    private static bool Equals(ReadOnlySpan<char> name, ReadOnlySpan<char> lowerCase)
    {
        if (name.Length != lowerCase.Length)
        {
            return false;
        }

        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if ((c >= 'A') && (c <= 'Z'))
            {
                c = (char)(c + 32);
            }

            if (c != lowerCase[i])
            {
                return false;
            }
        }

        return true;
    }
}
