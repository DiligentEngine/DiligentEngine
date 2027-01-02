namespace Diligent.Engine.Render;

using Diligent.Engine.Domain;
using Diligent.Geometry;
using Diligent.Imaging.Resource;
using Diligent.Materials.Resource;
using Diligent.Models.Resource;
using Diligent.Shaders.Resource;
using Diligent.Sprites.Resource;
using Diligent.Textures.Resource;

/// The render domain's declaration for the engine composition: its scene content, the resource
/// libraries it brings, and the catalog that describes its types. Built on first use, so no
/// static initialisation order matters.
public static class RenderDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule(
        "render",
        RenderScene.AddRenderSceneManagers,
        [
            GeometryResources.Module,
            ModelResources.Module,
            MaterialResources.Module,
            TextureResources.Module,
            SpriteResources.Module,
            ImageResources.Module,
            ShaderResources.Module,
            RenderProfileResources.Module,
            RenderSequenceTracks.Module,
            RenderPropertyTargets.Module,
        ],
        RenderReflection.RegisterAll);
}
