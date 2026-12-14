using System;

namespace Diligent.Resource;

/// The application's current resource manager, which it offers its subsystems on their manager
/// (RegisterService): a getter, since the manager changes with the project. It answers null
/// between projects.
public sealed class ApplicationResources
{
    public Func<ResourceManager?>? Current { get; set; }

    /// The manager now, or null: none, or no getter.
    public ResourceManager? Get() => Current?.Invoke();
}
