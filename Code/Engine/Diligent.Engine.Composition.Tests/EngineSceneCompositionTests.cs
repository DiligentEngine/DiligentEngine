using System;
using System.Text;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.GUI;
using Diligent.Engine.Render;
using Diligent.Engine.Sequencing;
using Diligent.Engine.Spline;
using Diligent.Net.Replication;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;

namespace Diligent.Engine.Composition.Tests;

/// The scene surface composition root: one per domain module list whose install entries ARE the
/// domains' own Add&lt;Domain&gt;SceneManagers functions, so a manager added to a domain cannot be
/// forgotten from a parallel headless list. Guarded here: every domain is present, and the managers
/// a hand kept copy of the list has dropped in the past resolve by type.
[Collection("EngineComposition")]
public sealed class EngineSceneCompositionTests
{
    [Fact]
    public void TheFullCompositionCoversEveryDomain()
    {
        SceneComposition composition = EngineSceneComposition.Build();

        // Particles, terrain, navigation and physics: their plugins'.
        Assert.True(composition.ModuleCount == 9, $"{composition.ModuleCount} modules");

        using Scene scratch = new Scene("surface");
        EngineSceneComposition.AddAllSceneManagers(scratch);

        // Each of these is the kind that goes missing from a tool's private copy of the list.
        Assert.True(scratch.HasSystem<PropertyAnimatorComponentManager>());
        Assert.True(scratch.HasSystem<PostProcessSystem>());
        Assert.True(scratch.HasSystem<BehaviorComponentManager>());
        Assert.True(scratch.HasSystem<GuiCanvasComponentManager>());
        Assert.True(scratch.HasSystem<AudioSourceComponentManager>());
        Assert.True(scratch.HasSystem<NetworkComponentManager>());
        Assert.True(scratch.HasSystem<SplineComponentManager>());
        Assert.True(scratch.HasSystem<SequenceSystem>());

        // The runtime spawn rides the composition, so every composed scene can spawn by id.
        Assert.True(scratch.HasSystem<PrefabSpawnSystem>());

        // Serialization routing: on disk type ids resolve to their managers.
        Assert.NotNull(scratch.FindManagerBySerializationId("net.Network"));
        Assert.Null(scratch.FindManagerBySerializationId("no.such.component"));
    }

    /// Every component says what it does for its entity, a sentence the Add Component picker shows
    /// under its list: a new component without one is caught here, not in the picker.
    [Fact]
    public void EveryComponentSaysWhatItDoes()
    {
        using Scene scratch = new Scene("descriptions");
        EngineSceneComposition.AddAllSceneManagers(scratch);
        StringBuilder missing = new StringBuilder();
        int components = 0;
        scratch.ForEachManager(manager =>
        {
            Type? type = manager.ComponentType;
            if (type == null)
            {
                return;
            }

            components++;
            DescriptionAttribute? description = (DescriptionAttribute?)Attribute
                .GetCustomAttribute(type, typeof(DescriptionAttribute));
            if (string.IsNullOrEmpty(description?.Text))
            {
                _ = missing.Append(type.Name).Append(' ');
            }
        });
        // Physics' four are its plugin's.
        Assert.True(components >= 28, $"{components} component types");
        Assert.True(missing.Length == 0, $"no description: {missing}");
    }
}
