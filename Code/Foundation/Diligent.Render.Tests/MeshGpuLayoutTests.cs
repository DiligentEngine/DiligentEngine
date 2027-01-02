namespace Diligent.Render.Tests;

using System.Runtime.CompilerServices;
using Xunit;

/// The mesh shaders' layout contract.
///
/// Each of these mirrors a block the shader declares. A field reordered or resized on one
/// side and not the other reads the wrong bytes and shows up as geometry in the wrong place,
/// which is a long way from the cause. These pin the sizes so the drift is caught here.
///
/// The Beef read a field's place with `offsetof`. C# has no such operator, so the offset is
/// measured from the struct's own storage, as Diligent.Core.Tests' Layout helper does: that is
/// the MANAGED layout, which is the one a copy to the GPU writes.
public sealed class MeshGpuLayoutTests
{
    [Fact]
    public void TheInstanceElementIsWhatTheShaderDeclares() =>
        Assert.Equal(144, Unsafe.SizeOf<MeshInstanceData>());

    [Fact]
    public void TheShadowViewBlockCarriesTheWindAndFadeLanes()
    {
        Assert.Equal(96, Unsafe.SizeOf<MeshShadowViewData>());

        // cbuffer PickView in pick_ids.vs.
        Assert.Equal(96, Unsafe.SizeOf<MeshPickViewData>());

        // cbuffer InstanceSet in instance_fade.hlsli.
        Assert.Equal(32, Unsafe.SizeOf<MeshInstanceSetData>());
    }

    /// The per instance entry is one uint4, which is what the shaders' StructuredBuffer&lt;uint4&gt;
    /// DrawOffsets reads, in either pass's layout: the forward and depth's
    /// (instance, bone base, last frame's bone base, the fade's bits) and the pick's (instance,
    /// bone base, generation, index plus one), one ring's stride for both.
    [Fact]
    public void TheOffsetsAttributeIsFourWordsInEitherLayout()
    {
        Assert.Equal(16, Unsafe.SizeOf<MeshDrawOffsets>());
        MeshDrawOffsets offsets = new MeshDrawOffsets();
        Assert.Equal(0, OffsetOf(ref offsets, ref offsets.InstanceIndex));
        Assert.Equal(4, OffsetOf(ref offsets, ref offsets.BoneBase));
        Assert.Equal(8, OffsetOf(ref offsets, ref offsets.PrevBoneBase));
        Assert.Equal(12, OffsetOf(ref offsets, ref offsets.Fade));

        Assert.Equal(16, Unsafe.SizeOf<MeshPickDrawOffsets>());
        MeshPickDrawOffsets pick = new MeshPickDrawOffsets();
        Assert.Equal(0, OffsetOf(ref pick, ref pick.InstanceIndex));
        Assert.Equal(4, OffsetOf(ref pick, ref pick.BoneBase));
        Assert.Equal(8, OffsetOf(ref pick, ref pick.PickGeneration));
        Assert.Equal(12, OffsetOf(ref pick, ref pick.PickIndex));
    }

    /// Every block has to sit on a sixteen byte boundary, since that is what a constant
    /// buffer's own packing rules assume throughout.
    [Fact]
    public void EveryBlockIsSixteenByteAligned()
    {
        Assert.Equal(0, Unsafe.SizeOf<MeshViewData>() % 16);
        Assert.Equal(0, Unsafe.SizeOf<MeshInstanceData>() % 16);
        Assert.Equal(0, Unsafe.SizeOf<MeshShadowViewData>() % 16);
        Assert.Equal(0, Unsafe.SizeOf<MeshPickViewData>() % 16);
        Assert.Equal(0, Unsafe.SizeOf<MeshDrawOffsets>() % 16);
    }

    /// The view block is handed out of a ring whose slot is a fixed size, so it must fit.
    [Fact]
    public void TheViewBlockFitsItsRingSlot()
    {
        Assert.Equal(656, Unsafe.SizeOf<MeshViewData>()); // view.hlsli's View
        Assert.True(Unsafe.SizeOf<MeshViewData>() <= 1024);
    }

    /// The mirrors the passes push or upload, each the size its shader's block is
    /// (the shader block integration check reads them member by member).
    [Fact]
    public void EachPassMirrorIsItsBlocksSize()
    {
        Assert.Equal(GpuLight.SizeInBytes, Unsafe.SizeOf<GpuLight>());
        Assert.Equal(GpuLocalShadow.SizeInBytes, Unsafe.SizeOf<GpuLocalShadow>());
        Assert.Equal(96, Unsafe.SizeOf<TonemapPush>()); // twenty floats and the fade
        Assert.Equal(40, Unsafe.SizeOf<FxaaPush>());
        Assert.Equal(32, Unsafe.SizeOf<ExposurePush>());
        Assert.Equal(64, Unsafe.SizeOf<DebugGeomPush>());
        Assert.Equal(16, Unsafe.SizeOf<DebugScreenPush>());
        Assert.Equal(128, Unsafe.SizeOf<GpuSpriteView>());
    }

