using System.Collections.Generic;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Render;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// Gizmos a module outside the scene editor adds for its components (a plugin's): every scene page
/// asks each provider for its renderers as it opens, after the built-in ones.
public static class GizmoRendererProviders
{
    private static readonly List<System.Action<GizmoRendererRegistry>> Providers = [];

    public static int Count => Providers.Count;

    /// Adds a provider; the same one again changes nothing.
    public static void Register(System.Action<GizmoRendererRegistry>? provider)
    {
        if ((provider == null) || Providers.Contains(provider))
        {
            return;
        }

        Providers.Add(provider);
    }

    /// Removes a provider (its plugin unloading): pages opened after draw none of its gizmos.
    public static void Unregister(System.Action<GizmoRendererRegistry> provider) =>
        _ = Providers.Remove(provider);

    /// Every provider's renderers, into a page's registry.
    public static void AddTo(GizmoRendererRegistry registry)
    {
        foreach (System.Action<GizmoRendererRegistry> provider in Providers)
        {
            provider(registry);
        }
    }
}
