using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Shaders;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Integration.ShaderBlocks;

/// One member as the mirror lays it out, under the shader's name for it.
internal readonly record struct FieldRow(string Name, int Offset);

/// Every engine shader block against its C# mirror, member by member. The engine's shaders are
/// cooked to SPIR-V as the engine cook does (CookEngineShaders), and each block's members are read
/// from what DXC compiled: its OpMemberName and OpMemberDecorate Offset, the offsets Vulkan uses
/// and the WGSL translation starts from. A field added, moved or renamed on one side only fails
/// here, which a size check alone does not catch (two fields swapped, a value moved into padding
/// of the same size). It needs no GPU.
///
/// THE OFFSETS ARE ASKED OF THE RUNTIME, where the Beef wrote `offsetof` at compile time: C# has
/// no such operator, and `Marshal.OffsetOf` over a `nameof`ed field is the same question, with the
/// field name still checked by the compiler.
public class ShaderBlockLayoutTests
{
    /// The engine's shaders and the official plugins' cooked once to SPIR-V, as the engine cook
    /// does; null without DXC.
    private static CookedShaderPack? CookCorpus(ShaderCompiler compiler)
    {
        string dataRoot = DataRoot.FindDataRoot();
        if (dataRoot.Length == 0)
        {
            return null;
        }

        // The official plugins' shaders, in their packages beside the data root, with the engine's.
        string plugins = System.IO.Path.Join(System.IO.Path.GetDirectoryName(dataRoot),
            "Code", "Plugins");
        List<string> pluginFolders = [];
        _ = Diligent.Core.IO.FileSystem.ListDirectory(plugins, (name, isDirectory) =>
        {
            if (!isDirectory)
            {
                return;
            }

            string folder = System.IO.Path.Join(plugins, name.ToString(), "Data/Engine/Shaders");
            if (Diligent.Core.IO.FileSystem.DirectoryExists(folder))
            {
                pluginFolders.Add(folder);
            }
        });
        pluginFolders.Sort(StringComparer.Ordinal);

        CookedShaderFormat[] formats = [CookedShaderFormat.SpirV];
        ShaderCookOptions options = new ShaderCookOptions
        {
            ShaderDirectory = CorePath.Join(dataRoot, "Engine/Shaders"),
            PluginShaderDirectories = [.. pluginFolders],
            ScratchDirectory = CorePath.Join(System.IO.Path.GetTempPath(),
                "diligent_shader_blocks"),
            Formats = formats,
            ValidateWgsl = false,
        };

        CookedShaderPack pack = new CookedShaderPack();
        ShaderCookReport report = new ShaderCookReport();
        ShaderPackCooker.CookEngineShaders(compiler, options, pack, report);
        Assert.True(report.Success, string.Join('\n', report.Errors));
        return pack;
    }

    /// A compiler, or null where this machine has no DXC runtime.
    private static ShaderCompiler? MakeCompiler()
    {
        ShaderCompiler compiler = new ShaderCompiler();
        if (compiler.Initialize().IsError)
        {
            compiler.Dispose();
            return null;
        }

        return compiler;
    }

    /// One row: the shader's name for the member, and the mirror's byte offset for `field`.
    private static FieldRow Row<T>(string shown, string field, int extra = 0) =>
        new FieldRow(shown, (int)Marshal.OffsetOf<T>(field) + extra);

    private static FieldRow[] GpuLightRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<GpuLight>(shown, field, extra);

