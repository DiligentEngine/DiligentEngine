using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Core;

/// One shortcut the user rebound: the action's id and the chord as a binding writes it
/// ("ctrl-shift-z"; empty is "no shortcut", on purpose, distinct from the declaration's default).
///
/// Version 2 keeps the chord as that text; version 1, written before the editor moved onto the GUI,
/// kept the old UI module's key code and modifier bits, which read once as their keys and save as
/// text after. HAND WRITTEN rather than generated: the body branches on the stored version.
///
/// THE VERSION 1 BRANCH IS KEPT although decision 5 means nothing this engine reads was written by
/// the Beef: it is the legacy reader of a record a settings file may carry, and the other rows'
/// legacy readers (the property animation clip's version 0, the sequence's) were kept on the same
/// ground.
public sealed class ShortcutOverrideEntry : ISerializable
{
    /// The identity the generated attribute emitted, from the qualified name.
    public static readonly ulong TypeId =
        Diligent.Core.Serialization.TypeId.Of("Diligent.Editor.Core.ShortcutOverrideEntry");

    public const uint DataVersion = 2;

    /// The oldest layout the reader below still understands.
    public const uint MinReadDataVersion = 1;

    public string Id = string.Empty;

    public string Keys = string.Empty;

    public EditorShortcut Chord => EditorShortcut.Of(Keys);

    /// A chord version 1 kept, the old UI module's key code (SDL's scancode, the USB HID usage) and
    /// modifier bits (SDL's: Shift 0x0003, Ctrl 0x00C0, Alt 0x0300, Gui 0x0C00), as the binding text
    /// the keymap reads ("ctrl-t"), the modifiers in the order KeystrokeName writes them so the text
    /// saves back unchanged. Empty for a key the GUI does not name (a modifier key alone, the
    /// keypad's equals) or no key at all.
    public static string LegacyChordKeys(uint key, uint modifiers)
    {
        string name = LegacyKeyName(key);
        if (name.Length == 0)
        {
            return string.Empty;
        }

        StringBuilder keys = new StringBuilder();
        if ((modifiers & 0x00C0) != 0)
        {
            _ = keys.Append("ctrl-");
        }

        if ((modifiers & 0x0003) != 0)
        {
            _ = keys.Append("shift-");
        }

        if ((modifiers & 0x0300) != 0)
        {
            _ = keys.Append("alt-");
        }

        if ((modifiers & 0x0C00) != 0)
        {
            _ = keys.Append("super-");
        }

        return keys.Append(name).ToString();
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);
        VersionedPayload.Begin(ar, TypeId, DataVersion, MinReadDataVersion, true);
        if (!ar.IsPayloadOk)
        {
            VersionedPayload.End(ar);
            return;
        }

        ar.BeginObject();
        Serializing.Serialize(ar, "id", ref Id);
        if (ar.Version >= 2)
        {
            Serializing.Serialize(ar, "keys", ref Keys);
        }
        else
        {
            uint key = 0;
            uint modifiers = 0;
            Serializing.SerializeValue(ar, "key", ref key);
            Serializing.SerializeValue(ar, "modifiers", ref modifiers);
            Keys = LegacyChordKeys(key, modifiers);
        }

        ar.EndObject();
        VersionedPayload.End(ar);
    }

    private static string LegacyKeyName(uint key)
    {
        if ((key >= 4) && (key <= 29))
        {
            return ((char)('a' + (key - 4))).ToString();
        }

        if ((key >= 30) && (key <= 38))
        {
            return ((char)('1' + (key - 30))).ToString();
        }

        if ((key >= 58) && (key <= 69))
        {
            return string.Create(CultureInfo.InvariantCulture, $"f{key - 57}");
        }

        if ((key >= 104) && (key <= 115))
        {
            return string.Create(CultureInfo.InvariantCulture, $"f{key - 91}");
        }

        if ((key >= 89) && (key <= 97))
        {
            return string.Create(CultureInfo.InvariantCulture, $"numpad{key - 88}");
        }

        return key switch
        {
            39 => "0",
            40 => "enter",
            41 => "escape",
            42 => "backspace",
            43 => "tab",
            44 => "space",
            45 => "minus",
            46 => "equals",
            47 => "leftbracket",
            48 => "rightbracket",
            49 => "backslash",
            51 => "semicolon",
            52 => "apostrophe",
            53 => "grave",
            54 => "comma",
            55 => "period",
            56 => "slash",
            57 => "capslock",
            70 => "printscreen",
            71 => "scrolllock",
            72 => "pause",
            73 => "insert",
            74 => "home",
            75 => "pageup",
            76 => "delete",
            77 => "end",
            78 => "pagedown",
            79 => "right",
            80 => "left",
            81 => "down",
            82 => "up",
            83 => "numlock",
            84 => "numpaddivide",
            85 => "numpadmultiply",
            86 => "numpadminus",
            87 => "numpadplus",
            88 => "numpadenter",
            98 => "numpad0",
            99 => "numpaddecimal",
            101 => "menu",
            _ => string.Empty,
        };
    }
}

