using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Render.Tests;

/// Effects: which materials select an effect's variant (an effect group whose gate is above
/// nought turns its flag on), the flag's name in the variant table, and PBR's buffer, which no
/// longer carries the wind (the block stays sixty four bytes, its former wind lanes padding).
public sealed class WindTests
{
    /// An effect's table as the shader system serves it, parsed from an effect block (the
    /// engine's own is wind.hlsli's; these tests are of the rule, not of wind's parameters).
    private static ShaderEffect WindTable()
    {
        ShaderEffectBlock block = new ShaderEffectBlock();
        ShaderProperties.ParseEffect(
            "effect Wind : WIND\n{\n    float Strength = 0 [0, 2] (gate);\n"
            + "    float Speed = 1 [0, 20];\n    float Height = 1 [0.01, 100];\n}\n", 0, block);
        Assert.True(block.IsOk);
        ShaderEffect effect = new ShaderEffect();
        block.Effect.CopyTo(effect);
        return effect;
    }

    [Fact]
    public void AMaterialTurnsAnEffectsVariantOnThroughItsGroupsGateAboveNought()
    {
        Assert.Equal(ShaderFlags.None, MeshRenderer.MaterialEffectFlags(null));

        ShaderEffect wind = WindTable();
        Material plain = MaterialPresets.CreatePbr("plain");
        plain.AddEffectGroup(wind);

        // Gate nought: off.
        Assert.Equal(ShaderFlags.None, MeshRenderer.MaterialEffectFlags(plain));

        Material card = MaterialPresets.CreatePbr("card");
        card.AddEffectGroup(wind);
        card.SetDefaultFloat("Wind.Strength", 0.2f);
        Assert.Equal(ShaderFlags.Wind, MeshRenderer.MaterialEffectFlags(card));

        // Not the gate: the variant is the gate's alone.
        card.SetDefaultFloat("Wind.Speed", 5.0f);
        card.SetDefaultFloat("Wind.Strength", 0.0f);
        Assert.Equal(ShaderFlags.None, MeshRenderer.MaterialEffectFlags(card));

        // A material without the group (built without the table, or on a shader that cannot
        // sway) never sways, and the old property name reaches nothing.
        Material unlit = MaterialPresets.CreateUnlit("unlit");
        unlit.SetDefaultFloat("WindStrength", 1.0f);
        unlit.SetDefaultFloat("Wind.Strength", 1.0f);
        Assert.Equal(ShaderFlags.None, MeshRenderer.MaterialEffectFlags(unlit));

        // The rule is the effect's flag, whatever the effect: a group whose table names another
        // flag turns that one on.
        ShaderEffect fade = new ShaderEffect();
        wind.CopyTo(fade);
        fade.Name = "Fade";
        fade.Flag = ShaderFlags.Dither;
        Material both = MaterialPresets.CreatePbr("both");
        both.AddEffectGroup(wind);
        both.AddEffectGroup(fade);
        both.SetDefaultFloat("Fade.Strength", 1.0f);
        Assert.Equal(ShaderFlags.Dither, MeshRenderer.MaterialEffectFlags(both));
    }

    [Fact]
    public void PbrsBufferHasNoWindLanesAndTheBlockStaysSixtyFourBytes()
    {
        Material pbr = MaterialPresets.CreatePbr("pbr");

        Assert.False(pbr.FindProperty("WindStrength", out _));
        Assert.False(pbr.FindProperty("WindSpeed", out _));
        Assert.False(pbr.FindProperty("WindHeight", out _));

        // The properties around the old lanes have not moved, so an existing cooked material
        // reads the same bytes it always did.
        Assert.True(pbr.FindProperty("Roughness", out MaterialPropertyDef roughness));
        Assert.Equal(20u, roughness.Offset);

        // 24 and 28 are padding.
        Assert.True(pbr.FindProperty("EmissiveColor", out MaterialPropertyDef emissive));
        Assert.Equal(32u, emissive.Offset);

        // 60 is padding.
        Assert.True(pbr.FindProperty("AlphaCutoff", out MaterialPropertyDef cutoff));
        Assert.Equal(56u, cutoff.Offset);
        Assert.Equal(64u, pbr.UniformDataSize);

        // Built without the effect's table: no group.
        Assert.Equal(0, pbr.EffectGroupCount);

        // The group's offsets are the effect's, in its own buffer.
        ShaderEffect wind = WindTable();
        pbr.AddEffectGroup(wind);
        Assert.Equal(1, pbr.EffectGroupCount);
        MaterialEffectGroup group = pbr.GetEffectGroup(0);
        Assert.Equal("Wind", group.Name);
        Assert.Equal(ShaderFlags.Wind, group.Flag);
        Assert.Equal(16u, group.UniformSize);
        Assert.Equal(0u, group.GateIndex);
        Assert.Equal("Strength", group.Properties[0].Name);

        Assert.True(group.FindProperty("Speed", out MaterialPropertyDef speed));
        Assert.Equal(4u, speed.Offset);

        Assert.True(group.FindProperty("Height", out MaterialPropertyDef height));
        Assert.Equal(8u, height.Offset);

        // The shader's buffer untouched.
        Assert.Equal(64u, pbr.UniformDataSize);

        // The flag names its define, so a stage's variants line can declare it.
        Assert.Equal(ShaderFlags.Wind, ShaderFlagNames.FlagFromName("WIND"));
    }

