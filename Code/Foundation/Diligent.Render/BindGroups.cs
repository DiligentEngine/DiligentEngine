using System;
using System.Collections.Generic;
using Diligent.RHI;

namespace Diligent.Render;

/// Bind groups kept per view.
public static class BindGroups
{
    /// Destroys the groups of `groups` whose view its owner has destroyed, and drops their
    /// entries. A group binds its view for good, so once the view goes, nothing can ask for the
    /// group again.
    ///
    /// The Beef removed through the iterator (`@entry.Remove()`), which C# forbids while
    /// enumerating a dictionary, so the dead keys are collected first and removed after.
    public static void DropGroupsOfDestroyedViews(IDevice device,
        Dictionary<TextureViewHandle, BindGroupHandle> groups)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(groups);

        List<TextureViewHandle> dead = [];
        foreach (KeyValuePair<TextureViewHandle, BindGroupHandle> entry in groups)
        {
            if (!device.IsLive(entry.Key))
            {
                dead.Add(entry.Key);
            }
        }

        foreach (TextureViewHandle key in dead)
        {
            BindGroupHandle group = groups[key];
            if (group.IsValid)
            {
                device.DestroyBindGroup(ref group);
            }

            _ = groups.Remove(key);
        }
    }
}
