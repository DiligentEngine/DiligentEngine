using System;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render;

/// Holds the scene's environment block and presents it through the settings seam.
///
/// A scene inspector edits it in place, and the scene's own serializer persists it inside the
/// versioned payload the seam wraps around these fields.
public class EnvironmentSystem : SceneSystem
{
    /// The scene's render clock, and last frame's value for the motion vectors.
    private float m_timeSeconds;
    private float m_prevTimeSeconds;

    /// The block itself, where the Beef handed out its address: an inspector writes the object's
    /// fields, so there is nothing to hand back.
    public EnvironmentSettings Environment { get; } = new EnvironmentSettings();

    /// The scene's render clock: seconds accumulated from the scene's OWN delta, which is the
    /// context, group and scene time scales composed by the scene manager, so time driven
    /// shading, the WIND sway, pauses and slows with the scene it belongs to.
    public float TimeSeconds => m_timeSeconds;

    public float PrevTimeSeconds => m_prevTimeSeconds;

    public override Type? SettingsType => typeof(EnvironmentSettings);

    public override object? Settings => Environment;

    public override string SettingsId => "environment";

    /// Version 2 adds the shadow reach, version 3 the source and its profile; an older block
    /// reads the defaults for what it lacks, the source Scene among them.
    public override uint SettingsDataVersion => 3;

    public override uint SettingsMinReadDataVersion => 1;

    /// The values in effect: the profile's while the source is Profile and it is loaded, the
    /// scene's own otherwise. What the renderer reads; Environment is always the scene's own
    /// block, its source and its stored values.
    public EnvironmentSettings Effective
    {
        get
        {
            if (Environment.Source == SettingsSource.Profile)
            {
                EnvironmentProfile? profile = Environment.Profile.Get;
                if (profile != null)
                {
                    return profile.Values;
                }
            }

            return Environment;
        }
    }

    public override Type? SettingsProfileType => typeof(EnvironmentProfile);

    public override object? EffectiveSettings => Effective;

    public override Guid SettingsProfile =>
        ((Environment.Source == SettingsSource.Profile) && (Environment.Profile.Get != null))
            ? Environment.Profile.Id
            : default;

    /// Advanced once a frame, in the update phase, and ONLY while the scene simulates: the
    /// editor's editing scene ticks every frame with simulation disabled, Simulate being what
    /// enables it, and a frozen world's grass has to stand still there. RUNTIME state, never
    /// serialized.
    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if (phase != ScenePhase.Update)
        {
            return;
        }

        if ((Scene != null) && !Scene.SimulationEnabled)
        {
            return;
        }

        m_prevTimeSeconds = m_timeSeconds;
        m_timeSeconds += deltaTime;
    }

    public override void ResolveResources(ResourceManager manager)
    {
        Environment.SkyTexture.Bind(manager);
        Environment.Profile.Bind(manager);

        // A profile edit's new reference: the loaded profile's values bind as a load's do.
        EnvironmentProfile? profile = Environment.Profile.Get;
        if (profile != null)
        {
            profile.Values.SkyTexture.Bind(manager);
        }
    }

    /// Bound by the next ResolveResources.
    public override void UseSettingsProfile(Guid profile)
    {
        Environment.Source =
            (profile == Guid.Empty) ? SettingsSource.Scene : SettingsSource.Profile;
        Environment.Profile.SetId(profile);
        Environment.Profile.ClearBinding();
    }

    public override void CopySettingsProfileIntoScene()
    {
        EnvironmentSettings effective = Effective;
        Ref<EnvironmentProfile> profile = Environment.Profile;

        // Into the block the seam hands out, rather than replacing it: the Beef assigned its
        // struct, and Effective may be this very block, so a copy of its own fields is a no-op.
        effective.CopyTo(Environment);
        Environment.Source = SettingsSource.Scene;

        // Kept, so the profile is a pick away.
        Environment.Profile = profile;
    }

    public override void SerializeSettings(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        bool write = ar.Mode == SerializeMode.Write;
        RenderSettingsValues.SerializeEnvironment(ar, Environment, write || (ar.Version >= 2));
        if (!write && (ar.Version < 3))
        {
            return;
        }

        RenderSettingsValues.SerializeEnum(ar, "source", ref Environment.Source);
        SerializeValue(ar, "profile", ref Environment.Profile.Id);
    }
}
