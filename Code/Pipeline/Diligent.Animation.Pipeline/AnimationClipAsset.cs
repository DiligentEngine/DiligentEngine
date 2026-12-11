using System;
using Diligent.Animation.Resource;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Animation.Pipeline;

/// The authored clip, whose source is the cooked wire, baked for root motion when the clip asks.
///
/// Appended, for the root motion cook: the skeleton the clip's bone indices address (a named root
/// resolves against it), and the armature's rest transform (its own channels, the clip's model
/// tracks, are turned into model space by its inverse). The importer sets both.
[DisplayName("Animation Clip")]
[Serialized]
public sealed partial class AnimationClipAsset : Asset
{
    public AnimationClipSource Source = new AnimationClipSource();

    [Appended]
    public Guid Skeleton;

    [Appended]
    public Float3 RestPosition = new Float3(0, 0, 0);

    [Appended]
    public Quaternion RestRotation = Quaternion.Identity;

    [Appended]
    public Float3 RestScale = new Float3(1, 1, 1);

    public Transform ModelRest => new Transform(RestPosition, RestRotation, RestScale);
}
