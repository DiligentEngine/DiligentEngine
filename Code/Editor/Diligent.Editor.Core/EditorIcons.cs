using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Diligent.Core;

namespace Diligent.Editor.Core;

/// A type's icon as a list row shows it: the image's source and the class that tints it.
public sealed class TypeIcon
{
    /// "Editor/Icons/Types/MeshComponent.svg", or empty: no icon anywhere.
    public string Source = string.Empty;

    /// "cat-rendering", or empty: no category, the plain icon colour.
    public string Class = string.Empty;
}

/// A type's icon, found by asking the type, never from a list of type names: the icon named after it
/// (Editor/Icons/Types/&lt;Name&gt;.svg), else its base's, up the chain, else a generic one the caller
/// names (Component, Asset). Its tint is a class a sheet styles, from the category the type declares
/// ([Category]) or its nearest base does; a type with no category keeps the plain icon colour.
///
/// A component is a struct, so its chain is ValueType and Object, which have no icons: a component
/// without its own icon takes the generic one. An asset's chain is its classes
/// (EnvironmentProfileAsset, SettingsProfileAsset, Asset).
public sealed class EditorIcons
{
    /// The folder type icons are in, relative to the editor's resources.
    public const string TypeIconFolder = "Editor/Icons/Types/";

    private readonly Func<string, bool>? m_exists;

    /// By the type, then by the fallback it was asked with. WEAK IN ITS KEYS: a type of a project's
    /// own code is let go of with its context, and a strong key kept that context alive.
    private readonly ConditionalWeakTable<Type, Dictionary<string, TypeIcon>> m_cache = new();

    /// The types ForTypeName found, by full name: only those that never unload, and no misses,
    /// since a project's type is missing until its code loads and goes when the code unloads.
    private readonly Dictionary<string, Type> m_typesByName =
        new Dictionary<string, Type>(StringComparer.Ordinal);

    /// ForTypeName's answers for a name no type has, by fallback.
    private readonly Dictionary<string, TypeIcon> m_unnamed =
        new Dictionary<string, TypeIcon>(StringComparer.Ordinal);

    /// `exists` says whether a file is there (the editor's resources answer it).
    public EditorIcons(Func<string, bool>? exists) => m_exists = exists;

    /// The class a category tints by: "cat-" and its letters and digits in lower case ("Rendering":
    /// cat-rendering; "Visual Effects": cat-visualeffects); empty when the category has neither.
    public static string CategoryClass(string category)
    {
        ArgumentNullException.ThrowIfNull(category);
        StringBuilder text = new StringBuilder("cat-");
        bool any = false;
        foreach (char c in category)
        {
            if ((c >= 'A') && (c <= 'Z'))
            {
                _ = text.Append((char)(c - 'A' + 'a'));
            }
            else if (((c >= 'a') && (c <= 'z')) || ((c >= '0') && (c <= '9')))
            {
                _ = text.Append(c);
            }
            else
            {
                continue;
            }

            any = true;
        }

        return any ? text.ToString() : string.Empty;
    }

    /// The icon of `type`: its own, else its nearest base's, else `fallback`'s (a generic type name:
    /// Component, Asset), else none; its class from the nearest category. Kept until Forget.
    public TypeIcon For(Type type, string fallback)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(fallback);
        if (!m_cache.TryGetValue(type, out Dictionary<string, TypeIcon>? known))
        {
            known = new Dictionary<string, TypeIcon>(StringComparer.Ordinal);
            m_cache.AddOrUpdate(type, known);
        }
        else if (known.TryGetValue(fallback, out TypeIcon? shown))
        {
            return shown;
        }

        TypeIcon icon = new TypeIcon();
        known[fallback] = icon;

        for (Type? t = type; (t != null) && (icon.Source.Length == 0); t = t.BaseType)
        {
            string name = t.Name;
            if (name.Length == 0)
            {
                continue;
            }

            string path = IconPath(name);
            if (Exists(path))
            {
                icon.Source = path;
            }
        }

        if ((icon.Source.Length == 0) && (fallback.Length > 0))
        {
            string path = IconPath(fallback);
            if (Exists(path))
            {
                icon.Source = path;
            }
        }

        // [Category] is not inherited, so the nearest one up the chain is looked for here.
        for (Type? t = type; (t != null) && (icon.Class.Length == 0); t = t.BaseType)
        {
            CategoryAttribute? category = (CategoryAttribute?)Attribute.GetCustomAttribute(t,
                typeof(CategoryAttribute), false);
            if (category != null)
            {
                icon.Class = CategoryClass(category.Name);
            }
        }

        return icon;
    }

    /// The icon of the type named `typeFullName` (as an importer names the asset type it makes:
    /// IFileImporter.ListedTypeName), as For finds it; `fallback`'s when no type has that name, else
    /// none. Kept until Forget.
    [RequiresUnreferencedCode(
        "Finds an asset type by the name an importer gives; see open question 6.")]
    public TypeIcon ForTypeName(string typeFullName, string fallback)
    {
        ArgumentNullException.ThrowIfNull(typeFullName);
        ArgumentNullException.ThrowIfNull(fallback);
        Type? type = null;
        if (typeFullName.Length > 0)
        {
            if (m_typesByName.TryGetValue(typeFullName, out Type? known))
            {
                type = known;
            }
            else
            {
                type = EditorPageRegistry.FindTypeByFullName(typeFullName);
                if ((type != null) && !type.Assembly.IsCollectible)
                {
                    m_typesByName[typeFullName] = type;
                }
            }
        }

        if (type != null)
        {
            return For(type, fallback);
        }

        if (m_unnamed.TryGetValue(fallback, out TypeIcon? shown))
        {
            return shown;
        }

        TypeIcon icon = new TypeIcon();
        m_unnamed[fallback] = icon;
        if (fallback.Length > 0)
        {
            string path = IconPath(fallback);
            if (Exists(path))
            {
                icon.Source = path;
            }
        }

        return icon;
    }

    /// Forgets what it found (the icon files changed on disk).
    public void Forget()
    {
        m_cache.Clear();
        m_unnamed.Clear();
    }

    private static string IconPath(string typeName) => $"{TypeIconFolder}{typeName}.svg";

    private bool Exists(string path) => (m_exists != null) && m_exists(path);
}
