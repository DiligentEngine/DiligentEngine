using System;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Render;
using Diligent.Scenes;
using Diligent.Sequencing;
using Xunit;
using static Diligent.Engine.Animation.Tests.Near;

namespace Diligent.Engine.Animation.Tests;

/// A sequence's clip track: its sections play skeletal clips over the entity's own pose through the
/// overlay, at the frame the playhead names (a seek lands on it), blended in and out, looped over a
/// section, and let go when the play ends.
public sealed class ClipTrackTests
{
    [Fact]
    public void ASectionShowsItsClipAtThePlayheadsFrameAndTheEndLetsGo()
    {
        using Stage stage = new Stage();
        Sequence sequence = OneSection(stage.Section(1.0f));
        Assert.True(IsNear(sequence.Duration, 2.0f, 1e-3f));
        SequencePlay play = new SequencePlay(stage.Level, sequence);
        Assert.True(play.Bind("Hero", stage.Hero));

        play.Play();

        // Before the section: the pose underneath.
        play.Advance(0.5f);
        Assert.True(IsNear(stage.Height(), 0.0f, 1e-3f));

        // Half way through the clip.
        play.Seek(1.5f);

        // The player's own tick does not move a driven clip.
        stage.Level.Update(0.01f);
        Assert.True(IsNear(stage.Height(), 1.0f, 1e-3f));
        play.Advance(0.25f);
        Assert.True(IsNear(stage.Height(), 1.5f, 1e-3f));

        // The end: released.
        play.Advance(1.0f);
        Assert.True(play.IsFinished);
        stage.Level.Update(0.01f);
        Assert.True(IsNear(stage.Height(), 0.0f, 1e-3f));
    }

    [Fact]
    public void ASectionBlendsInOverThePoseAndLoopsItsClipOverItsLength()
    {
        using Stage stage = new Stage();
        ClipSection section = stage.Section(0.0f);
        section.BlendIn = 0.5f;
        section.Length = 3.0f;
        section.Loop = true;
        Sequence sequence = OneSection(section);
        SequencePlay play = new SequencePlay(stage.Level, sequence);
        Assert.True(play.Bind("Hero", stage.Hero));

        play.Play();

        // The clip at 0.25 (height 0.5), half blended in.
        play.Advance(0.25f);
        Assert.True(IsNear(stage.Height(), 0.25f, 1e-3f));

        // The third time round, half way: in full.
        play.Seek(2.5f);
        Assert.True(IsNear(stage.Height(), 1.0f, 1e-3f));
        play.Stop();
    }

    /// Between two sections the overlay lets go, and the pose underneath shows.
    [Fact]
    public void BetweenSectionsThePoseUnderneathShows()
    {
        using Stage stage = new Stage();
        ClipSection first = stage.Section(0.0f);
        ClipSection second = stage.Section(2.0f);
        Sequence sequence = OneSection(first);
        ((ClipSequenceTrack)sequence.Tracks[0]).Sections.Add(second);
        sequence.Duration = 3.0f;
        SequencePlay play = new SequencePlay(stage.Level, sequence);
        Assert.True(play.Bind("Hero", stage.Hero));

        play.Play();
        play.Advance(0.5f);
        Assert.True(IsNear(stage.Height(), 1.0f, 1e-3f));

        // 1.5: between them.
        play.Advance(1.0f);
        stage.Level.Update(0.01f);
        Assert.True(IsNear(stage.Height(), 0.0f, 1e-3f));

        // 2.5: the second, half way.
        play.Advance(1.0f);
        Assert.True(IsNear(stage.Height(), 1.0f, 1e-3f));
        play.Stop();
    }

