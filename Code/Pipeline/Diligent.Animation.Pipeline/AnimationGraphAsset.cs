using System.Collections.Generic;
using Diligent.Animation.Resource;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Animation.Pipeline;

/// The authored graph: a state machine with its blend trees and clip references.
///
/// The canvas layout rides on the ASSET, not the source, so the builder cooks the source alone and
/// no editor state reaches the runtime.
[DisplayName("Animation Graph")]
[Serialized]
public sealed partial class AnimationGraphAsset : Asset
{
    public AnimationGraphSource Source = new AnimationGraphSource();

    /// One entry per layer of the source, in the same order.
    public List<AnimationGraphLayerLayout> LayerLayouts = [];
}
