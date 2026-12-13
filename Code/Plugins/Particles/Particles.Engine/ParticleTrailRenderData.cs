using System;
using Diligent.RHI;

namespace Particles;

/// A batched ribbon for one system: a borrowed triangle list the manager's scratch owns for
/// the frame, as the billboard batch carries its instances.
public sealed class ParticleTrailRenderData : ParticleRenderDataBase
{
    public ReadOnlyMemory<TrailVertex> Vertices;
    public uint VertexCount;
    public TextureViewHandle Texture = TextureViewHandle.Invalid;
    public ParticleBlendMode Blend = ParticleBlendMode.Alpha;

    public ParticleTrailRenderData() => ParticleKind = 1;
}
