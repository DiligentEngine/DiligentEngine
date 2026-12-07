namespace Diligent.Render;

/// What the registry knows about one category.
public struct CategoryInfo
{
    /// BORROWED in the Beef, where it was a StringView over a literal the registrant kept alive.
    /// A C# string reference carries its own lifetime, so the caller is no longer holding anything
    /// open for the registry's sake.
    public string Name;

    public SortMode Sort;

    public PassAffinity Affinity;

    public CategoryInfo()
    {
        Name = string.Empty;
        Sort = SortMode.FrontToBack;
        Affinity = PassAffinity.None;
    }

    public CategoryInfo(string name, SortMode sort, PassAffinity affinity)
    {
        Name = name;
        Sort = sort;
        Affinity = affinity;
    }
}
