using Diligent.Core;

namespace Diligent.PropertyAnimation.Resource.Tests;

/// A representative clip: a vector track, a colour track and a rotation one, which between them
/// exercise every kind and the channel cursor's walk back.
public static class ClipFixture
{
    public static PropertyAnimationClip Make()
    {
        PropertyAnimationClip clip = new PropertyAnimationClip();

        PropertyTrack position = new PropertyTrack
        {
            Target = "Transform",
            PropertyPath = "Position",
            Kind = TrackValueKind.Float3,
        };
        position.Channels[0].AddKey(new CurveKey(0.0f, 0.0f, CurveKeyInterpolation.Cubic,
            1.0f, 2.0f));
        position.Channels[0].AddKey(new CurveKey(2.0f, 20.0f));
        position.Channels[1].AddKey(new CurveKey(0.0f, 5.0f));
        position.Channels[2].AddKey(new CurveKey(0.0f, -1.0f, CurveKeyInterpolation.Constant));
        position.Channels[2].AddKey(new CurveKey(2.0f, 1.0f));
        clip.Tracks.Add(position);

        PropertyTrack color = new PropertyTrack
        {
            Target = "Light",
            PropertyPath = "Light.Tint",
            Kind = TrackValueKind.Color,
        };
        for (int c = 0; c < 4; c++)
        {
            color.Channels[c].AddKey(new CurveKey(0.0f, 0.0f));
            color.Channels[c].AddKey(new CurveKey(1.0f, 0.25f * (c + 1)));
        }

        clip.Tracks.Add(color);

        PropertyTrack rotation = new PropertyTrack
        {
            Target = "Transform",
            PropertyPath = "Rotation",
            Kind = TrackValueKind.Quat,
        };
        rotation.QuatKeys.Add(new QuatKey(0.0f, Quaternion.Identity));
        rotation.QuatKeys.Add(new QuatKey(1.0f,
            Quaternion.FromAxisAngle(new Float3(0, 1, 0), 1.0f)));
        clip.Tracks.Add(rotation);

        clip.Duration = clip.ComputeDuration();
        return clip;
    }
}
