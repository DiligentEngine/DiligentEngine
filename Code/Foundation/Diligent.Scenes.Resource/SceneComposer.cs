using System;

namespace Diligent.Scenes.Resource;

/// Gives a scene every manager the application knows, for a scratch scene that has to read an
/// arbitrary stream: what a resource factory asks its host for (IResourceServices) when it reads
/// scene data it does not own. The application composes it from its whole composition, plugins
/// included; a host without one (a headless tool) offers none.
public sealed class SceneComposer
{
    private readonly Action<Scene> m_install;

    /// The Beef TOOK OWNERSHIP of the delegate and deleted it; a C# delegate goes when nothing
    /// names it, so this only keeps it.
    public SceneComposer(Action<Scene> install)
    {
        ArgumentNullException.ThrowIfNull(install);
        m_install = install;
    }

    /// Adds every manager to <paramref name="scene"/>, which should be empty.
    public void Install(Scene scene) => m_install(scene);
}
