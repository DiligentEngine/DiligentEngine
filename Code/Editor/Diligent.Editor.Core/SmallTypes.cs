using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;

namespace Diligent.Editor.Core;

/// User facing notification severity; the application maps these to toasts.
public enum NoticeKind : byte
{
    Info,

    Success,

    Warning,

    Error,
}

/// Writes a live asset edit back to its source through the database it is handed.
public delegate Result AssetEditPersist(ContentDatabase database);

/// A page that shows code (a shader's, a text file's): where a log line, a problem or an outside
/// request points, it shows.
public interface ICodePage
{
    /// Moves the cursor to `line` and `column` (1-based; 0 is the start) and brings it into view.
    void ShowLine(uint line, uint column);
}

/// A sink for live asset edit persistence closures, terrain sculpt and the brushes to come.
/// EditorContext implements it; the viewport tool framework holds a BORROWED sink so a domain tool
/// registers a write back to source closure WITHOUT the framework depending on the context. The
/// sink outlives every page and tool.
public interface IAssetEditSink
{
    /// `persist` is handed the source database at drain time so it captures no database handle. The
    /// edit belongs to the page whose history is `owner` (its undo is a step there): that page's
    /// save writes it, and its Discard, or its close without saving, drops it. The last edit
    /// registered per page and asset wins.
    void RegisterAssetEdit(EditorCommandStack owner, Guid assetId, AssetEditPersist persist);
}

/// Creates pages for one primary object type and, through nearest type dispatch, its subclasses
/// unless a more specific factory is registered.
public interface IEditorPageFactory
{
    /// The primary object type this factory's pages edit. NULLABLE, as the Beef's was: a factory
    /// that answers null is refused by the registry and dropped, which is how a composition root's
    /// mistake is caught rather than dispatched on.
    Type? PrimaryType { get; }

    /// A page editing `instance`. Null on failure, an unreadable object say.
    EditorPage? CreatePage(EditorContext context, Instance instance);
}

/// One step of staging an asset into the preview scene.
public enum ThumbnailStageStep : byte
{
    /// Resources still resolving: Stage again next frame.
    Pending,

    /// The scene is populated; the framing carries the view.
    Ready,

    /// Cannot stage, a missing product or an unbound resource: negative cached.
    Failed,

    /// What it shows has an asset the cook has not made yet (the generator asked for it): nothing
    /// is drawn or cached, and the job runs again when the cook finishes.
    WaitingForCook,
}

/// A single reversible edit. Every mutation the editor makes is one of these: a property set, a
/// rename, a reparent, an entity created or destroyed. Nothing mutates directly, so undo covers
/// everything.
///
/// TypeId is the merge and group identity, a stable literal like "set_property"; commands of
/// different types never merge.
public abstract class EditorCommand
{
    /// Applies the edit. False means it did nothing (an invalid target, say) and the stack DROPS
    /// the command rather than pushing it.
    public abstract bool Execute();

    /// Reverts the edit. Only called after a successful Execute.
    public abstract void Undo();

    public abstract string TypeId { get; }

    /// Absorbs THIS, the newer command, into `previous`, already on the stack with the same TypeId:
    /// typically copy the new target value into it. True when absorbed; the stack then re-executes
    /// `previous` and discards this one. A slider drag becomes one entry.
    public virtual bool MergeInto(EditorCommand previous) => false;
}

