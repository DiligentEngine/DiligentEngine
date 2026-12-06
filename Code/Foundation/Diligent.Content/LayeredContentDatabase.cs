using System;
using Diligent.Core.Serialization;

namespace Diligent.Content;

/// Two databases seen as one: a PRIMARY that answers first, and a FALLBACK consulted only for a
/// record whose stored type the fall-through predicate accepts.
///
/// What an editor reads resources through: its cooked products first, and beneath them its
/// sources, for the authored records the cook never builds (a prefab document) and so only the
/// sources hold. Which stored types fall through is not decided here: the view names no type, and
/// the predicate comes from whoever reads through it (a resource manager answers from its
/// registered factories, ResourceManager.ReadsAuthoredRecord). Without a predicate nothing falls
/// through, so a source record (a texture's envelope) never reaches a reader that expects the
/// cooked form of it.
///
/// Records are answered from whichever database holds them, so an instance's object and data
/// streams read from that database's files. The tree (RootGroup) is the primary's.
///
/// Both databases are BORROWED and must outlive the view.
public sealed class LayeredContentDatabase : IContentDatabase
{
    private readonly IContentDatabase m_primary;
    private readonly IContentDatabase? m_fallback;

    /// Which stored types the fallback may answer for; null lets nothing fall through.
    ///
    /// Beef OWNED the delegate and deleted the previous one on every set; a C# delegate is
    /// collected, so setting it is the whole of it.
    private Func<string, bool>? m_fallsThrough;

    public LayeredContentDatabase(IContentDatabase primary, IContentDatabase? fallback)
    {
        ArgumentNullException.ThrowIfNull(primary);
        m_primary = primary;
        m_fallback = fallback;
    }

    public IContentDatabase Primary => m_primary;

    public IContentDatabase? Fallback => m_fallback;

    public Group RootGroup => m_primary.RootGroup;

    /// Which stored types the fallback may answer for; null lets nothing fall through.
    public void SetFallthrough(Func<string, bool>? fallsThrough) => m_fallsThrough = fallsThrough;

    public Instance? GetInstance(Guid id) =>
        m_primary.GetInstance(id) ?? Fallen(m_fallback?.GetInstance(id));

    public Instance? GetInstanceByPath(string path) =>
        m_primary.GetInstanceByPath(path) ?? Fallen(m_fallback?.GetInstanceByPath(path));

    public ISerializable? ReadObject(Guid id) => GetInstance(id)?.ReadObject();

    /// The fallback's record when its stored type falls through, else null.
    private Instance? Fallen(Instance? instance)
    {
        if (instance is null || m_fallsThrough is null)
        {
            return null;
        }

        return m_fallsThrough(instance.TypeName) ? instance : null;
    }
}
