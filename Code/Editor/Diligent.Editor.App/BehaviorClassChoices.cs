using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;

namespace Diligent.Editor.App;

/// What a behaviour class row offers: none, then the classes the game declares of the kind the slot
/// takes, by short name with the namespace beside it; and the class the row names when the game
/// does not declare it, so the row still says what it holds.
public sealed class BehaviorClassChoices
{
    public const string NoneText = "(none)";

    /// Each choice's class name, "" for none.
    private readonly List<string> m_names = [string.Empty];
    private readonly List<string> m_shown = [NoneText];

    /// The choices for a slot of `kind`, holding `current`.
    public BehaviorClassChoices(BehaviorClassCatalog catalog, BehaviorKind kind, string current)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);

        List<BehaviorClass> classes = [];
        catalog.ClassesOf(kind, classes);
        classes.Sort((a, b) =>
        {
            int byShort = string.CompareOrdinal(ShortName(a.ClassName), ShortName(b.ClassName));
            return (byShort != 0) ? byShort : string.CompareOrdinal(a.ClassName, b.ClassName);
        });

        foreach (BehaviorClass found in classes)
        {
            m_names.Add(found.ClassName);
            m_shown.Add(Shown(found.ClassName));
        }

        if ((current.Length != 0) && !m_names.Contains(current))
        {
            m_names.Add(current);
            m_shown.Add($"{current} (not found)");
        }
    }

    public int Count => m_names.Count;

    /// The choice that holds `name`; -1 for none of them.
    public int IndexOf(string name) => m_names.IndexOf(name);

    /// The class the choice `index` stands for; "" for none.
    public string NameAt(int index) => m_names[index];

    /// What the choice `index` shows.
    public string ShownAt(int index) => m_shown[index];

    /// "Holdout.Enemies.Turret" shows as "Turret (Holdout.Enemies)"; a class in no namespace by its
    /// name alone.
    public static string Shown(string className)
    {
        ArgumentNullException.ThrowIfNull(className);
        int dot = className.LastIndexOf('.');
        return (dot < 0) ? className : $"{className[(dot + 1)..]} ({className[..dot]})";
    }

    private static string ShortName(string className)
    {
        int dot = className.LastIndexOf('.');
        return (dot < 0) ? className : className[(dot + 1)..];
    }
}
