using System;
using Diligent.Content;
using Diligent.Pipeline.Core;

namespace Diligent.PropertyAnimation.Pipeline;

/// The property animation domain's New Asset creator: an empty clip, in the picked group or the
/// root.
public static class PropertyAnimationCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("Property Animation Clip", "Animation",
            typeof(PropertyAnimationClipAsset),
            context => CreateClip(context.Target, context.Name)));
    }

    /// An empty clip in `target`, named `requestedName` made unique ("Clip" when empty): the
    /// creator's body, and the animation panel's Create Clip.
    public static Instance? CreateClip(Group? target, string requestedName)
    {
        if (target == null)
        {
            return null;
        }

        return AssetCreator.CreateWritten(target,
            string.IsNullOrEmpty(requestedName) ? "Clip" : requestedName,
            typeof(PropertyAnimationClipAsset), new PropertyAnimationClipAsset());
    }
}