/// The user's shortcut overrides (Preferences &gt; Shortcuts), keyed by action id, a settings
/// section. Captured from the registry on Save, applied to it after every domain has registered its
/// actions (an id nobody registered, a domain not loaded in this build, stays in the section
/// untouched, so a later run still has it).
[Serialized(1)]
public sealed partial class EditorShortcutSettings
{
    public List<ShortcutOverrideEntry> Overrides = [];

    public ShortcutOverrideEntry? Find(string id)
    {
        foreach (ShortcutOverrideEntry entry in Overrides)
        {
            if (entry.Id == id)
            {
                return entry;
            }
        }

        return null;
    }

    /// The registry's overrides into the section: every registered action with one is written (added
    /// or updated), a registered one without is removed (reset to the default); an entry for an id
    /// the registry does not know is kept. Returns how many entries the section holds after.
    public int Capture(EditorActionRegistry actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        foreach (EditorActionDeclaration action in actions.Actions)
        {
            ShortcutOverrideEntry? entry = Find(action.Id);
            if (!actions.HasOverride(action.Id))
            {
                if (entry != null)
                {
                    _ = Overrides.Remove(entry);
                }

                continue;
            }

            if (entry == null)
            {
                entry = new ShortcutOverrideEntry { Id = action.Id };
                Overrides.Add(entry);
            }

            entry.Keys = actions.Shortcut(action.Id).Keys();
        }

        return Overrides.Count;
    }

    /// The section's overrides into the registry, entry by entry through Rebind: an unknown id is
    /// skipped silently (a domain not loaded), a collision is logged and skipped (the other action
    /// keeps the chord). Returns how many bound.
    public int ApplyTo(EditorActionRegistry actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        int applied = 0;
        foreach (ShortcutOverrideEntry entry in Overrides)
        {
            Result bound = actions.Rebind(entry.Id, entry.Chord,
                out EditorActionDeclaration? holder);
            if (bound.IsOk)
            {
                applied++;
            }
            else if ((bound.Error == ErrorCode.AlreadyExists) && (holder != null))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Editor: shortcut override for '{entry.Id}' skipped: '{holder.Id}' holds {entry.Chord}");
            }
        }

        return applied;
    }
}

/// The Preferences page's staged shortcut edits, a chord chosen per action or a reset to the
/// default, applied together on Save. Applying first frees every staged action's chord, so two
/// actions can swap chords in one save; a chord another (unstaged) action holds is a collision: that
/// action keeps it, the staged one goes back to what it had, and the collision is reported ("Ctrl+S:
/// 'Save' holds it"). The registry's overrides are then captured into the section for the store.
public sealed class ShortcutEdits
{
    private readonly List<Entry> m_entries = [];

    public int Count => m_entries.Count;

    public bool IsEmpty => m_entries.Count == 0;

    public void Set(string id, EditorShortcut chord)
    {
        Entry entry = Stage(id);
        entry.Reset = false;
        entry.Chord = chord;
    }

    public void Reset(string id)
    {
        Entry entry = Stage(id);
        entry.Reset = true;
        entry.Chord = new EditorShortcut();
    }

    public void Discard(string id)
    {
        Entry? entry = Pending(id);
        if (entry != null)
        {
            _ = m_entries.Remove(entry);
        }
    }

    public Entry? Pending(string id)
    {
        foreach (Entry entry in m_entries)
        {
            if (entry.Id == id)
            {
                return entry;
            }
        }

        return null;
    }

    /// Returns how many edits took effect; the collisions, one line each, appended to `collisions`
    /// when given. The edits are consumed.
    public int Apply(EditorActionRegistry actions, EditorShortcutSettings section,
        List<string>? collisions = null)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(section);

        // What each staged action had, to give back on a collision.
        bool[] hadOverride = new bool[m_entries.Count];
        EditorShortcut[] previous = new EditorShortcut[m_entries.Count];
        for (int i = 0; i < m_entries.Count; i++)
        {
            string id = m_entries[i].Id;
            hadOverride[i] = actions.HasOverride(id);
            previous[i] = actions.Shortcut(id);

            // Freed, so swaps work.
            _ = actions.Rebind(id, new EditorShortcut());
        }

        int applied = 0;
        for (int i = 0; i < m_entries.Count; i++)
        {
            Entry entry = m_entries[i];
            if (actions.Find(entry.Id) == null)
            {
                continue;
            }

            if (entry.Reset)
            {
                actions.ResetShortcut(entry.Id);
                applied++;
                continue;
            }

            if (actions.Rebind(entry.Id, entry.Chord, out EditorActionDeclaration? holder).IsOk)
            {
                applied++;
                continue;
            }

            // Back to what it had.
            if (hadOverride[i])
            {
                _ = actions.Rebind(entry.Id, previous[i]);
            }
            else
            {
                actions.ResetShortcut(entry.Id);
            }

            if ((collisions != null) && (holder != null))
            {
                collisions.Add($"{entry.Chord}: '{holder.Label}' holds it");
            }
        }

        m_entries.Clear();
        _ = section.Capture(actions);
        return applied;
    }

    private Entry Stage(string id)
    {
        Entry? entry = Pending(id);
        if (entry == null)
        {
            entry = new Entry { Id = id };
            m_entries.Add(entry);
        }

        return entry;
    }

    public sealed class Entry
    {
        public string Id = string.Empty;

        public bool Reset;

        public EditorShortcut Chord;
    }
}