    /// A shadow or pick view block is handed out at a dynamic offset, whose alignment is the slot
    /// size.
    [Fact]
    public void AViewBlockFitsItsDynamicSlot()
    {
        Assert.True(Unsafe.SizeOf<MeshShadowViewData>() <= 256);
        Assert.True(Unsafe.SizeOf<MeshPickViewData>() <= 256);
    }

    /// The probe record is four vectors of four, which the probe system's own buffer stride
    /// and the shading's declaration both assume.
    [Fact]
    public void TheProbeRecordIsFourVectors() => Assert.Equal(64, Unsafe.SizeOf<GpuProbe>());

    /// The push blocks stay within the portable limit, which is the smallest any backend
    /// guarantees.
    [Fact]
    public void ThePushBlocksStayWithinThePortableLimit()
    {
        Assert.True(Unsafe.SizeOf<SsgiPush>() <= 128);
        Assert.True(Unsafe.SizeOf<SsgiDownPush>() <= 128);
        Assert.True(Unsafe.SizeOf<SsgiBlurPush>() <= 128);
        Assert.True(Unsafe.SizeOf<SsgiResolvePush>() <= 128);

        // HLSL starts the resolve's float4 block on a 16 byte boundary; the C# side must too.
        SsgiResolvePush resolve = new SsgiResolvePush();
        Assert.Equal(64, OffsetOf(ref resolve, ref resolve.ViewToWorld));

        Assert.True(Unsafe.SizeOf<SsrPush>() <= 128);
        Assert.True(Unsafe.SizeOf<SsrResolvePush>() <= 128);
        Assert.True(Unsafe.SizeOf<DebugBlitPush>() <= 128);
        Assert.True(Unsafe.SizeOf<IblPush>() <= 128);
        Assert.True(Unsafe.SizeOf<ProbePrefilterPush>() <= 128);
    }

    /// The decal's constants are read as a uniform block rather than a push, being far too
    /// large for one, so only their alignment matters here.
    [Fact]
    public void TheDecalBlockIsSixMatricesAndVectors() =>
        Assert.Equal(240, Unsafe.SizeOf<DecalUniforms>());

    /// A sprite's instance record is nine vectors of four, which the vertex layout's nine
    /// attributes step over, each field at the offset sprite_common.hlsli reads it from.
    [Fact]
    public void TheSpriteInstanceIsNineVectors()
    {
        Assert.Equal(144, Unsafe.SizeOf<SpriteInstance>());
        SpriteInstance instance = new SpriteInstance();
        Assert.Equal(0, OffsetOf(ref instance, ref instance.Position));
        Assert.Equal(12, OffsetOf(ref instance, ref instance.Width));
        Assert.Equal(16, OffsetOf(ref instance, ref instance.Height));
        Assert.Equal(20, OffsetOf(ref instance, ref instance.Orientation));
        Assert.Equal(24, OffsetOf(ref instance, ref instance.Offset));
        Assert.Equal(32, OffsetOf(ref instance, ref instance.Tint));
        Assert.Equal(48, OffsetOf(ref instance, ref instance.UvRect));
        Assert.Equal(64, OffsetOf(ref instance, ref instance.AxisRight));
        Assert.Equal(80, OffsetOf(ref instance, ref instance.AxisUp));
        Assert.Equal(96, OffsetOf(ref instance, ref instance.UvRotated));
        Assert.Equal(100, OffsetOf(ref instance, ref instance.Roll));
        Assert.Equal(112, OffsetOf(ref instance, ref instance.DistortionShape));
        Assert.Equal(116, OffsetOf(ref instance, ref instance.DistortionStrength));
        Assert.Equal(120, OffsetOf(ref instance, ref instance.DistortionScroll));
        Assert.Equal(128, OffsetOf(ref instance, ref instance.DistortionRadius));
        Assert.Equal(132, OffsetOf(ref instance, ref instance.DistortionWidth));
    }

    /// Where a field sits inside its own struct, which is what the Beef's `offsetof` read.
    private static int OffsetOf<T, TField>(ref T value, ref TField field)
        where T : struct =>
        (int)Unsafe.ByteOffset(
            ref Unsafe.As<T, byte>(ref value),
            ref Unsafe.As<TField, byte>(ref field));
}
