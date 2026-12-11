using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Scenes;
using Diligent.Sequencing;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Render.Tests;

/// A sequence's fade: its keys give the amount over the play, the play begun last holds the
/// fade, and letting go clears it (or hands it to the play under it).
public sealed class FadeTests
{
    [Fact]
    public void ItsKeysGiveTheAmountAndThePlaysEndClearsIt()
    {
        using FadeStage stage = new FadeStage();
        Assert.Equal(0.0f, stage.Post.Fade.Amount);
        Sequence sequence = FadeOut(1.0f, new Color(1.0f, 0.5f, 0.25f, 1.0f));
        SequencePlay play = new SequencePlay(stage.World, sequence);

        play.Play();
        Assert.True(IsNear(stage.Post.Fade.Amount, 0.0f));
        play.Advance(0.5f);
        Assert.True(IsNear(stage.Post.Fade.Amount, 0.5f));
        Assert.True(IsNear(stage.Post.Fade.Color.G, 0.5f));

        // The end: released.
        play.Advance(1.0f);
        Assert.True(play.IsFinished);
        Assert.Equal(0.0f, stage.Post.Fade.Amount);
    }

    [Fact]
    public void AHeldPlayStaysFadedUntilItStops()
    {
        using FadeStage stage = new FadeStage();
        Sequence sequence = FadeOut(1.0f, new Color(0, 0, 0, 1));
        SequencePlay play = new SequencePlay(stage.World, sequence)
        {
            Finish = SequenceFinish.Hold,
        };
        play.Play();
        play.Advance(2.0f);
        Assert.True(play.IsFinished);
        Assert.True(IsNear(stage.Post.Fade.Amount, 1.0f));
        play.Stop();
        Assert.Equal(0.0f, stage.Post.Fade.Amount);
    }

    [Fact]
    public void ThePlayBegunLastHoldsTheFadeAndGivesItBackToTheOneUnderIt()
    {
        using FadeStage stage = new FadeStage();
        Sequence black = FadeOut(10.0f, new Color(0, 0, 0, 1));
        Sequence white = FadeOut(1.0f, new Color(1, 1, 1, 1));
        SequencePlay under = new SequencePlay(stage.World, black);
        SequencePlay over = new SequencePlay(stage.World, white);

        under.Play();
        over.Play();

        // The earlier play steps on: the later one keeps the fade.
        under.Advance(5.0f);
        over.Advance(0.5f);
        Assert.True(IsNear(stage.Post.Fade.Color.R, 1.0f));
        Assert.True(IsNear(stage.Post.Fade.Amount, 0.5f));
        over.Advance(1.0f);
        Assert.True(over.IsFinished);
        Assert.True(IsNear(stage.Post.Fade.Color.R, 0.0f));
        Assert.True(IsNear(stage.Post.Fade.Amount, 0.5f));
        under.Stop();
        Assert.Equal(0.0f, stage.Post.Fade.Amount);
    }

    /// A nested play fading late still counts as the play it is inside: begun before the other,
    /// it does not take the fade from the play begun after it.
    [Fact]
    public void ANestedPlaysFadeRanksAsItsOutermostPlay()
    {
        using FadeStage stage = new FadeStage();
        Sequence outerShot = FadeOut(10.0f, new Color(0, 0, 0, 1));
        Sequence innerShot = FadeOut(1.0f, new Color(0, 1, 0, 1));
        Sequence laterShot = FadeOut(1.0f, new Color(1, 1, 1, 1));
        SequencePlay outer = new SequencePlay(stage.World, outerShot);
        SequencePlay inner = new SequencePlay(stage.World, innerShot);
        inner.SetParent(outer);
        SequencePlay later = new SequencePlay(stage.World, laterShot);

        outer.Play();
        later.Play();

        // Claims last, but ranks as the outer play, begun before `later`.
        inner.Play();
        Assert.True(IsNear(stage.Post.Fade.Color.R, 1.0f)
            && IsNear(stage.Post.Fade.Color.G, 1.0f)
            && IsNear(stage.Post.Fade.Color.B, 1.0f));
        inner.Stop();
        later.Stop();
        outer.Stop();
    }

    [Fact]
    public void ASceneNothingRendersHasNoViewToFade()
    {
        using Scene bare = new Scene("bare");
        Sequence sequence = FadeOut(1.0f, new Color(0, 0, 0, 1));
        SequencePlay play = new SequencePlay(bare, sequence);
        play.Play();
        play.Advance(0.5f);
        Assert.True(play.IsPlaying);
    }

