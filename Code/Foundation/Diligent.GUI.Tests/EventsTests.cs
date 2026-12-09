using System.Collections.Generic;
using Xunit;

namespace Diligent.GUI.Tests;

/// Events without a scene: the names events, cursors and touch actions go by, the keys that type
/// text, a drop's effect and a drag payload's paths.
///
/// FIVE OF THE BEEF'S FIFTEEN EventsTests cases. Of the other ten, three are already covered here
/// by other files: its two popup cases by PopupPlacementTests, which has thirteen of its own, and
/// its model index case by ModelIndexTests, which asserts everything that one did. The remaining
/// seven wait on the files they test, all still Beef: four on Keymap, for KeyContextLayer,
/// ContextPredicate and the chords, two on MediaQuery, and one on ActionManager. EventsTests.bf
/// stays until those land, and these five must not be ported again.
public class EventsTests
{
    [Fact]
    public void TouchActionsReadAndWriteTheirWords()
    {
        Assert.Equal((byte)(Events.TouchPanX | Events.TouchPinchZoom),
            Events.TouchActionsNamed("pan-x pinch-zoom"));
        Assert.Equal(Events.TouchAuto, Events.TouchActionsNamed(" manipulation "));
        Assert.Equal(Events.TouchAuto, Events.TouchActionsNamed("auto"));
        Assert.Equal((byte)0, Events.TouchActionsNamed("none"));
        Assert.Null(Events.TouchActionsNamed("pan-x bogus"));
        Assert.Null(Events.TouchActionsNamed(string.Empty));

        Assert.Equal("pan-x pan-y", Written((byte)(Events.TouchPanX | Events.TouchPanY)));
        Assert.Equal("auto", Written(Events.TouchAuto));
        Assert.Equal("none", Written(0));
        Assert.Equal("pinch-zoom", Written(Events.TouchPinchZoom));
    }

    [Fact]
    public void CursorsAndEventTypesGoByTheirNames()
    {
        Assert.Equal(Cursor.NotAllowed, Events.CursorNamed("not-allowed"));
        Assert.Equal(Cursor.NoDrop, Events.CursorNamed("no-drop"));
        Assert.Equal(Cursor.Auto, Events.CursorNamed("bogus"));
        Assert.Equal("nesw-resize", Events.CursorName(Cursor.NeswResize));
        Assert.Equal("none", Events.CursorName(Cursor.None));

        Assert.True(Events.EventTypeNamed("blur", out EventType blur));
        Assert.Equal(EventType.FocusLost, blur);
        Assert.True(Events.EventTypeNamed("activate", out EventType activate));
        Assert.Equal(EventType.ItemActivate, activate);
        Assert.False(Events.EventTypeNamed("frobnicate", out _));
        Assert.Equal("click", Events.EventTypeName(EventType.MouseClick));
        Assert.Equal("entered", Events.EventTypeName(EventType.Entered));

        // No name.
        Assert.Empty(Events.EventTypeName(EventType.PositionChanged));

        Assert.Equal("pad", Events.InputKindName(InputKind.Pad));
        Assert.Equal("outside-press", Events.PopupCloseReasonName(PopupCloseReason.OutsidePress));
    }

    [Fact]
    public void TheKeysThatTypeTextAndTheModifierKeysOwnModifier()
    {
        Assert.True(Events.KeyTypesText(KeyCode.A));
        Assert.True(Events.KeyTypesText(KeyCode.Z));
        Assert.True(Events.KeyTypesText(KeyCode.Num3));
        Assert.True(Events.KeyTypesText(KeyCode.Slash));
        Assert.True(Events.KeyTypesText(KeyCode.Minus));
        Assert.True(Events.KeyTypesText(KeyCode.Keypad5));
        Assert.True(Events.KeyTypesText(KeyCode.KeypadDecimal));

        Assert.False(Events.KeyTypesText(KeyCode.KeypadEnter));
        Assert.False(Events.KeyTypesText(KeyCode.Return));
        Assert.False(Events.KeyTypesText(KeyCode.F1));
        Assert.False(Events.KeyTypesText(KeyCode.LeftShift));
        Assert.False(Events.KeyTypesText(KeyCode.CapsLock));

        Assert.Equal(Events.KeyModCtrl, Events.ModifierOfKey(KeyCode.RightCtrl));
        Assert.Equal(Events.KeyModSuper, Events.ModifierOfKey(KeyCode.LeftSuper));
        Assert.Equal(Events.KeyModNone, Events.ModifierOfKey(KeyCode.A));
    }

