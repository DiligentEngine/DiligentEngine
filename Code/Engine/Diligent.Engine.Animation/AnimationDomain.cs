using Diligent.Animation.Resource;
using Diligent.Engine.Domain;
using Diligent.PropertyAnimation.Resource;

namespace Diligent.Engine.Animation;

/// The animation domain's declaration for the engine composition: its scene content, the
/// resource libraries it brings, and the catalog that describes its types. Built on first use, so
/// no static initialisation order matters.
public static class AnimationDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule(
        "animation",
        AnimationScene.AddAnimationSceneManagers,
        [
            AnimationResources.Module,
            PropertyAnimationResources.Module,
            AnimationSequenceTracks.Module,
        ],
        AnimationReflection.RegisterAll);
}
