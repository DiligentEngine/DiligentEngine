using System;
using System.Collections.Generic;

namespace Diligent.Content;

/// What ContentDatabase.Refresh found: the records added, changed and removed by id, and the
/// envelopes it could not read yet, by path.
public sealed class ContentChanges
{
    /// A record whose envelope appeared, now in the index.
    public List<Guid> Added { get; } = [];

    /// A record whose envelope or one of its data streams changed, still in the index.
    public List<Guid> Changed { get; } = [];

    /// A record whose envelope went, out of the index now.
    public List<Guid> Removed { get; } = [];

    /// An envelope present but unreadable (one still being written, or broken): its old record is
    /// kept as it was, and a later refresh of the path tries again.
    public List<string> Unreadable { get; } = [];

    public bool IsEmpty =>
        Added.Count == 0 && Changed.Count == 0 && Removed.Count == 0 && Unreadable.Count == 0;

    public void Clear()
    {
        Added.Clear();
        Changed.Clear();
        Removed.Clear();
        Unreadable.Clear();
    }
}
