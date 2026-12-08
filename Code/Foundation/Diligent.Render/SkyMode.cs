namespace Diligent.Render;

/// How the scene's environment radiance, which is both the sky and the source of the image based
/// lighting, is produced.
///
/// The Beef carried [Reflect] and [Scriptable] here for the MCP scene schema; C# reflection is not
/// opt in, and the no-scripting decision retires the second.
public enum SkyMode : uint
{
    /// A gradient between horizon, zenith and ground.
    Procedural,

    /// A physically derived sky model.
    Analytic,

    /// One flat colour.
    Color,

    /// An equirectangular high dynamic range image.
    HDREquirect,

    /// A captured or authored cubemap.
    Cubemap,
}