    [Fact]
    public void ADropTakesAnAllowedEffectElseThePreferredOne()
    {
        DragPayload payload = new DragPayload
        {
            Allowed = Events.DropEffectsCopy,
        };

        DropQuery query = new DropQuery(payload);
        Assert.Equal(DropEffect.Move, query.Preferred);

        query.Accept(DropEffect.Copy);
        Assert.Equal(DropEffect.Copy, query.Effect);

        // Not allowed: the preferred one.
        query.Accept(DropEffect.Link);
        Assert.Equal(DropEffect.Move, query.Effect);

        query.Refuse("read only");
        Assert.Equal(DropEffect.None, query.Effect);
        Assert.True(query.Refused);
        Assert.Equal("read only", query.Reason);

        Assert.Equal(Events.DropEffectsLink, Events.DropEffectFlag(DropEffect.Link));
        Assert.Equal(Events.DropEffectsNone, Events.DropEffectFlag(DropEffect.None));
    }

    [Fact]
    public void AFilesPayloadsPathsAreItsTextItemsAndACopyKeepsItsOwn()
    {
        // The Beef built each item with TextVariant, which owned a copy of the string; a C# string
        // is immutable, so the string itself is the item.
        List<object?> list = ["a.png", 3, "b.txt"];

        DragPayload payload = new DragPayload
        {
            Type = "files",
            Label = "2 files",
            Value = list,
        };

        List<string> paths = [];
        Events.DroppedPaths(payload, paths);
        Assert.Equal(2, paths.Count);
        Assert.Equal("a.png", paths[0]);
        Assert.Equal("b.txt", paths[1]);

        DragPayload copy = new DragPayload();
        copy.Set(payload);
        payload.Type = "text";

        // The copy kept what it was given, which is what the Beef's deep copy was for.
        Assert.Equal("files", copy.Type);
        Assert.Equal("2 files", copy.Label);
        Assert.Equal(Events.DropEffectsAll, copy.Allowed);

        List<string> again = [];
        Events.DroppedPaths(copy, again);
        Assert.Equal(2, again.Count);

        // No value: nothing added, and nothing taken away either.
        Events.DroppedPaths(new DragPayload(), again);
        Assert.Equal(2, again.Count);

        // Reset puts it back as a fresh one.
        copy.Reset();
        Assert.Empty(copy.Type);
        Assert.Empty(copy.Label);
        Assert.Null(copy.Value);
        Assert.Equal(Events.DropEffectsAll, copy.Allowed);
    }

    /// Not the Beef's. Its cursor table was sized by a literal 20 rather than by Cursor's count,
    /// so even its compiler would not have caught a cursor added without a name: CursorName would
    /// read past the end. The event name table is deliberately partial, since a type like
    /// PositionChanged has no scripting name, so what is asked of it is that no two entries
    /// collide and that every name it does carry goes both ways.
    [Fact]
    public void TheCursorTableCoversEveryCursorAndTheEventNamesAreUniqueBothWays()
    {
        HashSet<string> cursors = [];
        foreach (Cursor cursor in System.Enum.GetValues<Cursor>())
        {
            string name = Events.CursorName(cursor);
            Assert.False(string.IsNullOrEmpty(name));
            Assert.True(cursors.Add(name), $"two cursors share the name {name}");
            Assert.Equal(cursor, Events.CursorNamed(name));
        }

        HashSet<string> names = [];
        HashSet<EventType> types = [];
        foreach (EventType type in System.Enum.GetValues<EventType>())
        {
            string name = Events.EventTypeName(type);
            if (name.Length == 0)
            {
                continue;
            }

            Assert.True(names.Add(name), $"two event types share the name {name}");
            Assert.True(types.Add(type), $"{type} is named twice");
            Assert.True(Events.EventTypeNamed(name, out EventType found));
            Assert.Equal(type, found);
        }

        // The thirty-nine the Beef's table held.
        Assert.Equal(39, names.Count);
    }

    private static string Written(byte bits)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        Events.TouchActionsName(bits, text);
        return text.ToString();
    }
}
