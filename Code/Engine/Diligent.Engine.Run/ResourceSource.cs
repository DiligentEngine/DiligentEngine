using System;
using Diligent.Resource;

namespace Diligent.Engine.Run;

/// The application's resource manager as a run's own code finds it (an application service, found
/// through the run's host): read per call, since a host may hand over another manager after startup
/// (an editor's, as a project opens or closes).
public sealed class ResourceSource
{
    private readonly Func<ResourceManager?>? m_resolve;

    /// Takes `resolve` (null: no manager).
    public ResourceSource(Func<ResourceManager?>? resolve) => m_resolve = resolve;

    /// The manager now, or null when there is none.
    public ResourceManager? Manager => m_resolve?.Invoke();
}
