using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.VFS;

/// Capability: list what is in a directory.
public interface IEnumerableFileSystem
{
    /// Appends the immediate children of a folder, where an empty folder means the mount root.
    Result Enumerate(string folder, List<DirEntry> outEntries);
}
