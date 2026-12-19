using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;

using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.SystemPaths;

namespace Diligent.Engine.Run;

/// A run's saves, the values a game keeps between runs, in stores.
///
/// Every game's saves are a folder (`&lt;project&gt;.saves/`): the global store
/// (`global.save.xml`, the values every playthrough shares and the player's bindings) and a game's
/// slots (`slot-&lt;name&gt;.save.xml`, one playthrough's values each), at most one open for
/// writing, and the slots read for a menu. The host names the folder (the player in the user data
/// directory, a Game tab in the project's Editor/ folder). One per run; the run registers it.
///
/// A game with player profiles keeps each player's slots apart (`players/&lt;key&gt;/`, SetPlayer):
/// the slot calls reach the player set, and the global store is still the one every player shares,
/// where the game keeps its list of players. With no player set the slots are the folder's own.
///
/// THE BEEF'S `SavesFacade` IS HERE, by decision 35: it forwarded every call to this object and
/// turned a handle into the `SaveStore` a script held. The store accessors below are that half, and
/// the type does not come. Its `Flush` also guarded on there being a saves folder, which reads
/// `HasSaves &amp;&amp; Flush()` here rather than being folded into Flush, whose answer for a run with no
/// folder (nothing to write, so true) is the Beef's and what the cases expect.
public sealed class RunSaves
{
    private const string GlobalFileName = "global.save.xml";
    private const string SlotPrefix = "slot-";
    private const string SlotSuffix = ".save.xml";
    private const int SlotNameMax = 32;
    private const string PlayersFolderName = "players";

    /// The longest name a whole-file write's temporary adds to a slot's path:
    /// ".&lt;process&gt;-&lt;n&gt;.tmp", each number up to ten digits.
    private const int TemporarySuffixMax = 26;

    /// Windows' MAX_PATH less its terminator: a longer path fails to open there.
    private const int WindowsPathMax = 259;

    private readonly SaveFile m_global = new SaveFile();

    private readonly List<SlotRead> m_reads = [];

    /// Each slot's saved time as last read or written by this run, so a menu's Slots, SlotTime and
    /// ReadSlot read each file once. Kept by every write this run makes to the slot; a file changed
    /// from outside the run (none while it plays) is read again once forgotten.
    private readonly Dictionary<string, long> m_times = new Dictionary<string, long>(
        StringComparer.Ordinal);

    private string m_folder = string.Empty;

    /// The player whose slots these are (folded), empty for the slots outside any player.
    private string m_player = string.Empty;

    /// A player was set in this run: a slot opened outside any player since is worth a warning.
    private bool m_playersUsed;

    private bool m_warnedNoPlayer;

    private SaveFile? m_slot;

    private string m_slotName = string.Empty;

    private SlotWrites m_slotWrites = SlotWrites.AsItPlays;

    private ulong m_nextSerial = 1;

    /// The clock a save's time comes from: Unix seconds. Tests set one.
    private Func<long>? m_clock;

    private bool m_warnedStale;

    private bool m_warnedReadOnly;

    public RunSaves()
    {
        m_global.Serial = m_nextSerial++;

        // Every copy of the game shares it: a write keeps what another copy wrote since.
        m_global.MergesOnWrite = true;
    }

    public string Folder => m_folder;

    /// The player whose slots the slot calls reach (folded), empty for the slots outside any
    /// player.
    public string Player => m_player;

    /// The longest path a slot's file may have: a player whose slots would be longer is refused.
    /// Windows' limit there, none elsewhere; tests set their own.
    public int PathLimit { get; set; } = OperatingSystem.IsWindows() ? WindowsPathMax : int.MaxValue;

    public SaveFile Global => m_global;

    public SaveStoreHandle GlobalHandle => new SaveStoreHandle(m_global.Serial);

    /// Whether this run keeps saves at all: a run with no folder has no slots and writes nowhere.
    public bool HasSaves => m_global.IsOpen;

