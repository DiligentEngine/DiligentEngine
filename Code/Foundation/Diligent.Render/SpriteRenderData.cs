namespace Diligent.Render;

using Diligent.Core;
using Diligent.Materials;
using Diligent.RHI;

/// One textured billboard quad.
///
/// Drawn by the sprite renderer, which SHARES the blended forward pass with transparent meshes so
/// the two interleave by depth rather than one being drawn wholly over the other. Its world
/// position is the base's centre, and the texture is borrowed.
public class SpriteRenderData : RenderData
{
    /// In world units.
    public Float2 Size = new Float2(1.0f, 1.0f);

    /// The quad's centre from the world position, along the quad's right and up, in world units.
    public Float2 Offset = new Float2(0.0f, 0.0f);

    /// The sub rectangle of an atlas, as an origin and an extent.
    public Float4 UvRect = new Float4(0.0f, 0.0f, 1.0f, 1.0f);

    /// The atlas holds the picture turned a quarter clockwise.
    public bool UvRotated;

    public Color Tint = new Color(1.0f, 1.0f, 1.0f, 1.0f);

    /// Nought faces the camera, one turns about the world's up axis, two lies in the world's
    /// horizontal plane, and three takes the axes below.
    public uint Orientation;

    /// A turn about the quad's normal, in radians, counter clockwise as seen from the front,
    /// applied after the orientation sets the quad's right and up.
    public float Roll;

    /// False composites over, true adds.
    public bool Additive;

    /// How a sprite in the Distortion category moves the picture behind it; that category draws
    /// offsets into the view's distortion image and no colour.
    public Distortion Distortion = new Distortion();

    /// For the world space UI category: drawn after tone mapping, colours intact.
    public bool PostTonemap;

    /// The oriented case's own axes.
    public Float3 AxisRight = new Float3(1.0f, 0.0f, 0.0f);
    public Float3 AxisUp = new Float3(0.0f, 1.0f, 0.0f);

    public TextureViewHandle Texture = TextureViewHandle.Invalid;

    /// The texture's own sampler, as its asset sets it up (nearest for pixel art). Invalid, for
    /// a raw view with none, samples with the renderer's linear one.
    public SamplerHandle Sampler = SamplerHandle.Invalid;
}
