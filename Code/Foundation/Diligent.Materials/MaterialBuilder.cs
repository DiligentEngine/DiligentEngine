using System;
using Diligent.Core;
using Diligent.Shaders;

namespace Diligent.Materials;

/// A fluent builder for authoring a material in code.
///
/// It does the two things that are tedious and easy to get subtly wrong by hand: laying the
/// uniform buffer out with the alignment the shader side expects, and handing out binding
/// ordinals in declaration order.
///
/// The Beef said the builder OWNED the material until Build took it, "so a builder abandoned part
/// way through frees what it had started". The collector handles an abandoned one; what Build
/// still does is EMPTY the builder, so a second call is a mistake rather than a second material
/// sharing the first's state, and it says so.
public sealed class MaterialBuilder
{
    private Material? m_material;
    private uint m_uniformOffset;
    private uint m_binding;

    public MaterialBuilder(string name) =>
        m_material = new Material { Name = name };

    public MaterialBuilder Shader(string shaderName)
    {
        Material material = Current;
        material.ShaderName = shaderName;

        // Both name the same string, so the two cannot drift. The Beef pointed the config's view
        // at the material's own storage for the same reason, and because the view had to live
        // exactly as long as the material.
        material.Pipeline.ShaderName = material.ShaderName;
        return this;
    }

    public MaterialBuilder Flags(ShaderFlags flags)
    {
        Material material = Current;
        material.ShaderFlags = flags;
        material.Pipeline.ShaderFlags = flags;
        return this;
    }

    public MaterialBuilder VertexLayout(VertexLayoutType layout)
    {
        Current.Pipeline.VertexLayout = layout;
        return this;
    }

    /// The group of an effect the material's shader declares (its variant flag in the shader's
    /// vertex variants), at the effect's defaults, from the effect's table: the shader system's
    /// (ShaderSystem.FindEffect, EffectForFlag). A builder without one makes a material without
    /// the group.
    public MaterialBuilder Effect(ShaderEffect effect)
    {
        Current.AddEffectGroup(effect);
        return this;
    }

    public MaterialBuilder Blend(BlendMode mode)
    {
        Current.Pipeline.BlendMode = mode;
        return this;
    }

    public MaterialBuilder Depth(DepthMode mode)
    {
        Current.Pipeline.DepthMode = mode;
        return this;
    }

    public MaterialBuilder Cull(CullModeConfig mode)
    {
        Current.Pipeline.CullMode = mode;
        return this;
    }

    public MaterialBuilder DoubleSided()
    {
        Current.Pipeline.CullMode = CullModeConfig.None;
        return this;
    }

    /// Alpha blended and depth READ ONLY, which is the pair that makes a transparent draw behave:
    /// writing depth would occlude whatever blends after it.
    public MaterialBuilder Transparent()
    {
        Material material = Current;
        material.Pipeline.BlendMode = BlendMode.AlphaBlend;
        material.Pipeline.DepthMode = DepthMode.ReadOnly;
        return this;
    }

    public MaterialBuilder Additive()
    {
        Material material = Current;
        material.Pipeline.BlendMode = BlendMode.Additive;
        material.Pipeline.DepthMode = DepthMode.ReadOnly;
        return this;
    }

    // ---- uniform properties ----

    public MaterialBuilder Float(string name, float value = 0.0f)
    {
        AddUniform(name, MaterialPropertyType.Float, 4);
        Current.AllocateDefaultUniformData();
        Current.SetDefaultFloat(name, value);
        return this;
    }

    public MaterialBuilder Float2(string name, Float2 value = default)
    {
        AddUniform(name, MaterialPropertyType.Float2, 8);
        Current.AllocateDefaultUniformData();
        Current.SetDefaultFloat2(name, value);
        return this;
    }

    /// A three component vector occupies SIXTEEN bytes, not twelve: that is the std140 rule every
    /// backend agrees on, and packing it tightly puts every following member at an offset the
    /// shader does not read from.
    public MaterialBuilder Float3(string name, Float3 value = default)
    {
        AddUniform(name, MaterialPropertyType.Float3, 12);
        Current.AllocateDefaultUniformData();
        Current.SetDefaultFloat3(name, value);
        return this;
    }

    public MaterialBuilder Float4(string name, Float4 value = default)
    {
        AddUniform(name, MaterialPropertyType.Float4, 16);
        Current.AllocateDefaultUniformData();
        Current.SetDefaultFloat4(name, value);
        return this;
    }

    /// An authored colour (sRGB rgba); the GPU sees it linear. White by default rather than
    /// transparent black, which is why this one cannot take `default`.
    public MaterialBuilder Color(string name) => Color(name, new Float4(1, 1, 1, 1));

    public MaterialBuilder Color(string name, Float4 value)
    {
        AddUniform(name, MaterialPropertyType.Color, 16);
        Current.AllocateDefaultUniformData();
        Current.SetDefaultFloat4(name, value);
        return this;
    }

    /// An authored colour with an intensity: sRGB rgb, a linear intensity in w, for a glow above
    /// white.
    public MaterialBuilder ColorHdr(string name, Float4 colorAndIntensity)
    {
        AddUniform(name, MaterialPropertyType.ColorHdr, 16);
        Current.AllocateDefaultUniformData();
        Current.SetDefaultFloat4(name, colorAndIntensity);
        return this;
    }

    // ---- resource properties ----

    public MaterialBuilder Texture(string name, TextureViewHandle defaultView = default)
    {
        AddResource(name, MaterialPropertyType.Texture2D);
        if (defaultView.IsValid)
        {
            Current.SetDefaultTexture(name, defaultView);
        }

        return this;
    }

    public MaterialBuilder TextureCube(string name, TextureViewHandle defaultView = default)
    {
        AddResource(name, MaterialPropertyType.TextureCube);
        if (defaultView.IsValid)
        {
            Current.SetDefaultTexture(name, defaultView);
        }

        return this;
    }

    public MaterialBuilder Sampler(string name, SamplerHandle defaultSampler = default)
    {
        AddResource(name, MaterialPropertyType.Sampler);
        if (defaultSampler.IsValid)
        {
            Current.SetDefaultSampler(name, defaultSampler);
        }

        return this;
    }

    /// Finishes and yields the material. The builder is EMPTY afterwards, so a second call is a
    /// mistake and throws rather than handing back a second reference to the first material.
    public Material Build()
    {
        Material finished = Current;
        finished.AllocateDefaultUniformData();
        m_material = null;
        return finished;
    }

    /// The material under construction.
    private Material Current =>
        m_material ?? throw new InvalidOperationException(
            "this builder's material has already been built and taken");

    /// Lays a uniform out by HLSL's cbuffer packing (ShaderProperties.PackCbufferMember, the rule
    /// a properties block's generated cbuffer follows too), so the offsets are where the shader
    /// reads: a float after a float3 shares its row, a float2 never straddles one.
    private void AddUniform(string name, MaterialPropertyType type, uint size)
    {
        Current.AddProperty(new MaterialPropertyDef
        {
            Name = name,
            Type = type,
            Binding = m_binding,
            Offset = ShaderProperties.PackCbufferMember(ref m_uniformOffset, size),
            Size = size,
        });

        m_binding++;
    }

    private void AddResource(string name, MaterialPropertyType type) =>
        Current.AddProperty(new MaterialPropertyDef
        {
            Name = name,
            Type = type,
            Binding = m_binding++,
        });
}
