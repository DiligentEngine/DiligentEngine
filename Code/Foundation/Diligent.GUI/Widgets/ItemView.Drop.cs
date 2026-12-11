using System;
using System.Text;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// Dropping onto an item view: where a drop would land, what the model says about it, and the
// indicator that shows it.
//
// THE MODEL DECIDES, NOT THE VIEW. Every place the view works out is offered to the model's
// CanDrop, and the view only draws what the model accepted. The reason the model gives for a
// refusal is passed back so the pointer can show it.
//
// A ROW IS IN QUARTERS: the outer quarters mean before and after, the middle half means ONTO the
// row. Where the model refuses the place and gives no reason, the view falls back to halves, so a
// model that takes insertions but not drops-onto still works without saying anything. A refusal
// WITH a reason is final, since the model meant it.
//
// A GRID READS ACROSS, and in a right-to-left grid the fraction is flipped: `before` is the inline
// start, which is the right.
//
// A DRAG FROM THE KEYS HAS NO POINT, so it lands on the current row: onto it where the model takes
// that, else after it.
//
// THE DROP IS DECIDED AT THE QUERY AND REPLAYED AT THE RELEASE. The release asks once more through
// the query path, so what is stored is the last answer; only the effect is taken fresh from the
// release, since a modifier may have changed it.
//
// THE DRAGGED IDS ARE READ BACK FROM THE SOURCE VIEW AT DROP TIME rather than stored, because
// ModelDrop's Ids is a borrowed span. See PendingDrop in ItemView.cs.
//
// A MOVE TO ANOTHER MODEL REMOVES THE ROWS FROM THIS ONE; a move within one model has already
// moved them, which is why the target's model is compared before anything is removed.

public abstract partial class ItemView
{
    protected override bool OnDragRequested(DragRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if ((DragType.Length == 0) || (m_model == null))
        {
            return false;
        }

        int item = request.FromKeyboard
            ? CurrentItem
            : ItemAt(ConvertToWorldSpace(request.Press));

        if (item < 0)
        {
            return false;
        }

        m_deferredItem = -1;
        if (!IsItemSelected(item))
        {
            SelectOnly(item);
            NotifySelectionByUser();
        }

        // The selection in item order (one row: no scan).
        m_dragIds.Clear();
        if (m_selected.Count == 1)
        {
            m_dragIds.Add(ItemIdAt(item));
        }
        else
        {
            for (int i = 0; i < ItemCount(); ++i)
            {
                if (IsItemSelected(i))
                {
                    m_dragIds.Add(ItemIdAt(i));
                }
            }
        }

        request.Payload.Type = DragType;

        // The view, weakly: a target reads its ids.
        request.Payload.Value = TakeElementRef();
        StringBuilder label = new StringBuilder();
        if (m_dragIds.Count == 1)
        {
            TypeAheadText(item, label);
        }
        else
        {
            _ = label.Append(m_dragIds.Count).Append(" items");
        }

        request.Payload.Label = label.ToString();
        request.Payload.Allowed = Events.DropEffectsCopy | Events.DropEffectsMove;
        m_onDragPayload?.Invoke(request.Payload, m_dragIds);
        return true;
    }

    protected override void OnDragQuery(DropQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (m_model == null)
        {
            return;
        }

        StringBuilder reason = new StringBuilder();
        ModelDrop drop = DropAt(query, out DropEffect effect, reason);
        if (effect == DropEffect.None)
        {
            SetDropIndicator(false, -1, DropPlace.After);
            if (reason.Length != 0)
            {
                query.Refuse(reason.ToString());
            }

            return;
        }

        query.Accept(effect);

        // The model's: a list takes text as a copy.
        query.Effect = effect;
        query.Reason = reason.ToString();

        int item = drop.Index.IsValid ? ItemOfId(m_model.IdOf(drop.Index)) : -1;
        query.Place = (int)drop.Place;
        SetDropIndicator(true, item, drop.Place);

        // What a drop now does; the release asks once more, here.
        m_lastDrop = new PendingDrop
        {
            Payload = drop.Payload,
            Index = drop.Index,
            Place = drop.Place,
            Effect = drop.Effect,
            Source = drop.Source,
            SourceView = SourceOf(query.Payload),
        };
    }

    protected override void OnDragLeave(DragEvent e) =>
        SetDropIndicator(false, -1, DropPlace.After);

