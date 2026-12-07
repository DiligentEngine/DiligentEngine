using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Animation.Resource;

/// Builds a cooked skeleton into the runtime hierarchy a player poses.
///
/// PURELY CPU: bones and matrices, with nothing to upload.
///
/// The Beef deleted the record it read, and deleted it separately when it turned out to be
/// something else stored under this type name. A C# record is collected, so the two paths
/// collapse into one pattern match: anything that is not this record is "not a skeleton" rather
/// than a skeleton that failed to read.
public sealed class SkeletonFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<Skeleton>();

    public Type CookedType => typeof(SkeletonSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => Build(instance);

    public object? DecodeStage(Instance instance) => Build(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static Skeleton? Build(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        ISerializable? stored = instance.ReadObject();
        if (stored is not SkeletonSource source)
        {
            return null;
        }

        Skeleton skeleton = new Skeleton();
        source.FillSkeleton(skeleton);
        return skeleton;
    }
}

/// Builds a cooked clip into the runtime one a player samples. PURELY CPU.
public sealed class AnimationClipFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<AnimationClip>();

    public Type CookedType => typeof(AnimationClipSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => Build(instance);

    public object? DecodeStage(Instance instance) => Build(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static AnimationClip? Build(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        ISerializable? stored = instance.ReadObject();
        if (stored is not AnimationClipSource source)
        {
            return null;
        }

        AnimationClip clip = new AnimationClip();

        // A malformed record binds NOTHING rather than a clip that is quietly short of keyframes:
        // the caller can see a missing resource, not a subtly wrong animation.
        return source.FillClip(clip) ? clip : null;
    }
}

/// Builds a cooked graph, binding each node's clip through the manager.
///
/// SYNCHRONOUS ONLY: those binds are what record the graph to clip edges, and an edge is the
/// manager's to write on the thread that owns it. A clip binds asynchronously on its own.
public sealed class AnimationGraphFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<AnimationGraph>();

    public Type CookedType => typeof(AnimationGraphSource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        ISerializable? stored = instance.ReadObject();
        if (stored is not AnimationGraphSource source)
        {
            return null;
        }

        AnimationGraph graph = new AnimationGraph();
        source.BuildInto(manager, graph);
        return graph;
    }
}
