using System;
using System.Globalization;
using Diligent.GUI;

namespace Diligent.Editor.App;

/// One asset or group as the Assets panel draws it: a tile's picture (its thumbnail once there is
/// one, its type's glyph till then, the star in a corner, a stale or failed badge in another) over
/// its name, or a list row's glyph, its name and what it is on one baseline (what it is at the end),
/// then its badge, its Always Export icon and star, on every row, lit when so and greyed when not (a
/// tile marks Always Export with a dot in its picture's corner). Its class (`asset-tile` or
/// `asset-row`) says which, and a group's has `group` too; the sheet draws the rest.
[GuiReflect]
public partial class AssetCell : UIWidget
{
    private readonly bool m_tile;

    // The tree's: the cell holds its parts and never lets one go. A tile's glyph, badge and star are
    // in its picture (m_thumb); a row's are its own.
    private readonly Panel? m_thumb;

    /// A row's name and kind.
    private readonly Panel? m_text;

    private readonly GUI.Image m_glyph;

    /// A tile's thumbnail; null on a row.
    private readonly GUI.Image? m_picture;

    private readonly Label m_name;
    private readonly Label m_kind;
    private readonly Label m_badge;

    /// A row's Always Export icon; null on a tile.
    private readonly GUI.Image? m_exportIcon;

    /// A tile's Always Export mark; null on a row.
    private readonly Panel? m_exportMark;

    private readonly GUI.Image m_star;

    /// The classes on the glyph and the badge now, taken off when they change.
    private string m_glyphClass = string.Empty;
    private string m_badgeClass = string.Empty;

    public AssetCell(bool tile)
    {
        m_tile = tile;
        AddClass(tile ? "asset-tile" : "asset-row");
        Node glyphHolder = this;
        if (tile)
        {
            m_thumb = Part<Panel>(this, "asset-thumb");
            glyphHolder = m_thumb;
        }

        Node marks = tile ? m_thumb! : this;
        m_glyph = Part<GUI.Image>(glyphHolder, tile ? "asset-glyph" : "row-icon");
        if (tile)
        {
            m_picture = Part<GUI.Image>(m_thumb!, "asset-picture");
            m_picture.Displayed = false;
        }

        // A row's name and kind share a baseline, the kind at the end, right-aligned (each row's
        // ends in the same place, its badge and star in columns after it).
        Node textHolder = this;
        if (!tile)
        {
            m_text = Part<Panel>(this, "asset-row-text");
            textHolder = m_text;
        }

        m_name = Part<Label>(textHolder, tile ? "asset-name" : "row-name");
        m_kind = Part<Label>(textHolder, "row-kind");

        // A tile says what it is in its tooltip.
        m_kind.Displayed = !tile;
        m_badge = Part<Label>(marks, "badge");

        // Always Export: a mark in a tile's corner; a row's icon in a column of its own, lit when
        // it is so, greyed when not, as its star is (every row shows both, so each column lines up).
        if (tile)
        {
            m_exportMark = Part<Panel>(m_thumb!, "export-mark");
            m_exportMark.Tooltip = "Always exported";

            // Its tooltip.
            m_exportMark.HitTestVisible = true;
        }
        else
        {
            m_exportIcon = Part<GUI.Image>(this, "badge-icon");

            // Not `export`: the export dialog's class.
            m_exportIcon.AddClass("always-export");
            m_exportIcon.Source = "Editor/Icons/export.svg";
            m_exportIcon.HitTestVisible = true;
        }

        m_star = Part<GUI.Image>(marks, "badge-icon");
        m_star.AddClass("star");
        m_star.Source = "Editor/Icons/star.svg";
        m_star.Tooltip = "Favourite";
        if (!tile)
        {
            m_star.HitTestVisible = true;
        }
    }

    public string Name => m_name.Text;

    public string Kind => m_kind.Text;

    public string Glyph => m_glyph.Source;

    /// The class tinting the glyph now; empty: none.
    public string GlyphClass => m_glyphClass;

    /// The badge's text, shown or not (ShowsBadge).
    public string Badge => m_badge.Text;

    public string BadgeClass => m_badgeClass;

    public bool ShowsBadge => m_badge.Displayed && m_badge.Visible;

    /// A tile's star shows; a row's is lit.
    public bool ShowsStar => m_tile ? m_star.Displayed : m_star.HasClass("on");

    /// Marked always exported: a tile's corner mark shown, a row's icon lit.
    public bool ShowsAlwaysExport =>
        m_tile ? m_exportMark!.Displayed : m_exportIcon!.HasClass("on");

    /// A tile's Always Export mark, a row's icon: the part that shows it.
    public UIWidget AlwaysExportPart => m_tile ? m_exportMark! : m_exportIcon!;

    public bool IsTile => m_tile;

