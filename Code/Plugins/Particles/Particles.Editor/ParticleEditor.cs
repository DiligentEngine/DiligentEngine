using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;

namespace Particles;

/// The particle editor's composition: the particle effect page, its rows' types with it.
public static class ParticleEditor
{
    /// The particle effect page; a page asks `services` (borrowed: the editor's, or a test's, which
    /// outlives the factory) for its own when it is made. The factory's key, for RemovePageFactory.
    public static ulong Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        RegisterRowTypes();
        return context.Pages.Register(new ParticleEffectPageFactory(services));
    }

    /// What the page's rows need, for the process (again changes nothing): the modules in the
    /// serializable registry, so a list's add can make each type, and the particle curves as one
    /// curve or gradient value for the toolkit's editors.
    public static void RegisterRowTypes()
    {
        ParticleModules.RegisterModules();
        FieldPropertySource.RegisterCurveType(typeof(ParticleCurveFloat),
            new FieldPropertySource.CurveParts("Keys", "KeyCount"));
        FieldPropertySource.RegisterGradientType(typeof(ParticleCurveColor),
            new FieldPropertySource.GradientParts("Colors", "ColorCount", "Alphas", "AlphaCount",
                "Interpolation"));
    }
}
