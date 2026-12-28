using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Resource;
using Diligent.RHI;
using Xunit;

namespace Diligent.Materials.Resource.Tests;

/// Building an authored source into a runtime material, and the dependency edges the build
/// records on the way.
public class MaterialFactoryTests
{
    [Fact]
    public void ASourceBuildsIntoARuntimeMaterial()
    {
        using MaterialFixture fixture = new MaterialFixture("scratch_material_build");
        MaterialSource source = CustomSource("painted");
        source.BlendMode = BlendMode.Additive;
        source.DepthMode = DepthMode.ReadOnly;
        source.CullMode = CullModeConfig.None;
        source.SamplerU = (byte)AddressMode.ClampToEdge;

        Guid id = fixture.CookMaterial("painted", source);
        Proxy<Material> material = fixture.Manager.Bind<Material>(id);

        Assert.NotNull(material.Get);
        Assert.Equal(Diligent.Resource.ResourceState.Ready, material.State);
        Assert.Equal("painted", material.Get.Name);
        Assert.Equal("custom", material.Get.ShaderName);
        Assert.True(material.Get.IsValid);

        // The declared layout came through verbatim, offsets included: the shader was
        // compiled against those, so recomputing them would be a second opinion.
        Assert.Equal(3, material.Get.PropertyCount);
        Assert.True(material.Get.FindProperty("BaseColor", out MaterialPropertyDef baseColor));
        Assert.Equal(0u, baseColor.Offset);
        Assert.True(material.Get.FindProperty("AlbedoMap", out MaterialPropertyDef albedo));
        Assert.True(albedo.IsTexture);

        ReadOnlySpan<float> defaults =
            MemoryMarshal.Cast<byte, float>(material.Get.DefaultUniformData);
        Assert.Equal(0.25f, defaults[0]);
        Assert.Equal(0.75f, defaults[2]);

        // The pipeline mirrors what the source asked for.
        Assert.Equal(BlendMode.Additive, material.Get.Pipeline.BlendMode);
        Assert.Equal(DepthMode.ReadOnly, material.Get.Pipeline.DepthMode);
        Assert.Equal(CullModeConfig.None, material.Get.Pipeline.CullMode);
        Assert.Equal(VertexLayoutType.Mesh, material.Get.Pipeline.VertexLayout);
        Assert.Equal("custom", material.Get.Pipeline.ShaderName);
        Assert.Equal(AddressMode.ClampToEdge, material.Get.SamplerU);
    }

    /// Naming a cooked shader resolves through it, and the BIND is what records the
    /// material to shader edge: reloading the shader is what brings the material back.
    [Fact]
    public void ACookedShaderResolvesAndRecordsTheEdge()
    {
        using MaterialFixture fixture = new MaterialFixture("scratch_material_shader");
        Guid shaderId = fixture.CookShader("lit");

        MaterialSource source = CustomSource("uses_lit");
        source.ShaderId = shaderId;

        // Deliberately different, to prove the resource wins over the fallback.
        source.ShaderName = "ignored";

        Guid id = fixture.CookMaterial("uses_lit", source);
        Proxy<Material> material = fixture.Manager.Bind<Material>(id);

        Assert.NotNull(material.Get);
        Assert.Equal("lit", material.Get.ShaderName);
        Assert.Empty(material.Get.DepthShaderName);
        Assert.Empty(material.Get.PickShaderName);

        List<Guid> dependencies = [];
        fixture.Manager.GetDependencies(id, dependencies);
        Assert.Contains(shaderId, dependencies);
    }

    /// A material on a shader with its own depth and pick programs draws the depth like passes
    /// with them: always when the shader moves its vertices, else only when the material is
    /// masked.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMaterialTakesItsShadersDepthAndPickProgramsWhereNeeded(bool always)
    {
        using MaterialFixture fixture = new MaterialFixture(
            $"scratch_material_programs_{always}");
        Guid shaderId = fixture.CookShader("lit", true, always);

        MaterialSource opaqueSource = CustomSource("opaque");
        opaqueSource.ShaderId = shaderId;
        MaterialSource maskedSource = CustomSource("masked");
        maskedSource.ShaderId = shaderId;
        maskedSource.BlendMode = BlendMode.Masked;

        Material? opaque = fixture.Manager
            .Bind<Material>(fixture.CookMaterial("opaque", opaqueSource)).Get;
        Material? masked = fixture.Manager
            .Bind<Material>(fixture.CookMaterial("masked", maskedSource)).Get;
        Assert.NotNull(opaque);
        Assert.NotNull(masked);

        Assert.Equal("lit.depth", masked.DepthShaderName);
        Assert.Equal("lit.pick", masked.PickShaderName);
        if (always)
        {
            Assert.Equal("lit.depth", opaque.DepthShaderName);
        }
        else
        {
            Assert.Empty(opaque.DepthShaderName);
            Assert.Empty(opaque.PickShaderName);
        }
    }

