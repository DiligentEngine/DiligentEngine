using System;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Project.Tests;

/// A scratch directory, fresh at construction and gone at disposal.
///
/// This is what the Beef did with a test named `ZzCleanup` to sort last: xunit orders nothing, so
/// the directory belongs to a fixture the case disposes. That case therefore does not come, and the
/// suite is one shorter than the Beef's for it.
public sealed class ProjectScratch : IDisposable
{
    public ProjectScratch(string root)
    {
        Root = root;
        _ = RemoveDirectoryRecursive(root);
        Xunit.Assert.True(CreateDirectory(root));
    }

    public string Root { get; }

    public string PathOf(string name) => $"{Root}/{name}";

    public void Dispose() => RemoveDirectoryRecursive(Root);
}
