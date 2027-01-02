namespace Diligent.VFS;

using System.Collections.Generic;

/// Per-mount notifier for content changes, polled by whoever cares.
public interface IChangeSource
{
    void Track(string locator);

    void Untrack(string locator);

    /// Appends the locators that changed since the last poll. True if any did.
    bool Poll(List<string> outChanged);
}
