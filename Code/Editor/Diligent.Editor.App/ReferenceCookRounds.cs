using System;
using System.Collections.Generic;

namespace Diligent.Editor.App;

/// The references the cook reaches one round at a time. A reference held inside a product is known
/// only once that product is built and loaded, so each cook can reveal references no earlier one
/// could see (a terrain's splat weights, held by its product). After each cook's reload, Next takes
/// the references still unresolved and answers those that wait for the cook and no round has asked
/// for yet: they cook next. The rounds end when one adds nothing new, and then they start over, so
/// a later cook may ask again. An id asked for that still has no product after its cook is not asked
/// for again in the same rounds.
public sealed class ReferenceCookRounds
{
    private readonly HashSet<Guid> m_asked = [];

    public List<Guid> Next(IReadOnlyList<Guid> unresolved, Func<Guid, bool> waitsForCook)
    {
        ArgumentNullException.ThrowIfNull(unresolved);
        ArgumentNullException.ThrowIfNull(waitsForCook);

        List<Guid> fresh = [];
        foreach (Guid id in unresolved)
        {
            if (m_asked.Contains(id) || !waitsForCook(id))
            {
                continue;
            }

            m_asked.Add(id);
            fresh.Add(id);
        }

        if (fresh.Count == 0)
        {
            m_asked.Clear();
        }

        return fresh;
    }
}
