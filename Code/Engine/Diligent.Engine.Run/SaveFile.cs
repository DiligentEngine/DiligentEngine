using System;
using System.Collections.Generic;
using System.Threading;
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
///
/// Two copies of a game (two play-in-editor instances, or a game started twice) can hold the same
/// file. A store that merges on write (the global store) reads the file again under a lock before
/// it writes, and puts only the values this copy changed over what is there, taking the rest as the
/// file has them: neither copy's changes are lost. A store that does not (a slot, one playthrough's)
/// is written whole, with a warning when another copy wrote it since this one read it.
public sealed class SaveFile
{
    /// How long a write waits for another copy's write to finish before it writes anyway.
    private const int LockWaitMilliseconds = 2000;

    private string m_path = string.Empty;

    /// The file's whole settings store: its sections, and any section a newer build wrote, kept so
    /// this build's write does not drop it.
    private SettingsStore m_store = new SettingsStore();

    private bool m_changed;

    /// The values this copy changed since it last wrote: the ones a merge puts over the file's.
    private readonly HashSet<string> m_changedKeys = new HashSet<string>(StringComparer.Ordinal);

    /// A section other than the values changed (MarkChanged): this copy's sections are written as
    /// they are, rather than taken from the file.
    private bool m_sectionsChanged;

    /// While a merge takes the file's values in, which are not this copy's changes.
    private bool m_merging;

    /// The saved time the file had when this copy last read or wrote it.
    private long m_knownSavedAt;

    /// NoteValueChanged, made once rather than at every Values.
    private readonly Action<string> m_noteValueChanged;

    public SaveFile() => m_noteValueChanged = NoteValueChanged;

    /// Whether a write merges with the file as another copy left it (the global store), rather than
    /// replacing it whole.
    public bool MergesOnWrite { get; set; }

    public bool IsOpen => m_path.Length != 0;

    public string Path => m_path;

    /// The game's values. A change to them marks the file, so the next flush writes it.
    public SaveValues Values
    {
        get
        {
            SaveValues values = m_store.Section<SaveValues>();
            values.SetOnChanged(m_noteValueChanged);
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
        ForgetChanges();
        m_knownSavedAt = 0;
        if ((m_path.Length == 0) || !FileExists(m_path))
        {
            return true;
        }

        if (LoadInto(m_store, m_path))
        {
            m_knownSavedAt = SavedAt;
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
        ForgetChanges();
        if (!FileExists(path))
        {
            return false;
        }

        if (LoadInto(m_store, path))
        {
            m_knownSavedAt = SavedAt;
            return true;
        }

        m_store = new SettingsStore();
        return false;
    }

    /// A change to a section other than the values (the bindings) that the next flush writes.
    public void MarkChanged()
    {
        m_changed = true;
        m_sectionsChanged = true;
    }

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

        if (MergesOnWrite)
        {
            return MergeAndWrite(now);
        }

        WarnIfReplaced();
        return WriteSaved(now);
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

    /// Reads the settings file at `path` into `store`. False when it cannot be opened or read.
    private static bool LoadInto(SettingsStore store, string path)
    {
        RegisterSections();
        FileStream file = new FileStream(path, FileMode.Read);
        bool read = file.IsValid && store.Load(file, XmlSerializerFactory()).IsOk;
        file.Dispose();
        return read;
    }

    private void NoteValueChanged(string key)
    {
        if (m_merging)
        {
            return;
        }

        m_changed = true;
        _ = m_changedKeys.Add(key);
    }

    private void ForgetChanges()
    {
        m_changed = false;
        m_changedKeys.Clear();
        m_sectionsChanged = false;
    }

    /// Writes the store with its saved time set to `now`; the changes forgotten once it is written.
    private bool WriteSaved(long now)
    {
        SaveInfo info = m_store.Section<SaveInfo>();
        long before = info.SavedAt;
        info.SavedAt = now;
        if (!Write())
        {
            info.SavedAt = before;
            return false;
        }

        ForgetChanges();
        m_knownSavedAt = now;
        return true;
    }

    /// Takes the file as another copy left it, puts this copy's changes over it, and writes the
    /// result, under the file's lock so two copies' merges do not cross. This copy's store becomes
    /// the merged one, so it sees the other copy's values from now on.
    private bool MergeAndWrite(long now)
    {
        using FileStream? held = HoldLock();
        if (FileExists(m_path))
        {
            SettingsStore onDisk = new SettingsStore();
            if (LoadInto(onDisk, m_path))
            {
                TakeTheRest(onDisk);
            }
            else
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Save: could not read the save '{m_path}' to merge with it; this copy's save replaces it");
            }
        }

        return WriteSaved(now);
    }

    /// Every value this copy did not change, as `onDisk` has it, and the other sections as it has
    /// them when this copy changed none.
    private void TakeTheRest(SettingsStore onDisk)
    {
        SaveValues mine = Values;
        SaveValues theirs = onDisk.Section<SaveValues>();
        HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < mine.Count; i++)
        {
            _ = keys.Add(mine[i].Key);
        }

        for (int i = 0; i < theirs.Count; i++)
        {
            _ = keys.Add(theirs[i].Key);
        }

        m_merging = true;
        try
        {
            foreach (string key in keys)
            {
                if (!m_changedKeys.Contains(key))
                {
                    _ = mine.SetFrom(theirs, key);
                }
            }
        }
        finally
        {
            m_merging = false;
        }

        if (!m_sectionsChanged)
        {
            // The same object the run's bindings hold, given the file's overrides.
            List<InputBindingOverride> overrides = Bindings.Overrides;
            overrides.Clear();
            overrides.AddRange(onDisk.Section<InputBindingOverrides>().Overrides);
        }
    }

    /// The file's lock, held until the stream is disposed; null when it cannot be had (a browser
    /// has one page per store, and no locks), or another copy kept it past the wait, when the write
    /// goes ahead without it.
    private FileStream? HoldLock()
    {
        if (OperatingSystem.IsBrowser())
        {
            return null;
        }

        string directory = Core.IO.Path.Parent(m_path).ToString();
        if (directory.Length != 0)
        {
            _ = CreateDirectory(directory);
        }

        FileStream lockFile = new FileStream(m_path + ".lock", FileMode.ReadWrite);
        if (lockFile.IsValid)
        {
            long waitedUntil = Environment.TickCount64 + LockWaitMilliseconds;
            do
            {
                if (lockFile.TryLock())
                {
                    return lockFile;
                }

                Thread.Sleep(5);
            }
            while (Environment.TickCount64 < waitedUntil);
        }

        lockFile.Dispose();
        GlobalLogger.Log(LogLevel.Warning,
            $"Save: could not lock the save '{m_path}'; it is written without the lock");
        return null;
    }

    /// Warns when another copy saved the file since this one read or wrote it: this whole write
    /// replaces that copy's.
    private void WarnIfReplaced()
    {
        if ((m_path.Length == 0) || !FileExists(m_path))
        {
            return;
        }

        SettingsStore onDisk = new SettingsStore();
        if (!LoadInto(onDisk, m_path))
        {
            return;
        }

        long theirs = onDisk.Find<SaveInfo>()?.SavedAt ?? 0;
        if (theirs > m_knownSavedAt)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Save: '{m_path}' was saved by another copy of the game since this one read it; this save replaces it");
        }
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