    /// The snapshot carries its scene's clock, and a reset clears it, so the frame's own
    /// clock stands in for a snapshot nothing stamped.
    [Fact]
    public void TheSnapshotCarriesItsScenesClockAndAResetClearsIt()
    {
        using ExtractedScene scene = new ExtractedScene();
        Assert.False(scene.HasTime);

        scene.SetTime(12.5f, 12.4f);
        Assert.True(scene.HasTime);
        Assert.Equal(12.5f, scene.TimeSeconds);
        Assert.Equal(12.4f, scene.PrevTimeSeconds);

        scene.Reset();
        Assert.False(scene.HasTime);
        Assert.Equal(0.0f, scene.TimeSeconds);
    }

    /// The depth like passes (the depth prepass, the shadow maps, the pick): the built-in
    /// programs, or a material's own when its shader has them, which then bind the material's
    /// set two they were generated for.
    [Fact]
    public void AMaterialsOwnDepthAndPickProgramsReplaceTheBuiltIns()
    {
        RenderRecordContext context = new RenderRecordContext();
        Material plain = MaterialPresets.CreatePbr("plain");
        MeshRenderer.DepthLikeChoice builtIn = MeshRenderer.DepthLikeFor(context, plain, false);
        Assert.Equal("shadow_depth", builtIn.Config.ShaderName);

        // Opaque, still: no set two.
        Assert.False(builtIn.MaterialSet);
        Assert.True(builtIn.Config.DepthOnly);

        Material waves = MaterialPresets.CreatePbr("waves");
        waves.DepthShaderName = "waves.depth";
        waves.PickShaderName = "waves.pick";
        waves.Pipeline.CullMode = CullModeConfig.None;
        MeshRenderer.DepthLikeChoice depth = MeshRenderer.DepthLikeFor(context, waves, false);
        Assert.Equal("waves.depth", depth.Config.ShaderName);
        Assert.True(depth.MaterialSet);
        Assert.True(depth.Config.ShaderFlags.HasFlag(ShaderFlags.Instanced));

        // Opaque: its vertex stage alone.
        Assert.True(depth.Config.DepthOnly);
        MeshRenderer.DepthLikeChoice pick = MeshRenderer.DepthLikeFor(context, waves, true);
        Assert.Equal("waves.pick", pick.Config.ShaderName);

        // As the material draws.
        Assert.Equal(CullModeConfig.None, pick.Config.CullMode);

        // Masked: the cut-out's fragment runs, over the material's set two.
        waves.Pipeline.BlendMode = BlendMode.Masked;
        MeshRenderer.DepthLikeChoice masked = MeshRenderer.DepthLikeFor(context, waves, false);
        Assert.False(masked.Config.DepthOnly);
        Assert.True(masked.Config.ShaderFlags.HasFlag(ShaderFlags.AlphaTest));

        // No material: the built-in.
        Assert.Equal("pick_ids", MeshRenderer.DepthLikeFor(context, null, true).Config.ShaderName);
    }

