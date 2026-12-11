using System;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Scenes;

namespace Diligent.Engine.Animation;

/// Where a bone attachment stands: following, waiting for its animator's first pose, or off for
/// what it cannot resolve (each off state logs once when it begins).
public enum BoneAttachmentStatus : byte
{
    Waiting,
    Following,
    NoAnimator,
    UnknownBone,
}

/// A bone attachment's runtime side, none of it saved. Created and dropped by its manager,
/// through the pool's lifecycle hooks.
public sealed class BoneAttachmentRuntime
{
    /// The skeleton the bone was found in, BORROWED and compared by reference.
    public Skeleton? ResolvedFor;

    public int BoneIndex = -1;

    /// The bone's bind pose in model space.
    public Float4x4 BindModel = Float4x4.Identity();

    public BoneAttachmentStatus Status = BoneAttachmentStatus.Waiting;

    public BoneAttachmentStatus Logged = BoneAttachmentStatus.Waiting;
}

/// An entity that follows one bone of the nearest animator, as a weapon in a hand or a hat on a
/// head does: the animator at or above it, else the one below (as IK finds it). The bones animate
/// only as a skinning palette, so an entity under a bone's node stands where the file put it
/// while the skin moves; this moves it, and its children ride along at their own offsets. The
/// importer puts one on the nearest bone node above each unskinned mesh of a rigged model
/// (ModelPlacement.RigidMeshBone).
[SerializableComponent("bone_attachment")]
[Reflect]
[DisplayName("Bone Attachment")]
[Category("Animation")]
[Description("Follows one bone of the animator above it while the scene runs, such as a weapon in a hand or a hat on a head; its children ride along.")]
public struct BoneAttachmentComponent : ISerializable
{
    /// The bone by name. A string, where the Beef owned a String the manager made and freed.
    [BoneName]
    [Description("The bone this entity follows.")]
    public string Bone = string.Empty;

    [Hidden]
    public BoneAttachmentRuntime? Runtime = null;

    public BoneAttachmentComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Serializing.Serialize(ar, "bone", ref Bone);
    }
}