/// An ordered, deduplicated selection set with a primary element, Items[0], the gizmo pivot and
/// transform anchor, and a change event the inspector, hierarchy and gizmos subscribe to. Selection
/// is deliberately NOT undoable.
///
/// The Beef's constraint was `where bool : operator T == T`, which is how it said "comparable with
/// ==". C# says `notnull` and compares through the default equality comparer, which is the same
/// comparison for every type this holds: a content Instance by reference, since it declares no
/// equality of its own, and an EntityHandle by its value, since it declares one. `IEquatable&lt;T&gt;`
/// would have been the closer reading of the Beef's words and it rules out the Instance, which is
/// the type the editor's own selection holds.
public sealed class Selection<T>
    where T : notnull
{
    private readonly List<T> m_items = [];

    /// Fired after any change to the set.
    public Action? OnChanged { get; set; }

    public IReadOnlyList<T> Items => m_items;

    public bool IsEmpty => m_items.Count == 0;

    public int Count => m_items.Count;

    /// The primary element, the pivot: the first item. Empty is the caller's to check.
    public T Primary => m_items[0];

    public bool Contains(T item) => m_items.Contains(item);

    public void Set(T item)
    {
        m_items.Clear();
        m_items.Add(item);
        Notify();
    }

    /// Replaces the selection; duplicates removed, the first occurrence stays primary.
    public void Set(ReadOnlySpan<T> items)
    {
        m_items.Clear();
        foreach (T item in items)
        {
            if (!Contains(item))
            {
                m_items.Add(item);
            }
        }

        Notify();
    }

    public void Add(T item)
    {
        if (Contains(item))
        {
            return;
        }

        m_items.Add(item);
        Notify();
    }

    public void Remove(T item)
    {
        if (m_items.Remove(item))
        {
            Notify();
        }
    }

    /// Adds when absent, removes when present: a ctrl click.
    public void Toggle(T item)
    {
        if (Contains(item))
        {
            Remove(item);
        }
        else
        {
            Add(item);
        }
    }

    public void Clear()
    {
        if (m_items.Count == 0)
        {
            return;
        }

        m_items.Clear();
        Notify();
    }

    private void Notify() => OnChanged?.Invoke();
}

/// What the editor's filter fields find, the asset browser's and picker's and the hierarchy's and
/// entity picker's alike: a thing whose name contains the text (any case), or whose guid begins
/// with it. So a guid copied from a log line, an MCP answer or a scene file finds what it names,
/// written whole or as its first few digits, with or without braces and dashes, in any case. A
/// whole guid (FilterAsGuid) is a request for that one thing: the fields select it.
public static class SearchFilter
{
    /// Whether `text` contains `part`, any case; an empty part is in everything.
    public static bool TextContains(string text, string part)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(part);
        return (part.Length == 0)
            || (text.Contains(part, StringComparison.OrdinalIgnoreCase));
    }

    /// Whether the filter finds the thing called `name` with id `id`: an empty one finds
    /// everything; otherwise its name contains the text (any case), or its guid begins with the
    /// text's hex digits.
    public static bool NameOrGuidMatches(string name, Guid id, string filter)
    {
        if (TextContains(name, filter))
        {
            return true;
        }

        if (!GuidDigits(filter, out string digits))
        {
            return false;
        }

        string text = id.ToString();
        int matched = 0;
        foreach (char c in text)
        {
            if (matched == digits.Length)
            {
                break;
            }

            if (c == '-')
            {
                continue;
            }

            if (c != digits[matched])
            {
                return false;
            }

            matched++;
        }

        return matched == digits.Length;
    }

    /// The guid the filter spells whole (all 32 digits; braces, case and dashes aside).
    public static bool FilterAsGuid(string filter, out Guid id)
    {
        id = Guid.Empty;
        return GuidDigits(filter, out string digits) && (digits.Length == 32)
            && Guid.TryParseExact(digits, "N", out id);
    }

    private static bool IsHex(char c) =>
        char.IsAsciiDigit(c) || ((char.ToLowerInvariant(c) >= 'a') && (char.ToLowerInvariant(c) <= 'f'));

    /// The filter's hex digits, lowercased, when it reads as (part of) a guid: hex digits, dashes,
    /// braces and spaces only, at least four digits. False otherwise.
    private static bool GuidDigits(string filter, out string digits)
    {
        ArgumentNullException.ThrowIfNull(filter);
        System.Text.StringBuilder text = new System.Text.StringBuilder(filter.Length);
        foreach (char c in filter)
        {
            if (IsHex(c))
            {
                _ = text.Append(char.ToLowerInvariant(c));
            }
            else if ((c != '-') && (c != '{') && (c != '}') && (c != ' '))
            {
                digits = string.Empty;
                return false;
            }
        }

        digits = text.ToString();
        return digits.Length >= 4;
    }
}
