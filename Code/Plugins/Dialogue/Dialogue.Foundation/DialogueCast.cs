using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Dialogue;

/// A mood a speaker's lines may name, and its portrait (a texture; nil uses the speaker's).
[DisplayName("Mood")]
[Serialized]
public sealed partial class DialogueMood
{
    [DisplayName("Name")]
    public string Name = string.Empty;

    [DisplayName("Portrait")]
    [References("Diligent.Texture.Resource.Texture")]
    public Guid Portrait;

    public DialogueMood()
    {
    }

    public DialogueMood(string name, Guid portrait)
    {
        Name = name;
        Portrait = portrait;
    }

}

/// One speaker: who a conversation's lines name, how the box shows them, and what they play.
[DisplayName("Speaker")]
[Serialized]
public sealed partial class DialogueSpeaker
{
    [DisplayName("Id")]
    [Description("What a conversation's lines name the speaker by: one word")]
    public string Id = string.Empty;

    [DisplayName("Shown Name")]
    [Description("The name the box shows; empty shows none")]
    public string ShownName = string.Empty;

    /// The box shows a name plate, tinted PlateColor.
    [DisplayName("Name Plate")]
    public bool Plate = true;

    [DisplayName("Plate Color")]
    [AsColor]
    public Float4 PlateColor = new Float4(0.5f, 0.5f, 0.5f, 1.0f);

    [DisplayName("Portrait")]
    [Description("For a mood without a portrait of its own")]
    [References("Diligent.Texture.Resource.Texture")]
    public Guid Portrait;

    /// A clip played while the speaker's line shows.
    [DisplayName("Talk Clip")]
    [References("Diligent.Animation.AnimationClip")]
    public Guid Talk;

    /// A sound played as the text types.
    [DisplayName("Voice")]
    [References("Diligent.Audio.AudioClip")]
    public Guid Voice;

    [DisplayName("Entity")]
    [Description("The level entity that plays the speaker, by name")]
    public string Entity = string.Empty;

    [DisplayName("Moods")]
    [Description("The moods a line may name; the first is the default")]
    public List<DialogueMood> Moods = [];

    [DisplayName("Clips")]
    [Description("The animation clips a conversation may play, by name")]
    [References("Diligent.Animation.AnimationClip")]
    public List<Guid> Clips = [];

    /// The mood `name`, or null.
    public DialogueMood? FindMood(string name)
    {
        foreach (DialogueMood mood in Moods)
        {
            if (mood.Name == name)
            {
                return mood;
            }
        }

        return null;
    }
}

/// The runtime product: a cast's speakers.
public sealed class DialogueCastResource
{
    public List<DialogueSpeaker> Speakers { get; } = [];

    /// The speaker `id`, or null.
    public DialogueSpeaker? Find(string id)
    {
        foreach (DialogueSpeaker speaker in Speakers)
        {
            if (speaker.Id == id)
            {
                return speaker;
            }
        }

        return null;
    }
}

/// The cooked form.
///
// 1: the first cooked form.
[Serialized(1)]
public sealed partial class DialogueCastSource
{
    public List<DialogueSpeaker> Speakers = [];
}

/// Loads a cooked DialogueCastSource into a DialogueCastResource: its speakers move in.
public sealed class DialogueCastFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<DialogueCastResource>();

    public Type CookedType => typeof(DialogueCastSource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not DialogueCastSource source)
        {
            return null;
        }

        DialogueCastResource product = new DialogueCastResource();
        product.Speakers.AddRange(source.Speakers);
        return product;
    }
}

/// The dialogue's resources: the cooked dialogue file and cast, and their factories, as the domain
/// the Engine part adds to the engine's composition when it loads.
[SerializableRegistry]
public static partial class DialogueResources
{
    private static ResourceModule? s_module;

    public static ResourceModule Module => s_module ??= new ResourceModule("dialogue",
        () => RegisterAll(),
        [
            ResourceFactoryDesc.ByDefault<DialogueResource, DialogueSource, DialogueFactory>(),
            ResourceFactoryDesc
                .ByDefault<DialogueCastResource, DialogueCastSource, DialogueCastFactory>(),
        ]);
}
