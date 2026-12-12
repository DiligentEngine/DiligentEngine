using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Editor.Core;
using Diligent.GUI;

namespace Diligent.Editor.App;

// The asset slot, as the kit draws it: the referenced asset's thumbnail, or its type glyph (its
// category's tint) until it has one, its name, and its verbs: pick (the target; a click on the name
// picks too), open, reveal (in the assets browser), clear. An empty slot says "Not set" and keeps
// only pick. A verb shows only when its owner wired it; open, reveal and clear need something
// referenced. It is a drop target for an asset of a type it takes, naming why not over one it does
// not: a drop and a pick are the same assignment.

/// A reference to an asset, picked, dropped on, opened, revealed and cleared. Its looks are the
/// sheet's (`.slot`, `.slot-glyph`, `.slot-name`, `button.slot-button`, `.slot.empty`).
[GuiReflect]
public partial class AssetPickerSlot : UIWidget
{
    /// The accepted type that means any asset: a field that is genuinely untyped. An empty list
    /// takes any too; a caller that names its types spells "any" as this.
    public const string AnyAsset = "*";

    // Owned by the tree: the slot holds its children and never lets one go.
    private readonly GUI.Image m_glyph;
    private readonly Label m_name;
    private readonly Button m_pick;
    private readonly Button m_open;
    private readonly Button m_reveal;
    private readonly Button m_clear;

    private readonly List<string> m_types = [];

    private System.Action? m_onPick;
    private System.Action? m_onOpen;
    private System.Action? m_onReveal;
    private System.Action? m_onClear;
    private System.Action<Guid>? m_onDropped;

    /// The category class on the glyph now, taken off when the glyph changes.
    private string m_glyphClass = string.Empty;

    /// The type glyph's path, shown again when the thumbnail goes.
    private string m_glyphSource = string.Empty;

    /// SetPicture: shown in the glyph's place.
    private Drawable? m_picture;

    private bool m_hasValue;
    private bool m_hasGlyph;

    public AssetPickerSlot()
    {
        Tag = "assetslot";
        AddClass("slot");
        m_glyph = new GUI.Image();
        m_glyph.AddClass("slot-glyph");
        m_glyph.HitTestVisible = false;
        m_name = new Label();
        m_name.AddClass("slot-name");

        // A click on it is the slot's: pick.
        m_name.HitTestVisible = false;
        AddChild(m_glyph);
        AddChild(m_name);
        m_pick = Verb("Editor/Icons/target.svg", "Pick (or drop an asset here)", Pick);
        m_open = Verb("Editor/Icons/open.svg", "Open", () => m_onOpen?.Invoke());
        m_reveal = Verb("Editor/Icons/folder-open.svg", "Show in Assets",
            () => m_onReveal?.Invoke());
        m_clear = Verb("Editor/Icons/close.svg", "Clear", () => m_onClear?.Invoke());
        SetValue(string.Empty);
    }

    public IReadOnlyList<string> AcceptedTypes => m_types;

    public bool HasValue => m_hasValue;

    public string ShownName => m_name.Text;

    /// The thumbnail it shows, or null.
    public Drawable? Picture => m_picture;

    public Button PickButton => m_pick;

    public Button OpenButton => m_open;

    public Button RevealButton => m_reveal;

    public Button ClearButton => m_clear;

    public GUI.Image GlyphImage => m_glyph;

    /// Whether `typeName`, a dragged asset's type, is one of `accepted` (by
    /// AssetTypeNames.Matches, or AnyAsset). For an owner that checks a type itself, as a list
    /// editor's append does.
    public static bool Accepts(IReadOnlyList<string> accepted, string typeName)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        foreach (string a in accepted)
        {
            if ((a == AnyAsset) || AssetTypeNames.Matches(typeName, a))
            {
                return true;
            }
        }