    /// A section starts its clip at its offset; a play that ends on a section and holds keeps the
    /// section's last frame until it stops.
    [Fact]
    public void ASectionStartsAtItsOffsetAndAHeldPlayKeepsItsLastFrame()
    {
        using Stage stage = new Stage();
        ClipSection section = stage.Section(0.0f);

        // The second half of the clip, over half a second.
        section.Offset = 0.5f;
        Sequence sequence = OneSection(section);
        Assert.True(IsNear(sequence.Duration, 0.5f, 1e-3f));
        SequencePlay play = new SequencePlay(stage.Level, sequence)
        {
            Finish = SequenceFinish.Hold,
        };
        Assert.True(play.Bind("Hero", stage.Hero));

        play.Play();

        // The clip at 0.75.
        play.Advance(0.25f);
        Assert.True(IsNear(stage.Height(), 1.5f, 1e-3f));
        play.Advance(1.0f);
        Assert.True(play.IsFinished);
        stage.Level.Update(0.01f);

        // Held on the clip's last frame.
        Assert.True(IsNear(stage.Height(), 2.0f, 1e-3f));
        play.Stop();
        stage.Level.Update(0.01f);
        Assert.True(IsNear(stage.Height(), 0.0f, 1e-3f));
    }

    [Fact]
    public void StoppingMidSectionEasesBackToThePoseUnderneath()
    {
        using Stage stage = new Stage();
        ClipSection section = stage.Section(0.0f);
        section.BlendOut = 0.2f;
        section.Length = 1.0f;
        Sequence sequence = OneSection(section);
        SequencePlay play = new SequencePlay(stage.Level, sequence);
        Assert.True(play.Bind("Hero", stage.Hero));

        play.Play();
        play.Advance(0.5f);
        Assert.True(IsNear(stage.Height(), 1.0f, 1e-3f));
        play.Stop();

        // Half way out.
        stage.Level.Update(0.1f);
        Assert.True((stage.Height() > 0.1f) && (stage.Height() < 1.1f),
            $"half way out: {stage.Height()}");
        stage.Level.Update(0.2f);
        Assert.True(IsNear(stage.Height(), 0.0f, 1e-3f));
    }

