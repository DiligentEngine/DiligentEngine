using System;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Input;
using Diligent.Settings;

// `Settings` names BOTH the namespace and the type in it, and inside this namespace the bare name
// resolves to the namespace. The same hazard as `Imaging.Image` and `Models.Model`, handled the
// same way the port handles `SeekOrigin`: an alias, so the type is named once.
using SettingsStore = Diligent.Settings.Settings;

using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.SystemPaths;
using static Diligent.Xml.Serialization.XmlFormat;

namespace Diligent.Engine.Run;

/// One store's file and its values: the global store, a slot open for writing, or a slot read.
///
/// The file is an ordinary settings file holding a values section and a saved-time section (when it
/// was last saved), written whole and atomically.
public sealed class SaveFile
{
    private string m_path = string.Empty;

    /// The file's whole settings store: its sections, and any section a newer build wrote, kept so
    /// this build's write does not drop it.
    private SettingsStore m_store = new SettingsStore();

    private bool m_changed;

    /// MarkChanged, made once rather than at every Values.
    private readonly Action m_markChanged;

    public SaveFile() => m_markChanged = MarkChanged;

    public bool IsOpen => m_path.Length != 0;

    public string Path => m_path;

    /// The game's values. A change to them marks the file, so the next flush writes it.
    public SaveValues Values
    {
        get
        {
            SaveValues values = m_store.Section<SaveValues>();
            values.SetOnChanged(m_markChanged);
            return values;
        }
    }

    /// The player's own bindings of the game's controls, a section of their own beside the values
    /// (so clearing the values keeps them); the global store's alone. Open replaces the store: ask
    /// again after it.
    public InputBindingOverrides Bindings => m_store.Section<InputBindingOverrides>();

    /// When this store was last saved (Unix seconds), nought for one never saved.
    public long SavedAt => m_store.Find<SaveInfo>()?.SavedAt ?? 0;

    public bool HasChanges => m_changed;

    /// Which store this is, for a handle: a number no other store of the run has had.
    public ulong Serial { get; set; }

    /// Names the store's file and reads it. Absent is an empty store. Unreadable is an empty store
    /// and a warning, and the file is set aside first ("&lt;path&gt;.unreadable") so the next write
    /// never replaces the player's progress; when it cannot be moved, the store is closed instead
    /// and writes nowhere. An empty path closes the store: values stay readable but are written
    /// nowhere. False when it was closed that way.
    public bool Open(string path)
    {
        m_path = path ?? string.Empty;
        m_store = new SettingsStore();
        m_changed = false;
        if ((m_path.Length == 0) || !FileExists(m_path))
        {
            return true;
        }

        RegisterSections();
        bool read;
        {
            // Closed at the end of this block, before the file may be moved aside below.
            FileStream file = new FileStream(m_path, FileMode.Read);
            read = file.IsValid && m_store.Load(file, XmlSerializerFactory()).IsOk;
            file.Dispose();
        }

        if (read)
        {
            return true;
        }

        m_store = new SettingsStore();
        if (SetAsideUnreadable(m_path, out string aside).IsOk)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Save: could not read the save '{m_path}'; it was moved to '{aside}', and the game starts from an empty save");
            return true;
        }

        GlobalLogger.Log(LogLevel.Warning,
            $"Save: could not read the save '{m_path}', nor move it aside; this run writes no save, so the file stays as it is");
        m_path = string.Empty;
        return false;
    }

    /// Reads the file at `path` as it is, without naming it for writing: a slot read. False, and an
    /// empty store, when it is absent or cannot be read; the file is left where it is.
    public bool Read(string path)
    {
        // A read names no file to write.
        m_path = string.Empty;
        m_store = new SettingsStore();
        m_changed = false;
        if (!FileExists(path))
        {
            return false;
        }

        RegisterSections();
        FileStream file = new FileStream(path, FileMode.Read);
        bool read = file.IsValid && m_store.Load(file, XmlSerializerFactory()).IsOk;
        file.Dispose();
        if (read)
        {
            return true;
        }

        m_store = new SettingsStore();
        return false;
    }

    /// A change the next flush writes. A setter that reported a change calls it.
    public void MarkChanged() => m_changed = true;

    /// Writes the store if it changed since the last write, its saved time set to `now`. True when
    /// the file holds it afterwards (nothing to write counts); false when the write failed or there
    /// is no file.
    public bool Flush(long now)
    {
        if (!IsOpen)
        {
            return false;
        }

        if (!m_changed)
        {
            return true;
        }

        SaveInfo info = m_store.Section<SaveInfo>();
        long before = info.SavedAt;
        info.SavedAt = now;
        if (!Write())
        {
            info.SavedAt = before;
            return false;
        }

        m_changed = false;
        return true;
    }

    /// Writes the store as it is, its saved time unchanged: a slot made empty, never saved.
    public bool WriteAsIs() => IsOpen && Write();

    /// The types of a save file's sections (its values, its saved time, the bindings): a load makes
    /// each by its name.
    private static void RegisterSections()
    {
        SaveValues.Register();
        SaveInfo.Register();
        InputBindingOverrides.Register();
    }

    private bool Write()
    {
        MemoryStream buffer = new MemoryStream();
        if (m_store.Save(buffer, XmlSerializerFactory()).IsError)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Save: could not encode the save '{m_path}'");
            return false;
        }

        string directory = Core.IO.Path.Parent(m_path).ToString();
        if (directory.Length != 0)
        {
            _ = CreateDirectory(directory);
        }

        if (WriteFileAtomic(m_path, buffer.Bytes).IsError)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Save: could not write the save '{m_path}'");
            return false;
        }

        // A browser keeps it only once pushed to the page's storage.
        PersistUserData();
        return true;
    }
}

/// How a slot open for writing is written: as the game plays (when the run stops, when the
/// application goes to the background, on a flush), or only at its save points (its own flush).
public enum SlotWrites : byte
{
    AsItPlays,
    AtSavePoints,
}

/// A store a game holds: the serial of a store of the run's saves. Invalid (nought), or stale once
/// its store is gone (a slot closed, deleted, replaced, or read again), it reaches nothing.
public readonly struct SaveStoreHandle : IEquatable<SaveStoreHandle>
{
    public SaveStoreHandle(ulong serial) => Serial = serial;

    public ulong Serial { get; }

    public bool IsSet => Serial != 0;

    public bool Equals(SaveStoreHandle other) => Serial == other.Serial;

    public override bool Equals(object? obj) => obj is SaveStoreHandle other && Equals(other);

    public override int GetHashCode() => Serial.GetHashCode();

    public static bool operator ==(SaveStoreHandle a, SaveStoreHandle b) => a.Equals(b);

    public static bool operator !=(SaveStoreHandle a, SaveStoreHandle b) => !a.Equals(b);
}
