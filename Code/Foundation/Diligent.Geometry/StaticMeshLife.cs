namespace Diligent.Geometry;

/// The token a StaticMesh owns for as long as it exists: holding it weakly is how a cache of what
/// was made from a mesh (its GPU upload) learns that the mesh is gone.
///
/// The Beef derived this from SharedObject, whose reference count let several owners share one
/// token and the last one out release it. Nothing is needed here: a WeakReference to this object
/// stops resolving once the mesh that owns it is collected, which is the whole question a cache
/// asks. SharedObject was not ported, and ResourceHold made the same call for the same reason.
public sealed class StaticMeshLife
{
}