    /// A tile showing its thumbnail; a row never does.
    public bool ShowsPicture => m_tile
        ? ((m_picture != null) && m_picture.Displayed && (m_picture.Drawable != null))
        : m_glyph.HasClass("row-picture");

    /// Its type's glyph shown: a row's always, a tile's until its thumbnail.
    public bool ShowsGlyph => m_glyph.Displayed;

    public Label NameLabel => m_name;

    public Label KindLabel => m_kind;

    public void Show(Shown shown)
    {
        SwapClass(m_glyph, ref m_glyphClass, shown.GlyphClass);

        // A tile shows the asset's picture once there is one, its type's glyph till then; a row,
        // the picture small in its icon's place.
        bool pictured = (m_picture != null) && (shown.Picture != null);
        if (m_picture != null)
        {
            if (m_picture.Drawable != shown.Picture)
            {
                m_picture.SetDrawable(shown.Picture);
            }

            m_picture.Displayed = pictured;
        }

        if (!m_tile && (shown.Picture != null))
        {
            if (m_glyph.Drawable != shown.Picture)
            {
                m_glyph.SetDrawable(shown.Picture);
            }

            m_glyph.AddClass("row-picture");
        }
        else
        {
            m_glyph.RemoveClass("row-picture");
            m_glyph.Source = shown.Glyph;
        }

        m_glyph.Displayed = !pictured;
        m_name.Text = shown.Name;
        m_kind.Text = shown.Kind;
        SwapClass(m_badge, ref m_badgeClass, shown.BadgeClass);
        m_badge.Text = shown.Badge;

        // A tile marks only what needs a look (stale, failed); a row says each state, its badge
        // keeping its column when it has none, its Always Export and star lit or greyed.
        if (m_tile)
        {
            m_badge.Displayed = (shown.Badge.Length > 0) && (shown.BadgeClass != "success");
            m_star.Displayed = shown.Favourite;
            m_exportMark!.Displayed = shown.AlwaysExported;
        }
        else
        {
            m_badge.Visible = shown.Badge.Length > 0;
            m_badge.Displayed = !shown.HidesStateColumns;
            m_exportIcon!.Displayed = !shown.HidesStateColumns;
            Lit(m_exportIcon, shown.AlwaysExported);
            m_exportIcon.Tooltip = shown.AlwaysExported
                ? "Always exported"
                : "Exported when something it ships uses it";
            Lit(m_star, shown.Favourite);
            m_star.Tooltip = shown.Favourite ? "Favourite" : "Not a favourite";
        }

        if (shown.Group)
        {
            AddClass("group");
        }
        else
        {
            RemoveClass("group");
        }

        if (!m_tile)
        {
            Tooltip = string.Empty;
        }
        else if (shown.Kind.Length == 0)
        {
            // A group: its folder says what it is.
            Tooltip = shown.Name;
        }
        else
        {
            Tooltip = string.Create(CultureInfo.InvariantCulture,
                $"{shown.Name} ({shown.Kind})");
        }
    }

    /// A part of class `cls` in `holder`: a press on it is the cell's.
    private static T Part<T>(Node holder, string cls)
        where T : UIWidget, new()
    {
        T part = new T();
        part.AddClass(cls);
        part.HitTestVisible = false;
        holder.AddChild(part);
        return part;
    }

    /// `widget`'s class `now` (empty: none) in place of the one it had, `held`, which becomes it.
    private static void SwapClass(UIWidget widget, ref string held, string now)
    {
        if (held.Length > 0)
        {
            widget.RemoveClass(held);
        }

        held = now;
        if (held.Length > 0)
        {
            widget.AddClass(held);
        }
    }

    private static void Lit(GUI.Image icon, bool on)
    {
        if (on)
        {
            icon.AddClass("on");
        }
        else
        {
            icon.RemoveClass("on");
        }
    }

    /// What a cell shows.
    public struct Shown
    {
        public Shown()
        {
        }

        public string Glyph { get; set; } = string.Empty;

        /// Its category's tint ("cat-rendering"); empty: the plain icon colour.
        public string GlyphClass { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        /// What it is: its type's display name, or a group's count.
        public string Kind { get; set; } = string.Empty;

        /// "Cooked", "Stale", "Failed"; empty: none.
        public string Badge { get; set; } = string.Empty;

        /// success, warning, danger.
        public string BadgeClass { get; set; } = string.Empty;

        public bool Favourite { get; set; }

        /// An export takes it (a group: all it holds) whatever reaches it.
        public bool AlwaysExported { get; set; }

        public bool Group { get; set; }

        /// A row without its badge and Always Export columns: a picker's, which asks neither.
        public bool HidesStateColumns { get; set; }

        /// Its thumbnail, in its glyph's place (a tile's and a row's); null: none yet.
        public Drawable? Picture { get; set; }
    }
}