    /// The effect's block is in the material's set (b1), so the shadow and the pick of a
    /// swaying draw bind it, with the built-in programs, which read the same block the forward
    /// stage does.
    [Fact]
    public void AnActiveEffectSelectsItsVariantAndBindsTheMaterialsSet()
    {
        RenderRecordContext context = new RenderRecordContext();
        ShaderEffect wind = WindTable();
        Material card = MaterialPresets.CreatePbr("card");
        card.AddEffectGroup(wind);
        MeshRenderer.DepthLikeChoice still = MeshRenderer.DepthLikeFor(context, card, false);
        Assert.False(still.MaterialSet);
        Assert.False(still.Config.ShaderFlags.HasFlag(ShaderFlags.Wind));

        card.SetDefaultFloat("Wind.Strength", 0.3f);
        for (int pass = 0; pass < 2; pass++)
        {
            bool pick = pass == 1;
            MeshRenderer.DepthLikeChoice sway = MeshRenderer.DepthLikeFor(context, card, pick);
            Assert.True(sway.MaterialSet);
            Assert.True(sway.Config.ShaderFlags.HasFlag(ShaderFlags.Wind));
            Assert.Equal(pick ? "pick_ids" : "shadow_depth", sway.Config.ShaderName);
        }
    }

    /// A tree: bark in slot zero, a masked foliage card in slot one. The prepass and the
    /// shadows cut the foliage's holes, as the forward does: drawn with slot zero's choice, the
    /// cards would write their whole quads' depth, and the gaps would show the clear colour.
    /// Slots that draw alike stay one draw of the whole mesh; a detail chain's level keeps its
    /// ranges.
    [Fact]
    public void EachSubmeshDrawsItsDepthWithItsOwnSlotsMaterialAMaskedSlotAsACutOut()
    {
        RenderRecordContext context = new RenderRecordContext();
        Material bark = MaterialPresets.CreatePbr("bark");
        Material leaves = MaterialPresets.CreatePbr("leaves");
        leaves.Pipeline.BlendMode = BlendMode.Masked;
        Material?[] slots = [bark, leaves];
        SubMesh[] subs =
        [
            new SubMesh(0, 300, 0, PrimitiveType.Triangles),
            new SubMesh(300, 120, 1, PrimitiveType.Triangles),
        ];

        List<MeshRenderer.DepthLikeRange> ranges = [];
        for (int pass = 0; pass < 2; pass++)
        {
            bool pick = pass == 1;
            MeshRenderer.DepthLikeRanges(context, bark, slots, subs, false, pick, ranges);
            Assert.Equal(2, ranges.Count);
            Assert.Same(bark, ranges[0].Material);
            Assert.Same(leaves, ranges[1].Material);
            Assert.False(ranges[1].Whole);
            Assert.Equal(300u, ranges[1].StartIndex);
            Assert.Equal(120u, ranges[1].IndexCount);
            MeshRenderer.DepthLikeChoice cut = MeshRenderer.DepthLikeFor(context,
                ranges[1].Material, pick);
            Assert.True(cut.Config.ShaderFlags.HasFlag(ShaderFlags.AlphaTest));
            Assert.True(cut.MaterialSet);
        }

        // Two opaque slots draw alike: one draw of the whole mesh, as before.
        Material trim = MaterialPresets.CreatePbr("trim");
        Material?[] opaque = [bark, trim];
        MeshRenderer.DepthLikeRanges(context, bark, opaque, subs, false, false, ranges);
        Assert.Single(ranges);
        Assert.True(ranges[0].Whole);

        // One masked material in every slot: one whole draw with it.
        Material?[] allLeaves = [leaves, leaves];
        MeshRenderer.DepthLikeRanges(context, leaves, allLeaves, subs, false, false, ranges);
        Assert.Single(ranges);
        Assert.True(ranges[0].Whole);
        Assert.Same(leaves, ranges[0].Material);

        // No submeshes: the whole mesh with slot zero. A slot out of range draws as slot zero.
        MeshRenderer.DepthLikeRanges(context, leaves, default, default, false, false, ranges);
        Assert.Single(ranges);
        Assert.True(ranges[0].Whole);
        Assert.Same(leaves, ranges[0].Material);
        subs[1].MaterialIndex = 7;
        MeshRenderer.DepthLikeRanges(context, bark, slots, subs, false, false, ranges);

        // Both bark now: alike.
        Assert.Single(ranges);
        Assert.Same(bark, ranges[0].Material);

        // A detail chain's level keeps its ranges even when they draw alike (the buffer holds
        // every level).
        MeshRenderer.DepthLikeRanges(context, bark, opaque, subs, true, false, ranges);
        Assert.Equal(2, ranges.Count);
    }

