using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Runtime;

// S0 spike: does a project's plugin part, loaded into a collectible context and enabled through
// the real PluginHost, leave nothing behind once its plugin unloads and the context unloads?
string partPath = Path.GetFullPath(args[0]);
Console.WriteLine($"part: {partPath}");

Report("clean", Cycle(partPath, clearRegistry: true, walkType: false));
Report("registry kept", Cycle(partPath, clearRegistry: false, walkType: false));
PluginRegistry.Clear(); // what the kept case left
Report("type cache", Cycle(partPath, clearRegistry: true, walkType: true));

// Twenty clean cycles: does memory come back each time?
long before = Settle();
for (int i = 0; i < 20; i++)
{
    _ = Cycle(partPath, clearRegistry: true, walkType: false);
}

long after = Settle();
Console.WriteLine($"20 clean cycles: managed memory {before / 1024} KB -> {after / 1024} KB");
return 0;

static void Report(string name, (bool collected, int gcPasses, bool reversed) r) =>
    Console.WriteLine($"{name,-14} collected={r.collected} after {r.gcPasses} GC pass(es); " +
        $"serializable registration reversed={r.reversed}");

static long Settle()
{
    for (int i = 0; i < 3; i++)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    return GC.GetTotalMemory(true);
}

static (bool, int, bool) Cycle(string partPath, bool clearRegistry, bool walkType)
{
    (WeakReference context, bool reversed) = LoadAndUnload(partPath, clearRegistry, walkType);
    int passes = 0;
    while (context.IsAlive && passes < 10)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        passes++;
    }

    return (!context.IsAlive, passes, reversed);
}

[MethodImpl(MethodImplOptions.NoInlining)]
static (WeakReference, bool) LoadAndUnload(string partPath, bool clearRegistry, bool walkType)
{
    ProjectContext context = new ProjectContext();
    Assembly part = context.LoadFromAssemblyPath(partPath);

    // Loading an assembly runs nothing in it, so the editor runs its module initializer itself:
    // that is what registers the part, as a linked one registers.
    RuntimeHelpers.RunModuleConstructor(part.ManifestModule.ModuleHandle);
    Type componentType = part.GetType("PluginUnload.Part.ProbeComponent")!;
    ulong typeId = (ulong)componentType.GetField("StableTypeId")!.GetValue(null)!;

    List<PluginPart> parts = [];
    foreach (PluginPart candidate in PluginRegistry.Parts)
    {
        if (candidate.GetType().Assembly == part)
        {
            parts.Add(candidate);
        }
    }

    bool reversed;
    using (SubsystemManager subsystems = new SubsystemManager())
    using (PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0"))
    {
        if (host.AddParts(parts.ToArray()).IsError)
        {
            throw new InvalidOperationException("the probe's parts were refused");
        }

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["probe"], report);
        if (report.Loaded.Count != 1 || !GlobalSerializableRegistry.Current.IsRegistered(typeId))
        {
            string refused = string.Join("; ", report.Refused.ConvertAll(r => r.Id + ": " + r.Reason));
            throw new InvalidOperationException($"the probe did not load: parts={parts.Count} " +
                $"loaded=[{string.Join(",", report.Loaded)}] refused=[{refused}] " +
                $"notEnabled=[{string.Join(",", report.NotEnabled)}] known=[{host.KnownIds()}] " +
                $"registered={GlobalSerializableRegistry.Current.IsRegistered(typeId)}");
        }

        if (walkType)
        {
            // One pass through an engine cache that plans per type, as a scene save would make.
            ReferenceIds.Collect(Activator.CreateInstance(componentType), new HashSet<Guid>());
        }

        host.Unload();
        reversed = !GlobalSerializableRegistry.Current.IsRegistered(typeId);
    }

    if (clearRegistry)
    {
        // Stands in for the per-context removal the spec proposes: PluginRegistry has only Clear.
        PluginRegistry.Clear();
    }

    parts.Clear();
    WeakReference weak = new WeakReference(context);
    context.Unload();
    return (weak, reversed);
}

/// A project's code: collectible, with the engine's assemblies shared from the default context.
internal sealed class ProjectContext : AssemblyLoadContext
{
    public ProjectContext()
        : base("Project", isCollectible: true)
    {
    }

    protected override Assembly? Load(AssemblyName name) => null;
}
