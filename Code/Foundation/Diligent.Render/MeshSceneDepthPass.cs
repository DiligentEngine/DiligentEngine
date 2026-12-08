namespace Diligent.Render;

/// Which depth only pass a mesh scene's batches are drawn into (Renderer.ResolveMeshSceneDepth).
public enum MeshSceneDepthPass : byte
{
    /// The camera's depth prepass: opaque meshes only.
    Prepass,

    /// A cascade or a local tile: opaque and masked casters, culled against the light's frustum.
    Shadow,

    /// The pick ids: opaque and masked, each instance writing its entity.
    Pick,
}
