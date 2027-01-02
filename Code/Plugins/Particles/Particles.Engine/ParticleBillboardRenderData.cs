namespace Particles;

using System;
using Diligent.Materials;
using Diligent.RHI;

/// A BATCH: one item per system, texture and blend, carrying a borrowed run of packed
/// instances.
///
/// This is the difference from the sprite path, which emits one item per sprite. A particle
/// count would flood the draw list's sort otherwise, so the renderer takes the batch and emits
/// one instanced draw from it.
///
/// THE RUN IS A ReadOnlyMemory, where the Beef carried a pointer into the manager's scratch:
/// that is how every other borrowed run travels here (MultiMeshRenderData's transforms), so the
/// renderer copies from a span rather than through a raw pointer.
public sealed class ParticleBillboardRenderData : ParticleRenderDataBase
{
    public ReadOnlyMemory<ParticleBillboardInstance> Instances;
    public uint Count;
    public TextureViewHandle Texture = TextureViewHandle.Invalid;

    /// Selects the renderer's blend pipeline.
    public ParticleBlendMode Blend = ParticleBlendMode.Alpha;

    /// How a Distortion blend system moves the picture behind it.
    public Distortion Distortion = new Distortion();
}
