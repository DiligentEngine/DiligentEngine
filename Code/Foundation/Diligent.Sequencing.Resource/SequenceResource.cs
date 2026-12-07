using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Sequencing.Resource;

/// The runtime product: a sequence, shared and unchanged by every play of it.
public sealed class SequenceResource
{
    public Sequence Sequence { get; set; } = new Sequence();
}

/// The cooked form: the sequence as Sequence.Serialize writes it (each track as its kind's type
/// name and fields).
public sealed class SequenceSource : ISerializable
{
    public Sequence Sequence { get; set; } = new Sequence();

    public void Serialize(ISerializer ar) => Sequence.Serialize(ar);
}

/// Loads a cooked SequenceSource into a SequenceResource and binds what its tracks refer to.
public sealed class SequenceFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<SequenceResource>();

    public Type CookedType => typeof(SequenceSource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not SequenceSource source)
        {
            return null;
        }

        // The source's sequence moves into the product whole. The Beef swapped them so its own
        // destructor would delete an empty one; handing the reference over is the whole of that
        // here, and the source is left with a fresh sequence so nothing reads a moved one.
        SequenceResource product = new SequenceResource
        {
            Sequence = source.Sequence,
        };
        source.Sequence = new Sequence();

        foreach (SequenceTrack track in product.Sequence.Tracks)
        {
            track?.ResolveResources(manager);
        }

        return product;
    }
}

/// Registration for the sequence resource: the cooked source, the resource and the nested track
/// kind, besides the sequence library's own kinds.
public static class SequenceResources
{
    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory the engine
    /// composition creates from.
    public static ResourceModule Module => s_module ??= new ResourceModule("sequence",
        () => RegisterAll(),
        [ResourceFactoryDesc.ByDefault<SequenceResource, SequenceSource, SequenceFactory>()]);

    /// The source into the global registry unless another is given. The track kinds always go
    /// into the global one, where a sequence's reader finds them.
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(TypeId.Of("Diligent.Sequencing.Resource.SequenceSource"),
            () => new SequenceSource());
        SequenceTracks.RegisterTypes();
        SequenceTracks.Register<NestedSequenceTrack>();
    }
}