    /// The pane's opaque item: its frame in the prepass and the shadows, never its glass (the
    /// transparent item draws that, in no depth pass). Unsplit, both draw alike as one.
    [Fact]
    public void AnItemOfAMeshSplitByCategoryDrawsItsOwnCategorysRangesAlone()
    {
        RenderRecordContext context = new RenderRecordContext();
        Material frame = MaterialPresets.CreatePbr("frame");
        Material glass = MaterialPresets.CreatePbr("glass");
        glass.Pipeline.BlendMode = BlendMode.AlphaBlend;
        Assert.Equal(RenderCategories.Opaque, RenderCategories.CategoryForMaterial(frame));
        Assert.Equal(RenderCategories.Transparent, RenderCategories.CategoryForMaterial(glass));

        // Fading: out of the prepass.
        Assert.Equal(RenderCategories.Masked, RenderCategories.MeshSlotCategory(frame, 0.5f));
        Assert.Equal(RenderCategories.Transparent,
            RenderCategories.MeshSlotCategory(glass, 0.5f));

        Material?[] slots = [frame, glass];
        SubMesh[] subs =
        [
            new SubMesh(0, 60, 0, PrimitiveType.Triangles),
            new SubMesh(60, 12, 1, PrimitiveType.Triangles),
        ];

        MeshRenderData item = new MeshRenderData
        {
            Material = frame,
            SubmeshMaterials = slots,
            Category = RenderCategories.Opaque,
            CategorySlots = true,
        };

        List<MeshRenderer.DepthLikeRange> ranges = [];
        MeshRenderer.DepthLikeRanges(context, frame, slots, subs, false, false, ranges, item);
        Assert.Single(ranges);
        Assert.Same(frame, ranges[0].Material);

        // The frame's indices, not the whole mesh's.
        Assert.False(ranges[0].Whole);
        Assert.Equal(60u, ranges[0].IndexCount);

        // Not split: the plain program for both, so one whole draw.
        item.CategorySlots = false;
        MeshRenderer.DepthLikeRanges(context, frame, slots, subs, false, false, ranges, item);
        Assert.Single(ranges);
        Assert.True(ranges[0].Whole);
    }

    /// The pane's transparent item: its glass blends with the transparent pass's one colour
    /// target, never with the frame's opaque five (the frame is slot zero, the item's
    /// material). Unsplit, a slot of another pass keeps the mesh's pipeline, as before.
    [Fact]
    public void AnItemOfAMeshSplitByCategoryDrawsItsSlotsWithTheirOwnPipelines()
    {
        RenderRecordContext context = new RenderRecordContext();
        Material frame = MaterialPresets.CreatePbr("frame");
        Material glass = MaterialPresets.CreatePbr("glass");
        glass.Pipeline.BlendMode = BlendMode.AlphaBlend;
        MeshRenderData item = new MeshRenderData
        {
            Material = frame,
            Category = RenderCategories.Transparent,
            CategorySlots = true,
        };

        PipelineConfig meshConfig = MeshRenderer.ConfigFor(item, frame, context);

        // Every mesh draws instanced, a lone one as an instanced draw of one.
        Assert.True(meshConfig.Instanced);
        Assert.True(meshConfig.ShaderFlags.HasFlag(ShaderFlags.Instanced));
        Assert.Equal(5u, meshConfig.ColorTargetCount);
        PipelineConfig own = MeshRenderer.SlotConfigFor(item, meshConfig, glass, context);
        Assert.Equal(BlendMode.AlphaBlend, own.BlendMode);
        Assert.Equal(1u, own.ColorTargetCount);

        item.CategorySlots = false;
        PipelineConfig kept = MeshRenderer.SlotConfigFor(item, meshConfig, glass, context);
        Assert.Equal(5u, kept.ColorTargetCount);
    }

