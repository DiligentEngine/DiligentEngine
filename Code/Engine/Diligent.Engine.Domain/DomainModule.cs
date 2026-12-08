using System;
using System.Collections.Generic;
using Diligent.Resource;
using Diligent.Scenes;

namespace Diligent.Engine.Domain;

/// One engine domain's declaration, with every facet it contributes: its scene content (the
/// managers and settings bearing systems a scene gets) and the resource libraries it brings
/// (their types and factory descriptions). Declared once, in the domain's own library, as that
/// library's own Domain.Module; the composition root lists the domains and answers for a
/// facet, and never collects anything itself.
///
/// Reflection is the runtime's, so a domain declares no reflection registrar.
public sealed class DomainModule
{
    private readonly SceneModule? m_scene;
    private readonly ResourceModule[] m_resources;

    /// A domain with scene content.
    ///
    /// The Beef kept the scene facet as a BY VALUE struct and handed out a pointer into itself,
    /// which was safe only because a domain module lives for the process. A C# SceneModule is a
    /// reference, so the facet is simply the module or null.
    public DomainModule(string id, Action<Scene>? installScene,
        ResourceModule[]? resources = null)
    {
        Id = id;
        m_scene = (installScene != null) ? new SceneModule(id, installScene, null) : null;
        m_resources = resources ?? [];
    }

    public string Id { get; }

    public bool HasScene => m_scene != null;

    /// The scene facet, for the root's SceneComposition; null for a domain with no scene content.
    public SceneModule? Scene => m_scene;

    public IReadOnlyList<ResourceModule> Resources => m_resources;
}
