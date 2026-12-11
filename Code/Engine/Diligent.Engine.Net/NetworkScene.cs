using System;
using Diligent.Net.Replication;
using Diligent.Scenes;

namespace Diligent.Engine.Net;

/// The engine level net module install.
///
/// Foundation's component managers PLUS the fixed lane driver, so replication ships with the
/// managers as ONE composition module rather than two that could be added separately.
public static class NetworkScene
{
    public static void AddNetworkSceneManagers(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ReplicationScene.AddNetworkSceneManagers(scene);
        _ = scene.AddSystem<NetworkSceneSystem>();
    }
}
