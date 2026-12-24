using System;
using Diligent.Core.Reflection;

namespace Diligent.Core;

/// A settings block's member that belongs to the SCENE even while the block takes its values
/// from a shared profile: the block's source and its profile reference.
///
/// An editor that edits the profile in place of the scene's own values leaves these on the scene,
/// because a profile has no source of its own.
[NeedsAccessors]
[AttributeUsage(
    AttributeTargets.Field | AttributeTargets.Property,
    Inherited = false,
    AllowMultiple = false)]
public sealed class SceneOnlyAttribute : Attribute
{
}
