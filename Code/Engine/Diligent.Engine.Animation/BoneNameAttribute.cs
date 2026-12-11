using System;

namespace Diligent.Engine.Animation;

/// A text field that names a bone of its animator's skeleton (an IK chain's thigh, an aim's
/// head): the inspector offers that skeleton's bones for it rather than free text.
///
/// The Beef carried `.ReflectAttribute` so its reflection kept the attribute itself; .NET keeps
/// an attribute whose type is named in code, so the mark is all that is needed here.
[AttributeUsage(AttributeTargets.Field, Inherited = false, AllowMultiple = false)]
public sealed class BoneNameAttribute : Attribute
{
}