    /// The drop as the last query found it; the release asked again where it landed.
    protected override void OnDrop(DragEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_model == null) || !m_dropOver)
        {
            return;
        }

        ModelDrop drop = m_lastDrop.ToDrop();

        // Only the effect is fresh: a modifier may have changed it.
        drop.Effect = e.Effect;
        SetDropIndicator(false, -1, DropPlace.After);
        m_model.Drop(drop);
    }

    protected override void OnDragEnd(DragResult result)
    {
        // Moved to another model: the rows leave this one. See the file comment.
        if ((result.Effect == DropEffect.Move) && (m_model != null) && (m_dragIds.Count != 0))
        {
            if ((result.Target is not ItemView target) || (target.Model != m_model))
            {
                m_model.RemoveIds(
                    System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_dragIds));
            }
        }

        m_dragIds.Clear();
    }

    /// The insertion line before or after a row, across a grid's cell edge, or an outline round
    /// the row a drop goes onto.
    public override void OnDrawAbove(DrawContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (!m_dropOver)
        {
            return;
        }

        PartStyle part = GetPartStyle("drop-indicator");
        Color color = part.HasBackground
            ? part.Box.BackgroundColor
            : new Color(0.31f, 0.61f, 1.0f, 1.0f);

        Rect box = ContentBounds;
        Rect row;
        if (m_dropItem < 0)
        {
            int count = ItemCount();
            row = (count > 0)
                ? ItemBounds(count - 1)
                : new Rect(box.X, box.Y + ContentTopInset, box.Width, 0.0f);
        }
        else
        {
            row = ItemBounds(m_dropItem);
        }

        row.X -= ScrollOffset.X;
        row.Y -= ScrollOffset.Y;

        ctx.PushClip(box);
        bool across = m_layout == ItemLayout.Grid;
        if ((m_dropPlace == DropPlace.On) && (m_dropItem >= 0))
        {
            PathBuilder pb = new PathBuilder();
            pb.MoveTo(row.X + 1.0f, row.Y + 1.0f);
            pb.LineTo(row.X + row.Width - 1.0f, row.Y + 1.0f);
            pb.LineTo(row.X + row.Width - 1.0f, row.Y + row.Height - 1.0f);
            pb.LineTo(row.X + 1.0f, row.Y + row.Height - 1.0f);
            pb.Close();
            ctx.VG.StrokePath(pb.ToPath(), color, new StrokeStyle(2.0f));
        }
        else
        {
            bool before = (m_dropPlace == DropPlace.Before) && (m_dropItem >= 0);

            // `before` is the inline start.
            bool left = before != IsRightToLeft;
            Rect line = across
                ? new Rect(left ? row.X - 1.0f : row.X + row.Width - 1.0f, row.Y, 2.0f,
                    row.Height)
                : new Rect(row.X, (before ? row.Y : row.Y + row.Height) - 1.0f, row.Width,
                    2.0f);
            ctx.VG.FillRect(new Rectangle(line.X, line.Y, line.Width, line.Height), color);
        }

        ctx.PopClip();
    }

    /// The item view a payload's value names, weakly, or null.
    private static ItemView? SourceOf(DragPayload payload)
    {
        if (payload.Value is not Node.ElementRef weak)
        {
            return null;
        }

        return (weak.Table != null)
            ? weak.Table.Resolve(weak.Slot, weak.Generation) as ItemView
            : null;
    }

    /// Where a drop at the query's point lands, as the model hears it. See the file comment.
    private ModelDrop DropAt(DropQuery query, out DropEffect effect, StringBuilder reason)
    {
        effect = DropEffect.None;

        // new, not default: ModelDrop's own comment says why, and defaulting it skipped the very
        // constructor that comment is about.
        ModelDrop drop = new ModelDrop();
        drop.Payload = query.Payload;
        drop.Effect = query.Preferred;

        // From an item view: its dragged rows and its model.
        ItemView? source = SourceOf(query.Payload);
        if (source != null)
        {
            drop.Ids = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
                source.m_dragIds);
            drop.Source = source.m_model;
        }

        // From the keys: the current row. See the file comment.
        if (query.FromKeyboard)
        {
            int current = CurrentItem;
            drop.Index = (current >= 0) ? ItemToModelIndex(current) : new ModelIndex();
            drop.Place = (current >= 0) ? DropPlace.On : DropPlace.After;
            effect = m_model!.CanDrop(drop, reason);
            if ((effect == DropEffect.None) && (reason.Length == 0) && (current >= 0))
            {
                drop.Place = DropPlace.After;
                effect = m_model.CanDrop(drop, reason);
            }

            return drop;
        }

        int item = ItemAt(ConvertToWorldSpace(query.Local));
        if (item < 0)
        {
            // Past the rows: the end.
            drop.Index = new ModelIndex();
            drop.Place = DropPlace.After;
            effect = m_model!.CanDrop(drop, reason);
            return drop;
        }

        drop.Index = ItemToModelIndex(item);

        // Where in the row: quarters at the edges, the middle onto it. See the file comment.
        Rect b = ItemBounds(item);
        Float2 content = new Float2(query.Local.X + ScrollOffset.X,
            query.Local.Y + ScrollOffset.Y);
        bool across = m_layout == ItemLayout.Grid;
        float at = across
            ? (content.X - b.X) / Diligent.Core.Math.Max(1.0f, b.Width)
            : (content.Y - b.Y) / Diligent.Core.Math.Max(1.0f, b.Height);
        if (across && IsRightToLeft)
        {
            // `before` is the inline start, which is the right.
            at = 1.0f - at;
        }

        drop.Place = (at < 0.25f)
            ? DropPlace.Before
            : ((at > 0.75f) ? DropPlace.After : DropPlace.On);
        effect = m_model!.CanDrop(drop, reason);

        // A place the model refuses without a reason falls back to the halves.
        if ((effect == DropEffect.None) && (reason.Length == 0))
        {
            drop.Place = (drop.Place == DropPlace.On)
                ? ((at < 0.5f) ? DropPlace.Before : DropPlace.After)
                : DropPlace.On;
            effect = m_model.CanDrop(drop, reason);
        }

        return drop;
    }

    private void SetDropIndicator(bool over, int item, DropPlace place)
    {
        if ((over == m_dropOver) && (item == m_dropItem) && (place == m_dropPlace))
        {
            return;
        }

        m_dropOver = over;
        m_dropItem = item;
        m_dropPlace = place;
        Invalidate();
    }
}