    /// A Distortion material draws with a distortion surface and builds; one on another shader,
    /// or another blend on a distortion surface, would draw an offset as a colour or a colour as
    /// an offset, and is refused.
    [Fact]
    public void ADistortionMaterialAndItsShaderMustAgree()
    {
        using MaterialFixture fixture = new MaterialFixture("scratch_material_distortion");
        Guid shimmer = fixture.CookShader("shimmer", distortion: true);
        Guid lit = fixture.CookShader("lit");

        MaterialSource agreed = CustomSource("agreed");
        agreed.ShaderId = shimmer;
        agreed.BlendMode = BlendMode.Distortion;
        MaterialSource notASurface = CustomSource("not_a_surface");
        notASurface.ShaderId = lit;
        notASurface.BlendMode = BlendMode.Distortion;
        MaterialSource notABlend = CustomSource("not_a_blend");
        notABlend.ShaderId = shimmer;
        notABlend.BlendMode = BlendMode.AlphaBlend;

        Material? drawn = fixture.Manager
            .Bind<Material>(fixture.CookMaterial("agreed", agreed)).Get;
        Assert.NotNull(drawn);
        Assert.Equal(BlendMode.Distortion, drawn.Pipeline.BlendMode);
        Assert.Null(fixture.Manager
            .Bind<Material>(fixture.CookMaterial("not_a_surface", notASurface)).Get);
        Assert.Null(fixture.Manager
            .Bind<Material>(fixture.CookMaterial("not_a_blend", notABlend)).Get);
    }

    /// A shader id that resolves to nothing falls back to the name rather than failing: a
    /// material whose shader is not cooked yet still describes itself.
    [Fact]
    public void AnUnresolvableShaderIdFallsBackToTheName()
    {
        using MaterialFixture fixture = new MaterialFixture("scratch_material_noshader");

        MaterialSource source = CustomSource("orphan");
        source.ShaderId = Guid.NewGuid();
        source.ShaderName = "custom";

        Guid id = fixture.CookMaterial("orphan", source);
        Proxy<Material> material = fixture.Manager.Bind<Material>(id);

        Assert.NotNull(material.Get);
        Assert.Equal("custom", material.Get.ShaderName);
    }

    /// The stored texture slots are resolved and installed as defaults, which is what makes
    /// a cooked material self contained.
    [Fact]
    public void TheTextureSlotsAreBoundAndRecordTheirEdges()
    {
        using MaterialFixture fixture = new MaterialFixture("scratch_material_textures");
        Guid textureId = fixture.CookTexture("albedo");

        MaterialSource source = CustomSource("textured");
        source.TextureSlots.Add("AlbedoMap");
        source.TextureIds.Add(textureId);

        Guid id = fixture.CookMaterial("textured", source);
        Proxy<Material> material = fixture.Manager.Bind<Material>(id);

        Assert.NotNull(material.Get);
        int slot = material.Get.GetPropertyIndex("AlbedoMap");
        Assert.True(slot >= 0);
        Assert.True(material.Get.GetDefaultTexture(slot).IsValid);

        List<Guid> dependencies = [];
        fixture.Manager.GetDependencies(id, dependencies);
        Assert.Contains(textureId, dependencies);
    }

    /// A material holds the texture whose view it draws with, and so does a copy of it: the
    /// texture is not released while either draws with it, and is once neither does.
    ///
    /// The Beef deleted the material and then the copy, each delete releasing a share of the
    /// hold. Nothing deletes a product here, so the counterpart of a delete is dropping the last
    /// reference and letting the collector take it: the handle watches each hold weakly and
    /// stops counting one whose owner is gone.
    ///
    /// THE MIDDLE OF THE CASE IS A METHOD rather than a block, which is the one thing the shape
    /// of this test owes to the runtime. A debug build keeps a local alive to the end of its
    /// method whether or not the code still uses it, so a `copy = null` in this frame does not
    /// make the copy collectable and the case could not observe its own subject. A frame that
    /// RETURNS has no such locals, so the copy's whole life is DriveBothThenDropTheMaterial, and
    /// what comes back is a weak reference that says whether it really went.
    [Fact]
    public void AMaterialAndItsCopyHoldTheTextureTheyDrawWith()
    {
        using MaterialFixture fixture =
            new MaterialFixture("scratch_material_holds_texture");
        Guid textureId = fixture.CookTexture("albedo");
        MaterialSource source = CustomSource("textured");
        source.TextureSlots.Add("AlbedoMap");
        source.TextureIds.Add(textureId);
        Guid id = fixture.CookMaterial("textured", source);
        fixture.Manager.SetUnusedFrames(2);

        ResourceHandle? texture = fixture.Manager.FindHandle(textureId);
        WeakReference<Material> copy =
            DriveBothThenDropTheMaterial(fixture, id, textureId, out texture);
        Assert.NotNull(texture);

        // And once neither draws with it, it goes.
        Settle();
        Assert.False(copy.TryGetTarget(out _), "the copy was collected");
        Assert.Equal(0, texture.Holds);
        for (int i = 0; i < 20; i++)
        {
            fixture.Manager.CollectGarbage();
        }

        Assert.Null(texture.Product);
    }

