using System.Collections.Generic;

namespace Diligent.Textures.Resource;

/// What the worker produced, waiting for the main thread to turn it into a GPU texture.
///
/// Both halves of a cooked texture are read off the content database, which opens independent
/// streams and whose registries are read only during a load, so both are safe to do on a worker.
/// Nothing in here touches the RHI: that is the whole point of the split.
internal sealed class DecodedTexture
{
    /// The cooked record; null for a render texture.
    public TextureResource? Record;

    /// The render texture record, when that is what was stored: no pixels, the camera that targets
    /// it draws them.
    public RenderTextureResource? RenderTarget;

    /// The cooked "data" stream.
    public List<byte> Pixels = [];
}
