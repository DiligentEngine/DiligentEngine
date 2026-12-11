using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Render;
using Diligent.Pipeline.Core;
using Diligent.Resource;

namespace Diligent.Render.Pipeline;

/// A settings asset the editor shows beside a preview: its values, reached without naming their
/// type.
///
/// The Beef handed out the values' ADDRESS, since a settings block was a struct; a C# settings
/// block is a class (decision 32), so the OBJECT is the handle and the layout `void*` goes.
public abstract class PreviewedSettingsAsset : Asset, ISerializable
{
    public abstract Type ValuesType { get; }

    public abstract object ValuesObject { get; }

    public abstract void Serialize(ISerializer ar);
}

/// A profile asset: a settings block's values, which a scene's block takes (by reference, or copied
/// into a preview scene's).
public abstract class SettingsProfileAsset : PreviewedSettingsAsset
{
    /// Takes a settings block's values, of ValuesType. The block's own source and profile reference
    /// are not a profile's.
    public abstract void SetValues(object values);

    /// Gives a settings block these values, a preview scene's; its source and profile kept.
    public abstract void CopyValuesInto(object block);
}

/// An authored Environment Profile: the value fields of a scene's environment block, which a block
/// whose source is Profile uses.
///
/// Describes ITSELF rather than carrying the generator's mark: the values are written by the block's
/// own serializer, so a field added to the block reaches its profile.
[Category("Rendering")]
[DisplayName("Environment Profile")]
public sealed class EnvironmentProfileAsset : SettingsProfileAsset
{
    public EnvironmentSettings Values { get; } = new EnvironmentSettings();

    public override Type ValuesType => typeof(EnvironmentSettings);

    public override object ValuesObject => Values;

    public override void SetValues(object values)
    {
        ((EnvironmentSettings)values).CopyTo(Values);
        Values.Source = SettingsSource.Scene;
        Values.Profile = new Ref<EnvironmentProfile>(Guid.Empty);
    }

    public override void CopyValuesInto(object block)
    {
        EnvironmentSettings to = (EnvironmentSettings)block;
        SettingsSource source = to.Source;
        Ref<EnvironmentProfile> profile = to.Profile;
        Values.CopyTo(to);
        to.Source = source;
        to.Profile = profile;
    }

    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        ar.Key("fileName");
        FileName.Serialize(ar);
        RenderSettingsValues.SerializeEnvironment(ar, Values, true);
        ar.EndObject();
    }
}

/// An authored Post Process Profile.
[Category("Rendering")]
[DisplayName("Post Process Profile")]
public sealed class PostProcessProfileAsset : SettingsProfileAsset
{
    public PostProcessSettings Values { get; } = new PostProcessSettings();

    public override Type ValuesType => typeof(PostProcessSettings);

    public override object ValuesObject => Values;

    public override void SetValues(object values)
    {
        ((PostProcessSettings)values).CopyTo(Values);
        Values.Source = SettingsSource.Scene;
        Values.Profile = new Ref<PostProcessProfile>(Guid.Empty);
    }

    public override void CopyValuesInto(object block)
    {
        PostProcessSettings to = (PostProcessSettings)block;
        SettingsSource source = to.Source;
        Ref<PostProcessProfile> profile = to.Profile;
        Values.CopyTo(to);
        to.Source = source;
        to.Profile = profile;
    }

    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        ar.Key("fileName");
        FileName.Serialize(ar);

        // One saved before the antialiasing mode was the quality level's has the key: read and
        // dropped.
        RenderSettingsValues.SerializePost(ar, Values,
            (ar.Mode == SerializeMode.Read) && ((ar as Serializer)?.IsSelfDescribing ?? false)
                && ar.HasKey("aaMode"));
        ar.EndObject();
    }
}

/// An authored Render Quality: one quality level a project offers, what the scenes' look costs on
/// it. Cooked to its record by a copy, as the profiles are.
[Category("Rendering")]
[DisplayName("Render Quality")]
public sealed class RenderQualityAsset : PreviewedSettingsAsset
{
    public RenderQualitySettings Values { get; } = new RenderQualitySettings();

    public override Type ValuesType => typeof(RenderQualitySettings);

    public override object ValuesObject => Values;

    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        ar.Key("fileName");
        FileName.Serialize(ar);
        Values.SerializeValues(ar);
        ar.EndObject();
    }
}
