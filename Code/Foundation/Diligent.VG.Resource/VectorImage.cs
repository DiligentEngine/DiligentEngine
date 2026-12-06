using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.VG.Resource;

/// The cooked form of a vector image: a validated `.svg` document. The cook loads it as the
/// renderer reads it and fails on one it cannot, then ships the text; whatever draws it parses it
/// again. Nothing in it is a UI's: a theme's icon, a game's HUD art and an editor's glyph are the
/// same record, so it needs neither the renderer nor a UI to read.
[Serialized(1)]
public sealed partial class VectorImageResource
{
    public string Svg = string.Empty;
}

/// A loaded vector image: its SVG text.
public sealed class VectorImage
{
    public string Svg { get; set; } = string.Empty;
}

/// Builds a cooked vector image record into a runtime one.
public sealed class VectorImageFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<VectorImage>();

    public Type CookedType => typeof(VectorImageResource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => Build(instance);

    public object? DecodeStage(Instance instance) => Build(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static VectorImage? Build(Instance instance)
    {
        ISerializable? stored = instance.ReadObject();
        if (stored is not VectorImageResource record)
        {
            return null;
        }

        VectorImage image = new VectorImage
        {
            Svg = record.Svg,
        };

        return image;
    }
}
