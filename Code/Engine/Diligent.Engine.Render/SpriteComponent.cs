using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Textures.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render;

/// A textured billboard drawn at the entity's world position, sized in world units.
[SerializableComponent("sprite")]
[Reflect]
[DisplayName("Sprite")]
[Category("Rendering")]
[Description("Draws a textured billboard at the entity, facing the camera or fixed in the world.")]
public struct SpriteComponent : ISerializable, IComponentResources
{
    /// A runtime override for a sample or procedural art, which WINS over the asset.
    /// BORROWED: whoever made it keeps it alive while the component is attached. Code only;
    /// a script sets the asset.
    [Hidden]
    public TextureViewHandle Texture = TextureViewHandle.Invalid;

    /// The cooked texture, which is what an editor picks, what a script sets and what
    /// serializes.
    public Ref<Texture> TextureAsset = new Ref<Texture>(Guid.Empty);

    /// Width and height in world units.
    public Float2 Size = new Float2(1.0f, 1.0f);

    /// The atlas sub rect, as u, v, w, h. The whole texture by default.
    public Float4 UvRect = new Float4(0.0f, 0.0f, 1.0f, 1.0f);

    public Color Tint = new Color(1.0f, 1.0f, 1.0f, 1.0f);

    public SpriteOrientation Orientation = SpriteOrientation.CameraFacing;

    /// False is alpha over, true is additive, which is what a glow wants.
    public bool Additive;

    /// Drawn AFTER tonemap, so world UI keeps the colours it was authored in.
    [Hidden]
    public bool PostTonemap;

    public bool Visible = true;

    public SpriteComponent()
    {
    }

    /// The raw view override is runtime only, so only the ASSET reference binds.
    public void ResolveResources(ResourceManager manager) => TextureAsset.Bind(manager);

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "texture", ref TextureAsset.Id);
        ar.Key("size");
        Serializing.Serialize(ar, ref Size);
        ar.Key("uvRect");
        Serializing.Serialize(ar, ref UvRect);
        ar.Key("tint");
        Serializing.Serialize(ar, ref Tint);

        uint orientation = (uint)Orientation;
        SerializeValue(ar, "orientation", ref orientation);
        Orientation = (SpriteOrientation)orientation;

        SerializeValue(ar, "additive", ref Additive);
        SerializeValue(ar, "visible", ref Visible);
    }
}
