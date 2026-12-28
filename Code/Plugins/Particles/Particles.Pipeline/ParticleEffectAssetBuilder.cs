using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Core;
using Diligent.Resource;

namespace Particles;

/// Bakes the authored effect into its cooked resource and resolves its soft references.
public sealed class ParticleEffectAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(ParticleEffectAsset);

    public Type ProductType => typeof(ParticleEffectResource);

    /// Four, the last of a run of format changes: per system mesh and scale for the mesh render
    /// mode, then a material for it, then that material becoming a list, one per submesh with
    /// slot nought the whole mesh. The strict reader needs the new keys, so stale products have
    /// to re-cook. Five: curves of Core's keys and gradients, and size over lifetime as size,
    /// separateAxes and sizeY (the product's data version 1). Six: each system its sub-emitters
    /// (the product's data version 2). Seven: each system its stretch scale (the product's data
    /// version 3). Eight: each emitter its start delay (the product's data version 4). Nine: each system
    /// its offset (the product's data version 5). Ten: each system its depth bias (the
    /// product's data version 6). Eleven: the lifetime colour curves scale the start colour (the
    /// product's data version 7). Twelve: a flipbook's random start (the product's data
    /// version 8). Thirteen: a sub-emitter's Every (the product's data version 9). Fourteen: a
    /// trail's texture mode (the product's data version 10). Fifteen: each system its distortion
    /// settings (the product's data version 11).
    public int Version => 15;

    /// What each system draws with is a runtime REFERENCE (the factory binds it at load): its
    /// texture, its mesh and its materials, by id, or a texture by its edit time path. Declared
    /// so a cook of the effect cooks them too (a scene's first cook reached the effect but not
    /// its texture), and asset_uses and the export's reach see them.
    public void ScanDependencies(Asset asset, AssetBuildContext context, AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(outDeps);

        ParticleEffectAsset authored = (ParticleEffectAsset)asset;
        ParticleEffect effect = authored.Effect;
        for (int index = 0; index < effect.SystemCount; index++)
        {
            ParticleSystem? system = effect.GetSystem(index);
            if (system == null)
            {
                continue;
            }

            if (system.TextureRef.Id != Guid.Empty)
            {
                outDeps.References.Add(system.TextureRef.Id);
            }

            if (system.MeshRef.Id != Guid.Empty)
            {
                outDeps.References.Add(system.MeshRef.Id);
            }

            foreach (Ref<Diligent.Materials.Material> material in system.MaterialRefs)
            {
                if (material.Id != Guid.Empty)
                {
                    outDeps.References.Add(material.Id);
                }
            }

            string path = authored.SystemTexturePath(index);
            if ((path.Length != 0) && (context.Database != null))
            {
                Instance? named = context.Database.GetInstanceByPath(path);
                if (named != null)
                {
                    outDeps.References.Add(named.Id);
                }
            }
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if ((context.Output == null) || (context.Serializers == null))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        ParticleEffectAsset authored = (ParticleEffectAsset)asset;

        // A faithful copy, which goes out through a serializer and back: the modules are
        // polymorphic, and that is the one piece of code that already knows how to rebuild
        // every one of them.
        ParticleEffectResource cooked = new ParticleEffectResource();
        Result cloned = ParticleEffectSerialization.CloneEffect(authored.Effect, cooked.Effect,
            context.Serializers);
        if (cloned.IsError)
        {
            return cloned;
        }

        // Then RESOLVE: each system's edit time texture PATH becomes the cooked texture's
        // identity, which the factory binds when it loads.
        ParticleEffect effect = cooked.Effect;
        for (int system = 0; system < effect.SystemCount; system++)
        {
            string path = authored.SystemTexturePath(system);
            if (path.Length == 0)
            {
                continue;
            }

            Instance? referenced = context.Database?.GetInstanceByPath(path);
            if (referenced == null)
            {
                // The referenced asset has to be cooked first.
                return Result.Fail(ErrorCode.NotFound);
            }

            effect.GetSystem(system)!.TextureRef =
                new Ref<Diligent.Textures.Resource.Texture>(referenced.Id);
        }

        return context.Output.WriteObject(cooked);
    }
}
