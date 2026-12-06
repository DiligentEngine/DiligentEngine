using System;

namespace Diligent.Resource;

/// Routes Ref binds through the async path for the duration of a scope.
///
/// A scene load flips this on around resolving its resources, so the whole scene's set decodes on
/// workers instead of one blocking build after another. The caller then pumps to completion
/// behind a loading screen.
///
/// Restores the PREVIOUS mode rather than turning it off, so nesting works and an early return
/// cannot leave the manager in async mode for everything that follows.
public struct AsyncBindScope : IDisposable
{
    private readonly ResourceManager? m_manager;
    private readonly bool m_previous;

    public AsyncBindScope(ResourceManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        m_manager = manager;
        m_previous = manager.AsyncBindsEnabled;
        manager.SetAsyncBinds(true);
    }

    public void Dispose() => m_manager?.SetAsyncBinds(m_previous);
}
