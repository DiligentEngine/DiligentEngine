using System;
using Diligent.Content;
using Diligent.Core.IO;

namespace Diligent.Audio.Resource;

/// A re-openable source over a cooked instance's own "data" stream.
///
/// Each play opens an INDEPENDENT seekable stream through the mount, whether that is a directory
/// or an archive, so two voices of one clip never share a cursor.
///
/// The content database owns the instance and outlives every product built from it, which is what
/// makes holding the instance here safe.
public sealed class ContentInstanceStreamSource : IAudioStreamSource
{
    private readonly Instance m_instance;

    public ContentInstanceStreamSource(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        m_instance = instance;
    }

    public IStream OpenStream() => m_instance.ReadData("data")!;
}
