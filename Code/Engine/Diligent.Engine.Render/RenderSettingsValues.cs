using System;
using System.Runtime.CompilerServices;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render;

/// The value fields of the environment and post settings blocks, in one order for the scene's
/// block and the profile records, so a field added to a block reaches its profile. The block's
/// source and profile reference are not values: the scene system writes those itself.
public static class RenderSettingsValues
{
    /// `shadowReach` says the shadow reach fields are present: a scene block read at version 1
    /// has none, and keeps the defaults it rendered with.
    public static void SerializeEnvironment(ISerializer ar, EnvironmentSettings e,
        bool shadowReach)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(e);

        SerializeValue(ar, "skyTexture", ref e.SkyTexture.Id);
        ar.Key("ambientColor");
        Serialize(ar, ref e.AmbientColor);
        SerializeValue(ar, "ambientIntensity", ref e.AmbientIntensity);
        SerializeEnum(ar, "skyMode", ref e.SkyMode);
        SerializeValue(ar, "skyIntensity", ref e.SkyIntensity);
        SerializeValue(ar, "skyBackgroundIntensity", ref e.SkyBackgroundIntensity);
        SerializeValue(ar, "skyRotation", ref e.SkyRotation);
        ar.Key("skyHorizon");
        Serialize(ar, ref e.SkyHorizon);
        ar.Key("skyZenith");
        Serialize(ar, ref e.SkyZenith);
        ar.Key("skyGround");
        Serialize(ar, ref e.SkyGround);
        SerializeValue(ar, "sunIntensity", ref e.SunIntensity);
        SerializeValue(ar, "sunAngularSize", ref e.SunAngularSize);
        SerializeValue(ar, "turbidity", ref e.Turbidity);
        SerializeValue(ar, "iblDiffuseIntensity", ref e.IblDiffuseIntensity);
        SerializeValue(ar, "iblSpecularIntensity", ref e.IblSpecularIntensity);
        if (!shadowReach)
        {
            return;
        }

        SerializeValue(ar, "shadowDistance", ref e.ShadowDistance);
        SerializeValue(ar, "shadowCascadeSplit", ref e.ShadowCascadeSplit);
        SerializeValue(ar, "shadowFadeDistance", ref e.ShadowFadeDistance);
    }

    /// `storedAaMode`: the payload has the older layout, with the antialiasing mode the quality
    /// levels now hold. It is read and dropped (a mode other than Off is logged, for its level to
    /// take); written as Off, a payload at that layout, as a test writes one.
    public static void SerializePost(ISerializer ar, PostProcessSettings p, bool storedAaMode)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(p);

        SerializeValue(ar, "exposureEV", ref p.ExposureEV);
        SerializeEnum(ar, "tonemapOperator", ref p.TonemapOperator);
        SerializeValue(ar, "bloomEnabled", ref p.BloomEnabled);
        SerializeValue(ar, "bloomThreshold", ref p.BloomThreshold);
        SerializeValue(ar, "bloomKnee", ref p.BloomKnee);
        SerializeValue(ar, "bloomIntensity", ref p.BloomIntensity);
        SerializeEnum(ar, "aoMode", ref p.AoMode);
        SerializeValue(ar, "aoStrength", ref p.AoStrength);
        SerializeValue(ar, "aoRadius", ref p.AoRadius);
        SerializeValue(ar, "aoIntensity", ref p.AoIntensity);
        SerializeValue(ar, "ssrEnabled", ref p.SsrEnabled);
        SerializeValue(ar, "ssrIntensity", ref p.SsrIntensity);
        if (storedAaMode)
        {
            uint aaMode = 0;
            SerializeValue(ar, "aaMode", ref aaMode);
            if ((ar.Mode == SerializeMode.Read) && (aaMode != 0))
            {
                GlobalLogger.Log(
                    LogLevel.Warning,
                    $"Render: post settings saved with antialiasing {((aaMode == 2) ? "TAA" : "FXAA")}: antialiasing is the quality level's now (a Render Quality's `antialiasing`); set it there");
            }
        }

        SerializeValue(ar, "taaBlendFactor", ref p.TaaBlendFactor);
        SerializeValue(ar, "taaVarianceGamma", ref p.TaaVarianceGamma);
        SerializeValue(ar, "fxaaSubpixel", ref p.FxaaSubpixel);
        SerializeValue(ar, "autoExposure", ref p.AutoExposure);
        SerializeValue(ar, "autoExposureKey", ref p.AutoExposureKey);
        SerializeValue(ar, "autoExposureSpeed", ref p.AutoExposureSpeed);
        SerializeValue(ar, "autoExposureMinEV", ref p.AutoExposureMinEV);
        SerializeValue(ar, "autoExposureMaxEV", ref p.AutoExposureMaxEV);
        SerializeValue(ar, "gradingLut", ref p.GradingLut.Id);
        SerializeValue(ar, "gradingIntensity", ref p.GradingIntensity);
        SerializeValue(ar, "ssgiEnabled", ref p.SsgiEnabled);
        SerializeValue(ar, "ssgiIntensity", ref p.SsgiIntensity);
    }

    /// Round trips an enum through its underlying width, which is what the dispatcher takes.
    ///
    /// THROUGH uint32 RATHER THAN THE ENUM'S BITS, which is what Core's own SerializeEnum does:
    /// the width is part of the payload, and a text serializer writes a number for a uint where
    /// it would write a byte blob for raw bits. Every enum written through here is uint32 backed,
    /// and Unsafe.BitCast refuses any other width rather than truncating one quietly.
    public static void SerializeEnum<TEnum>(ISerializer ar, ReadOnlySpan<char> key, ref TEnum value)
        where TEnum : unmanaged, Enum
    {
        uint raw = Unsafe.BitCast<TEnum, uint>(value);
        SerializeValue(ar, key, ref raw);
        value = Unsafe.BitCast<uint, TEnum>(raw);
    }
}
