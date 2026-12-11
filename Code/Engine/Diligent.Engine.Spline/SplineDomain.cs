using Diligent.Engine.Domain;

namespace Diligent.Engine.Spline;

/// The spline domain's declaration for the engine composition: its scene content. Built on first
/// use, so no static initialisation order matters.
public static class SplineDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module =>
        s_module ??= new DomainModule("spline", SplineScene.AddSplineSceneManagers);
}
