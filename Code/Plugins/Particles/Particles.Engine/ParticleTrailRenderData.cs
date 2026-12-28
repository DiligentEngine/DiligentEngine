using System;
using Diligent.Materials;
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

    /// How a Distortion blend ribbon moves the picture behind it: its texture as an offset map.
    public Distortion Distortion = new Distortion();

    public ParticleTrailRenderData() => ParticleKind = 1;
}
