// A bone's local transform is Core's own Transform: position, rotation and scale.
//
// The Beef wrote `typealias BoneTransform = Transform`, "an alias rather than a copy, because the
// lerp and the matrix are already there and a second spelling of the same three fields would be a
// second place to fix". A C# using alias belongs to its file and a global one to its assembly, so
// this declares it for the module and a consumer that wants the short name links this file, as
// Diligent.Run's RunId is handled. A consumer that does not sees `Transform`, which is the same
// type.
global using BoneTransform = Diligent.Core.Transform;
