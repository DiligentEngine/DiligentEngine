using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core.Serialization;
using Diligent.Scenes.Resource;
using Diligent.Scenes;
using Diligent.Sprites;
using Diligent.Sprites.Resource;
using Xunit;

namespace Diligent.Engine.Render.Tests;

/// A sprite animator playing its sprite's atlas clips through a running scene.
public sealed class SpriteAnimatorTests
{
    private sealed class Heard : IEntityEventSink
    {
        public readonly List<string> Events = [];

        public void OnEntityEvent(Scene scene, EntityEvent entityEvent)
        {
            List<string> parts = [entityEvent.Name];
            foreach (EntityEventArg arg in entityEvent.Args)
            {
                parts.Add(arg.String);
            }

            Events.Add(string.Join(' ', parts));
        }
    }

    private static SpriteAtlas Atlas() => new SpriteAtlas(new SpriteAtlasSource
    {
        Frames =
        [
            new SpriteFrame("w0", 0, 0, 8, 8), new SpriteFrame("w1", 8, 0, 8, 8),
            new SpriteFrame("w2", 16, 0, 8, 8), new SpriteFrame("w3", 24, 0, 8, 8),
            new SpriteFrame("idle", 32, 0, 8, 8),
        ],
        Clips =
        [
            new SpriteClip
            {
                Name = "attack",
                Frames = ["w0", "w1", "w2", "w3"],
                SecondsPerFrame = 0.25f,
                Loop = false,
                Events = [new SpriteClipEvent(0, "swing"), new SpriteClipEvent(2, "hit")],
            },
            new SpriteClip { Name = "idle", Frames = ["idle"], SecondsPerFrame = 0.5f },
        ],
    }, default);

    [Fact]
    public void AnAnimatorPlaysItsClipOnTheSpriteRaisingItsEventsAndItsEnd()
    {
        using Scene scene = new Scene("world");
        SpriteComponentManager sprites = scene.AddSystem<SpriteComponentManager>();
        SpriteAnimatorComponentManager animators =
            scene.AddSystem<SpriteAnimatorComponentManager>();
        Heard heard = new Heard();
        scene.AddEntityEventSink(heard);

        EntityHandle hero = scene.CreateEntity("Hero");
        sprites.Add(hero).Atlas.SetDirect(Atlas());
        animators.Add(hero).Clip = "attack";

        // Still: nothing plays, the sprite keeps what it was given.
        scene.SetSimulationEnabled(false);
        scene.Update(0.1f);
        Assert.Equal(string.Empty, sprites.Get(hero).Frame);
        Assert.False(animators.IsPlaying(hero));

        scene.SetSimulationEnabled(true);
        scene.Update(0.1f);
        Assert.True(animators.IsPlaying(hero));
        Assert.Equal("attack", animators.PlayingClip(hero));
        Assert.Equal("w0", sprites.Get(hero).Frame);
        Assert.Equal(["spriteEvent swing attack"], heard.Events);

        scene.Update(0.5f);
        Assert.Equal("w0", sprites.Get(hero).Frame); // the frame the tick began on
        Assert.Equal(["spriteEvent swing attack", "spriteEvent hit attack"], heard.Events);

        heard.Events.Clear();
        scene.Update(0.5f);
        Assert.True(animators.HasEnded(hero));
        Assert.Equal("w3", sprites.Get(hero).Frame);
        Assert.Equal(["spriteFinished attack"], heard.Events);

        // Ended, it holds.
        heard.Events.Clear();
        scene.Update(0.5f);
        Assert.Equal("w3", sprites.Get(hero).Frame);
        Assert.Empty(heard.Events);

        // Another clip by name, looping.
        animators.Play(hero, "idle");
        scene.Update(2.0f);
        scene.Update(2.0f);
        Assert.True(animators.IsPlaying(hero));
        Assert.Equal("idle", sprites.Get(hero).Frame);

        animators.Stop(hero);
        Assert.Equal(SpriteAnimatorState.Idle, animators.StateOf(hero));

        // A clip the atlas does not have stops the animator.
        animators.Play(hero, "dance");
        scene.Update(0.1f);
        Assert.False(animators.IsPlaying(hero));
        Assert.Equal("idle", sprites.Get(hero).Frame);
    }

    [Fact]
    public void AnAnimatorNotToPlayOnStartWaitsForPlay()
    {
        using Scene scene = new Scene("world");
        SpriteComponentManager sprites = scene.AddSystem<SpriteComponentManager>();
        SpriteAnimatorComponentManager animators =
            scene.AddSystem<SpriteAnimatorComponentManager>();
        EntityHandle hero = scene.CreateEntity("Hero");
        sprites.Add(hero).Atlas.SetDirect(Atlas());
        ref SpriteAnimatorComponent animator = ref animators.Add(hero);
        animator.Clip = "attack";
        animator.PlayOnStart = false;
        animator.Speed = 2.0f;

        scene.Update(0.1f);
        Assert.False(animators.IsPlaying(hero));

        animators.Play(hero);
        scene.Update(0.3f);
        scene.Update(0.1f);

        // Twice as fast: 0.6 seconds of clip in, the third frame.
        Assert.Equal("w2", sprites.Get(hero).Frame);
    }

    /// A scene carries its animators: the authored clip, speed and start, none of the play.
    [Fact]
    public void AnAnimatorIsSavedWithItsScene()
    {
        Core.IO.MemoryStream blob = new Core.IO.MemoryStream();
        using (Scene scene = new Scene())
        {
            SpriteAnimatorComponentManager animators =
                scene.AddSystem<SpriteAnimatorComponentManager>();
            ref SpriteAnimatorComponent animator = ref animators.Add(scene.CreateEntity("Hero"));
            animator.Clip = "attack";
            animator.Speed = 1.5f;
            animator.PlayOnStart = false;
            animator.Time = 3.0f;

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, scene);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = new Scene();
        SpriteAnimatorComponentManager read = loaded.AddSystem<SpriteAnimatorComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, loaded);
        Assert.True(reader.IsOk);

        EntityHandle owner = EntityHandle.Invalid;
        read.ForEach((in SpriteAnimatorComponent component, EntityHandle entity) => owner = entity);
        Assert.True(owner.IsAssigned);
        ref readonly SpriteAnimatorComponent animatorRead = ref read.Get(owner);
        Assert.False(Unsafe.IsNullRef(in animatorRead));
        Assert.Equal("attack", animatorRead.Clip);
        Assert.Equal(1.5f, animatorRead.Speed);
        Assert.False(animatorRead.PlayOnStart);
        Assert.Equal(0.0f, animatorRead.Time); // runtime only
    }
}