        return
        [
            R("positionWS", nameof(GpuLight.PositionWS)),
            R("range", nameof(GpuLight.Range)),
            R("color", nameof(GpuLight.Color)),
            R("intensity", nameof(GpuLight.Intensity)),
            R("directionWS", nameof(GpuLight.DirectionWS)),
            R("type", nameof(GpuLight.Type)),
            R("innerCos", nameof(GpuLight.InnerCos)),
            R("outerCos", nameof(GpuLight.OuterCos)),
            R("shadowIndex", nameof(GpuLight.ShadowIndex)),
            R("shadowStrength", nameof(GpuLight.ShadowStrength)),
        ];
    }

    private static FieldRow[] GpuLocalShadowRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<GpuLocalShadow>(shown, field, extra);

        return
        [
            R("viewProj", nameof(GpuLocalShadow.ViewProjection)),
            R("atlasScaleBias", nameof(GpuLocalShadow.AtlasScaleBias)),
            R("depthBias", nameof(GpuLocalShadow.DepthBias)),
            R("atlasSelect", nameof(GpuLocalShadow.AtlasSelect)),
            R("normalBiasPerDistance", nameof(GpuLocalShadow.NormalBiasPerDistance)),
            R("_localPad", nameof(GpuLocalShadow.Pad2)),
        ];
    }

    private static FieldRow[] GpuProbeRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<GpuProbe>(shown, field, extra);

        return
        [
            R("center", nameof(GpuProbe.Center)),
            R("intensity", nameof(GpuProbe.Intensity)),
            R("boxMin", nameof(GpuProbe.BoxMin)),
            R("blendDistance", nameof(GpuProbe.BlendDistance)),
            R("boxMax", nameof(GpuProbe.BoxMax)),
            R("slice", nameof(GpuProbe.Slice)),
            R("mipCount", nameof(GpuProbe.MipCount)),
            R("priority", nameof(GpuProbe.Priority)),
            R("parallax", nameof(GpuProbe.Parallax)),
            R("_probeRecordPad", nameof(GpuProbe.Pad)),
        ];
    }

    private static FieldRow[] DecalUniformsRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<DecalUniforms>(shown, field, extra);

        return
        [
            R("World", nameof(DecalUniforms.World)),
            R("InvWorld", nameof(DecalUniforms.InvWorld)),
            R("InvViewProj", nameof(DecalUniforms.InvViewProj)),
            R("Color", nameof(DecalUniforms.Color)),
            R("InvTargetSize", nameof(DecalUniforms.InvTargetSize)),
            R("FadeStartCos", nameof(DecalUniforms.FadeStartCos)),
            R("FadeEndCos", nameof(DecalUniforms.FadeEndCos)),
            R("YFlip", nameof(DecalUniforms.YFlip)),
            R("_decalPad0", nameof(DecalUniforms.Pad0)),
            R("_decalPad1", nameof(DecalUniforms.Pad1)),
            R("_decalPad2", nameof(DecalUniforms.Pad2)),
        ];
    }

    private static FieldRow[] ViewRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<MeshViewData>(shown, field, extra);

        return
        [
            R("ViewProj", nameof(MeshViewData.ViewProj)),
            R("View", nameof(MeshViewData.View)),
            R("CascadeViewProj", nameof(MeshViewData.CascadeViewProj)),
            R("CameraPos", nameof(MeshViewData.CameraPos)),
            R("LightCount", nameof(MeshViewData.LightCount)),
            R("LightOffset", nameof(MeshViewData.LightOffset)),
            R("ClusterVpX", nameof(MeshViewData.ClusterViewportX)),
            R("ClusterVpY", nameof(MeshViewData.ClusterViewportY)),
            R("IBLMaxLod", nameof(MeshViewData.IblMaxLod)),
            R("ClusterGridX", nameof(MeshViewData.ClusterGridX)),
            R("ClusterGridY", nameof(MeshViewData.ClusterGridY)),
            R("ClusterSliceCount", nameof(MeshViewData.ClusterSliceCount)),
            R("ClusterTileSize", nameof(MeshViewData.ClusterTileSize)),
            R("ClusterNear", nameof(MeshViewData.ClusterNear)),
            R("ClusterFar", nameof(MeshViewData.ClusterFar)),
            R("ClusterLogScale", nameof(MeshViewData.ClusterLogScale)),
            R("ClusterLogBias", nameof(MeshViewData.ClusterLogBias)),
            R("Ambient", nameof(MeshViewData.Ambient)),
            R("ShadowCascadeCount", nameof(MeshViewData.ShadowCascadeCount)),
            R("CascadeSplitFar", nameof(MeshViewData.CascadeSplitFar)),
            R("CascadeTexelSize", nameof(MeshViewData.CascadeTexelSize)),
            R("ShadowNormalBias", nameof(MeshViewData.ShadowNormalBias)),
            R("ShadowDepthBias", nameof(MeshViewData.ShadowDepthBias)),
            R("CascadeLayerBase", nameof(MeshViewData.CascadeLayerBase)),
            R("LocalShadowBase", nameof(MeshViewData.LocalShadowBase)),
            R("PrevViewProj", nameof(MeshViewData.PrevViewProj)),
            R("Jitter", nameof(MeshViewData.Jitter)),
            R("PrevJitter", nameof(MeshViewData.PrevJitter)),
            R("ProbeBase", nameof(MeshViewData.ProbeBase)),
            R("ProbeCount", nameof(MeshViewData.ProbeCount)),
            R("_probePad0", nameof(MeshViewData.ProbePad0)),
            R("_probePad1", nameof(MeshViewData.ProbePad1)),
            R("ShadowFarFade", nameof(MeshViewData.ShadowFarFade)),
            R("ShadowUvYSign", nameof(MeshViewData.ShadowUvYSign)),
            R("_shadowPad0", nameof(MeshViewData.ShadowPad0)),
            R("_shadowPad1", nameof(MeshViewData.ShadowPad1)),
            R("DebugMode", nameof(MeshViewData.DebugMode)),
            R("_debugPad0", nameof(MeshViewData.DebugPad0)),
            R("_debugPad1", nameof(MeshViewData.DebugPad1)),
            R("_debugPad2", nameof(MeshViewData.DebugPad2)),
            R("IblDiffuse", nameof(MeshViewData.IblDiffuse)),
            R("IblSpecular", nameof(MeshViewData.IblSpecular)),
            R("SceneTime", nameof(MeshViewData.SceneTime)),
            R("PrevSceneTime", nameof(MeshViewData.PrevSceneTime)),
        ];
    }

    private static FieldRow[] InstanceRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<MeshInstanceData>(shown, field, extra);

        return
        [
            R("World", nameof(MeshInstanceData.World)),
            R("PrevWorld", nameof(MeshInstanceData.PrevWorld)),
            R("Tint", nameof(MeshInstanceData.Tint)),
        ];
    }

    private static FieldRow[] ShadowViewRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<MeshShadowViewData>(shown, field, extra);

        return
        [
            R("LightViewProj", nameof(MeshShadowViewData.LightViewProj)),
            R("ShadowCamera", nameof(MeshShadowViewData.Camera)),
            R("ShadowFadeFromCamera", nameof(MeshShadowViewData.FadeFromCamera)),
            R("SceneTime", nameof(MeshShadowViewData.SceneTime)),
            R("_shadowPad0", nameof(MeshShadowViewData.Pad0)),
            R("_shadowPad1", nameof(MeshShadowViewData.Pad1)),
            R("_shadowPad2", nameof(MeshShadowViewData.Pad2)),
        ];
    }

    private static FieldRow[] PickViewRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<MeshPickViewData>(shown, field, extra);

        return
        [
            R("ViewProj", nameof(MeshPickViewData.ViewProj)),
            R("SceneTime", nameof(MeshPickViewData.SceneTime)),
            R("_pickPad0", nameof(MeshPickViewData.Pad0)),
            R("_pickPad1", nameof(MeshPickViewData.Pad1)),
            R("_pickPad2", nameof(MeshPickViewData.Pad2)),
            R("PickCamera", nameof(MeshPickViewData.Camera)),
            R("_pickPad3", nameof(MeshPickViewData.Pad3)),
        ];
    }

    private static FieldRow[] InstanceSetRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<MeshInstanceSetData>(shown, field, extra);

        return
        [
            R("FadeStart", nameof(MeshInstanceSetData.FadeStart)),
            R("FadeEnd", nameof(MeshInstanceSetData.FadeEnd)),
            R("InstanceCount", nameof(MeshInstanceSetData.InstanceCount)),
            R("SetMaterialRow", nameof(MeshInstanceSetData.MaterialRow)),
            R("SetPickIndex", nameof(MeshInstanceSetData.PickIndex)),
            R("SetPickGeneration", nameof(MeshInstanceSetData.PickGeneration)),
            R("_setPad1", nameof(MeshInstanceSetData.Pad1)),
            R("_setPad2", nameof(MeshInstanceSetData.Pad2)),
        ];
    }

    private static FieldRow[] SkyRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<SkyUniform>(shown, field, extra);

        return
        [
            R("InvViewProj", nameof(SkyUniform.InvViewProj)),
            R("PrevViewProj", nameof(SkyUniform.PrevViewProj)),
            R("CameraPos", nameof(SkyUniform.CameraPos)),
            R("BackgroundIntensity", nameof(SkyUniform.BackgroundIntensity)),
            R("SunDirection", nameof(SkyUniform.SunDirection)),
            R("SunAngularSizeDegrees", nameof(SkyUniform.SunAngularSizeDegrees)),
            R("SunColor", nameof(SkyUniform.SunColor)),
            R("SunIntensity", nameof(SkyUniform.SunIntensity)),
            R("Jitter", nameof(SkyUniform.Jitter)),
            R("PrevJitter", nameof(SkyUniform.PrevJitter)),
            R("SceneYSign", nameof(SkyUniform.SceneYSign)),
            R("_skyPad0", nameof(SkyUniform.Pad0)),
            R("_skyPad1", nameof(SkyUniform.Pad1)),
            R("_skyPad2", nameof(SkyUniform.Pad2)),
        ];
    }

    private static FieldRow[] IblPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<IblPush>(shown, field, extra);

        return
        [
            R("FaceIndex", nameof(IblPush.FaceIndex)),
            R("Mode", nameof(IblPush.Mode)),
            R("Roughness", nameof(IblPush.Roughness)),
            R("SkyIntensity", nameof(IblPush.SkyIntensity)),
            R("SunDirection", nameof(IblPush.SunDirection)),
            R("SunAngularSize", nameof(IblPush.SunAngularSize)),
            R("Horizon", nameof(IblPush.Horizon)),
            R("SunIntensity", nameof(IblPush.SunIntensity)),
            R("Zenith", nameof(IblPush.Zenith)),
            R("SkyRotation", nameof(IblPush.SkyRotation)),
            R("Ground", nameof(IblPush.Ground)),
            R("Turbidity", nameof(IblPush.Turbidity)),
        ];
    }

    private static FieldRow[] PrefilterPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<ProbePrefilterPush>(shown, field, extra);

        return
        [
            R("FaceIndex", nameof(ProbePrefilterPush.FaceIndex)),
            R("Roughness", nameof(ProbePrefilterPush.Roughness)),
            R("Pad", nameof(ProbePrefilterPush.Pad0)),
        ];
    }

    private static FieldRow[] ClusterBuildParamsRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<ClusterBuildParams>(shown, field, extra);

        return
        [
            R("GridX", nameof(ClusterBuildParams.GridX)),
            R("GridY", nameof(ClusterBuildParams.GridY)),
            R("SliceCount", nameof(ClusterBuildParams.SliceCount)),
            R("TileSize", nameof(ClusterBuildParams.TileSize)),
            R("Near", nameof(ClusterBuildParams.NearZ)),
            R("Far", nameof(ClusterBuildParams.FarZ)),
            R("LogScale", nameof(ClusterBuildParams.LogScale)),
            R("LogBias", nameof(ClusterBuildParams.LogBias)),
            R("LightCount", nameof(ClusterBuildParams.LightCount)),
            R("LightOffset", nameof(ClusterBuildParams.LightOffset)),
            R("Orthographic", nameof(ClusterBuildParams.Orthographic)),
            R("SlotsPerCluster", nameof(ClusterBuildParams.SlotsPerCluster)),
            R("ViewMatrix", nameof(ClusterBuildParams.ViewMatrix)),
            R("InvProjection", nameof(ClusterBuildParams.InverseProjection)),
        ];
    }

    private static FieldRow[] GtaoPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<GtaoPush>(shown, field, extra);

        return
        [
            R("InvProj", nameof(GtaoPush.InvProj)),
            R("TexelSize", nameof(GtaoPush.TexelSize)),
            R("Radius", nameof(GtaoPush.Radius)),
            R("Intensity", nameof(GtaoPush.Intensity)),
            R("ProjScaleY", nameof(GtaoPush.ProjScaleY)),
            R("FrameMod", nameof(GtaoPush.FrameMod)),
            R("DebugMode", nameof(GtaoPush.DebugMode)),
            R("Orthographic", nameof(GtaoPush.Orthographic)),
            R("Slices", nameof(GtaoPush.Slices)),
            R("Steps", nameof(GtaoPush.Steps)),
            R("VpMin", nameof(GtaoPush.VpMin)),
            R("VpSize", nameof(GtaoPush.VpSize)),
        ];
    }

    private static FieldRow[] SsaoPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<SsaoPush>(shown, field, extra);

        return
        [
            R("InvProj", nameof(SsaoPush.InvProj)),
            R("TexelSize", nameof(SsaoPush.TexelSize)),
            R("Jitter", nameof(SsaoPush.Jitter)),
            R("VpMin", nameof(SsaoPush.VpMin)),
            R("VpSize", nameof(SsaoPush.VpSize)),
            R("ProjXX", nameof(SsaoPush.ProjXX)),
            R("ProjYY", nameof(SsaoPush.ProjYY)),
            R("Radius", nameof(SsaoPush.Radius)),
            R("Intensity", nameof(SsaoPush.Intensity)),
            R("Bias", nameof(SsaoPush.Bias)),
            R("SampleCount", nameof(SsaoPush.SampleCount)),
            R("DebugMode", nameof(SsaoPush.DebugMode)),
            R("Orthographic", nameof(SsaoPush.Orthographic)),
        ];
    }

    private static FieldRow[] AoBlurPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<AoBlurPush>(shown, field, extra);

        return
        [
            R("Dir", nameof(AoBlurPush.Direction)),
            R("TexelSize", nameof(AoBlurPush.TexelSize)),
            R("VpMin", nameof(AoBlurPush.VpMin)),
            R("VpSize", nameof(AoBlurPush.VpSize)),
            R("DepthSigma", nameof(AoBlurPush.DepthSigma)),
            R("_pad0", nameof(AoBlurPush.Pad0)),
            R("_pad1", nameof(AoBlurPush.Pad1)),
            R("_pad2", nameof(AoBlurPush.Pad2)),
        ];
    }

    private static FieldRow[] AoApplyPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<AoApplyPush>(shown, field, extra);

        return
        [
            R("Strength", nameof(AoApplyPush.Strength)),
            R("FlipAoY", nameof(AoApplyPush.FlipAoY)),
            R("_pad1", nameof(AoApplyPush.Pad1)),
            R("_pad2", nameof(AoApplyPush.Pad2)),
        ];
    }

    private static FieldRow[] DistortionApplyPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<DistortionApplyPush>(shown, field, extra);

        return
        [
            R("ViewportMin", nameof(DistortionApplyPush.ViewportMin)),
            R("ViewportMax", nameof(DistortionApplyPush.ViewportMax)),
        ];
    }

    private static FieldRow[] BloomPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<BloomPush>(shown, field, extra);

        return
        [
            R("SrcTexel", nameof(BloomPush.SrcTexel)),
            R("Threshold", nameof(BloomPush.Threshold)),
            R("Knee", nameof(BloomPush.Knee)),
            R("FirstPass", nameof(BloomPush.FirstPass)),
            R("_pad0", nameof(BloomPush.Pad0)),
            R("_pad1", nameof(BloomPush.Pad1)),
            R("_pad2", nameof(BloomPush.Pad2)),
        ];
    }

    private static FieldRow[] TaaPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<TaaPush>(shown, field, extra);

        return
        [
            R("TexelSize", nameof(TaaPush.TexelSize)),
            R("BlendFactor", nameof(TaaPush.BlendFactor)),
            R("HistoryValid", nameof(TaaPush.HistoryValid)),
            R("VarianceGamma", nameof(TaaPush.VarianceGamma)),
            R("MotionScale", nameof(TaaPush.MotionScale)),
            R("NearPlane", nameof(TaaPush.NearPlane)),
            R("FarPlane", nameof(TaaPush.FarPlane)),
            R("Orthographic", nameof(TaaPush.Orthographic)),
            R("_pad0", nameof(TaaPush.Pad0)),
            R("VpMin", nameof(TaaPush.VpMin)),
            R("VpSize", nameof(TaaPush.VpSize)),
            R("_pad1", nameof(TaaPush.Pad1)),
            R("_pad2", nameof(TaaPush.Pad2)),
        ];
    }

    private static FieldRow[] CutoutPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<GpuCutoutPush>(shown, field, extra);

        return
        [
            R("AlphaThreshold", nameof(GpuCutoutPush.AlphaThreshold)),
            R("_cutoutPad0", nameof(GpuCutoutPush.Pad0)),
            R("_cutoutPad1", nameof(GpuCutoutPush.Pad1)),
            R("_cutoutPad2", nameof(GpuCutoutPush.Pad2)),
        ];
    }

    private static FieldRow[] SsgiPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<SsgiPush>(shown, field, extra);

        return
        [
            R("InvProj", nameof(SsgiPush.InvProj)),
            R("VpMin", nameof(SsgiPush.VpMin)),
            R("VpSize", nameof(SsgiPush.VpSize)),
            R("Jitter", nameof(SsgiPush.Jitter)),
            R("ProjXX", nameof(SsgiPush.ProjXX)),
            R("ProjYY", nameof(SsgiPush.ProjYY)),
            R("Thickness", nameof(SsgiPush.Thickness)),
            R("Radius", nameof(SsgiPush.Radius)),
            R("MaxSteps", nameof(SsgiPush.MaxSteps)),
            R("RayCount", nameof(SsgiPush.RayCount)),
            R("YSign", nameof(SsgiPush.YSign)),
            R("FrameIndex", nameof(SsgiPush.FrameIndex)),
            R("MaxRadiance", nameof(SsgiPush.MaxRadiance)),
            R("_pad0", nameof(SsgiPush.Pad0)),
        ];
    }

    private static FieldRow[] SsgiDownPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<SsgiDownPush>(shown, field, extra);

        return
        [
            R("SrcTexelSize", nameof(SsgiDownPush.SrcTexelSize)),
            R("_pad0", nameof(SsgiDownPush.Pad0)),
        ];
    }

    private static FieldRow[] SsgiBlurPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<SsgiBlurPush>(shown, field, extra);

        return
        [
            R("TexelSize", nameof(SsgiBlurPush.TexelSize)),
            R("DepthSigma", nameof(SsgiBlurPush.DepthSigma)),
            R("Step", nameof(SsgiBlurPush.Step)),
            R("InvProj", nameof(SsgiBlurPush.InvProj)),
            R("VpMin", nameof(SsgiBlurPush.VpMin)),
            R("VpSize", nameof(SsgiBlurPush.VpSize)),
            R("YSign", nameof(SsgiBlurPush.YSign)),
            R("_pad1", nameof(SsgiBlurPush.Pad1)),
        ];
    }

    private static FieldRow[] SsgiResolvePushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<SsgiResolvePush>(shown, field, extra);

        return
        [
            R("VpMin", nameof(SsgiResolvePush.VpMin)),
            R("VpSize", nameof(SsgiResolvePush.VpSize)),
            R("TexelSize", nameof(SsgiResolvePush.TexelSize)),
            R("BlendFactor", nameof(SsgiResolvePush.BlendFactor)),
            R("HistoryValid", nameof(SsgiResolvePush.HistoryValid)),
            R("VarianceGamma", nameof(SsgiResolvePush.VarianceGamma)),
            R("MotionScale", nameof(SsgiResolvePush.MotionScale)),
            R("TemporalOn", nameof(SsgiResolvePush.TemporalOn)),
            R("Debug", nameof(SsgiResolvePush.Debug)),
            R("OutputAccum", nameof(SsgiResolvePush.OutputAccum)),
            R("Intensity", nameof(SsgiResolvePush.Intensity)),
            R("_pad0", nameof(SsgiResolvePush.Pad0)),
            R("_pad1", nameof(SsgiResolvePush.Pad1)),
            R("ViewToWorld0", nameof(SsgiResolvePush.ViewToWorld)),
            R("ViewToWorld1", nameof(SsgiResolvePush.ViewToWorld), 16),
            R("ViewToWorld2", nameof(SsgiResolvePush.ViewToWorld), 32),
            R("SkyAmbient", nameof(SsgiResolvePush.SkyAmbient)),
            R("ShSkyDimmer", nameof(SsgiResolvePush.ShSkyDimmer)),
        ];
    }

    private static FieldRow[] SsrPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<SsrPush>(shown, field, extra);

        return
        [
            R("InvProj", nameof(SsrPush.InvProj)),
            R("VpMin", nameof(SsrPush.VpMin)),
            R("VpSize", nameof(SsrPush.VpSize)),
            R("Jitter", nameof(SsrPush.Jitter)),
            R("ProjXX", nameof(SsrPush.ProjXX)),
            R("ProjYY", nameof(SsrPush.ProjYY)),
            R("Thickness", nameof(SsrPush.Thickness)),
            R("Intensity", nameof(SsrPush.Intensity)),
            R("EdgeFade", nameof(SsrPush.EdgeFade)),
            R("RoughnessCutoff", nameof(SsrPush.RoughCutoff)),
            R("MaxSteps", nameof(SsrPush.MaxSteps)),
            R("YSign", nameof(SsrPush.YSign)),
            R("Debug", nameof(SsrPush.Debug)),
            R("Glossy", nameof(SsrPush.Glossy)),
        ];
    }

    private static FieldRow[] SsrResolvePushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<SsrResolvePush>(shown, field, extra);

        return
        [
            R("VpMin", nameof(SsrResolvePush.VpMin)),
            R("VpSize", nameof(SsrResolvePush.VpSize)),
            R("TexelSize", nameof(SsrResolvePush.TexelSize)),
            R("BlendFactor", nameof(SsrResolvePush.BlendFactor)),
            R("HistoryValid", nameof(SsrResolvePush.HistoryValid)),
            R("VarianceGamma", nameof(SsrResolvePush.VarianceGamma)),
            R("MotionScale", nameof(SsrResolvePush.MotionScale)),
            R("TemporalOn", nameof(SsrResolvePush.TemporalOn)),
            R("Debug", nameof(SsrResolvePush.Debug)),
            R("GhostReject", nameof(SsrResolvePush.GhostReject)),
        ];
    }

    private static FieldRow[] TonemapPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<TonemapPush>(shown, field, extra);

        return
        [
            R("Exposure", nameof(TonemapPush.Exposure)),
            R("BloomIntensity", nameof(TonemapPush.BloomIntensity)),
            R("UvScale", nameof(TonemapPush.UvScale)),
            R("UvOffset", nameof(TonemapPush.UvOffset)),
            R("AoStrength", nameof(TonemapPush.AoStrength)),
            R("DebugShowAo", nameof(TonemapPush.DebugShowAo)),
            R("Operator", nameof(TonemapPush.Operator)),
            R("FlipSceneY", nameof(TonemapPush.FlipSceneY)),
            R("AutoExposure", nameof(TonemapPush.AutoExposure)),
            R("AutoKey", nameof(TonemapPush.AutoKey)),
            R("AutoMin", nameof(TonemapPush.AutoMin)),
            R("AutoMax", nameof(TonemapPush.AutoMax)),
            R("GradeIntensity", nameof(TonemapPush.GradeIntensity)),
            R("LutSize", nameof(TonemapPush.LutSize)),
            R("EncodeOutput", nameof(TonemapPush.EncodeOutput)),
            R("Rotation", nameof(TonemapPush.Rotation)),
            R("_tonemapPad0", nameof(TonemapPush.Pad0)),
            R("_tonemapPad1", nameof(TonemapPush.Pad1)),
            R("Fade", nameof(TonemapPush.Fade)),
        ];
    }

    private static FieldRow[] FxaaPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<FxaaPush>(shown, field, extra);

        return
        [
            R("TexelSize", nameof(FxaaPush.TexelSize)),
            R("UvScale", nameof(FxaaPush.UvScale)),
            R("UvOffset", nameof(FxaaPush.UvOffset)),
            R("SubpixelQuality", nameof(FxaaPush.SubpixelQuality)),
            R("EdgeThreshold", nameof(FxaaPush.EdgeThreshold)),
            R("EdgeThresholdMin", nameof(FxaaPush.EdgeThresholdMin)),
            R("LinearInput", nameof(FxaaPush.LinearInput)),
        ];
    }

    private static FieldRow[] ExposurePushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<ExposurePush>(shown, field, extra);

        return
        [
            R("UvScale", nameof(ExposurePush.UvScale)),
            R("UvOffset", nameof(ExposurePush.UvOffset)),
            R("DtSpeed", nameof(ExposurePush.DtSpeed)),
            R("HistoryValid", nameof(ExposurePush.HistoryValid)),
            R("Pad0", nameof(ExposurePush.Pad0)),
            R("Pad1", nameof(ExposurePush.Pad1)),
        ];
    }

    private static FieldRow[] DebugBlitPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<DebugBlitPush>(shown, field, extra);

        return
        [
            R("UvScale", nameof(DebugBlitPush.UvScaleX)),
            R("UvOffset", nameof(DebugBlitPush.UvOffsetX)),
            R("SourceSize", nameof(DebugBlitPush.SourceWidth)),
            R("RangeMin", nameof(DebugBlitPush.RangeMin)),
            R("RangeMax", nameof(DebugBlitPush.RangeMax)),
            R("NearZ", nameof(DebugBlitPush.NearZ)),
            R("FarZ", nameof(DebugBlitPush.FarZ)),
            R("Mode", nameof(DebugBlitPush.Mode)),
            R("_pad", nameof(DebugBlitPush.Pad)),
        ];
    }

    private static FieldRow[] DebugGeomPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<DebugGeomPush>(shown, field, extra);

        return
        [
            R("ViewProj", nameof(DebugGeomPush.ViewProj)),
        ];
    }

    private static FieldRow[] DebugGridPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<GridPush>(shown, field, extra);

        return
        [
            R("ViewProj", nameof(GridPush.ViewProj)),
            R("OriginExtent", nameof(GridPush.OriginExtent)),
            R("AxisUSpacing", nameof(GridPush.AxisUSpacing)),
            R("AxisVBlend", nameof(GridPush.AxisVBlend)),
            R("CameraFade", nameof(GridPush.CameraFade)),
        ];
    }

    private static FieldRow[] DebugScreenPushRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<DebugScreenPush>(shown, field, extra);

        return
        [
            R("InvSize", nameof(DebugScreenPush.InvSize)),
            R("_pad", nameof(DebugScreenPush.Pad)),
        ];
    }

    private static FieldRow[] SpriteViewRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<GpuSpriteView>(shown, field, extra);

        return
        [
            R("ViewProj", nameof(GpuSpriteView.ViewProj)),
            R("View", nameof(GpuSpriteView.View)),
        ];
    }

    private static FieldRow[] ParticleViewRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<Particles.GpuParticleView>(shown, field, extra);

        return
        [
            R("ViewProj", nameof(Particles.GpuParticleView.ViewProj)),
            R("View", nameof(Particles.GpuParticleView.View)),
            R("ProjZScale", nameof(Particles.GpuParticleView.ProjZScale)),
            R("ProjZOffset", nameof(Particles.GpuParticleView.ProjZOffset)),
            R("ProjWScale", nameof(Particles.GpuParticleView.ProjWScale)),
            R("_particleViewPad0", nameof(Particles.GpuParticleView.Pad0)),
        ];
    }

    private static FieldRow[] TerrainViewRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<Terrain.GpuTerrainView>(shown, field, extra);

        return
        [
            R("ChunkToWorld", nameof(Terrain.GpuTerrainView.ChunkToWorld)),
            R("ViewProj", nameof(Terrain.GpuTerrainView.ViewProj)),
            R("View", nameof(Terrain.GpuTerrainView.View)),
            R("PrevViewProj", nameof(Terrain.GpuTerrainView.PrevViewProj)),
            R("CascadeViewProj", nameof(Terrain.GpuTerrainView.CascadeViewProj)),
            R("LightDir", nameof(Terrain.GpuTerrainView.LightDir)),
            R("_terrainViewPad0", nameof(Terrain.GpuTerrainView.Pad0)),
            R("CameraPos", nameof(Terrain.GpuTerrainView.CameraPos)),
            R("_terrainViewPad1", nameof(Terrain.GpuTerrainView.Pad1)),
            R("Jitter", nameof(Terrain.GpuTerrainView.Jitter)),
            R("PrevJitter", nameof(Terrain.GpuTerrainView.PrevJitter)),
            R("CascadeSplitFar", nameof(Terrain.GpuTerrainView.CascadeSplitFar)),
            R("CascadeTexelSize", nameof(Terrain.GpuTerrainView.CascadeTexelSize)),
            R("CascadeCount", nameof(Terrain.GpuTerrainView.CascadeCount)),
            R("CascadeLayerBase", nameof(Terrain.GpuTerrainView.CascadeLayerBase)),
            R("ShadowNormalBias", nameof(Terrain.GpuTerrainView.ShadowNormalBias)),
            R("ShadowDepthBias", nameof(Terrain.GpuTerrainView.ShadowDepthBias)),
            R("ShadowFarFade", nameof(Terrain.GpuTerrainView.ShadowFarFade)),
            R("ShadowUvYSign", nameof(Terrain.GpuTerrainView.ShadowUvYSign)),
            R("HeightBlendContrast", nameof(Terrain.GpuTerrainView.HeightBlendContrast)),
            R("HeightMapsBound", nameof(Terrain.GpuTerrainView.HeightMapsBound)),
            R("PaletteCount", nameof(Terrain.GpuTerrainView.PaletteCount)),
            R("WeightsBound", nameof(Terrain.GpuTerrainView.WeightsBound)),
            R("BaseTileScale", nameof(Terrain.GpuTerrainView.BaseTileScale)),
            R("BaseBound", nameof(Terrain.GpuTerrainView.BaseBound)),
            R("MaskMapsBound", nameof(Terrain.GpuTerrainView.MaskMapsBound)),
            R("_terrainViewPad2", nameof(Terrain.GpuTerrainView.Pad2)),
            R("_terrainViewPad3", nameof(Terrain.GpuTerrainView.Pad3)),
            R("_terrainViewPad4", nameof(Terrain.GpuTerrainView.Pad4)),
            R("ShadowStrength", nameof(Terrain.GpuTerrainView.ShadowStrength)),
            R("_terrainViewPad5", nameof(Terrain.GpuTerrainView.Pad5)),
            R("_terrainViewPad6", nameof(Terrain.GpuTerrainView.Pad6)),
            R("_terrainViewPad7", nameof(Terrain.GpuTerrainView.Pad7)),
        ];
    }

    private static FieldRow[] TerrainPickViewRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<Terrain.GpuTerrainPickView>(shown, field, extra);

        return
        [
            R("ChunkToWorld", nameof(Terrain.GpuTerrainPickView.ChunkToWorld)),
            R("ViewProj", nameof(Terrain.GpuTerrainPickView.ViewProj)),
            R("PickIndex", nameof(Terrain.GpuTerrainPickView.PickIndex)),
            R("PickGeneration", nameof(Terrain.GpuTerrainPickView.PickGeneration)),
            R("_pickViewPad0", nameof(Terrain.GpuTerrainPickView.Pad0)),
            R("_pickViewPad1", nameof(Terrain.GpuTerrainPickView.Pad1)),
        ];
    }

    private static FieldRow[] TerrainChunkRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<Terrain.GpuTerrainChunk>(shown, field, extra);

        return
        [
            R("OriginXZ", nameof(Terrain.GpuTerrainChunk.OriginXZ)),
            R("SizeXZ", nameof(Terrain.GpuTerrainChunk.SizeXZ)),
            R("TexelBase", nameof(Terrain.GpuTerrainChunk.TexelBase)),
            R("TexelSpan", nameof(Terrain.GpuTerrainChunk.TexelSpan)),
            R("HeightRange", nameof(Terrain.GpuTerrainChunk.HeightRange)),
            R("GridSize", nameof(Terrain.GpuTerrainChunk.GridSize)),
            R("SkirtDepth", nameof(Terrain.GpuTerrainChunk.SkirtDepth)),
            R("_terrainChunkPad0", nameof(Terrain.GpuTerrainChunk.Pad0)),
        ];
    }

    private static FieldRow[] VGUniformsRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<Diligent.VG.Renderer.VGUniforms>(shown, field, extra);

        return
        [
            R("Projection", nameof(Diligent.VG.Renderer.VGUniforms.Projection)),
            R("DistanceFieldPixelRange",
                nameof(Diligent.VG.Renderer.VGUniforms.DistanceFieldPixelRange)),
            R("DistanceFieldAtlasWidth",
                nameof(Diligent.VG.Renderer.VGUniforms.DistanceFieldAtlasWidth)),
            R("DistanceFieldAtlasHeight",
                nameof(Diligent.VG.Renderer.VGUniforms.DistanceFieldAtlasHeight)),
            R("BlendSpace", nameof(Diligent.VG.Renderer.VGUniforms.BlendSpace)),
        ];
    }

    private static FieldRow[] VGBlurRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<Diligent.VG.Renderer.VGBlurUniforms>(shown, field, extra);

        return
        [
            R("Step", nameof(Diligent.VG.Renderer.VGBlurUniforms.Step)),
            R("Region", nameof(Diligent.VG.Renderer.VGBlurUniforms.Region)),
            R("Sigma", nameof(Diligent.VG.Renderer.VGBlurUniforms.Sigma)),
            R("Radius", nameof(Diligent.VG.Renderer.VGBlurUniforms.Radius)),
            R("Unused", nameof(Diligent.VG.Renderer.VGBlurUniforms.Unused)),
        ];
    }

    private static FieldRow[] VGColorRows()
    {
        static FieldRow R(string shown, string field, int extra = 0) =>
            Row<Diligent.VG.Renderer.VGColorUniforms>(shown, field, extra);

        return
        [
            R("Red", nameof(Diligent.VG.Renderer.VGColorUniforms.Red)),
            R("Green", nameof(Diligent.VG.Renderer.VGColorUniforms.Green)),
            R("Blue", nameof(Diligent.VG.Renderer.VGColorUniforms.Blue)),
            R("BlendSpace", nameof(Diligent.VG.Renderer.VGColorUniforms.BlendSpace)),
            R("Pad", nameof(Diligent.VG.Renderer.VGColorUniforms.Pad)),
            R("Unused", nameof(Diligent.VG.Renderer.VGColorUniforms.Unused)),
        ];
    }

    [Fact]
    public void EveryEngineBlockMatchesItsMirrorMemberByMember()
    {
        using ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
            return;
        }

        CookedShaderPack? pack = CookCorpus(compiler);
        Assert.NotNull(pack);

        void Check(string shader, ShaderStage stage, ShaderFlags flags, string spirvName,
            ReadOnlySpan<FieldRow> fields)
        {
            string at = $"{shader} {stage} {flags} {spirvName}";
            Assert.True(pack.Find(shader, stage, flags, CookedShaderFormat.SpirV)
                .TryGetValue(out ReadOnlyMemory<byte> blob), $"{at}: not in the pack");
            SpirvBlocks module = new SpirvBlocks(blob.Span);
            List<SpirvMember>? members = module.Find(spirvName);
            Assert.True(members != null, $"{at}: no such block");
            Assert.True(members!.Count == fields.Length,
                $"{at}: {members.Count} members in the shader, {fields.Length} in the mirror");
            for (int i = 0; i < System.Math.Min(fields.Length, members.Count); i++)
            {
                FieldRow field = fields[i];
                SpirvMember member = members[i];
                Assert.True(member.Name == field.Name,
                    $"{at}: member {i} is {member.Name} in the shader, {field.Name} in the "
                    + "mirror");
                Assert.True(member.HasOffset, $"{at}: {member.Name} has no offset");
                Assert.True(member.Offset == (uint)field.Offset,
                    $"{at}: {field.Name} at {member.Offset} in the shader, {field.Offset} in "
                    + "the mirror");
            }
        }

        FieldRow[] view = ViewRows();
        FieldRow[] instance = InstanceRows();
        FieldRow[] instanceSet = InstanceSetRows();
        FieldRow[] cutout = CutoutPushRows();
        FieldRow[] light = GpuLightRows();
        FieldRow[] ibl = IblPushRows();
        FieldRow[] bloom = BloomPushRows();
        FieldRow[] sky = SkyRows();
        FieldRow[] terrainView = TerrainViewRows();
        FieldRow[] terrainChunk = TerrainChunkRows();
        FieldRow[] particleView = ParticleViewRows();

        Check("forward", ShaderStage.Fragment, ShaderFlags.None, "type.View", view);
        Check("forward", ShaderStage.Vertex, ShaderFlags.Instanced, "InstanceData", instance);
        Check("shadow_depth", ShaderStage.Vertex, ShaderFlags.Instanced, "InstanceData",
            instance);
        Check("shadow_depth", ShaderStage.Vertex, ShaderFlags.None, "type.ShadowView",
            ShadowViewRows());
        Check("pick_ids", ShaderStage.Vertex, ShaderFlags.Instanced, "InstanceData", instance);
        Check("pick_ids", ShaderStage.Vertex, ShaderFlags.None, "type.PickView", PickViewRows());
        Check("shadow_depth", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.CutoutPush", cutout);
        Check("pick_ids", ShaderStage.Fragment, ShaderFlags.AlphaTest,
            "type.ConstantBuffer.CutoutPush", cutout);
        Check("forward", ShaderStage.Vertex, ShaderFlags.Instanced, "type.InstanceSet",
            instanceSet);
        Check("shadow_depth", ShaderStage.Vertex, ShaderFlags.Instanced, "type.InstanceSet",
            instanceSet);
        Check("pick_ids", ShaderStage.Vertex, ShaderFlags.Instanced, "type.InstanceSet",
            instanceSet);
        Check("forward", ShaderStage.Fragment, ShaderFlags.None, "GpuLight", light);
        Check("cluster_build", ShaderStage.Compute, ShaderFlags.None, "GpuLight", light);
        Check("forward", ShaderStage.Fragment, ShaderFlags.None, "GpuLocalShadow",
            GpuLocalShadowRows());
        Check("forward", ShaderStage.Fragment, ShaderFlags.None, "GpuProbe", GpuProbeRows());
        Check("decal", ShaderStage.Fragment, ShaderFlags.None, "type.DecalUniforms",
            DecalUniformsRows());
        Check("phong", ShaderStage.Fragment, ShaderFlags.None, "type.View", view);
        Check("unlit", ShaderStage.Fragment, ShaderFlags.GBuffer, "type.View", view);
        Check("sky", ShaderStage.Vertex, ShaderFlags.None, "type.Sky", sky);
        Check("sky", ShaderStage.Fragment, ShaderFlags.None, "type.Sky", sky);
        Check("ibl_procenv", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.IblPush", ibl);
        Check("ibl_downsample", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.IblPush", ibl);
        Check("ibl_prefilter", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.IblPush", ibl);
        Check("probe_prefilter_ps", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.Push", PrefilterPushRows());
        Check("cluster_build", ShaderStage.Compute, ShaderFlags.None, "type.ClusterBuildParams",
            ClusterBuildParamsRows());
        Check("ao_gtao", ShaderStage.Fragment, ShaderFlags.None, "type.ConstantBuffer.GtaoPush",
            GtaoPushRows());
        Check("ao_ssao", ShaderStage.Fragment, ShaderFlags.None, "type.ConstantBuffer.SsaoPush",
            SsaoPushRows());
        Check("ao_blur", ShaderStage.Fragment, ShaderFlags.None, "type.ConstantBuffer.BlurPush",
            AoBlurPushRows());
        Check("ao_apply", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.ApplyPush", AoApplyPushRows());
        Check("distortion_apply", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.DistortionApplyPush", DistortionApplyPushRows());
        Check("bloom_ds", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.BloomPush", bloom);
        Check("bloom_us", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.BloomPush", bloom);
        Check("taa", ShaderStage.Fragment, ShaderFlags.None, "type.ConstantBuffer.TaaPush",
            TaaPushRows());
        Check("ssgi", ShaderStage.Fragment, ShaderFlags.None, "type.ConstantBuffer.SsgiPush",
            SsgiPushRows());
        Check("ssgi_down", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.SsgiDownPush", SsgiDownPushRows());
        Check("ssgi_blur", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.SsgiBlurPush", SsgiBlurPushRows());
        Check("ssgi_resolve", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.SsgiResolvePush", SsgiResolvePushRows());
        Check("ssr", ShaderStage.Fragment, ShaderFlags.None, "type.ConstantBuffer.SsrPush",
            SsrPushRows());
        Check("ssr_resolve", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.SsrResolvePush", SsrResolvePushRows());
        Check("tonemap", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.TonemapPush", TonemapPushRows());
        Check("fxaa", ShaderStage.Fragment, ShaderFlags.None, "type.ConstantBuffer.FxaaPush",
            FxaaPushRows());
        Check("exposure_measure", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.ExposurePush", ExposurePushRows());
        Check("debug_blit", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.DebugBlitPush", DebugBlitPushRows());
        Check("debug_geom", ShaderStage.Vertex, ShaderFlags.None,
            "type.ConstantBuffer.GeomPush", DebugGeomPushRows());
        Check("debug_grid", ShaderStage.Vertex, ShaderFlags.None,
            "type.ConstantBuffer.GridPush", DebugGridPushRows());
        Check("debug_grid", ShaderStage.Fragment, ShaderFlags.None,
            "type.ConstantBuffer.GridPush", DebugGridPushRows());
        Check("debug_screen", ShaderStage.Vertex, ShaderFlags.None,
            "type.ConstantBuffer.ScreenPush", DebugScreenPushRows());
        Check("sprite", ShaderStage.Vertex, ShaderFlags.None, "type.SpriteView",
            SpriteViewRows());
        Check("particle", ShaderStage.Vertex, ShaderFlags.None, "type.ParticleView",
            particleView);
        Check("particle", ShaderStage.Fragment, ShaderFlags.None, "type.ParticleView",
            particleView);
        Check("particletrail", ShaderStage.Vertex, ShaderFlags.None, "type.ParticleView",
            particleView);

        // Multiply's own pixel shader, the shading shared with the others through particle_ps.hlsli.
        Check("particle_multiply", ShaderStage.Fragment, ShaderFlags.None, "type.ParticleView",
            particleView);
        Assert.True(pack.Find("particletrail_multiply", ShaderStage.Fragment, ShaderFlags.None,
            CookedShaderFormat.SpirV).IsOk, "the multiply trail's pixel shader cooks");

        // The premultiplied pixel shaders, and every colour pixel shader drawn after the tone map
        // in its encoded variant, for a camera that blends encoded.
        Check("particle_premultiplied", ShaderStage.Fragment, ShaderFlags.None,
            "type.ParticleView", particleView);
        Check("particle", ShaderStage.Fragment, ShaderFlags.EncodedOutput, "type.ParticleView",
            particleView);
        foreach (string encoded in new[] { "sprite", "particle_multiply", "particle_premultiplied",
            "particletrail", "particletrail_multiply", "particletrail_premultiplied" })
        {
            Assert.True(pack.Find(encoded, ShaderStage.Fragment, ShaderFlags.EncodedOutput,
                CookedShaderFormat.SpirV).IsOk, $"{encoded} cooks its encoded variant");
        }

        // The distorting billboard and ribbon, which read the view through their own stages.
        Check("particle_distortion", ShaderStage.Vertex, ShaderFlags.None, "type.ParticleView",
            particleView);
        Check("particle_distortion", ShaderStage.Fragment, ShaderFlags.None, "type.ParticleView",
            particleView);
        Check("particletrail_distortion", ShaderStage.Vertex, ShaderFlags.None,
            "type.ParticleView", particleView);
        Assert.True(pack.Find("particletrail_distortion", ShaderStage.Fragment, ShaderFlags.None,
            CookedShaderFormat.SpirV).IsOk, "the distorting trail's pixel shader cooks");
        Check("sprite_distortion", ShaderStage.Vertex, ShaderFlags.None, "type.SpriteView",
            SpriteViewRows());
        Check("terrain", ShaderStage.Fragment, ShaderFlags.None, "type.TerrainView",
            terrainView);

        // The vertex stages declare a PREFIX of the same table: four members, and the depth
        // stage's two.
        Check("terrain", ShaderStage.Vertex, ShaderFlags.None, "type.TerrainView",
            terrainView.AsSpan(0, 4));
        Check("terrain_depth", ShaderStage.Vertex, ShaderFlags.None, "type.TerrainView",
            terrainView.AsSpan(0, 2));
        Check("terrain_pick", ShaderStage.Vertex, ShaderFlags.None, "type.TerrainPickView",
            TerrainPickViewRows());
        Check("terrain", ShaderStage.Vertex, ShaderFlags.None, "type.TerrainChunk",
            terrainChunk);
        Check("terrain_depth", ShaderStage.Vertex, ShaderFlags.None, "type.TerrainChunk",
            terrainChunk);
        Check("terrain_pick", ShaderStage.Vertex, ShaderFlags.None, "type.TerrainChunk",
            terrainChunk);
        Check("vg", ShaderStage.Vertex, ShaderFlags.None, "type.VGUniforms", VGUniformsRows());
        Check("vg_blur", ShaderStage.Fragment, ShaderFlags.None, "type.VGBlur", VGBlurRows());
        Check("vg_color", ShaderStage.Fragment, ShaderFlags.None, "type.VGColor", VGColorRows());
    }

    /// A built-in material's cbuffer Material has no mirror struct: MaterialBuilder lays its
    /// uniforms out by HLSL packing (CreatePbr, CreatePhong, CreateUnlit). Each shader member
    /// must be a uniform property of the same name at the same offset, and each uniform property
    /// a shader member.
    [Fact]
    public void TheBuiltInMaterialsBuffersMatchTheirMaterialBuilderLayouts()
    {
        using ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
            return;
        }

        CookedShaderPack? pack = CookCorpus(compiler);
        Assert.NotNull(pack);

        void Check(string shader, ShaderStage stage, ShaderFlags flags, Material material)
        {
            string at = $"{shader} {stage} {flags}";
            Assert.True(pack.Find(shader, stage, flags, CookedShaderFormat.SpirV)
                .TryGetValue(out ReadOnlyMemory<byte> blob), $"{at}: not in the pack");
            SpirvBlocks module = new SpirvBlocks(blob.Span);
            List<SpirvMember>? members = module.Find("type.Material");
            Assert.True(members != null, $"{at}: no Material block");
            int uniforms = 0;
            foreach (MaterialPropertyDef property in material.Properties)
            {
                if (property.IsUniform)
                {
                    uniforms++;
                }
            }

            // Padding is padding: a member named `_...` holds a place (PBR's former wind lanes)
            // and is no property.
            int named = 0;
            foreach (SpirvMember member in members!)
            {
                if (!member.Name.StartsWith('_'))
                {
                    named++;
                }
            }

            Assert.True(named == uniforms,
                $"{at}: {named} members in the shader, {uniforms} uniforms in the material");
            foreach (SpirvMember member in members)
            {
                if (member.Name.StartsWith('_'))
                {
                    continue;
                }

                Assert.True(material.FindProperty(member.Name,
                    out MaterialPropertyDef property), $"{at}: {member.Name} is no property");
                Assert.True(property.IsUniform, $"{at}: {member.Name} is not a uniform");
                Assert.True(member.HasOffset && (property.Offset == member.Offset),
                    $"{at}: {member.Name} at {member.Offset} in the shader, {property.Offset} "
                    + "in the material");
            }
        }

        // The vertex stages declare no material buffer: the wind reads its own block (the next
        // test).
        Check("forward", ShaderStage.Fragment, ShaderFlags.None,
            MaterialPresets.CreatePbr("pbr"));
        Check("phong", ShaderStage.Fragment, ShaderFlags.None,
            MaterialPresets.CreatePhong("phong"));
        Check("unlit", ShaderStage.Fragment, ShaderFlags.None,
            MaterialPresets.CreateUnlit("unlit"));
    }

    /// The effect block in wind.hlsli is the one declaration of the wind's parameters: the cook
    /// records its table in the pack, and the material system fills the buffer by that table's
    /// offsets. Every stage that sways must read the same layout.
    [Fact]
    public void EveryWindVertexStagesWindBlockMatchesTheEffectsTable()
    {
        using ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
            return;
        }

        CookedShaderPack? pack = CookCorpus(compiler);
        Assert.NotNull(pack);

        ShaderEffect? wind = pack.Effects.ForFlag(ShaderFlags.Wind);
        Assert.NotNull(wind);
        Assert.Equal("Wind", wind.Name);
        Assert.NotNull(wind.Gate);
        Assert.Equal("Strength", wind.Gate!.Name);

        string spirvName = "type.ConstantBuffer." + ShaderProperties.EffectStructName(wind.Name);
        foreach (string shader in (string[])["forward", "phong", "unlit", "shadow_depth",
            "pick_ids"])
        {
            Assert.True(pack.Find(shader, ShaderStage.Vertex, ShaderFlags.Wind,
                    CookedShaderFormat.SpirV).TryGetValue(out ReadOnlyMemory<byte> blob),
                $"{shader}: its WIND vertex variant is not in the pack");
            SpirvBlocks module = new SpirvBlocks(blob.Span);
            List<SpirvMember>? members = module.Find(spirvName);
            Assert.True(members != null, $"{shader}: no {spirvName}");
            Assert.True(members!.Count == wind.Properties.Count,
                $"{shader}: {members.Count} members, {wind.Properties.Count} in the table");
            for (int i = 0; i < System.Math.Min(members.Count, wind.Properties.Count); i++)
            {
                SpirvMember member = members[i];
                ShaderProperty property = wind.Properties[i];
                Assert.True(member.Name == property.Name,
                    $"{shader}: member {i} is {member.Name}, the table's {property.Name}");
                Assert.True(member.HasOffset && (member.Offset == property.Offset),
                    $"{shader}: {member.Name} at {member.Offset}, the table's "
                    + $"{property.Offset}");
            }

            // Not the material's buffer: no vertex stage declares one for the wind any more.
            Assert.True(module.Find("type.Material") == null,
                $"{shader}: a Material block in its vertex stage");
        }

        // What each built-in's vertex stage declares, as the mirror table states it (the effects
        // a material on it may carry where no shader system is at hand): its `// variants` line,
        // as the cook read it.
        foreach (BuiltinShadingInfo builtin in MaterialPresets.BuiltinShadings)
        {
            Assert.True(
                pack.DeclaredMask(builtin.ShaderName, ShaderStage.Vertex)
                    == builtin.VertexVariants,
                $"{builtin.ShaderName}: the pack declares "
                + $"{pack.DeclaredMask(builtin.ShaderName, ShaderStage.Vertex)}, the table "
                + $"{builtin.VertexVariants}");
        }
    }

    /// The engine renderers' mirrors, each its block's size (the render library's own are checked
    /// in Diligent.Render.Tests).
    [Fact]
    public unsafe void TheEngineRenderersMirrorsAreTheirBlocksSizes()
    {
        Assert.Equal(144, sizeof(Particles.GpuParticleView));

        // Eight matrices, ten vectors.
        Assert.Equal(672, sizeof(Terrain.GpuTerrainView));

        // Six pairs and two scalars.
        Assert.Equal(56, sizeof(Terrain.GpuTerrainChunk));
        Assert.Equal(144, sizeof(Terrain.GpuTerrainPickView));
    }

    [Fact]
    public void TheReaderFindsABlocksMembersAndOffsetsInCompiledSpirv()
    {
        using ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
            return;
        }

        const string Source = """
            cbuffer Probe : register(b0) { float4 A; float B; float C; float4 D; };
            float4 main() : SV_Target0 { return A * B + D * C; }
            """;

        CompileResult result = compiler.Compile(System.Text.Encoding.UTF8.GetBytes(Source),
            ShaderStage.Fragment, "main", ShaderTarget.SPIRV, new CompileOptions());
        Assert.True(result.Success, result.Messages);

        SpirvBlocks module = new SpirvBlocks(result.Bytecode);
        List<SpirvMember>? members = module.Find("type.Probe");
        Assert.NotNull(members);
        Assert.Equal(4, members.Count);
        Assert.Equal("A", members[0].Name);
        Assert.Equal(0u, members[0].Offset);
        Assert.Equal("B", members[1].Name);
        Assert.Equal(16u, members[1].Offset);
        Assert.Equal(20u, members[2].Offset);

        // HLSL packing: a float4 does not straddle a 16-byte row.
        Assert.Equal("D", members[3].Name);
        Assert.Equal(32u, members[3].Offset);
        Assert.Null(module.Find("type.Missing"));
    }
}
