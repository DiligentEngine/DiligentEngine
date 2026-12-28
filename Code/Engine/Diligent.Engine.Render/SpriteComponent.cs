using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Sprites.Resource;
using Diligent.Textures.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render;

/// A textured billboard drawn at the entity's world position: a whole texture sized in world units,
/// or a named frame of a sprite atlas, sized by the atlas's pixels per unit. The pivot is the
/// point of the picture that sits on the entity.
/// Data version 3 saves PostTonemap; an older record reads as drawn before the tone map.
/// Data version 4 saves Roll; an older record reads as unturned.
[SerializableComponent("sprite", 4, 1)]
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

    /// A sprite atlas: with a frame named, the frame is drawn instead of the texture.
    public Ref<SpriteAtlas> Atlas = new Ref<SpriteAtlas>(Guid.Empty);

    /// The atlas frame drawn, which a sprite animator sets as its clip plays.
    public string Frame = string.Empty;

    /// Width and height in world units; for an atlas frame, a scale on the frame's own size.
    public Float2 Size = new Float2(1.0f, 1.0f);

    /// The point of the picture on the entity, from (0, 0) its bottom left to (1, 1) its top
    /// right: (0.5, 0) stands a character on its feet. For an atlas frame, a point of the frame
    /// before trimming, so every frame of a clip keeps it in place.
    public Float2 Pivot = new Float2(0.5f, 0.5f);

    /// The texture's sub rect, as u, v, w, h. The whole texture by default; an atlas frame sets
    /// its own.
    public Float4 UvRect = new Float4(0.0f, 0.0f, 1.0f, 1.0f);

    public Color Tint = new Color(1.0f, 1.0f, 1.0f, 1.0f);

    public SpriteOrientation Orientation = SpriteOrientation.CameraFacing;

    /// A turn of the picture about the quad's normal, in radians, counter clockwise as seen
    /// from the front. Every orientation takes it, so a camera facing sprite turns while it
    /// still faces the camera.
    [Range(-3.15f, 3.15f, 0.01f)]
    [Description("Turns the picture about its own facing, in radians, counter clockwise as seen from the front.")]
    public float Roll;

    /// False is alpha over, true is additive, which is what a glow wants.
    public bool Additive;

    /// Drawn AFTER tonemap, so it keeps the colours it was authored in (world UI, pixel art).
    /// Still hidden behind the scene, but sorted only among the other sprites drawn after it.
    [DisplayName("Post Tonemap")]
    [Description("Draws the sprite after tone mapping, in its authored colours. It is still hidden behind the scene, but sorted only with other Post Tonemap sprites.")]
    public bool PostTonemap;

    public bool Visible = true;

    public SpriteComponent()
    {
    }

    /// The raw view override is runtime only, so only the ASSET references bind.
    public void ResolveResources(ResourceManager manager)
    {
        TextureAsset.Bind(manager);
        Atlas.Bind(manager);
    }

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

        // Version 1 had no atlas: a whole texture about its centre, read as one.
        if ((ar.Mode == SerializeMode.Read) && (ar.Version == 1))
        {
            return;
        }

        SerializeValue(ar, "atlas", ref Atlas.Id);
        Serializing.Serialize(ar, "frame", ref Frame);
        ar.Key("pivot");
        Serializing.Serialize(ar, ref Pivot);
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 3))
        {
            SerializeValue(ar, "postTonemap", ref PostTonemap);
        }

        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 4))
        {
            SerializeValue(ar, "roll", ref Roll);
        }
    }
}
