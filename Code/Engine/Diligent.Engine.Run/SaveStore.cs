using System;
using System.Collections.Generic;

namespace Diligent.Engine.Run;

/// A store of a run's saves, as a game holds it (`SaveStore slot = saves.OpenSlotStore("1");`): the
/// saves, WEAKLY, and the store's handle. A copy is the same store. Once the store is gone (a slot
/// closed, deleted, replaced or read again) or was never there, its reads give their fallbacks and
/// its writes go nowhere, with one warning a run. A game hands it to whatever keeps state for it.
///
/// WEAKLY for the reason the Beef's script weak table existed: a store handed to something that
/// outlives the run must not keep the run's saves alive. `WeakReference` is that table's whole job,
/// as it was for the behaviour bases and the sequence play handle.
public readonly struct SaveStore
{
    private readonly WeakReference<RunSaves>? m_saves;
    private readonly ulong m_serial;

    public SaveStore()
    {
    }

    public SaveStore(RunSaves? saves, SaveStoreHandle handle)
    {
        if (handle.IsSet && (saves != null))
        {
            m_saves = new WeakReference<RunSaves>(saves);
            m_serial = handle.Serial;
        }
    }

    /// The store's handle in its run's saves.
    public SaveStoreHandle Handle => new SaveStoreHandle(m_serial);

    /// The run's saves it belongs to; null when they are gone or it names none.
    public RunSaves? Saves =>
        ((m_saves != null) && m_saves.TryGetTarget(out RunSaves? saves)) ? saves : null;

    /// Whether the store is still there.
    public bool IsValid()
    {
        RunSaves? saves = Saves;
        return (saves != null) && (saves.Resolve(Handle) != null);
    }

    /// The slot's name (in lower case); empty for the global store, or a store that is gone.
    public string Name() => Saves?.NameOf(Handle) ?? string.Empty;

    public bool Has(string key)
    {
        SaveFile? file = Store(false);
        return (file != null) && file.Values.Has(key);
    }

    public void Remove(string key)
    {
        SaveFile? file = Store(true);
        Changed(file, (file != null) && file.Values.Remove(key));
    }

    /// Forgets every value in the store.
    public void Clear()
    {
        SaveFile? file = Store(true);
        Changed(file, (file != null) && file.Values.Clear());
    }

    public int GetInt(string key, int fallback)
    {
        SaveFile? file = Store(false);
        return (file != null) ? file.Values.GetInt(key, fallback) : fallback;
    }

    public void SetInt(string key, int value)
    {
        SaveFile? file = Store(true);
        Changed(file, (file != null) && file.Values.SetInt(key, value));
    }

    /// A value saved as an int reads as a float too.
    public float GetFloat(string key, float fallback)
    {
        SaveFile? file = Store(false);
        return (file != null) ? file.Values.GetFloat(key, fallback) : fallback;
    }

    public void SetFloat(string key, float value)
    {
        SaveFile? file = Store(true);
        Changed(file, (file != null) && file.Values.SetFloat(key, value));
    }

    public bool GetBool(string key, bool fallback)
    {
        SaveFile? file = Store(false);
        return (file != null) ? file.Values.GetBool(key, fallback) : fallback;
    }

    public void SetBool(string key, bool value)
    {
        SaveFile? file = Store(true);
        Changed(file, (file != null) && file.Values.SetBool(key, value));
    }

    public string GetString(string key, string fallback)
    {
        SaveFile? file = Store(false);
        return (file != null) ? file.Values.GetText(key, fallback) : fallback;
    }

    public void SetString(string key, string value)
    {
        SaveFile? file = Store(true);
        Changed(file, (file != null) && file.Values.SetText(key, value));
    }

    /// A list of numbers, saved whole (a recorded run).
    public void SetFloats(string key, List<float> values)
    {
        SaveFile? file = Store(true);
        if ((file == null) || (values == null))
        {
            return;
        }

        Changed(file,
            file.Values.SetFloats(key,
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(values)));
    }

    /// Fills `outValues` with the list under `key`; false, and empty, when there is none (or the
    /// value under it is not a list).
    public bool GetFloats(string key, List<float> outValues)
    {
        if (outValues == null)
        {
            return false;
        }

        outValues.Clear();
        SaveFile? file = Store(false);
        return (file != null) && file.Values.GetFloats(key, outValues);
    }

    /// The store's own flush: writes it now if it changed (a save point, for a slot written at its
    /// save points). False for a slot read, a store that is gone, or a failed write.
    public bool Flush()
    {
        RunSaves? saves = Saves;
        if (saves == null)
        {
            return false;
        }

        if (saves.Resolve(Handle) == null)
        {
            saves.WarnStale();
            return false;
        }

        return saves.Flush(Handle);
    }

    private static void Changed(SaveFile? file, bool changed)
    {
        if ((file != null) && changed)
        {
            file.MarkChanged();
        }
    }

    /// The store this reaches; null (and a warning once) when it is gone. `write`: refused for a
    /// slot read.
    private SaveFile? Store(bool write)
    {
        RunSaves? saves = Saves;
        if (saves == null)
        {
            // No run (an editor tool), or its saves are gone: every fallback.
            return null;
        }

        SaveFile? file = saves.Resolve(Handle);
        if (file == null)
        {
            saves.WarnStale();
            return null;
        }

        if (write && saves.IsReadOnly(Handle))
        {
            saves.WarnReadOnly();
            return null;
        }

        return file;
    }
}