    [Fact]
    public void ASequenceReadsItsFadeBackByItsKind()
    {
        RenderSequenceTracks.Register();
        Sequence original = FadeOut(2.0f, new Color(0.2f, 0.4f, 0.6f, 1.0f));
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            original.Serialize(writer);
            Assert.True(writer.IsOk);
        }

        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
        Sequence read = new Sequence();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            read.Serialize(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Single(read.Tracks);
        FadeSequenceTrack? fade = read.Tracks[0] as FadeSequenceTrack;
        Assert.NotNull(fade);
        Assert.True(IsNear(fade.Color.G, 0.4f));
        Assert.Equal(2, fade.Amount.KeyCount);
        Assert.True(IsNear(fade.Amount.Evaluate(1.0f), 0.5f));
        Assert.Equal(CurveKeyInterpolation.Linear, fade.Amount.Keys[1].Interpolation);
        Assert.True(IsNear(fade.Duration, 2.0f));

        bool listed = false;
        foreach (Type kind in SequenceTracks.Kinds)
        {
            listed |= kind == typeof(FadeSequenceTrack);
        }

        Assert.True(listed);
    }

    /// The render hands the scene's winning fade to the view's post config, over the authored
    /// post.
    [Fact]
    public void AViewIsGivenTheScenesWinningFade()
    {
        string dataRoot = DataRoot.FindDataRoot();
        if (dataRoot.Length == 0)
        {
            return;
        }

        NativeFileSystem mount = new NativeFileSystem(dataRoot);
        IBackend backend = NullRhi.CreateBackend();
        IDevice device = backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
        using RenderSubsystem subsystem = new RenderSubsystem(device, 2, mount);

        using FadeStage stage = new FadeStage();
        Assert.Equal(0.0f, subsystem.ViewPost(stage.World).Fade.W);
        object holder = new object();
        stage.Post.FadeClaims.Claim(holder, 1,
            new ScreenFade(new Color(0.25f, 0.5f, 0.75f, 1.0f), 0.4f));
        Float4 fade = subsystem.ViewPost(stage.World).Fade;
        Assert.True(IsNear(fade.X, 0.25f) && IsNear(fade.Y, 0.5f) && IsNear(fade.Z, 0.75f)
            && IsNear(fade.W, 0.4f));
        stage.Post.FadeClaims.Release(holder);
        Assert.Equal(0.0f, subsystem.ViewPost(stage.World).Fade.W);

        device.Destroy();
        backend.Destroy();
    }

    [Fact]
    public void TheFadesAmountIsOneCurveChannelAShotIsASection()
    {
        FadeSequenceTrack fade = new FadeSequenceTrack();
        Assert.Equal(1, fade.KeyChannelCount);
        Assert.Same(fade.Amount, fade.KeyCurve(0));
        Assert.Equal(0, fade.InsertKey(0, 0.5f));
        Assert.True(IsNear(fade.Amount.Keys[0].Value, 0.0f));

        CameraCutSequenceTrack cuts = new CameraCutSequenceTrack();
        Assert.Equal(0, cuts.AddSection(2.0f));
        cuts.SetSection(0, 1.0f, 3.0f);
        Assert.True(IsNear(cuts.Duration, 4.0f));
        cuts.RemoveSection(0);
        Assert.Equal(0, cuts.SectionCount);
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-4f;

    /// From nothing to all over `seconds`, in `color`.
    private static Sequence FadeOut(float seconds, Color color)
    {
        FadeSequenceTrack track = new FadeSequenceTrack
        {
            Color = color,
        };
        track.Amount.AddKey(new CurveKey
        {
            Time = 0.0f,
            Value = 0.0f,
            Interpolation = CurveKeyInterpolation.Linear,
        });
        track.Amount.AddKey(new CurveKey
        {
            Time = seconds,
            Value = 1.0f,
            Interpolation = CurveKeyInterpolation.Linear,
        });
        Sequence sequence = new Sequence
        {
            Duration = seconds,
        };
        sequence.Tracks.Add(track);
        return sequence;
    }

    private sealed class FadeStage : IDisposable
    {
        public FadeStage()
        {
            World = new Scene("fades");
            Post = World.AddSystem<PostProcessSystem>();
        }

        public Scene World { get; }

        public PostProcessSystem Post { get; }

        public void Dispose() => World.Dispose();
    }
}