        return false;
    }

    /// A refused drop's warning, naming every type the refuser takes, for an owner's toast: "brick
    /// is a TextureAsset - this field takes StaticMeshAsset or SkinnedMeshAsset". The any-asset
    /// wildcard reads as words. `noun` is what refused it ("field", "list").
    public static string RejectionText(string assetName, string typeName,
        IReadOnlyList<string> accepted, string noun)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        string label = TypeLabel(typeName);
        StringBuilder text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture,
            $"{assetName} is {Article(label)} {label} - this {noun} takes ");
        if (accepted.Count == 0)
        {
            return text.Append("no asset").ToString();
        }

        for (int i = 0; i < accepted.Count; i++)
        {
            if (i > 0)
            {
                _ = text.Append(((i + 1) == accepted.Count) ? " or " : ", ");
            }

            _ = text.Append(TypeLabel(accepted[i]));
        }

        return text.ToString();
    }

    // The verbs, each shown once wired.

    public void SetOnPick(System.Action? pick)
    {
        m_onPick = pick;
        Show();
    }

    public void SetOnOpen(System.Action? open)
    {
        m_onOpen = open;
        Show();
    }

    public void SetOnReveal(System.Action? reveal)
    {
        m_onReveal = reveal;
        Show();
    }

    public void SetOnClear(System.Action? clear)
    {
        m_onClear = clear;
        Show();
    }

    /// An asset of a type it takes was dropped on it: assign it (the pick's write). Unwired, it is
    /// no drop target.
    public void SetOnDropped(System.Action<Guid>? dropped) => m_onDropped = dropped;

    /// The asset types it takes, by name, full or short (AssetTypeNames.Matches); empty, or
    /// AnyAsset among them: any.
    public void SetAcceptedTypes(ReadOnlySpan<string> types)
    {
        m_types.Clear();
        foreach (string type in types)
        {
            m_types.Add(type);
        }
    }

    /// The asset types that may fill a reference to `target`, asked of `refs` (the builders': a
    /// texture's and a render texture's for a Texture), as the ones it takes; none when `refs`
    /// cannot say.
    public void AcceptTypesOf(ResourceRefServices? refs, Type? target)
    {
        m_types.Clear();
        refs?.AcceptedTypes?.Invoke(target, m_types);
    }

    /// What it references: the asset's name, or nothing (`name` empty).
    public void SetValue(string name)
    {
        m_hasValue = name.Length > 0;
        m_name.Text = m_hasValue ? name : "Not set";
        Show();
    }

    /// The referenced asset type's glyph, and its category's class (a tint); empty: none.
    public void SetGlyph(string path, string categoryClass = "")
    {
        if (m_glyphClass.Length > 0)
        {
            m_glyph.RemoveClass(m_glyphClass);
        }

        m_glyphClass = categoryClass;
        if (m_glyphClass.Length > 0)
        {
            m_glyph.AddClass(m_glyphClass);
        }

        m_glyphSource = path;
        if (m_picture == null)
        {
            m_glyph.Source = path;
        }

        m_hasGlyph = path.Length > 0;
        Show();
    }

    /// The glyph of a type, as EditorIcons found it (its icon and its category's class); null:
    /// none.
    public void SetGlyph(TypeIcon? icon)
    {
        if (icon == null)
        {
            SetGlyph(string.Empty, string.Empty);
        }
        else
        {
            SetGlyph(icon.Source, icon.Class);
        }
    }

    /// The referenced asset's thumbnail, drawn in the glyph's place, untinted; null: the glyph.
    public void SetPicture(Drawable? picture)
    {
        if (picture == m_picture)
        {
            return;
        }

        m_picture = picture;
        if (m_picture != null)
        {
            m_glyph.SetDrawable(m_picture);
            m_glyph.AddClass("slot-picture");
        }
        else
        {
            m_glyph.RemoveClass("slot-picture");
            m_glyph.SetDrawable(null);

            // Back to the type's glyph.
            m_glyph.Source = m_glyphSource;
        }

        Show();
    }

    /// Picks, as its target button does.
    public void Pick() => m_onPick?.Invoke();

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if ((e.Button != MouseButton.Left) || (m_onPick == null))
        {
            return;
        }

        e.Handled = true;
        Pick();
    }

    protected override void OnDragQuery(DropQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (m_onDropped == null)
        {
            return;
        }

        AssetDrag dragged = new AssetDrag();
        if (Takes(query.Payload, dragged, out string why))
        {
            query.Accept(DropEffect.Link);
            query.Reason = string.Create(CultureInfo.InvariantCulture, $"Use {dragged.Name}");
        }
        else if (dragged.Id != Guid.Empty)
        {
            // An asset it does not take, or several; another payload is not ours to refuse.
            query.Refuse(why);
        }
    }

    protected override void OnDrop(DragEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        AssetDrag dropped = new AssetDrag();
        if ((m_onDropped != null) && Takes(e.Payload, dropped, out _))
        {
            m_onDropped(dropped.Id);
        }
    }

    /// "an" before a vowel, "a" otherwise: the rejection text's article.
    private static string Article(string word)
    {
        char first = (word.Length == 0) ? 'x' : word[0];
        return "AEIOUaeiou".Contains(first, StringComparison.Ordinal) ? "an" : "a";
    }

    /// A type as the rejection text names it: the wildcard as words.
    private static string TypeLabel(string typeName) =>
        (typeName == AnyAsset) ? "any asset" : typeName;

    /// Whether it takes what `payload` carries (read into `outAsset`), and why not when not.
    private bool Takes(DragPayload payload, AssetDrag outAsset, out string outWhy)
    {
        // AnyAsset takes any, as no types at all do.
        bool any = false;
        foreach (string type in m_types)
        {
            any |= type == AnyAsset;
        }

        ReadOnlySpan<string> types = any
            ? default
            : System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_types);
        return AssetDrag.Takes(payload, types, outAsset, out outWhy);
    }

    /// A verb's button, added to the row. Borrowed: the slot holds it.
    private Button Verb(string icon, string tooltip, System.Action click)
    {
        Button button = new Button
        {
            Icon = icon,
            Tooltip = tooltip,
        };
        button.AddClass("slot-button");
        button.SetOnClick(click);
        AddChild(button);
        return button;
    }

    /// The verbs it has, the empty look.
    private void Show()
    {
        if (m_hasValue)
        {
            RemoveClass("empty");
        }
        else
        {
            AddClass("empty");
        }

        m_glyph.Displayed = m_hasValue && (m_hasGlyph || (m_picture != null));
        m_pick.Displayed = m_onPick != null;
        m_open.Displayed = (m_onOpen != null) && m_hasValue;
        m_reveal.Displayed = (m_onReveal != null) && m_hasValue;
        m_clear.Displayed = (m_onClear != null) && m_hasValue;
    }
}