    public long Now => (m_clock != null) ? m_clock() : WallClock.UnixTime;

    public SaveStoreHandle OpenedSlot =>
        (m_slot != null) ? new SaveStoreHandle(m_slot.Serial) : default;

    public string OpenedSlotName => m_slotName;

    /// A slot name: 1 to 32 letters, digits, '-' and '_'. Folded to lower case for the file, so a
    /// name is one slot on every platform.
    public static bool IsSlotName(string name)
    {
        if (string.IsNullOrEmpty(name) || (name.Length > SlotNameMax))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!char.IsLetterOrDigit(c) && (c != '-') && (c != '_'))
            {
                return false;
            }

            if (c >= 0x80)
            {
                return false;
            }
        }

        return true;
    }

    public static string FoldSlotName(string name) => name.ToLowerInvariant();

    /// The global store's file in a saves folder: one of the two places the files' names are
    /// spelled.
    public static string GlobalFile(string folder) => Core.IO.Path.Join(folder, GlobalFileName);

    /// The slot `name`'s file in a saves folder (folded; `name` already a slot name).
    public static string SlotFile(string folder, string name) =>
        Core.IO.Path.Join(folder, $"{SlotPrefix}{FoldSlotName(name)}{SlotSuffix}");

    /// The folder of a player's slots in a saves folder (`player` folded and a slot name): one
    /// beside the global store, which every player shares.
    public static string PlayerFolder(string folder, string player) =>
        Core.IO.Path.Join(Core.IO.Path.Join(folder, PlayersFolderName), FoldSlotName(player));

    public void SetClock(Func<long>? clock) => m_clock = clock;

    /// Makes the slot calls reach `player`'s slots, in a folder of their own; the global store stays
    /// the one every player shares. The key is the game's own for the player (a profile's id it
    /// made, such as a GUID without its dashes), named by the slot names' rule: 1 to 32 letters,
    /// digits, '-' and '_', case not counting. Empty returns to the slots outside any player.
    ///
    /// The open slot is written first by its rule and let go, and every slot read and time is
    /// forgotten, so nothing of one player's reaches another's menu. False, and the player as it
    /// was, when the key breaks the rule, there is no folder, or the player's slot files would be
    /// longer than this platform opens.
    public bool SetPlayer(string player)
    {
        string folded = string.Empty;
        if (!string.IsNullOrEmpty(player))
        {
            if (!CheckSlotName(player, "SetPlayer", out folded))
            {
                return false;
            }

            string longest = SlotFile(PlayerFolder(m_folder, folded), new string('x', SlotNameMax));
            if (!Core.IO.Path.IsAbsolute(longest))
            {
                longest = Core.IO.Path.Join(CurrentDirectory, longest);
            }

            if (longest.Length + TemporarySuffixMax > PathLimit)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Save: SetPlayer: the player's slot files would be too long for this system to open ('{longest}', {longest.Length + TemporarySuffixMax} characters with a write's temporary, over {PathLimit}); keep the game's saves in a shorter folder");
                return false;
            }
        }

        if (string.Equals(m_player, folded, StringComparison.Ordinal))
        {
            return true;
        }

        LetGoOfSlot(true);
        m_reads.Clear();
        m_times.Clear();
        m_player = folded;
        m_playersUsed |= folded.Length != 0;
        return true;
    }

    /// Every player with a slots folder (folded keys), in order, into `outPlayers`.
    public void Players(List<string> outPlayers)
    {
        ArgumentNullException.ThrowIfNull(outPlayers);

        outPlayers.Clear();
        if (m_folder.Length == 0)
        {
            return;
        }

        _ = ListDirectory(Core.IO.Path.Join(m_folder, PlayersFolderName), (entry, isDirectory) =>
        {
            string name = entry.ToString();
            if (isDirectory && IsSlotName(name)
                && string.Equals(FoldSlotName(name), name, StringComparison.Ordinal))
            {
                outPlayers.Add(name);
            }
        });
        outPlayers.Sort(StringComparer.Ordinal);
    }

    /// Deletes a player's slots, their folder and all. Refused for the player set now (set
    /// another first); false when there was none.
    public bool DeletePlayer(string player)
    {
        if (!CheckSlotName(player, "DeletePlayer", out string folded))
        {
            return false;
        }

        if (string.Equals(m_player, folded, StringComparison.Ordinal))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Save: DeletePlayer: '{folded}' is the player set now; set another first");
            return false;
        }

        string path = PlayerFolder(m_folder, folded);
        bool deleted = DirectoryExists(path) && RemoveDirectoryRecursive(path);
        if (deleted)
        {
            PersistUserData();
        }

        return deleted;
    }

    /// Names the saves folder and reads the global store from it; any slot open or read before is
    /// let go, unwritten. An empty folder keeps the global store for the run only, and has no
    /// slots.
    public void Open(string folder)
    {
        m_slot = null;
        m_slotName = string.Empty;
        m_player = string.Empty;
        m_playersUsed = false;
        m_warnedNoPlayer = false;
        m_reads.Clear();
        m_times.Clear();
        m_folder = folder ?? string.Empty;
        _ = m_global.Open((m_folder.Length == 0) ? string.Empty : GlobalPath());

        // A handle to the store before reaches nothing.
        m_global.Serial = m_nextSerial++;
    }

    /// The slot `name` open for writing, made at once (an empty file, never saved) when it has no
    /// file. The slot open before is written first by its rule, then let go. Invalid, and the open
    /// slot as it was, when the name breaks the rule, there is no folder, or the file cannot be read
    /// and cannot be set aside. The open slot again returns its handle, its rule changed to
    /// `writes`.
    public SaveStoreHandle OpenSlot(string name, SlotWrites writes = SlotWrites.AsItPlays)
    {
        if (!CheckSlotName(name, "OpenSlot", out string folded))
        {
            return default;
        }

        if (m_playersUsed && (m_player.Length == 0) && !m_warnedNoPlayer)
        {
            // Most likely a game with players that forgot to set one again.
            m_warnedNoPlayer = true;
            GlobalLogger.Log(LogLevel.Warning,
                $"Save: OpenSlot: '{folded}' opens outside any player, though this run has set one; SetPlayer chooses whose slots these are");
        }

        if ((m_slot != null) && string.Equals(m_slotName, folded, StringComparison.Ordinal))
        {
            m_slotWrites = writes;
            return new SaveStoreHandle(m_slot.Serial);
        }

        string path = SlotPath(folded);
        SaveFile file = new SaveFile();
        if (!file.Open(path))
        {
            // The warning named the file; the open slot stays as it was.
            return default;
        }

        // A new slot, or one whose unreadable file was just set aside: its file is written now,
        // empty and never saved, so the slot is there from the start.
        if (!FileExists(path) && !file.WriteAsIs())
        {
            // A slot that cannot be made is not opened.
            return default;
        }

        KnowTime(folded, file.SavedAt);
        LetGoOfSlot(true);
        file.Serial = m_nextSerial++;
        m_slot = file;
        m_slotName = folded;
        m_slotWrites = writes;
        return new SaveStoreHandle(m_slot.Serial);
    }

    /// The slot `name` as it is on disk now, read only: a snapshot for a menu's summary. A slot
    /// read again replaces the earlier read of it. Invalid when there is no such slot, or its file
    /// cannot be read (left where it is, with a warning).
    public SaveStoreHandle ReadSlot(string name)
    {
        if (!CheckSlotName(name, "ReadSlot", out string folded))
        {
            return default;
        }

        ForgetReads(folded);
        string path = SlotPath(folded);
        if (!FileExists(path))
        {
            return default;
        }

        SaveFile file = new SaveFile();
        if (!file.Read(path))
        {
            ForgetTime(folded);
            GlobalLogger.Log(LogLevel.Warning,
                $"Save: could not read the slot '{folded}' ('{path}'); it is left as it is");
            return default;
        }

        KnowTime(folded, file.SavedAt);
        file.Serial = m_nextSerial++;
        m_reads.Add(new SlotRead(folded, file));
        return new SaveStoreHandle(file.Serial);
    }

    /// Writes the open slot by its rule and lets it go.
    public void CloseSlot() => LetGoOfSlot(true);

    /// Every slot's name, the one saved last first (by the time inside each, then by name; never
    /// saved last), into `outNames`. A file that cannot be read is left out, with a warning.
    public void Slots(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        if (m_folder.Length == 0)
        {
            return;
        }

        List<string> found = [];
        _ = ListDirectory(SlotFolder(), (entry, isDirectory) =>
        {
            if (!isDirectory && entry.StartsWith(SlotPrefix, StringComparison.Ordinal)
                && entry.EndsWith(SlotSuffix, StringComparison.Ordinal)
                && (entry.Length > SlotPrefix.Length + SlotSuffix.Length))
            {
                found.Add(entry[SlotPrefix.Length..^SlotSuffix.Length].ToString());
            }
        });

        List<(string Name, long SavedAt)> listed = [];
        foreach (string name in found)
        {
            if (!IsSlotName(name)
                || !string.Equals(FoldSlotName(name), name, StringComparison.Ordinal))
            {
                // Not a file this engine wrote.
                continue;
            }

            if (m_times.TryGetValue(name, out long known))
            {
                // Read or written this run already.
                listed.Add((name, known));
                continue;
            }

            SaveFile file = new SaveFile();
            if (!file.Read(SlotPath(name)))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Save: could not read the slot '{name}'; it is left out of the slots, and left as it is");
                continue;
            }

            KnowTime(name, file.SavedAt);
            listed.Add((name, file.SavedAt));
        }

        // The one saved last first; never saved (nought) last; equal times by name.
        listed.Sort((a, b) => (a.SavedAt != b.SavedAt)
            ? ((a.SavedAt > b.SavedAt) ? -1 : 1)
            : string.CompareOrdinal(a.Name, b.Name));
        foreach ((string Name, long SavedAt) slot in listed)
        {
            outNames.Add(slot.Name);
        }
    }

    public bool HasSlot(string name) =>
        CheckSlotName(name, "HasSlot", out string folded) && FileExists(SlotPath(folded));

    /// Deletes the slot's file; the open slot is let go first, unwritten. False when there was
    /// none.
    public bool DeleteSlot(string name)
    {
        if (!CheckSlotName(name, "DeleteSlot", out string folded))
        {
            return false;
        }

        if ((m_slot != null) && string.Equals(m_slotName, folded, StringComparison.Ordinal))
        {
            LetGoOfSlot(false);
        }

        ForgetReads(folded);
        ForgetTime(folded);
        string path = SlotPath(folded);

        // A missing file deletes "fine": there was none.
        bool deleted = FileExists(path) && DeleteFile(path);
        if (deleted)
        {
            PersistUserData();
        }

        return deleted;
    }

    /// Copies `from` over `to` (made or replaced), keeping its saved time. The open slot as `from`
    /// is written first when it is written as it plays (one written at save points is copied as it
    /// was last saved). Refused onto the open slot: its next write would undo the copy.
    public bool CopySlot(string from, string to) => CopySlot(from, to, m_player, "CopySlot");

    /// Copies `fromPlayer`'s slot `from` over the slot `to` of the player set now (empty for the
    /// slots outside any player): a game taking slots made before it had players into a player's.
    /// The same rules as CopySlot.
    public bool CopySlotFromPlayer(string fromPlayer, string from, string to)
    {
        string player = string.Empty;
        if (!string.IsNullOrEmpty(fromPlayer)
            && !CheckSlotName(fromPlayer, "CopySlotFromPlayer", out player))
        {
            return false;
        }

        return CopySlot(from, to, player, "CopySlotFromPlayer");
    }

    private bool CopySlot(string from, string to, string fromPlayer, string call)
    {
        if (!CheckSlotName(from, call, out string source)
            || !CheckSlotName(to, call, out string target))
        {
            return false;
        }

        bool samePlayer = string.Equals(fromPlayer, m_player, StringComparison.Ordinal);
        string sourcePath = SlotFile(
            (fromPlayer.Length == 0) ? m_folder : PlayerFolder(m_folder, fromPlayer), source);

        if ((m_slot != null) && string.Equals(m_slotName, target, StringComparison.Ordinal))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Save: {call}: '{target}' is the open slot, and its next write would undo the copy; close it first");
            return false;
        }

        if (samePlayer && string.Equals(source, target, StringComparison.Ordinal))
        {
            return HasSlot(source);
        }

        if (samePlayer && (m_slot != null)
            && string.Equals(m_slotName, source, StringComparison.Ordinal)
            && (m_slotWrites == SlotWrites.AsItPlays))
        {
            _ = m_slot.Flush(Now);
        }

        List<byte> bytes = [];
        if (ReadFile(sourcePath, bytes).IsError)
        {
            return false;
        }

        ForgetReads(target);

        // The copy's time is the source's, read when next asked.
        ForgetTime(target);
        _ = CreateDirectory(SlotFolder());
        if (WriteFileAtomic(SlotPath(target),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes)).IsError)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Save: {call}: could not write the slot '{target}'");
            return false;
        }

        PersistUserData();
        return true;
    }

    /// When the slot was last saved (Unix seconds); nought when it was never saved or there is
    /// none.
    public long SlotTime(string name)
    {
        if (!CheckSlotName(name, "SlotTime", out string folded))
        {
            return 0;
        }

        if ((m_slot != null) && string.Equals(m_slotName, folded, StringComparison.Ordinal))
        {
            // As last written.
            return m_slot.SavedAt;
        }

        if (m_times.TryGetValue(folded, out long known))
        {
            return known;
        }

        SaveFile file = new SaveFile();
        if (!file.Read(SlotPath(folded)))
        {
            return 0;
        }

        KnowTime(folded, file.SavedAt);
        return file.SavedAt;
    }

    /// The store a handle reaches, or null when it is invalid or stale.
    public SaveFile? Resolve(SaveStoreHandle handle)
    {
        if (!handle.IsSet)
        {
            return null;
        }

        if (handle.Serial == m_global.Serial)
        {
            return m_global;
        }

        if ((m_slot != null) && (handle.Serial == m_slot.Serial))
        {
            return m_slot;
        }

        foreach (SlotRead read in m_reads)
        {
            if (handle.Serial == read.File.Serial)
            {
                return read.File;
            }
        }

        return null;
    }

    /// The store's name: a slot's (folded), empty for the global store or a stale handle.
    public string NameOf(SaveStoreHandle handle)
    {
        if ((m_slot != null) && (handle.Serial == m_slot.Serial))
        {
            return m_slotName;
        }

        foreach (SlotRead read in m_reads)
        {
            if (handle.Serial == read.File.Serial)
            {
                return read.Name;
            }
        }

        return string.Empty;
    }

    /// One warning a run, for a store used after it was gone.
    public void WarnStale()
    {
        if (m_warnedStale)
        {
            return;
        }

        m_warnedStale = true;
        GlobalLogger.Log(LogLevel.Warning,
            $"Save: a save store was used after it was closed, deleted or replaced (or was never opened): its reads give their fallbacks and its writes go nowhere");
    }

    /// One warning a run, for a slot read written.
    public void WarnReadOnly()
    {
        if (m_warnedReadOnly)
        {
            return;
        }

        m_warnedReadOnly = true;
        GlobalLogger.Log(LogLevel.Warning,
            $"Save: a slot read is read only: write to the slot opened for writing");
    }

    /// Whether the handle reaches a slot read, whose values are not for writing.
    public bool IsReadOnly(SaveStoreHandle handle)
    {
        foreach (SlotRead read in m_reads)
        {
            if (handle.Serial == read.File.Serial)
            {
                return true;
            }
        }

        return false;
    }

    /// Writes every store that changed, but a slot written at its save points: the end of a run,
    /// the application going to the background, a general flush. True when every store written
    /// holds its values afterwards.
    public bool Flush()
    {
        long now = Now;
        bool written = !m_global.IsOpen || m_global.Flush(now);
        if ((m_slot != null) && (m_slotWrites == SlotWrites.AsItPlays))
        {
            written = m_slot.Flush(now) && written;
            KnowTime(m_slotName, m_slot.SavedAt);
        }

        return written;
    }

    /// A store's own flush: writes it whatever its rule (a save point). False for a slot read, a
    /// stale handle, or a failed write.
    public bool Flush(SaveStoreHandle handle)
    {
        if (IsReadOnly(handle))
        {
            return false;
        }

        SaveFile? file = Resolve(handle);
        if ((file == null) || !file.Flush(Now))
        {
            return false;
        }

        if (ReferenceEquals(file, m_slot))
        {
            KnowTime(m_slotName, file.SavedAt);
        }

        return true;
    }

    // ---- the stores a game holds, which the Beef's facade handed out ----

    /// The store `handle` reaches, as a game holds it.
    public SaveStore StoreOf(SaveStoreHandle handle) => new SaveStore(this, handle);

    /// The global store: the values every playthrough shares.
    public SaveStore GlobalStore() => StoreOf(GlobalHandle);

    /// The slot `name` open for writing (made when it has no file); the slot open before is written
    /// and let go. A store that is not there when the name is not a slot name or the run keeps no
    /// saves.
    public SaveStore OpenSlotStore(string name, SlotWrites writes = SlotWrites.AsItPlays) =>
        StoreOf(OpenSlot(name, writes));

    /// The slot `name`'s values as they were last saved, read only, for a menu; reading it again
    /// replaces this read.
    public SaveStore ReadSlotStore(string name) => StoreOf(ReadSlot(name));

    /// The slot open for writing; a store that is not there when none is.
    public SaveStore OpenedSlotStore() => StoreOf(OpenedSlot);

    private string GlobalPath() => GlobalFile(m_folder);

    private string SlotPath(string folded) => SlotFile(SlotFolder(), folded);

    /// Where the slot calls reach: the player's folder, or the saves folder outside any player.
    private string SlotFolder() =>
        (m_player.Length == 0) ? m_folder : PlayerFolder(m_folder, m_player);

    private void KnowTime(string folded, long savedAt) => m_times[folded] = savedAt;

    private void ForgetTime(string folded) => m_times.Remove(folded);

    /// The folded name when it is a slot name and there is a folder; else a warning and false.
    private bool CheckSlotName(string name, string call, out string folded)
    {
        folded = string.Empty;
        if (!IsSlotName(name))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Save: {call}: '{name}' is not a slot name (1 to 32 letters, digits, '-' and '_')");
            return false;
        }

        if (m_folder.Length == 0)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Save: {call}: this run keeps no saves folder, so it has no slots");
            return false;
        }

        folded = FoldSlotName(name);
        return true;
    }

    private void ForgetReads(string folded)
    {
        for (int i = m_reads.Count - 1; i >= 0; i--)
        {
            if (string.Equals(m_reads[i].Name, folded, StringComparison.Ordinal))
            {
                m_reads.RemoveAt(i);
            }
        }
    }

    private void LetGoOfSlot(bool write)
    {
        if ((m_slot != null) && write && (m_slotWrites == SlotWrites.AsItPlays))
        {
            _ = m_slot.Flush(Now);
            KnowTime(m_slotName, m_slot.SavedAt);
        }

        m_slot = null;
        m_slotName = string.Empty;
    }

    private sealed class SlotRead
    {
        public SlotRead(string name, SaveFile file)
        {
            Name = name;
            File = file;
        }

        public string Name { get; }

        public SaveFile File { get; }
    }
}