    /// Binds the material, clones it, drops the MATERIAL and checks the copy's hold alone keeps
    /// the texture. Answers a weak reference to the copy, whose only strong reference was this
    /// frame's.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<Material> DriveBothThenDropTheMaterial(MaterialFixture fixture,
        Guid id, Guid textureId, out ResourceHandle? texture)
    {
        Proxy<Material> material = fixture.Manager.Bind<Material>(id);
        material.Retain();
        texture = fixture.Manager.FindHandle(textureId);
        Assert.NotNull(texture);
        Assert.True(texture.Holds > 0, "the material holds it");
        Assert.NotNull(material.Get);

        Material copy = material.Get.Clone();
        Assert.True(copy.GetDefaultTexture(copy.GetPropertyIndex("AlbedoMap")).IsValid,
            "the copy draws with the same view");

        for (int i = 0; i < 5; i++)
        {
            fixture.Manager.CollectGarbage();
        }

        Assert.NotNull(texture.Product);

        // The material goes; its copy still draws with the view.
        material.Forget();
        Settle();
        for (int i = 0; i < 20; i++)
        {
            fixture.Manager.CollectGarbage();
        }

        Assert.Null(fixture.Manager.FindHandle(id)?.Product);
        Assert.NotNull(texture.Product);
        Assert.True(texture.Holds > 0, "the copy holds the texture");

        return new WeakReference<Material>(copy);
    }

    /// Collects what is unreachable, so a hold whose owner has just been dropped is given back
    /// at a moment this test chooses. The Beef's delete did this by hand.
    private static void Settle()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    /// A slot that cannot be filled leaves the material usable: the system substitutes a
    /// neutral texture, so a material whose textures are not cooked yet still draws.
    [Fact]
    public void AnUnbindableSlotLeavesTheMaterialUsable()
    {
        using MaterialFixture fixture = new MaterialFixture("scratch_material_missingtex");

        MaterialSource source = CustomSource("hopeful");
        source.TextureSlots.Add("AlbedoMap");
        source.TextureIds.Add(Guid.NewGuid());

        // A slot the material's layout does not have, which is the other way this goes
        // wrong and must also not be fatal.
        source.TextureSlots.Add("NoSuchMap");
        source.TextureIds.Add(Guid.NewGuid());

        Guid id = fixture.CookMaterial("hopeful", source);
        Proxy<Material> material = fixture.Manager.Bind<Material>(id);

        Assert.NotNull(material.Get);
        Assert.False(
            material.Get.GetDefaultTexture(material.Get.GetPropertyIndex("AlbedoMap")).IsValid,
            "left unbound for the system to fill");
    }

    /// A NIL id is not a failed bind, it is a slot nobody assigned. It must not even be
    /// looked up.
    [Fact]
    public void ANilTextureIdIsSkipped()
    {
        using MaterialFixture fixture = new MaterialFixture("scratch_material_niltex");

        MaterialSource source = CustomSource("blank");
        source.TextureSlots.Add("AlbedoMap");
        source.TextureIds.Add(default);

        Guid id = fixture.CookMaterial("blank", source);
        Proxy<Material> material = fixture.Manager.Bind<Material>(id);

        Assert.NotNull(material.Get);
        List<Guid> dependencies = [];
        fixture.Manager.GetDependencies(id, dependencies);
        Assert.Empty(dependencies);
    }

    /// Something else stored under the material type name is not a material.
    [Fact]
    public void AnInstanceHoldingSomethingElseFailsToBuild()
    {
        using MaterialFixture fixture = new MaterialFixture("scratch_material_wrongtype");

        Instance? instance = fixture.Database.RootGroup.CreateInstance("stranger",
            "demo.NotAMaterial");
        Assert.NotNull(instance);
        _ = instance.WriteObject(CustomSource("stranger"));

        Proxy<Material> material = fixture.Manager.Bind<Material>(instance.Id);
        Assert.Null(material.Get);
        Assert.Equal(Diligent.Resource.ResourceState.Failed, material.State);
    }

    /// A source for a shader that is NOT the forward one, so the contract check passes and
    /// each test can state only what it is about.
    private static MaterialSource CustomSource(string name = "m")
    {
        Material material = MaterialPresets.CreateUnlit(name,
            new Float4(0.25f, 0.5f, 0.75f, 1), "custom");

        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(material, default, source);
        return source;
    }
}
