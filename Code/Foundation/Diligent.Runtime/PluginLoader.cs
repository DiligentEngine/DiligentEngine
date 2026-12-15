using System;
using System.Collections.Generic;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;

namespace Diligent.Runtime;

/// One loaded plugin part, and what unloading it will take with it.
internal sealed class PluginEntry
{
    /// Compiled in; the host keeps it.
    public PluginPart Part = null!;

    /// The context the part's load and unload are handed: the plugin host's.
    public PluginContext Context = null!;

    /// Serializable ids its load added, so they can be taken back when it unloads.
    public List<ulong> RegisteredIds = [];

    /// Reflected type names its load described, by full name, taken back the same way: a tool
    /// answering type_info about a disabled plugin's types describes a surface the host no
    /// longer has.
    public List<string> RegisteredTypeNames = [];

    /// One list per extra recorder, in the host's recorder order, holding what that recorder saw
    /// the part add.
    public List<List<ulong>> Recorded = [];

    public string Name = string.Empty;
}

/// Loads plugin parts and, more importantly, gets them back out. The PluginHost, which decides
/// what a project enables, loads parts through it; every part is compiled in.
///
/// Unloading is the hard half. A part registers serializable factories and table entries; a
/// plugin no longer enabled must leave none of them behind, or its types stay constructible and
/// its contributions keep joining scenes. So the loader records what each part added and takes it
/// back when the part unloads.
///
/// It records that by OBSERVING the registry across the part's load rather than by asking the
/// part to declare it. A part that forgets to declare something is exactly the part that leaves
/// something behind, so the loader does not rely on being told.
///
/// Observing rather than comparing snapshots either side, because a snapshot cannot tell WHO
/// added an id. Anything else that registered while the load ran would be attributed to the part
/// and torn out with it, and an id the part re-registered over one that already existed would be
/// reversed although another party still owns it. The observer fires only on a real insert, which
/// is exactly the set that has to come back out.
///
/// TWO REGISTRIES ARE OBSERVED, for the same reason and in the same way: the serializable
/// factories, without which a plugin's types stay constructible, and the reflect catalog, which
/// is what the MCP reflection tools and an inspector read. Serializable ids are hashed from
/// names rather than handed out by a loader, so there is nothing to reverse about the ids
/// themselves; what has to come back out is the registration. What the extension point covers
/// beyond those is anything a plugin registers in a layer ABOVE Runtime (a scene manager's
/// contributions being the case that exists today), which plugs in through AddRecorder, so one
/// unload still reverses everything the part did.
public sealed class PluginLoader : IDisposable
{
    private readonly List<PluginEntry> m_entries = [];

    /// Each recorder belongs to the layer that supplied it and must outlive the loader.
    private readonly List<IRegistrationRecorder> m_recorders = [];

    public int Count => m_entries.Count;

    /// The plugin whose parts' loads registered serializable type <paramref name="id"/>, or empty
    /// for a type no loaded part registered (the engine's).
    public string OwnerOf(ulong id)
    {
        foreach (PluginEntry entry in m_entries)
        {
            if (entry.RegisteredIds.Contains(id))
            {
                return entry.Context.PluginId;
            }
        }

        return string.Empty;
    }

    /// Appends every serializable type the parts of plugin <paramref name="pluginId"/> registered.
    public void TypesOf(string pluginId, List<ulong> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        foreach (PluginEntry entry in m_entries)
        {
            if (entry.Context.PluginId == pluginId)
            {
                outIds.AddRange(entry.RegisteredIds);
            }
        }
    }

    /// Adds a recorder, which must outlive the loader.
    ///
    /// Add before loading anything: a part already loaded was not recorded through this recorder
    /// and unloading it will not reverse what it added there.
    public void AddRecorder(IRegistrationRecorder recorder)
    {
        if (recorder is not null)
        {
            m_recorders.Add(recorder);
        }
    }