    /// A shadow pass of a forest is bound by the triangles it pushes: the built in shadow and
    /// prepass program reads each vertex from a static mesh's depth stream (position + uv, 20
    /// bytes) instead of the full 52 byte vertex.
    [Fact]
    public void TheBuiltInDepthPassesReadAStaticMeshsSlimDepthStream()
    {
        RenderRecordContext context = new RenderRecordContext();
        Material leaves = MaterialPresets.CreatePbr("leaves");

        // A cut-out: it reads the uv too.
        leaves.Pipeline.BlendMode = BlendMode.Masked;
        foreach (bool masked in (bool[])[false, true])
        {
            Material? material = masked ? leaves : null;
            PipelineConfig shadow = MeshRenderer.DepthLikeFor(context, material, false).Config;
            Assert.True(MeshRenderer.ChooseDepthLikeStream(ref shadow, false, true, false));
            Assert.Equal(VertexLayoutType.DepthStream, shadow.VertexLayout);
            Assert.True(shadow.ShaderFlags.HasFlag(ShaderFlags.DepthStream));
            Assert.Equal(GpuMesh.DepthStreamStride, VertexLayouts.Stride(shadow.VertexLayout));
        }

        // A skinned mesh deforms from its full vertex and its skinning stream.
        PipelineConfig skinned = MeshRenderer.DepthLikeFor(context, null, false).Config;
        Assert.False(MeshRenderer.ChooseDepthLikeStream(ref skinned, true, true, false));
        Assert.Equal(VertexLayoutType.SkinnedMesh, skinned.VertexLayout);
        Assert.False(skinned.ShaderFlags.HasFlag(ShaderFlags.DepthStream));

        // The pick, a material's own depth program (a surface shader reads the normal and
        // tangent), and a mesh with no depth stream all take the full vertex.
        PipelineConfig pick = MeshRenderer.DepthLikeFor(context, null, true).Config;
        Assert.False(MeshRenderer.ChooseDepthLikeStream(ref pick, false, true, true));
        Assert.Equal(VertexLayoutType.Mesh, pick.VertexLayout);
        Material waves = MaterialPresets.CreatePbr("waves");
        waves.DepthShaderName = "waves.depth";
        PipelineConfig own = MeshRenderer.DepthLikeFor(context, waves, false).Config;
        Assert.False(MeshRenderer.ChooseDepthLikeStream(ref own, false, true, false));
        Assert.Equal(VertexLayoutType.Mesh, own.VertexLayout);
        PipelineConfig none = MeshRenderer.DepthLikeFor(context, null, false).Config;
        Assert.False(MeshRenderer.ChooseDepthLikeStream(ref none, false, false, false));
        Assert.Equal(VertexLayoutType.Mesh, none.VertexLayout);
    }

    /// The forward cuts out where albedo alpha times base colour alpha falls below
    /// AlphaCutoff; the built in shadow and pick programs read the albedo alone, against the
    /// threshold pushed for them, so a caster's shadow has the holes its draw has.
    [Fact]
    public void ACutOutsShadowAndPickTestItsAlbedoAtTheMaterialsOwnThreshold()
    {
        Material leaves = MaterialPresets.CreatePbr("leaves");
        leaves.Pipeline.BlendMode = BlendMode.Masked;
        MaterialInstance plain = new MaterialInstance(leaves);

        // The default cutoff.
        Assert.True(System.Math.Abs(MeshRenderer.CutoutThreshold(plain) - 0.5f) < 0.0001f);

        // Not the 0.5 the shadow assumed.
        MaterialInstance forest = new MaterialInstance(leaves);
        forest.SetFloat("AlphaCutoff", 0.45f);
        Assert.True(System.Math.Abs(MeshRenderer.CutoutThreshold(forest) - 0.45f) < 0.0001f);

        // Half the albedo's alpha survives.
        MaterialInstance faded = new MaterialInstance(leaves);
        faded.SetFloat("AlphaCutoff", 0.4f);
        faded.SetColor("BaseColor", new Float4(1, 1, 1, 0.5f));
        Assert.True(System.Math.Abs(MeshRenderer.CutoutThreshold(faded) - 0.8f) < 0.0001f);

        // Nothing passes, as in the forward.
        MaterialInstance clear = new MaterialInstance(leaves);
        clear.SetColor("BaseColor", new Float4(1, 1, 1, 0));
        Assert.True(MeshRenderer.CutoutThreshold(clear) > 1.0f);

        // A material with no such properties (a custom shader's own block) keeps the default.
        Material bare = new MaterialBuilder("bare").Float("Glow", 1.0f).Build();
        MaterialInstance custom = new MaterialInstance(bare);
        Assert.True(System.Math.Abs(MeshRenderer.CutoutThreshold(custom) - 0.5f) < 0.0001f);
    }
}
