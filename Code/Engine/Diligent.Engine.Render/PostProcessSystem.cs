using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render;

/// A fade over a view: Color as authored (display values), mixed in by Amount (0 to 1).
public struct ScreenFade
{
    public Color Color = new Color(0.0f, 0.0f, 0.0f, 1.0f);
    public float Amount;

    public ScreenFade()
    {
    }

    public ScreenFade(Color color, float amount)
    {
        Color = color;
        Amount = amount;
    }
}

/// Holds the scene's post process block and presents it through the settings seam, the same
/// shape the environment uses.
public class PostProcessSystem : SceneSystem
{
    /// The block itself, as the environment system holds its own.
    public PostProcessSettings Post { get; } = new PostProcessSettings();

    /// A fade over the scene's whole view (a sequence's fade track): the winning claim's colour
    /// mixed over the finished image by its amount, under the HUD. Runtime state only, never
    /// saved; not one of the settings.
    public SceneClaims<ScreenFade> FadeClaims { get; } = new SceneClaims<ScreenFade>();

    /// The fade in effect: the winning claim, or none (amount 0).
    public ScreenFade Fade =>
        FadeClaims.Winning(out ScreenFade fade) ? fade : new ScreenFade();

    public override Type? SettingsType => typeof(PostProcessSettings);

    public override object? Settings => Post;

    public override string SettingsId => "postprocess";

    /// Version 3 drops the antialiasing mode (the quality level's now); version 2 adds the source
    /// and its profile, and a version 1 block reads the source Scene.
    public override uint SettingsDataVersion => 3;

    public override uint SettingsMinReadDataVersion => 1;

    /// The values in effect, as the environment's: the profile's while the source is Profile
    /// and it is loaded, the scene's own otherwise.
    public PostProcessSettings Effective
    {
        get
        {
            if (Post.Source == SettingsSource.Profile)
            {
                PostProcessProfile? profile = Post.Profile.Get;
                if (profile != null)
                {
                    return profile.Values;
                }
            }

            return Post;
        }
    }

    public override Type? SettingsProfileType => typeof(PostProcessProfile);

    public override object? EffectiveSettings => Effective;

    public override Guid SettingsProfile =>
        ((Post.Source == SettingsSource.Profile) && (Post.Profile.Get != null))
            ? Post.Profile.Id
            : default;

    public override void ResolveResources(ResourceManager manager)
    {
        Post.GradingLut.Bind(manager);
        Post.Profile.Bind(manager);

        // A profile edit's new reference: the loaded profile's values bind as a load's do.
        PostProcessProfile? profile = Post.Profile.Get;
        if (profile != null)
        {
            profile.Values.GradingLut.Bind(manager);
        }
    }

    /// Bound by the next ResolveResources.
    public override void UseSettingsProfile(Guid profile)
    {
        Post.Source = (profile == Guid.Empty) ? SettingsSource.Scene : SettingsSource.Profile;
        Post.Profile.SetId(profile);
        Post.Profile.ClearBinding();
    }

    public override void CopySettingsProfileIntoScene()
    {
        PostProcessSettings effective = Effective;
        Ref<PostProcessProfile> profile = Post.Profile;

        // Into the block the seam hands out: Effective may be this very block.
        effective.CopyTo(Post);
        Post.Source = SettingsSource.Scene;

        // Kept, so the profile is a pick away.
        Post.Profile = profile;
    }

    public override void SerializeSettings(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        RenderSettingsValues.SerializePost(ar, Post,
            (ar.Mode == SerializeMode.Read) && (ar.Version < 3));
        if ((ar.Mode == SerializeMode.Read) && (ar.Version < 2))
        {
            return;
        }

        RenderSettingsValues.SerializeEnum(ar, "source", ref Post.Source);
        SerializeValue(ar, "profile", ref Post.Profile.Id);
    }
}