    /// Loads a plugin part compiled into this binary: calls its Load with
    /// <paramref name="context"/> under the recording. The context must outlive the part's unload.
    public void AddPart(PluginPart? part, PluginContext? context)
    {
        if (part is null || context is null)
        {
            return;
        }

        PluginEntry entry = new PluginEntry
        {
            Part = part,
            Context = context,
            Name = $"{part.PluginId}.{part.Kind}",
        };

        m_entries.Add(entry);
        LoadRecording(entry);
    }

    /// Unloads everything in REVERSE load order, so a part built on another comes down before the
    /// one it was built on: each part's own teardown, then what it registered.
    /// Unloads the parts of <paramref name="pluginId"/>, in reverse load order, reversing what
    /// each registered.
    public void Unload(string pluginId)
    {
        for (int i = m_entries.Count - 1; i >= 0; i--)
        {
            PluginEntry entry = m_entries[i];
            if (entry.Context.PluginId != pluginId)
            {
                continue;
            }

            entry.Part.Unload(entry.Context);
            ReverseRecorded(entry);
            m_entries.RemoveAt(i);
        }
    }

    public void UnloadAll()
    {
        for (int i = m_entries.Count - 1; i >= 0; i--)
        {
            PluginEntry entry = m_entries[i];
            entry.Part.Unload(entry.Context);
            ReverseRecorded(entry);
            m_entries.RemoveAt(i);
        }
    }

    /// The Beef's destructor called UnloadAll, so a loader going out of scope reversed everything
    /// its parts had done. C# has none to lean on, so the host disposes it.
    public void Dispose() => UnloadAll();

    /// Runs the part's load with every registry observed, so whatever it added is known without
    /// the part having to say.
    private void LoadRecording(PluginEntry entry)
    {
        GlobalSerializableRegistry.Current.SetRegistrationObserver(entry.RegisteredIds.Add);
        GlobalTypeCatalog.Current.SetRegistrationObserver(entry.RegisteredTypeNames.Add);

        // One sink per recorder, in recorder order, so ReverseRecorded can pair them up.
        entry.Recorded.Clear();
        for (int i = 0; i < m_recorders.Count; i++)
        {
            entry.Recorded.Add([]);
        }

        for (int i = 0; i < m_recorders.Count; i++)
        {
            m_recorders[i].Arm(entry.Recorded[i]);
        }

        entry.Part.Load(entry.Context);

        // Disarmed in reverse, and unconditionally: a recorder left armed would attribute the
        // NEXT part's registrations to this one.
        for (int i = m_recorders.Count - 1; i >= 0; i--)
        {
            m_recorders[i].Disarm();
        }

        GlobalTypeCatalog.Current.SetRegistrationObserver(null);
        GlobalSerializableRegistry.Current.SetRegistrationObserver(null);
    }

    /// Takes back everything this part registered, in the reverse of the order it was recorded.
    ///
    /// The extra recorders go FIRST: a scene manager has to let go of live scenes before the
    /// types those scenes are built out of stop being constructible.
    private void ReverseRecorded(PluginEntry entry)
    {
        for (int r = entry.Recorded.Count - 1; r >= 0; r--)
        {
            if (r < m_recorders.Count)
            {
                List<ulong> recorded = entry.Recorded[r];
                for (int i = recorded.Count - 1; i >= 0; i--)
                {
                    m_recorders[r].Reverse(recorded[i]);
                }
            }

            entry.Recorded[r].Clear();
        }

        for (int i = entry.RegisteredIds.Count - 1; i >= 0; i--)
        {
            _ = GlobalSerializableRegistry.Current.Unregister(entry.RegisteredIds[i]);
        }

        entry.RegisteredIds.Clear();

        // The descriptions LAST: they are data about types rather than a way of making one, so
        // nothing above them is waiting on their removal.
        for (int i = entry.RegisteredTypeNames.Count - 1; i >= 0; i--)
        {
            _ = GlobalTypeCatalog.Current.Remove(entry.RegisteredTypeNames[i]);
        }

        entry.RegisteredTypeNames.Clear();
    }
}