    [Fact]
    public void ASequenceReadsItsClipSectionsBackByTheirKind()
    {
        AnimationSequenceTracks.Register();
        ClipSequenceTrack track = new ClipSequenceTrack
        {
            Binding = 0,
        };
        ClipSection section = new ClipSection();
        Guid clipId = new Guid(0x12, 0x34, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        section.Clip.SetId(clipId);
        section.Start = 1.5f;
        section.Length = 2.0f;
        section.Offset = 0.25f;
        section.Speed = 2.0f;
        section.BlendIn = 0.1f;
        section.BlendOut = 0.3f;
        section.Loop = true;
        track.Sections.Add(section);
        Sequence original = new Sequence();
        original.Bindings.Add(new SequenceBinding("Hero"));
        original.Tracks.Add(track);

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
        original.Serialize(writer);
        Assert.True(writer.IsOk);
        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
        Sequence read = new Sequence();
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        read.Serialize(reader);
        Assert.True(reader.IsOk);
        Assert.Single(read.Tracks);
        ClipSequenceTrack? clips = read.Tracks[0] as ClipSequenceTrack;
        Assert.NotNull(clips);
        Assert.Single(clips.Sections);
        ClipSection back = clips.Sections[0];
        Assert.Equal(clipId, back.Clip.Id);
        Assert.True(IsNear(back.Start, 1.5f, 1e-3f));
        Assert.True(IsNear(back.Length, 2.0f, 1e-3f));
        Assert.True(IsNear(back.Offset, 0.25f, 1e-3f));
        Assert.True(IsNear(back.Speed, 2.0f, 1e-3f));
        Assert.True(IsNear(back.BlendIn, 0.1f, 1e-3f));
        Assert.True(IsNear(back.BlendOut, 0.3f, 1e-3f));
        Assert.True(back.Loop);
        Assert.True(IsNear(clips.Duration, 3.5f, 1e-3f));

        bool listed = false;
        foreach (Type kind in SequenceTracks.Kinds)
        {
            listed |= kind == typeof(ClipSequenceTrack);
        }

        Assert.True(listed);
    }

    [Fact]
    public void AStartTrimmedLaterMovesTheClipsOffsetWithItSoWhatPlaysStaysPut()
    {
        ClipSequenceTrack track = new ClipSequenceTrack();
        Assert.Equal(0, track.AddSection(2.0f));

        // Sorted by start.
        Assert.Equal(0, track.AddSection(1.0f));
        Assert.Equal(2, track.SectionCount);

        // Read, modify, WRITE BACK: the Beef edited the element by reference.
        ClipSection faster = track.Sections[1];
        faster.Speed = 2.0f;
        track.Sections[1] = faster;

        // Trimmed half a second at double speed.
        track.SetSection(1, 2.5f, 0.5f);
        Assert.True(IsNear(track.Sections[1].Offset, 1.0f, 1e-3f));
        track.GetSection(1, out float start, out float length, out string label);
        Assert.True(IsNear(start, 2.5f, 1e-3f));
        Assert.True(IsNear(length, 0.5f, 1e-3f));

        // No clip yet.
        Assert.Equal("Clip", label);
        track.RemoveSection(0);
        Assert.Equal(1, track.SectionCount);
    }

    /// The bone climbs from 0 to 2 over the clip's second.
    private static AnimationClip Rise()
    {
        AnimationClip clip = new AnimationClip("Rise", 1.0f, false);
        clip.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 0, 0));
        clip.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(0, 2, 0));
        return clip;
    }

    private static Sequence OneSection(ClipSection section)
    {
        ClipSequenceTrack track = new ClipSequenceTrack
        {
            Binding = 0,
        };
        track.Sections.Add(section);
        Sequence sequence = new Sequence();
        sequence.Bindings.Add(new SequenceBinding("Hero"));
        sequence.Tracks.Add(track);
        sequence.Duration = track.Duration;
        return sequence;
    }

    private sealed class Stage : IDisposable
    {
        public Stage()
        {
            Skeleton.Bones[0].Index = 0;
            Skeleton.Bones[0].ParentIndex = -1;
            Skeleton.FindRootBones();
            Skeleton.BuildChildIndices();
            Skeleton.ComputeInverseBindPoses();
            Stand.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 0, 0));
            Stand.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(0, 0, 0));
            _ = Level.AddSystem<MeshComponentManager>();
            AnimationScene.AddAnimationSceneManagers(Level);
            Hero = Level.CreateEntity("Hero");
            ref SkeletalAnimationComponent animator = ref Animators.Add(Hero);
            animator.Skeleton.SetDirect(Skeleton);
            animator.Clip.SetDirect(Stand);

            // The player is built.
            Level.Update(0.01f);
            Assert.NotNull(Animators.Get(Hero).Player);
        }

        public Scene Level { get; } = new Scene("clips");

        public Skeleton Skeleton { get; } = new Skeleton(1);

        public AnimationClip Stand { get; } = new AnimationClip("Stand", 1.0f, true);

        public AnimationClip Clip { get; } = Rise();

        public EntityHandle Hero { get; }

        public SkeletalAnimationComponentManager Animators =>
            Level.GetSystem<SkeletalAnimationComponentManager>()!;

        public float Height()
        {
            AnimationPlayer player = Animators.Get(Hero).Player!;

            // Evaluates.
            _ = player.GetSkinningMatrices();
            return player.GetFinalPoses()[0].Position.Y;
        }

        /// A section of the stage's clip at `start`, with no blends.
        public ClipSection Section(float start)
        {
            ClipSection section = new ClipSection
            {
                Start = start,
                BlendIn = 0.0f,
                BlendOut = 0.0f,
            };
            section.Clip.SetDirect(Clip);
            return section;
        }

        public void Dispose() => Level.Dispose();
    }
}
