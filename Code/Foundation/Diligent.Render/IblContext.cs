using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;

namespace Diligent.Render;

/// ONE SCENE's image based lighting products, and the sky state they were built from.
///
/// A frame can render several scenes side by side, each with its own authored sky, so the
/// products are pooled by scene identity rather than held once on the system. Every view binds
/// its own scene's.
///
/// The fields are owned by the image based lighting system, which creates, rebuilds and
/// evicts them; a consumer reads the products and the handles.
///
/// The two per level arrays are [InlineArray] structs, as the Beef's `T[IBLSystem.cEnvMips]`
/// fixed arrays were: a C# class field cannot hold a fixed array any other way, and a handle
/// zeroed as an element is invalid, which is the Beef's `.Invalid` default.
public sealed class IblContext
{
    /// The scene this belongs to, which is the pool's key. Borrowed, and compared by identity.
    public object? Scene;

    /// Stamped at creation and never reused, so a cache that keys on the environment view can
    /// pair the two and notice an address that came back around after an eviction.
    public ulong Uid;

    public ulong LastUsedFrame;

    /// The source radiance, whose first level is written from the scene's sky and whose
    /// remaining levels are box downsampled for the prefilter to sample.
    public TextureHandle EnvCube = TextureHandle.Invalid;
    public TextureViewHandle EnvView = TextureViewHandle.Invalid;

    /// One single level view of each environment level, bound as the source when writing the
    /// next: the read then covers only that level, never the one being written.
    public ViewArray EnvMipViews;

    /// The prefiltered specular, one level per roughness.
    public TextureHandle PrefilterCube = TextureHandle.Invalid;
    public TextureViewHandle PrefilterView = TextureViewHandle.Invalid;

    /// The size the prefiltered cube was made at.
    public uint PrefilterResolution;

    /// The nine spherical harmonic coefficients of the diffuse irradiance.
    public BufferHandle ShBuffer = BufferHandle.Invalid;

    public BindGroupHandle EnvBindGroup = BindGroupHandle.Invalid;
    public GroupArray EnvMipBindGroups;
    public BindGroupHandle ShBindGroup = BindGroupHandle.Invalid;

    /// Groups over the scene's OWN sky texture, which the context does not own.
    public BindGroupHandle ExternalEquirectBindGroup = BindGroupHandle.Invalid;
    public BindGroupHandle ExternalCubeBindGroup = BindGroupHandle.Invalid;
    public ulong ExternalUid;

    public ResourceState EnvState = ResourceState.Undefined;
    public ResourceState PrefilterState = ResourceState.Undefined;

    /// This frame's handles, valid once prepared. The forward reads them, so the graph orders
    /// any rebuild before the shading and puts the barriers in.
    public RGHandle PrefilterHandle = RGHandle.Invalid;
    public RGHandle ShHandle = RGHandle.Invalid;
    public RGHandle EnvHandle = RGHandle.Invalid;

    public SkySnapshot Sky = new SkySnapshot();

    /// The sun now.
    public Float3 SunDir = new Float3(0.0f, -1.0f, 0.0f);

    /// The sun the products were baked with.
    public Float3 BakedSunDir = new Float3(0.0f, -1.0f, 0.0f);

    public bool Dirty = true;

    /// From ONE system wide counter, so a value never collides across contexts and a
    /// downstream cache can key on it alone.
    public ulong Generation;

    /// The tick of the last programmatic source change this context saw.
    public ulong SourceStamp;

    /// The sky pass draws a crisp analytic disc for the untextured skies. A textured
    /// environment carries its own sun, so drawing one over it would double it.
    public bool HasSunDisc => (Sky.Mode != SkyMode.HDREquirect) && (Sky.Mode != SkyMode.Cubemap);

    [InlineArray(IBLSystem.EnvMips)]
    public struct ViewArray
    {
        private TextureViewHandle m_element;
    }

    [InlineArray(IBLSystem.EnvMips)]
    public struct GroupArray
    {
        private BindGroupHandle m_element;
    }
}
