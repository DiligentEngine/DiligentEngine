using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Editor.Core;
using Diligent.Resource;
using Diligent.Scenes;

namespace Particles;

/// A particle effect on an emitter entity, prewarmed so the shot shows it mid burst.
public sealed class ParticleThumbnailGenerator : ISceneThumbnailGenerator
{
    private EntityHandle m_emitter = EntityHandle.Invalid;
    private bool m_staged;

    public bool NeedsPrivateScene => true;

    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        outNames.Add("ParticleEffectAsset");
    }

    public ThumbnailStageStep Stage(Guid id, Scene scene, ResourceManager resources,
        ref ThumbnailFraming outFraming)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(resources);

        ParticleEffectComponentManager? manager =
            scene.GetSystem<ParticleEffectComponentManager>();
        if (manager == null)
        {
            return ThumbnailStageStep.Failed;
        }

        if (!m_staged)
        {
            EntityHandle emitter = scene.CreateEntity("ThumbEmitter");
            ref ParticleEffectComponent added = ref manager.Add(emitter);
            added.EffectAsset.SetId(id);
            added.EffectAsset.Bind(resources);
            m_emitter = emitter;
            m_staged = true;
        }

        if (!manager.Has(m_emitter))
        {
            return ThumbnailStageStep.Failed;
        }

        ref ParticleEffectComponent component = ref manager.Edit(m_emitter);
        if (Unsafe.IsNullRef(ref component))
        {
            return ThumbnailStageStep.Failed;
        }

        if (component.EffectAsset.Get == null)
        {
            return (!component.EffectAsset.IsBound
                || (component.EffectAsset.State == ResourceState.Failed)
                || (component.EffectAsset.State == ResourceState.Unbuilt))
                ? ThumbnailStageStep.Failed
                : ThumbnailStageStep.Pending;
        }

        outFraming.Radius = 2.5f;

        // 0.75s at the fixed step.
        outFraming.PrewarmSteps = 45;
        return ThumbnailStageStep.Ready;
    }

    public void Unstage(Scene scene)
    {
        m_staged = false;
        m_emitter = EntityHandle.Invalid;
    }
}
