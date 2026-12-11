using System;
using System.Collections.Generic;
using Diligent.Engine.Domain;
using Diligent.Engine.Run;
using Diligent.Engine.Scenes;
using Diligent.Runtime;
using Diligent.Scenes;

namespace Diligent.Engine.Composition;

/// Told as a plugin's domain joins the composition and as it leaves, so what a host made from the
/// composition (its resource factories) follows it whenever the plugin loads: before the host made
/// it, or after.
public interface IPluginDomainObserver
{
    /// After the domain has joined the composition.
    void OnDomainAdded(DomainModule domain);

    /// As the plugin unloads: nothing of the domain's may be used after this returns.
    void OnDomainRemoved(DomainModule domain);
}

/// What a plugin's Engine part adds to the engine, through the service its host provides
/// (PluginContext.Find&lt;EnginePluginServices&gt;): a domain (its resource modules join the
/// composition), a scene manager (it reaches live scenes and new ones) and a run service (its per
/// run state, in every live run and every run made after). The service records what each plugin
/// added, so the plugin host's unload takes it all out again, in reverse.
///
/// THE SCRIPT TYPES GO WITH THE SCRIPTING. The Beef also took a plugin's own script types here and
/// put them on every script surface the process binds against, tagged with the plugin, so a script
/// reached them while the plugin was enabled and the cooks' surface hash moved with them. A plugin
/// whose native code the game calls needs no such registration.
public sealed class EnginePluginServices : IRegistrationRecorder
{
    /// This service's token for a domain added, and the composition's for it.
    private readonly List<ulong> m_tokens = [];
    private readonly List<ulong> m_domains = [];

    /// Each domain added, BORROWED (its plugin's), told to the observer as it leaves.
    private readonly List<DomainModule> m_domainModules = [];

    /// This service's token for a run service added, and the run contributions' for it.
    private readonly List<ulong> m_runTokens = [];
    private readonly List<ulong> m_runServices = [];

    /// Who hears the domains plugins add and remove. BORROWED; null for no one.
    private IPluginDomainObserver? m_observer;

    /// The armed part's sink. BORROWED, the loader's; null while none loads.
    private List<ulong>? m_sink;

    private ulong m_nextToken = 1;

    /// Hands this service to `host`'s plugins and records what they add through it, and the scene
    /// managers they contribute. Before the host enables any; this outlives the host.
    public bool Attach(PluginHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        if (!host.Provide(this))
        {
            return false;
        }

        host.Loader.AddRecorder(this);
        host.Loader.AddRecorder(SceneContributionRecorder.Global);
        return true;
    }

    /// Who hears the domains plugins add and remove (null: no one). BORROWED: it outlives the
    /// plugins it hears about.
    public void SetObserver(IPluginDomainObserver? observer) => m_observer = observer;

    /// Adds a domain to the composition (EngineComposition.AddPluginDomain). False, with nothing
    /// added, for a domain with scene content: scene managers come through AddSceneManager.
    /// `module` is BORROWED (the plugin's) and outlives its unload.
    public bool AddDomain(DomainModule? module)
    {
        ulong domain = EngineComposition.AddPluginDomain(module);
        if (domain == 0)
        {
            return false;
        }

        ulong token = m_nextToken++;
        m_tokens.Add(token);
        m_domains.Add(domain);
        m_domainModules.Add(module!);
        m_sink?.Add(token);
        m_observer?.OnDomainAdded(module!);
        return true;
    }

    /// Adds a scene manager to every live scene and every scene made after. The scene contribution
    /// recorder the host armed records it, and it is reversed with the rest.
    /// Static because it reaches only the global contributions, where the Beef's was an instance
    /// method on the service: a plugin's part calls it through the service it found either way.
    public static void AddSceneManager(SceneModuleContribution contribution) =>
        SceneModuleContributions.Global.Add(contribution);

    /// Adds a service to every live run and every run made after (the plugin's per run state);
    /// taken out of each run as the plugin unloads. False, with nothing added, for one with no type
    /// or no install.
    public bool AddRunService(RunServiceContribution contribution)
    {
        ulong service = RunServiceContributions.Global.Add(contribution);
        if (service == 0)
        {
            return false;
        }

        ulong token = m_nextToken++;
        m_runTokens.Add(token);
        m_runServices.Add(service);
        m_sink?.Add(token);
        return true;
    }

    /// Armed around each part's load, so what it added is recorded against it.
    public void Arm(List<ulong> sink) => m_sink = sink;

    public void Disarm() => m_sink = null;

    public void Reverse(ulong id)
    {
        int run = m_runTokens.IndexOf(id);
        if (run >= 0)
        {
            RunServiceContributions.Global.Remove(m_runServices[run]);
            m_runTokens.RemoveAt(run);
            m_runServices.RemoveAt(run);
            return;
        }

        int index = m_tokens.IndexOf(id);
        if (index < 0)
        {
            return;
        }

        ulong domain = m_domains[index];
        DomainModule module = m_domainModules[index];
        m_tokens.RemoveAt(index);
        m_domains.RemoveAt(index);
        m_domainModules.RemoveAt(index);
        m_observer?.OnDomainRemoved(module);
        EngineComposition.RemovePluginDomain(domain);
    }
}
