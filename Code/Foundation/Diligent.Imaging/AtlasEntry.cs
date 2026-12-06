namespace Diligent.Imaging;

/// One image waiting to be packed, under the name it will be found by. The image is BORROWED: the
/// caller keeps it alive until the atlas is built.
public sealed class AtlasEntry
{
    public required string Name { get; init; }

    public required ImageData Image { get; init; }
}
