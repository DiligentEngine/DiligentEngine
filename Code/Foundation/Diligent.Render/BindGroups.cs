namespace Diligent.Render;

using System;
using System.Collections.Generic;
using Diligent.RHI;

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
        DropGroupsOfDestroyedViews(device, groups, static view => view);
    }

    /// As above, for groups keyed by more than their view (a view and a sampler): `viewOf` names
    /// the view a key binds.
    public static void DropGroupsOfDestroyedViews<TKey>(IDevice device,
        Dictionary<TKey, BindGroupHandle> groups, Func<TKey, TextureViewHandle> viewOf)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(viewOf);
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(groups);

        List<TKey> dead = [];
        foreach (KeyValuePair<TKey, BindGroupHandle> entry in groups)
        {
            if (!device.IsLive(viewOf(entry.Key)))
            {
                dead.Add(entry.Key);
            }
        }

        foreach (TKey key in dead)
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
