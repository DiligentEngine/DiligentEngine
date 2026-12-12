using System;
using System.Collections.Generic;
using Diligent.Core.Logging;
using Diligent.Runtime;

namespace Diligent.Editor.Project;

/// What an export hook is handed: the project, the preset and the staged dist's folder. All
/// BORROWED, for the hook's call.
public readonly struct ExportHookContext
{
    public ExportHookContext(EditorProject project, ExportPreset preset, string outputDirectory)
    {
        Project = project;
        Preset = preset;
        OutputDirectory = outputDirectory;
    }

    public EditorProject Project { get; }

    public ExportPreset Preset { get; }

    public string OutputDirectory { get; }
}

/// A hook: runs after the dist is staged; false, with why in `why`, fails the export.
///
/// THE BEEF NESTED THIS TYPEALIAS in the service. A C# delegate nested in a class is reachable
/// only as `ExportPluginServices.Hook`, which reads worse at every call site than the name on its
/// own, and a nested delegate cannot be used in the enclosing class's own signatures before it is
/// declared.
public delegate bool ExportHook(ExportHookContext context, out string why);

/// What a plugin's Tooling part adds to an export, through the service its host provides
/// (PluginContext.Find&lt;ExportPluginServices&gt;): hooks that run once a preset's dist is staged, for
/// what a plugin's data cannot say (a platform's own packaging step, a file written from the
/// project's settings). A hook that fails fails the export, with its reason. The service records
/// what each plugin added, so the plugin host's unload takes it out again.
public sealed class ExportPluginServices : IRegistrationRecorder
{
    private readonly List<Entry> m_hooks = [];

    /// The armed part's sink. BORROWED, the loader's; null while none loads.
    private List<ulong>? m_sink;

    private ulong m_nextToken = 1;

    public int Count => m_hooks.Count;

    /// Hands this service to `host`'s plugins and records what they add through it. Before the host
    /// enables any; this outlives the host.
    public bool Attach(PluginHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (!host.Provide(this))
        {
            return false;
        }

        host.Loader.AddRecorder(this);
        return true;
    }

    /// Adds a hook every export runs after staging, in the order they were added; `name` says whose
    /// it is in a failure. False for a null one.
    ///
    /// The Beef TOOK OWNERSHIP of the delegate and deleted it with the entry; here the collector
    /// takes it when the entry goes, and reversing a registration drops the reference.
    public bool AddHook(string name, ExportHook hook)
    {
        if (hook == null)
        {
            return false;
        }

        Entry entry = new Entry(m_nextToken++, name, hook);
        m_hooks.Add(entry);
        m_sink?.Add(entry.Token);
        return true;
    }

    /// Runs every hook over a staged dist: false at the first that fails, "&lt;name&gt;: &lt;why&gt;" in
    /// `failure`.
    public bool Run(ExportHookContext context, out string failure)
    {
        foreach (Entry entry in m_hooks)
        {
            if (!entry.Run(context, out string why))
            {
                failure = $"{entry.Name}: {why}";
                return false;
            }

            GlobalLogger.Log(LogLevel.Information, $"Export: export hook '{entry.Name}' ran");
        }

        failure = string.Empty;
        return true;
    }

    /// Armed around each part's load, so what it added is recorded against it.
    public void Arm(List<ulong> sink) => m_sink = sink;

    public void Disarm() => m_sink = null;

    public void Reverse(ulong id)
    {
        for (int i = 0; i < m_hooks.Count; i++)
        {
            if (m_hooks[i].Token == id)
            {
                m_hooks.RemoveAt(i);
                return;
            }
        }
    }

    private sealed class Entry
    {
        public Entry(ulong token, string name, ExportHook run)
        {
            Token = token;
            Name = name;
            Run = run;
        }

        /// This service's, what the recording keeps.
        public ulong Token { get; }

        public string Name { get; }

        public ExportHook Run { get; }
    }
}
