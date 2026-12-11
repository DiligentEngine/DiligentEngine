using System;
using System.Collections.Generic;

namespace Diligent.Engine.Run;

/// How a run's window presents, reached by a game as `Display`: what an options menu's frame rate
/// setting lists, the mode the window presents in, and a switch.
///
/// The host fills it and decides what choosing does, as the quality levels work: the player offers
/// the modes its window takes, presents in a choice and keeps it in the user's settings; a Game tab
/// offers the same and keeps a choice for the session without presenting in it, since it draws in
/// the editor's windows, which present as the editor's preferences say. A run that offers none
/// lists none, reads an empty name and refuses a set.
///
/// A PLAIN SERVICE, as every other facade in the port is: the host language is the script language,
/// so what the Beef reached under a short name a game calls directly.
public sealed class DisplayOptions
{
    private readonly List<string> m_modes = [];

    private string m_current = string.Empty;

    /// Presents in the mode named, one offered; false when the window refused it.
    private Func<string, bool>? m_onChoose;

    // === The host's ===

    /// The mode the window presents in, by name.
    public string CurrentMode
    {
        get => m_current;
        set => m_current = value ?? string.Empty;
    }

    /// Offers no modes.
    public void Clear()
    {
        m_modes.Clear();
        m_current = string.Empty;
    }

    /// Offers a mode by its name ("vsync", "mailbox", "immediate"), after those offered already.
    public void Add(string name) => m_modes.Add(name);

    /// Whether the mode named `name` is offered.
    public bool Offers(string name) => m_modes.Contains(name);

    /// What choosing a mode does: presents in it, true when the window took it. Replaces any
    /// earlier one.
    public void SetOnChoose(Func<string, bool>? onChoose) => m_onChoose = onChoose;

    // === A game's ===

    /// Fills `outNames` with the present modes the window takes, by name, vsync first.
    public void PresentModes(List<string> outNames)
    {
        if (outNames == null)
        {
            return;
        }

        outNames.Clear();
        outNames.AddRange(m_modes);
    }

    /// The mode the window presents in.
    public string PresentMode() => m_current;

    /// Presents in the mode named `name` now, and keeps the choice; false, and nothing changes, for
    /// a mode the run does not offer or the window refused.
    public bool SetPresentMode(string name)
    {
        if (!Offers(name))
        {
            return false;
        }

        if ((m_onChoose != null) && !m_onChoose(name))
        {
            return false;
        }

        m_current = name;
        return true;
    }
}
