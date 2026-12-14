using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Textures.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render;

/// A projected decal: it sprays its texture onto whatever surface lies under an oriented box.
///
/// The box projects along the entity's local +Z, so the entity is oriented to point +Z INTO
/// the surface. Size is the box extents: x and y are the footprint, z is how far along the
/// projection axis it reaches.
[SerializableComponent("decal")]
[Reflect]
[DisplayName("Decal")]
[Category("Rendering")]
[Description("Projects a texture onto the surfaces inside the entity's box, along its local Z axis.")]
public struct DecalComponent : ISerializable, IComponentResources
{
    /// A runtime override, which WINS over the asset. BORROWED. Code only; a script sets the
    /// asset.
    [Hidden]
    public TextureViewHandle Texture = TextureViewHandle.Invalid;

    /// The cooked texture: what an editor picks, what a script sets and what serializes.
    public Ref<Texture> TextureAsset = new Ref<Texture>(Guid.Empty);

    public Float3 Size = new Float3(1.0f, 1.0f, 1.0f);

    public Color Color = new Color(1.0f, 1.0f, 1.0f, 1.0f);

    /// Angle fade start, in radians.
    public float FadeStart;

    /// Angle fade end, in radians. Roughly seventy five degrees.
    public float FadeEnd = 1.30f;

    public bool Visible = true;

    public DecalComponent()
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
        ar.Key("color");
        Serializing.Serialize(ar, ref Color);
        SerializeValue(ar, "fadeStart", ref FadeStart);
        SerializeValue(ar, "fadeEnd", ref FadeEnd);
        SerializeValue(ar, "visible", ref Visible);
    }
}
