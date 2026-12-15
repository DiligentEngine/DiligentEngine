using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;

namespace Diligent.Runtime;

/// A plugin the host would not enable, and why.
public sealed class PluginRefusal
{
    public string Id = string.Empty;
    public string Reason = string.Empty;
}

/// What one Load did: the plugins enabled, in load order, the ones refused, with why, and the
/// ones not enabled on this platform, which are absent rather than refused.
public sealed class PluginLoadReport
{
    public List<string> Loaded = [];
    public List<PluginRefusal> Refused = [];
    public List<string> NotEnabled = [];

    /// This report's lines appended to <paramref name="into"/>.
    public void CopyTo(PluginLoadReport into)
    {
        ArgumentNullException.ThrowIfNull(into);

        into.Loaded.AddRange(Loaded);

        foreach (PluginRefusal refusal in Refused)
        {
            into.Refused.Add(new PluginRefusal { Id = refusal.Id, Reason = refusal.Reason });
        }

        into.NotEnabled.AddRange(NotEnabled);
    }

    public void Clear()
    {
        Loaded.Clear();
        Refused.Clear();
        NotEnabled.Clear();
    }

    /// The refusal of <paramref name="id"/>, or null.
    public PluginRefusal? FindRefusal(string id)
    {
        foreach (PluginRefusal refusal in Refused)
        {
            if (refusal.Id == id)
            {
                return refusal;
            }
        }

        return null;
    }
}

/// The enabled plugins of one process. It knows the plugins compiled into the binary and, given
/// the entries a project enables:
///
///   1. resolves each id, and keeps those enabled on the host's platform;
///   2. checks each manifest, the dependencies (enabled, loadable, recent enough; a dependency on a
///      slot is met by the slot's one provider, whichever it is) and the `provides` slots (one
///      provider each), refusing with a message, never faulting;
///   3. loads the parts the host's role takes, in dependency order, through the PluginLoader's
///      recording, and unloads in reverse.
///
/// A plugin that is compiled in but not enabled is never touched: dormant costs nothing.
///
/// The Beef's destructor called Unload. C# has none to lean on, so this is IDisposable and its
/// owner disposes it.
public sealed class PluginHost : IDisposable
{
    private readonly SubsystemManager m_subsystems;
    private readonly HostRole m_role;
    private readonly string m_engineVersion;

    /// The tag the project's entries and the manifests name platforms by.
    private readonly string m_platform;

    /// What the last Load did.
    private readonly PluginLoadReport m_report = new PluginLoadReport();

    /// What the layers above provide, by type. The providers keep them alive.
    private readonly Dictionary<Type, object> m_services = [];

    private readonly List<Candidate> m_candidates = [];

    /// One per enabled plugin, alive until its parts unload.
    private readonly List<PluginContext> m_contexts = [];

    private readonly PluginLoader m_loader = new PluginLoader();
    private readonly List<string> m_loaded = [];

    /// <paramref name="subsystems"/> outlives the host. <paramref name="engineVersion"/> is the
    /// version every manifest is checked against (the engine's numbers, as compatibility compares
    /// them). <paramref name="platform"/> is the one the host enables plugins for; empty is the
    /// one it runs on.
    public PluginHost(SubsystemManager subsystems, HostRole role, string engineVersion,
        string? platform = null)
    {
        m_subsystems = subsystems;
        m_role = role;
        m_engineVersion = engineVersion ?? string.Empty;
        m_platform = string.IsNullOrEmpty(platform) ? HostPlatform : platform;
    }

    public HostRole Role => m_role;

    public string Platform => m_platform;

