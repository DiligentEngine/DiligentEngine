namespace Diligent.Render;

/// The categories a draw can belong to, with their sort and pass rules.
///
/// Categories are ASSIGNED IDS at registration, so an extension adds one without editing the built
/// in list. The core pre registers its own at their well known ids, which is what keeps the
/// constants beside them true, and registration is idempotent by name.
///
/// One instance per process. Registration happens at start up, on one thread; the reads, which
/// happen while a draw list is being built, then need no lock.
public sealed class CategoryRegistry
{
    private static CategoryRegistry? s_instance;

    private readonly CategoryInfo[] m_info = new CategoryInfo[RenderCategories.MaxCategories];
    private ushort m_count;

    public CategoryRegistry()
    {
        // In id order, so the ids match the constants beside them.
        _ = Register("Opaque", SortMode.FrontToBack, PassAffinity.Opaque);
        _ = Register("Masked", SortMode.FrontToBack, PassAffinity.Opaque);
        _ = Register("Transparent", SortMode.BackToFront, PassAffinity.Blended);
        _ = Register("Sky", SortMode.FrontToBack, PassAffinity.None);
        _ = Register("Decal", SortMode.FrontToBack, PassAffinity.None);

        // A light is a shading input rather than something drawn.
        _ = Register("Light", SortMode.FrontToBack, PassAffinity.None);
        _ = Register("ReflectionProbe", SortMode.FrontToBack, PassAffinity.None);
        _ = Register("GUI", SortMode.BackToFront, PassAffinity.Blended);
        _ = Register("Particle", SortMode.BackToFront, PassAffinity.Blended);
        _ = Register("WorldUI", SortMode.BackToFront, PassAffinity.PostTonemap);
        _ = Register("Distortion", SortMode.BackToFront, PassAffinity.Distortion);
    }

    /// The ONE registry.
    ///
    /// Shared rather than per module: the producers register categories and the sorter reads them,
    /// and two copies would disagree about the ids, which sorts a draw into the wrong pass rather
    /// than failing.
    public static CategoryRegistry Instance => s_instance ??= new CategoryRegistry();

    public ushort Count => m_count;

    /// Idempotent by NAME: registering a name that is taken hands back the id it already has. The
    /// maximum comes back when there is no room, which a caller treats as a refusal.
    public ushort Register(string name, SortMode sort, PassAffinity affinity)
    {
        for (ushort i = 0; i < m_count; i++)
        {
            if (m_info[i].Name == name)
            {
                return i;
            }
        }

        if (m_count >= RenderCategories.MaxCategories)
        {
            return RenderCategories.MaxCategories;
        }

        ushort id = m_count;
        m_info[id] = new CategoryInfo(name, sort, affinity);
        m_count++;
        return id;
    }

    public SortMode Sort(ushort category) =>
        (category < m_count) ? m_info[category].Sort : SortMode.FrontToBack;

    public PassAffinity Affinity(ushort category) =>
        (category < m_count) ? m_info[category].Affinity : PassAffinity.None;

    public string Name(ushort category) =>
        (category < m_count) ? m_info[category].Name : string.Empty;
}
