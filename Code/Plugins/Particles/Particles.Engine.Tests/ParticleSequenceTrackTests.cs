namespace Particles.Tests;

using Diligent.Core;
using Diligent.Scenes;
using Diligent.Sequencing;
using Xunit;

/// A sequence plays a part's particle effect for each of a particle track's sections.
public class ParticleSequenceTrackTests
{
    [Fact]
    public void AParticleTrackStartsItsPartsEffectAsASectionBeginsAndStopsItAsItEnds()
    {
        using ParticleResourceFixture fixture =
            new ParticleResourceFixture("scratch_engine_pfx_sequence");
        ParticleEffectResource record = new ParticleEffectResource();
        ParticleSystem system = record.Effect.AddSystem(64);
        system.Emitter.SpawnRate = 100.0f;
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.2f, 0.2f);
        Diligent.Content.Instance smoke = fixture.Database.RootGroup!.CreateInstance("smoke",
            "Particles.ParticleEffectResource")!;
        Assert.True(smoke.WriteObject(record).IsOk);

        using Scene scene = new Scene();
        ParticleEffectComponentManager manager =
            scene.AddSystem<ParticleEffectComponentManager>();
        EntityHandle chimney = scene.CreateEntity("Chimney");
        ref ParticleEffectComponent component = ref manager.Add(chimney);
        component.AutoPlay = false;
        component.EffectAsset = new Diligent.Resource.Ref<ParticleEffectResource>(smoke.Id);
        manager.ResolveResources(fixture.Manager);
        scene.Update(0.1f);
        Assert.False(manager.IsPlaying(chimney));

        ParticleSequenceTracks.Register();
        Sequence sequence = new Sequence();
        sequence.Bindings.Add(new SequenceBinding("Chimney"));
        ParticleSequenceTrack track = new ParticleSequenceTrack { Binding = 0 };
        Assert.Equal(0, track.AddSection(0.5f));
        sequence.Tracks.Add(track);
        sequence.Duration = 3.0f;

        SequencePlay play = new SequencePlay(scene, sequence);
        Assert.True(play.Bind("Chimney", chimney));
        play.Play();
        play.Advance(0.25f);
        scene.Update(0.1f);
        Assert.False(manager.IsPlaying(chimney));

        play.Advance(0.5f);
        scene.Update(0.1f);
        Assert.True(manager.IsPlaying(chimney));

        // Past the section's end: it stops emitting, and what is alive finishes out.
        play.Advance(1.0f);
        for (int i = 0; i < 5; i++)
        {
            scene.Update(0.1f);
        }

        Assert.False(manager.IsPlaying(chimney));
    }
}
