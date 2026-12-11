using System;
using System.Collections.Generic;
using Diligent.Content;

namespace Diligent.ModelImporter;

/// Naming what an import creates when something of that name may already be there.
///
/// Re-import is the whole point: a same named instance OF THE SAME TYPE from a previous import is
/// REUSED, so its identity survives, its cooked product overwrites in place, and everything
/// pointing at it, materials, prefabs, placed scenes, follows the re-imported content instead of
/// dangling.
internal static class ClaimedInstances
{
    /// Reuses or creates the instance for a name, recording the name as taken.
    ///
    /// A name already claimed THIS run, which two source textures called the same thing produce, or
    /// one squatted by a DIFFERENT type, gets a numeric suffix rather than colliding. Names compare
    /// as the database holds them, case aside: "Skeleton" taken, "skeleton" is taken too.
    public static Instance? Claim(Group group, string @base, string typeName,
        List<string> claimed)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(claimed);

        string name = @base;
        for (uint n = 2; ; ++n)
        {
            bool taken = false;
            foreach (string c in claimed)
            {
                if (Group.NamesEqualIgnoringCase(c, name))
                {
                    taken = true;
                    break;
                }
            }

            if (!taken)
            {
                // One held in another case is another entry's: the database will not make this.
                Instance? existing = group.GetInstanceIgnoringCase(name);
                if ((existing == null)
                    || (string.Equals(existing.Name, name, StringComparison.Ordinal)
                        && string.Equals(existing.TypeName, typeName, StringComparison.Ordinal)))
                {
                    Instance? instance = existing ?? group.CreateInstance(name, typeName);
                    if (instance != null)
                    {
                        claimed.Add(name);
                    }

                    return instance;
                }
            }

            name = $"{@base}.{n}";
        }
    }
}