    /// The platform tag of the running build, as the export templates and manifests name it.
    ///
    /// Beef decided this at COMPILE time with its platform defines; .NET asks the runtime, which
    /// answers the same question for a build that runs where it was built and the right one for a
    /// portable one.
    public static string HostPlatform
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                return "Win64";
            }

            if (OperatingSystem.IsMacOS())
            {
                return "macOS";
            }

            if (OperatingSystem.IsBrowser())
            {
                return "Web";
            }

            // Android before Linux: a .NET build for Android is also a Linux one.
            return OperatingSystem.IsAndroid() ? "Android64" : "Linux64";
        }
    }

    /// The loader the parts load through, for adding recorders before Load.
    public PluginLoader Loader => m_loader;

    /// Hands <paramref name="service"/> (which must outlive the host) to every plugin this host
    /// enables, as PluginContext.Find&lt;T&gt;. One service per type: a second Provide of a type
    /// replaces the first. False once plugins are loaded: their contexts read the table, so it is
    /// fixed then.
    public bool Provide<T>(T service)
        where T : class
    {
        if (m_contexts.Count != 0 || service is null)
        {
            return false;
        }

        m_services[typeof(T)] = service;
        return true;
    }

    /// A plugin compiled into this binary: its manifest's text and its parts linked here (they
    /// outlive the host). A manifest that does not read is a build defect: Internal, and nothing
    /// is added. A second plugin of an id already known is ignored.
    public Result AddLinked(string manifestXml, ReadOnlySpan<PluginPart> parts)
    {
        PluginManifest manifest = new PluginManifest();
        if (PluginManifest.Read(manifestXml, manifest).IsError)
        {
            return ErrorCode.Internal;
        }

        if (Find(manifest.Id) is not null)
        {
            return Result.Ok;
        }

        Candidate candidate = new Candidate { Manifest = manifest };
        foreach (PluginPart part in parts)
        {
            if (part is not null)
            {
                candidate.Parts.Add(part);
            }
        }

        m_candidates.Add(candidate);
        return Result.Ok;
    }

    /// The parts registered in this binary (PluginRegistry): AddParts over them.
    public Result AddRegistered() => AddParts(PluginRegistry.Parts);

    /// Plugins as their parts carry them (they outlive the host): grouped by plugin, each
    /// plugin's manifest its first part's, in id order, so the order the parts came in changes
    /// nothing. A plugin whose manifest is missing or does not read is a build defect: Internal,
    /// and nothing of the set is added.
    public Result AddParts(ReadOnlySpan<PluginPart> parts)
    {
        List<string> ids = [];
        foreach (PluginPart part in parts)
        {
            if (part is not null && !ids.Contains(part.PluginId))
            {
                ids.Add(part.PluginId);
            }
        }

        ids.Sort(StringComparer.Ordinal);

        List<List<PluginPart>> groups = [];
        List<string> manifests = [];

        foreach (string id in ids)
        {
            List<PluginPart> group = [];
            groups.Add(group);

            string xml = string.Empty;
            foreach (PluginPart part in parts)
            {
                if (part is null || part.PluginId != id)
                {
                    continue;
                }

                group.Add(part);
                if (xml.Length == 0)
                {
                    xml = part.ManifestXml;
                }
            }

            // Read before any is added, so a defect leaves the host as it was.
            if (xml.Length == 0 || PluginManifest.Read(xml, new PluginManifest()).IsError)
            {
                return ErrorCode.Internal;
            }

            manifests.Add(xml);
        }

        for (int i = 0; i < groups.Count; i++)
        {
            Result added = AddLinked(manifests[i], groups[i].ToArray());
            if (added.IsError)
            {
                return added;
            }
        }

        return Result.Ok;
    }

    /// The ids of the plugins compiled in, comma separated, in the order they were added.
    public string KnownIds()
    {
        StringBuilder ids = new StringBuilder();
        foreach (Candidate candidate in m_candidates)
        {
            if (ids.Length != 0)
            {
                _ = ids.Append(',');
            }

            _ = ids.Append(candidate.Id);
        }

        return ids.ToString();
    }

    /// Whether a plugin of this id is compiled in.
    public bool Knows(string id) => Find(id) is not null;

    public bool IsLoaded(string id) => m_loaded.Contains(id);

    /// The plugins loaded, in load order.
    public IReadOnlyList<string> Loaded => m_loaded;

    /// The loaded plugin whose load registered serializable type <paramref name="id"/>, or empty
    /// for a type none did (the engine's). What a script's facade belongs to.
    public string OwnerOf(ulong id) => m_loader.OwnerOf(id);

    /// Appends the serializable types a loaded plugin registered (none for one not loaded).
    public void TypesOf(string id, List<ulong> outIds) => m_loader.TypesOf(id, outIds);

    /// The manifest of a plugin compiled in, or null.
    public PluginManifest? Manifest(string id) => Find(id)?.Manifest;

    /// What the last Load did (empty before one, and after Unload).
    public PluginLoadReport Report => m_report;

    /// The settings an enabled plugin's parts read (PluginContext.Settings&lt;T&gt;), or null
    /// when it is not enabled or asked for none. An editor edits them here and writes them into
    /// the project's entry.
    public object? Settings(string id) => FindContext(id)?.SettingsObject;

    /// False when an enabled plugin's settings did not read from the project's entry, so its
    /// settings object holds the defaults and must not be written over the entry.
    public bool SettingsRead(string id)
    {
        PluginContext? context = FindContext(id);
        return context is null || context.SettingsRead;
    }

    /// Enables the plugins <paramref name="ids"/> names as entries naming no platforms and no
    /// settings (every platform their manifests support, their settings' defaults).
    public void Load(IReadOnlyList<string> ids, PluginLoadReport outReport)
    {
        ArgumentNullException.ThrowIfNull(ids);

        List<EnabledPlugin> entries = [];
        foreach (string id in ids)
        {
            entries.Add(new EnabledPlugin { Id = id });
        }

        Load(entries, outReport);
    }

    /// Enables the plugins the project's entries enable on this host's platform, in the project's
    /// order, the report appended to <paramref name="outReport"/> and kept (Report). Called again,
    /// it enables further plugins beside those loaded, which count as dependencies and slot
    /// holders: a project's own packages, once its code has built and its parts are added. An
    /// entry for a plugin already loaded is left as it is.
    public void Load(IReadOnlyList<EnabledPlugin> enabled, PluginLoadReport outReport)
    {
        ArgumentNullException.ThrowIfNull(enabled);
        ArgumentNullException.ThrowIfNull(outReport);

        List<Candidate> accepted = [];
        List<Candidate> loaded = m_candidates.FindAll(candidate => IsLoaded(candidate.Id));

        // Beside accepted: each one's entry.
        List<EnabledPlugin> acceptedEntries = [];
        PluginLoadReport report = new PluginLoadReport();

        // 1. Resolve and check each manifest and the platform; then the slots, first come first
        // served.
        foreach (EnabledPlugin entry in enabled)
        {
            string id = entry.Id;
            if (FindIn(accepted, id) is not null || report.FindRefusal(id) is not null
                || report.NotEnabled.Contains(id) || IsLoaded(id))
            {
                continue; // listed twice, or loaded by an earlier load
            }

            Candidate? candidate = Find(id);
            if (candidate is null)
            {
                Refuse(report, id, $"plugin '{id}' is not in this build");
                continue;
            }

            PluginEnablement enablement = entry.EnablementOn(candidate.Manifest, m_platform);
            if (enablement == PluginEnablement.NotEnabled)
            {
                report.NotEnabled.Add(id);
                continue;
            }

            if (enablement == PluginEnablement.Unsupported)
            {
                Refuse(report, id,
                    $"plugin '{id}' is enabled on {m_platform}, which it does not support");
                continue;
            }

            StringBuilder whyNot = new StringBuilder();
            if (!candidate.Manifest.Check(m_engineVersion, whyNot))
            {
                Refuse(report, id, whyNot.ToString());
                continue;
            }

            string missing = MissingPart(candidate);
            if (missing.Length != 0)
            {
                Refuse(report, id, missing);
                continue;
            }

            string? taken = null;
            string slot = string.Empty;
            foreach (string provided in candidate.Manifest.Provides)
            {
                foreach (Candidate other in (List<Candidate>)[.. loaded, .. accepted])
                {
                    foreach (string otherSlot in other.Manifest.Provides)
                    {
                        if (otherSlot == provided)
                        {
                            taken = other.Manifest.Id;
                            slot = provided;
                        }
                    }
                }
            }

            if (taken is not null)
            {
                Refuse(report, id,
                    $"plugin '{id}' provides '{slot}', which '{taken}' already provides");
                continue;
            }

            accepted.Add(candidate);
            acceptedEntries.Add(entry);
        }

        // 2. Dependencies, to a fixed point: refusing one plugin may strand its dependents.
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = 0; i < accepted.Count; i++)
            {
                string why = UnmetDependency(accepted[i].Manifest, [.. loaded, .. accepted],
                    report);
                if (why.Length != 0)
                {
                    Refuse(report, accepted[i].Id, why);
                    accepted.RemoveAt(i);
                    acceptedEntries.RemoveAt(i);
                    changed = true;
                    break;
                }
            }
        }

        // 3. Dependency order (depth first, dependencies before dependents); a cycle is refused.
        List<Candidate> order = [];
        List<Candidate> visiting = [];
        List<string> cyclic = [];
        foreach (Candidate candidate in accepted)
        {
            Visit(candidate, accepted, order, visiting, cyclic);
        }

        // 4. Each plugin's parts for this role, a plugin whose dependency did not load skipped.
        foreach (Candidate candidate in order)
        {
            PluginManifest manifest = candidate.Manifest;
            if (cyclic.Contains(manifest.Id))
            {
                Refuse(report, manifest.Id,
                    $"plugin '{manifest.Id}' is in a dependency cycle");
                continue;
            }

            PluginDependency? failed = null;
            foreach (PluginDependency dependency in manifest.DependsOn)
            {
                Candidate? provider = ProviderOf(dependency, [.. loaded, .. accepted]);
                if ((provider is null) || !IsLoaded(provider.Id))
                {
                    failed = dependency;
                    break;
                }
            }

            if (failed is not null)
            {
                Refuse(report, manifest.Id,
                    $"plugin '{manifest.Id}' needs {failed.Named()}, which did not load");
                continue;
            }

            string why = LoadParts(candidate, acceptedEntries[accepted.IndexOf(candidate)]);
            if (why.Length != 0)
            {
                Refuse(report, manifest.Id, why);
                continue;
            }

            m_loaded.Add(manifest.Id);
            report.Loaded.Add(manifest.Id);
        }

        report.CopyTo(m_report);
        report.CopyTo(outReport);
    }

    /// Unloads the plugins <paramref name="ids"/> names, in reverse load order, reversing what
    /// each registered, and forgets their parts: a project's own packages, whose code is going (a
    /// later load adds the new parts first, AddParts). Refused, with nothing unloaded and why in
    /// <paramref name="why"/>, when a loaded plugin outside the set depends on one in it.
    public Result Unload(IReadOnlyList<string> ids, out string why)
    {
        ArgumentNullException.ThrowIfNull(ids);
        why = string.Empty;
        HashSet<string> going = new HashSet<string>(ids, StringComparer.Ordinal);

        List<Candidate> loaded = m_candidates.FindAll(candidate => IsLoaded(candidate.Id));
        foreach (Candidate staying in loaded)
        {
            if (going.Contains(staying.Id))
            {
                continue;
            }

            foreach (PluginDependency dependency in staying.Manifest.DependsOn)
            {
                Candidate? provider = ProviderOf(dependency, loaded);
                if ((provider is not null) && going.Contains(provider.Id))
                {
                    why = $"plugin '{staying.Id}' needs '{provider.Id}', which would unload";
                    return ErrorCode.InvalidArgument;
                }
            }
        }

        for (int i = m_loaded.Count - 1; i >= 0; i--)
        {
            string id = m_loaded[i];
            if (!going.Contains(id))
            {
                continue;
            }

            m_loader.Unload(id);
            _ = m_contexts.RemoveAll(context => context.PluginId == id);
            m_loaded.RemoveAt(i);
        }

        _ = m_candidates.RemoveAll(candidate => going.Contains(candidate.Id));
        return Result.Ok;
    }

    /// Unloads every enabled part in reverse load order, reversing what each registered.
    public void Unload()
    {
        m_loader.UnloadAll();
        m_contexts.Clear();
        m_loaded.Clear();
        m_report.Clear();
    }

    public void Dispose() => Unload();

    private PluginContext? FindContext(string id)
    {
        foreach (PluginContext context in m_contexts)
        {
            if (context.PluginId == id)
            {
                return context;
            }
        }

        return null;
    }

    private static void Refuse(PluginLoadReport report, string id, string reason)
    {
        if (report.FindRefusal(id) is not null)
        {
            return;
        }

        report.Refused.Add(new PluginRefusal { Id = id, Reason = reason });
    }

    private Candidate? Find(string id) => FindIn(m_candidates, id);

    private static Candidate? FindIn(List<Candidate> candidates, string id)
    {
        foreach (Candidate candidate in candidates)
        {
            if (candidate.Id == id)
            {
                return candidate;
            }
        }

        return null;
    }

    /// Why a part the manifest lists for this role is not compiled in; empty when every one is.
    private string MissingPart(Candidate candidate)
    {
        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            PluginPartKind kind = (PluginPartKind)i;
            if (!m_role.Loads(kind) || !candidate.Manifest.HasPart(kind))
            {
                continue;
            }

            if (candidate.Part(kind) is null)
            {
                return $"plugin '{candidate.Id}': its {kind} part is not in this build";
            }
        }

        return string.Empty;
    }

    /// What a dependency is met by among <paramref name="accepted"/>: the plugin of its id, or the
    /// provider of its slot (at most one: a slot has one provider). Null when none is.
    private static Candidate? ProviderOf(PluginDependency dependency, List<Candidate> accepted)
    {
        if (!dependency.IsSlot)
        {
            return FindIn(accepted, dependency.Id);
        }

        foreach (Candidate candidate in accepted)
        {
            if (candidate.Manifest.Provides.Contains(dependency.Slot))
            {
                return candidate;
            }
        }

        return null;
    }

    /// Why a dependency of <paramref name="manifest"/> is not met among
    /// <paramref name="accepted"/>; empty when all are.
    private string UnmetDependency(PluginManifest manifest, List<Candidate> accepted,
        PluginLoadReport report)
    {
        foreach (PluginDependency dependency in manifest.DependsOn)
        {
            Candidate? found = ProviderOf(dependency, accepted);
            if ((found is null) && dependency.IsSlot)
            {
                // A refused provider names why; otherwise none was enabled.
                foreach (PluginRefusal refusal in report.Refused)
                {
                    Candidate? refused = Find(refusal.Id);
                    if ((refused is not null)
                        && refused.Manifest.Provides.Contains(dependency.Slot))
                    {
                        return $"plugin '{manifest.Id}' needs a provider of '{dependency.Slot}'; '{refusal.Id}' provides it and was refused";
                    }
                }

                return $"plugin '{manifest.Id}' needs a provider of '{dependency.Slot}', and none is enabled";
            }

            if (found is null)
            {
                return report.FindRefusal(dependency.Id) is not null
                    ? $"plugin '{manifest.Id}' needs '{dependency.Id}', which was refused"
                    : $"plugin '{manifest.Id}' needs '{dependency.Id}', which is not enabled";
            }

            if (dependency.IsSlot)
            {
                continue; // any provider, any version
            }

            Result<PluginVersion> have = PluginVersion.Parse(found.Manifest.Version);
            Result<PluginVersion> want = PluginVersion.Parse(dependency.Version);
            if (have.IsError || want.IsError
                || !PluginVersion.AtLeast(have.Value, want.Value))
            {
                return $"plugin '{manifest.Id}' needs '{dependency.Id}' {dependency.Version} or later; it is {found.Manifest.Version}";
            }
        }

        return string.Empty;
    }

    private static void Visit(Candidate candidate, List<Candidate> accepted,
        List<Candidate> order, List<Candidate> visiting, List<string> cyclic)
    {
        if (order.Contains(candidate))
        {
            return;
        }

        if (visiting.Contains(candidate))
        {
            // Back on a plugin still being visited: everything from it to here is a cycle.
            bool inCycle = false;
            foreach (Candidate member in visiting)
            {
                inCycle = inCycle || ReferenceEquals(member, candidate);
                if (inCycle && !cyclic.Contains(member.Id))
                {
                    cyclic.Add(member.Id);
                }
            }

            return;
        }

        visiting.Add(candidate);

        foreach (PluginDependency dependency in candidate.Manifest.DependsOn)
        {
            Candidate? next = ProviderOf(dependency, accepted);
            if (next is not null)
            {
                Visit(next, accepted, order, visiting, cyclic);
            }
        }

        visiting.RemoveAt(visiting.Count - 1);
        order.Add(candidate);
    }

    /// Loads the candidate's parts for this role in kind order, handed the entry's settings; says
    /// why not, and loads nothing, when one is not this plugin's.
    private string LoadParts(Candidate candidate, EnabledPlugin entry)
    {
        PluginManifest manifest = candidate.Manifest;

        // Every part is checked before any loads, so a plugin refused here leaves nothing behind.
        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            PluginPartKind kind = (PluginPartKind)i;
            if (!m_role.Loads(kind) || !manifest.HasPart(kind))
            {
                continue;
            }

            PluginPart? part = candidate.Part(kind);
            if (part is null || part.PluginId != manifest.Id)
            {
                return $"plugin '{manifest.Id}': its {kind} part is not this plugin's";
            }
        }

        PluginContext context = new PluginContext(m_role, m_subsystems, manifest.Id, m_services,
            entry.Settings.ToArray());
        m_contexts.Add(context);

        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            PluginPartKind kind = (PluginPartKind)i;
            if (m_role.Loads(kind) && manifest.HasPart(kind))
            {
                m_loader.AddPart(candidate.Part(kind), context);
            }
        }

        return string.Empty;
    }

    /// A plugin the host could enable: its manifest (the host's) and the parts compiled in.
    private sealed class Candidate
    {
        public PluginManifest Manifest = null!;
        public List<PluginPart> Parts = [];

        public string Id => Manifest.Id;

        /// The compiled-in part of <paramref name="kind"/>, or null.
        public PluginPart? Part(PluginPartKind kind)
        {
            foreach (PluginPart part in Parts)
            {
                if (part.Kind == kind)
                {
                    return part;
                }
            }

            return null;
        }
    }
}
