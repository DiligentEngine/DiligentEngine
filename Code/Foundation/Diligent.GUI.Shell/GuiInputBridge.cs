using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Shell;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The platform input bridge.
//
// Keeps the GUI core platform agnostic: the core EventDispatcher exposes an abstract Inject* API;
// this bridge is the ONLY place that knows about the platform input layer (Diligent.Shell). It
// translates a stream of shell InputEvents (already gated and transformed by InputSurface and
// InputRouter) into dispatcher injections, mapping platform enums to GUI enums and window space
// positions to content space through a ContentFit.
//
// The InputSurface consumption lives here, never in the core. Every platform type is written out
// in full (Diligent.Shell.KeyCode, never KeyCode), as the Beef wrote it: the GUI has enums of its
// own by those names, and seeing which side of the seam a name is on is the point of the file.
//
// WHAT THE PORT DOES DIFFERENTLY, and only where the language made it:
//
//   The Beef's five Compiler.Assert statements, which broke the BUILD when a key added to one
//   enum pulled a run out of step with the other, have no C# counterpart. The same five facts are
//   checked in BridgeTests, with the rest of the mapping, where a failure is a red test rather
//   than a red build.
//
//   An event's text arrives as UTF-8 BYTES in a fixed buffer (Diligent.Shell.EventText), where
//   the Beef made a StringView over them and the GUI read bytes throughout. The GUI reads chars
//   here, so the bridge decodes, into a buffer on the stack: text arrives a keystroke at a time
//   and nothing is allocated for it.
//
//   What the window was last told about the text input area is a tuple, not five ints compared in
//   a loop: C# compares a tuple by value.

/// Translates platform input events into EventDispatcher injections. The dispatcher, the text
/// input window, the cursor's mouse and the input kind tracker are all borrowed.
public sealed class GuiInputBridge
{
    private const float StickPress = 0.5f;
    private const float StickRelease = 0.33f;

    /// Where the window was last told the focused field types (SyncTextInputArea), and the value
    /// that is nothing told yet.
    private static readonly (int X, int Y, int Width, int Height, int CaretX) NoArea =
        (-1, -1, -1, -1, -1);

    /// The runs of keys the shell and the GUI list in the same order, each by the key it starts
    /// at on both sides.
    private static readonly Run[] Runs =
    [
        new Run(Diligent.Shell.KeyCode.F13, Diligent.Shell.KeyCode.F24, KeyCode.F13),
        new Run(Diligent.Shell.KeyCode.Minus, Diligent.Shell.KeyCode.Slash, KeyCode.Minus),
        new Run(Diligent.Shell.KeyCode.CapsLock, Diligent.Shell.KeyCode.Pause, KeyCode.CapsLock),
        new Run(
            Diligent.Shell.KeyCode.Keypad0,
            Diligent.Shell.KeyCode.KeypadDecimal,
            KeyCode.Keypad0),
        new Run(Diligent.Shell.KeyCode.LeftCtrl, Diligent.Shell.KeyCode.RightGui, KeyCode.LeftCtrl),
    ];

    /// The polled fingers as last seen.
    private readonly List<PumpedFinger> m_pumpedFingers = [];

    private readonly EventDispatcher? m_dispatcher;

    /// The window whose IME follows GUI focus (optional).
    private Diligent.Shell.IWindow? m_textInputTarget;

    /// The mouse whose cursor follows the GUI's (optional).
    private Diligent.Shell.IMouse? m_cursorTarget;

    /// The cursor last applied; Count is none yet.
    private Diligent.Shell.CursorType m_shownCursor = Diligent.Shell.CursorType.Count;

    /// The bridge hid the cursor (a pad in use).
    private bool m_cursorHidden;

    /// The host's input kind tracker (optional), and its last kind passed on.
    private Diligent.Input.InputKindTracker? m_inputKind;
    private Diligent.Input.InputKind m_passedKind = Diligent.Input.InputKind.Pointer;

    private ContentFit m_fit = new ContentFit();
    private (int X, int Y, int Width, int Height, int CaretX) m_textInputArea = NoArea;
    private bool m_hasFit;

    /// For placing touch events (SetWindowSize).
    private Float2 m_windowSize;

    /// A finger was used: the mouse may be the platform's copy of it.
    private bool m_touchSeen;

    /// The polled pointer while it was free.
    private Float2 m_lastPointer;

    /// Where it was when the lock began.
    private Float2 m_lockedAt;

    /// The polled mouse is in relative mode.
    private bool m_pointerLocked;

    /// Where the driving finger last was (content space).
    private Float2 m_lastTouchAt;

    private int m_stickX;
    private int m_stickY;

    /// The pad buttons pressed and not yet released (a bit by PadButton).
    private uint m_padArmed;

    /// The focus when the first of them went down: compared only, never followed.
    private Node? m_padArmedOn;

    public GuiInputBridge(EventDispatcher? dispatcher)
    {
        m_dispatcher = dispatcher;
    }

    /// Whether the pointer is over the GUI now (a node that takes it), for a host that polls.
    public bool IsPointerOverGui =>
        (m_dispatcher != null) && m_dispatcher.IsPointerOver(m_dispatcher.MousePosition);

    public static InputKind MapInputKind(Diligent.Input.InputKind kind) => kind switch
    {
        Diligent.Input.InputKind.Keyboard => InputKind.Keyboard,
        Diligent.Input.InputKind.Pad => InputKind.Pad,
        _ => InputKind.Pointer,
    };

    /// Map the platform key code to the GUI's platform agnostic KeyCode (as a uint). Every key the
    /// GUI or a binding names; text still arrives through TextInput (a key's code is for
    /// shortcuts, not for what it types).
    public static uint MapKey(Diligent.Shell.KeyCode key)
    {
        KeyCode mapped;
        switch (key)
        {
            case Diligent.Shell.KeyCode.Return: mapped = KeyCode.Return; break;
            case Diligent.Shell.KeyCode.Escape: mapped = KeyCode.Escape; break;
            case Diligent.Shell.KeyCode.Backspace: mapped = KeyCode.Backspace; break;
            case Diligent.Shell.KeyCode.Tab: mapped = KeyCode.Tab; break;
            case Diligent.Shell.KeyCode.Space: mapped = KeyCode.Space; break;
            case Diligent.Shell.KeyCode.Delete: mapped = KeyCode.Delete; break;
            case Diligent.Shell.KeyCode.Insert: mapped = KeyCode.Insert; break;
            case Diligent.Shell.KeyCode.Home: mapped = KeyCode.Home; break;
            case Diligent.Shell.KeyCode.End: mapped = KeyCode.End; break;
            case Diligent.Shell.KeyCode.PageUp: mapped = KeyCode.PageUp; break;
            case Diligent.Shell.KeyCode.PageDown: mapped = KeyCode.PageDown; break;
            case Diligent.Shell.KeyCode.Left: mapped = KeyCode.Left; break;
            case Diligent.Shell.KeyCode.Right: mapped = KeyCode.Right; break;
            case Diligent.Shell.KeyCode.Up: mapped = KeyCode.Up; break;
            case Diligent.Shell.KeyCode.Down: mapped = KeyCode.Down; break;
            default:
                // Letters, digits and F1 to F12: the editing shortcuts and every binding.
                uint k = (uint)key;
                if ((k >= (uint)Diligent.Shell.KeyCode.A) && (k <= (uint)Diligent.Shell.KeyCode.Z))
                {
                    mapped = Events.LetterKeys[(int)(k - (uint)Diligent.Shell.KeyCode.A)];
                }
                else if ((k >= (uint)Diligent.Shell.KeyCode.Num0)
                    && (k <= (uint)Diligent.Shell.KeyCode.Num9))
                {
                    mapped = (KeyCode)((uint)KeyCode.Num0
                        + (k - (uint)Diligent.Shell.KeyCode.Num0));
                }
                else if ((k >= (uint)Diligent.Shell.KeyCode.F1)
                    && (k <= (uint)Diligent.Shell.KeyCode.F12))
                {
                    mapped = (KeyCode)((uint)KeyCode.F1 + (k - (uint)Diligent.Shell.KeyCode.F1));
                }
                else if (key == Diligent.Shell.KeyCode.Menu)
                {
                    mapped = KeyCode.Menu;
                }
                else if (key == Diligent.Shell.KeyCode.Back)
                {
                    mapped = KeyCode.Back;
                }
                else
                {
                    mapped = MapKeyRange(key);
                }

                break;
        }

        return (uint)mapped;
    }

    /// A shell gamepad button as a keystroke's pad button; false for the d-pad and the rest.
    public static bool MapPadButton(Diligent.Shell.GamepadButton button, out PadButton outPad)
    {
        switch (button)
        {
            case Diligent.Shell.GamepadButton.South: outPad = PadButton.South; return true;
            case Diligent.Shell.GamepadButton.East: outPad = PadButton.East; return true;
            case Diligent.Shell.GamepadButton.West: outPad = PadButton.West; return true;
            case Diligent.Shell.GamepadButton.North: outPad = PadButton.North; return true;
            case Diligent.Shell.GamepadButton.Start: outPad = PadButton.Start; return true;
            case Diligent.Shell.GamepadButton.Back: outPad = PadButton.Back; return true;
            case Diligent.Shell.GamepadButton.LeftShoulder:
                outPad = PadButton.LeftShoulder;
                return true;
            case Diligent.Shell.GamepadButton.RightShoulder:
                outPad = PadButton.RightShoulder;
                return true;
            default:
                outPad = PadButton.South;
                return false;
        }
    }

    public static uint MapModifiers(Diligent.Shell.KeyModifiers mods)
    {
        uint result = 0;

        // HasAny, not HasFlag: Shift is both shift bits, and either one alone is a Shift.
        if (mods.HasAny(Diligent.Shell.KeyModifiers.Shift))
        {
            result |= Events.KeyModShift;
        }

        if (mods.HasAny(Diligent.Shell.KeyModifiers.Ctrl))
        {
            result |= Events.KeyModCtrl;
        }

        if (mods.HasAny(Diligent.Shell.KeyModifiers.Alt))
        {
            result |= Events.KeyModAlt;
        }

        if (mods.HasAny(Diligent.Shell.KeyModifiers.Gui))
        {
            result |= Events.KeyModSuper;
        }

        return result;
    }

    /// The content fit maps window and region space event positions into GUI content space.
    /// Without one, positions pass through unchanged (identity).
    public void SetContentFit(ContentFit fit)
    {
        m_fit = fit;
        m_hasFit = true;
    }

    public void ClearContentFit() => m_hasFit = false;

    /// The window's size in the coordinates its mouse reports in: touch events arrive normalized
    /// over the window, and Dispatch places them with it (without it, touch events are not
    /// forwarded). PumpFromSurface needs none: its surface places fingers.
    public void SetWindowSize(Float2 size) => m_windowSize = size;

    /// The window whose platform text input (IME) follows GUI focus. Once set, the bridge enables
    /// text input while a text editing widget holds focus and disables it otherwise, reconciled
    /// after each Dispatch and PumpFromSurface, so no per widget or per app wiring is needed. Pass
    /// null to disable the feature.
    public void SetTextInputTarget(Diligent.Shell.IWindow? window) => m_textInputTarget = window;

    /// The mouse whose cursor follows the GUI's (CSS `cursor` on the node under the pointer),
    /// reconciled after each Dispatch and PumpFromSurface. Pass null to leave the cursor alone.
    public void SetCursorTarget(Diligent.Shell.IMouse? mouse)
    {
        m_cursorTarget = mouse;

        // Apply on the next sync.
        m_shownCursor = Diligent.Shell.CursorType.Count;
    }

    /// The host's input kind tracker (Diligent.Input's, which the host updates each frame from its
    /// devices): the bridge passes each change of its kind on to the dispatcher, for what reaches
    /// no widget (a mouse moved, a stick pushed). Its kind when attached is not passed: the
    /// dispatcher starts as it does. Null detaches it.
    public void SetInputKindTracker(Diligent.Input.InputKindTracker? tracker)
    {
        m_inputKind = tracker;
        if (tracker != null)
        {
            m_passedKind = tracker.Kind;
        }
    }

    public void SyncInputKind()
    {
        if ((m_inputKind == null) || (m_dispatcher == null)
            || (m_inputKind.Kind == m_passedKind))
        {
            return;
        }

        m_passedKind = m_inputKind.Kind;
        m_dispatcher.InputKind = MapInputKind(m_passedKind);
    }

    /// The tracker's kind passed on, then the cursor: the GUI's (CSS `cursor`), hidden while it
    /// says none (a pad in use). Only a cursor the bridge hid is shown again by it, so a game that
    /// hides the cursor itself (mouse look) is left alone.
    public void SyncCursor()
    {
        SyncInputKind();
        if ((m_cursorTarget == null) || (m_dispatcher == null))
        {
            return;
        }

        Cursor wanted = m_dispatcher.Cursor;
        bool hide = wanted == Cursor.None;
        if (hide != m_cursorHidden)
        {
            m_cursorHidden = hide;
            m_cursorTarget.SetCursorVisible(!hide);
        }

        if (hide)
        {
            return;
        }

        Diligent.Shell.CursorType cursor = MapCursor(wanted);
        if (cursor == m_shownCursor)
        {
            return;
        }

        m_shownCursor = cursor;
        m_cursorTarget.SetCursor(cursor);
    }

    /// Files the OS dropped (IShell.DrainDroppedFiles): the ones for `windowId` (0: any; a drop
    /// that names no window counts as this one's), grouped by where they landed (a drop of several
    /// arrives a file at a time), each group placed in content space and handed to the dispatcher
    /// as one drop. True when something took one.
    public bool DispatchFileDrops(IReadOnlyList<Diligent.Shell.DroppedFile> drops,
        uint windowId = 0)
    {
        ArgumentNullException.ThrowIfNull(drops);

        if (m_dispatcher == null)
        {
            return false;
        }

        bool taken = false;
        int i = 0;
        while (i < drops.Count)
        {
            Diligent.Shell.DroppedFile first = drops[i];
            List<string> paths = [];
            int j = i;
            for (; (j < drops.Count) && (drops[j].Window == first.Window)
                && (drops[j].X == first.X) && (drops[j].Y == first.Y); j++)
            {
                paths.Add(drops[j].Path);
            }

            // A drop the OS names no window for (0) is taken as this one's.
            if ((windowId == 0) || (first.Window == windowId) || (first.Window == 0))
            {
                taken = m_dispatcher.InjectFileDrop(ToContent(new Float2(first.X, first.Y)), paths)
                    || taken;
            }

            i = j;
        }

        return taken;
    }

    /// Reconcile the target window's text input state with the focused node's wish. Called
    /// automatically from Dispatch and PumpFromSurface; exposed for apps that drive focus by other
    /// means.
    public void SyncTextInput()
    {
        if ((m_textInputTarget == null) || (m_dispatcher == null))
        {
            return;
        }

        bool want = m_dispatcher.WantsTextInput;
        Diligent.Shell.TextInputKind kind = m_dispatcher.IsTextInputSecret
            ? Diligent.Shell.TextInputKind.Secret
            : Diligent.Shell.TextInputKind.Text;

        // A move between a field and a password switches kind.
        if (want && (!m_textInputTarget.IsTextInputActive
            || (m_textInputTarget.ActiveTextInputKind != kind)))
        {
            m_textInputTarget.StartTextInput(kind);
        }
        else if (!want && m_textInputTarget.IsTextInputActive)
        {
            m_textInputTarget.StopTextInput();
        }

        SyncTextInputArea();
    }

    /// Tells the window where the focused field types (its line, the caret across it), in window
    /// coordinates, when that moved: the IME shows its candidates beside it.
    public void SyncTextInputArea()
    {
        // The Beef read the dispatcher here without asking whether it had one, which only held
        // because SyncTextInput had just checked. Nullable references make the check explicit.
        if ((m_textInputTarget == null) || (m_dispatcher == null)
            || !m_dispatcher.GetTextInputArea(out Rect area, out float caretX))
        {
            return;
        }

        Float2 a = new Float2(area.X, area.Y);
        Float2 b = new Float2(area.X + area.Width, area.Y + area.Height);
        Float2 caret = new Float2(area.X + caretX, area.Y);
        if (m_hasFit)
        {
            a = m_fit.FromContent(a);
            b = m_fit.FromContent(b);
            caret = m_fit.FromContent(caret);
        }

        (int X, int Y, int Width, int Height, int CaretX) shown = (
            (int)CoreMath.Min(a.X, b.X),
            (int)CoreMath.Min(a.Y, b.Y),
            (int)(CoreMath.Abs(b.X - a.X) + 0.5f),
            (int)(CoreMath.Abs(b.Y - a.Y) + 0.5f),
            (int)(caret.X - CoreMath.Min(a.X, b.X)));

        if (shown == m_textInputArea)
        {
            return;
        }

        m_textInputArea = shown;
        m_textInputTarget.SetTextInputArea(
            shown.X, shown.Y, shown.Width, shown.Height, shown.CaretX);
    }

    /// Translate one platform input event into a dispatcher injection. Returns true if the GUI
    /// used it (a handler took it, or the pointer is over a node that takes it), so a game host
    /// leaves it alone; false if the GUI did not (or the event is not routed: an unmapped button,
    /// or the platform's mouse copy of a finger, which the touch events already brought).
    /// Reconciles text input and the cursor afterwards, since a routed event (a click, a Tab) can
    /// change focus and what is under the pointer.
    public bool Dispatch(Diligent.Shell.InputEvent inputEvent)
    {
        if (m_dispatcher == null)
        {
            return false;
        }

        bool routed = true;
        switch (inputEvent.Kind)
        {
            case Diligent.Shell.InputEventKind.MouseMove:
            {
                Float2 at = ToContent(new Float2(inputEvent.X, inputEvent.Y));
                routed = !IsTouchCopy(at)
                    && m_dispatcher.InjectMouseMove(at, MapModifiers(inputEvent.Modifiers));
                break;
            }

            case Diligent.Shell.InputEventKind.MouseButtonDown:
            {
                Float2 at = ToContent(new Float2(inputEvent.X, inputEvent.Y));
                routed = !IsTouchCopy(at) && m_dispatcher.InjectMouseDown(
                    at, MapButton(inputEvent.Button), MapModifiers(inputEvent.Modifiers));
                break;
            }

            case Diligent.Shell.InputEventKind.MouseButtonUp:
            {
                Float2 at = ToContent(new Float2(inputEvent.X, inputEvent.Y));
                routed = !IsTouchCopy(at) && m_dispatcher.InjectMouseUp(
                    at, MapButton(inputEvent.Button), MapModifiers(inputEvent.Modifiers));
                break;
            }

            case Diligent.Shell.InputEventKind.TouchDown:
            case Diligent.Shell.InputEventKind.TouchMove:
            case Diligent.Shell.InputEventKind.TouchUp:
            {
                if ((m_windowSize.X <= 0.0f) || (m_windowSize.Y <= 0.0f))
                {
                    // No window size: a finger cannot be placed.
                    routed = false;
                }
                else
                {
                    Float2 at = ToContent(new Float2(
                        inputEvent.X * m_windowSize.X, inputEvent.Y * m_windowSize.Y));
                    routed = ForwardTouch(inputEvent.Kind, inputEvent.TouchId, at);
                }

                break;
            }

            case Diligent.Shell.InputEventKind.TouchCancel:
                routed = m_dispatcher.InjectTouchCancel(inputEvent.TouchId);
                break;

            case Diligent.Shell.InputEventKind.PinchBegin:
                routed = m_dispatcher.InjectPinch(EventType.GestureStart, 1.0f);
                break;

            case Diligent.Shell.InputEventKind.PinchUpdate:
                routed = m_dispatcher.InjectPinch(EventType.GestureChange, inputEvent.Value);
                break;

            case Diligent.Shell.InputEventKind.PinchEnd:
                routed = m_dispatcher.InjectPinch(EventType.GestureEnd, 1.0f);
                break;

            case Diligent.Shell.InputEventKind.MouseWheel:
                // For wheel, X and Y are the scroll delta; position is the last known cursor spot.
                routed = m_dispatcher.InjectMouseWheel(
                    m_dispatcher.MousePosition,
                    new Float2(inputEvent.X, inputEvent.Y),
                    MapModifiers(inputEvent.Modifiers));
                break;

            case Diligent.Shell.InputEventKind.KeyDown:
                routed = m_dispatcher.InjectKeyDown(
                    MapKey(inputEvent.Key), MapModifiers(inputEvent.Modifiers));
                break;

            case Diligent.Shell.InputEventKind.KeyUp:
                routed = m_dispatcher.InjectKeyUp(
                    MapKey(inputEvent.Key), MapModifiers(inputEvent.Modifiers));
                break;

            case Diligent.Shell.InputEventKind.TextInput:
            {
                Span<char> text = stackalloc char[Diligent.Shell.EventText.Length];
                routed = m_dispatcher.InjectText(TextOf(inputEvent.Text, text));
                break;
            }

            case Diligent.Shell.InputEventKind.TextEditing:
            {
                Span<char> text = stackalloc char[Diligent.Shell.EventText.Length];
                routed = m_dispatcher.InjectComposition(
                    TextOf(inputEvent.Text, text), inputEvent.EditCursor);
                break;
            }

            case Diligent.Shell.InputEventKind.GamepadButtonDown:
            case Diligent.Shell.InputEventKind.GamepadButtonUp:
                routed = DispatchPadButton(
                    inputEvent.PadButton,
                    inputEvent.Kind == Diligent.Shell.InputEventKind.GamepadButtonDown);
                break;

            case Diligent.Shell.InputEventKind.GamepadAxis:
                routed = DispatchStick(inputEvent.PadAxis, inputEvent.Value);
                break;

            default:
                routed = false;
                break;
        }

        SyncTextInput();
        SyncCursor();
        return routed;
    }

    /// Read a gated InputSurface (its mouse is already content space) and drive the dispatcher: the
    /// frame's mouse steps in order, each where it happened, then hover where the pointer is, and
    /// the wheel. The recommended path for a viewport hosted GUI, the surface handling transform
    /// and gating, and a fresh InjectMouseMove each frame keeping hover current. (Keyboard and text
    /// still come through the event based Dispatch path.)
    public void PumpFromSurface(Diligent.Shell.InputSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);

        PumpDevices(surface.Mouse, surface.Touch, surface.Keyboard);
    }

    /// PumpFromSurface's read from devices however they come (an engine's active input source,
    /// already in content space): the fingers, the mouse's steps, its place and its wheel;
    /// `keyboard` gives the wheel's modifiers. Any may be null.
    public void PumpDevices(Diligent.Shell.IMouse? mouse, Diligent.Shell.ITouch? touch,
        Diligent.Shell.IKeyboard? keyboard)
    {
        if (m_dispatcher == null)
        {
            return;
        }

        // Fingers first (in the mouse's coordinates): the first one down drives the pointer; it
        // went down, moved or lifted since the last pump.
        if (touch != null)
        {
            PumpTouch(touch);
        }

        if (mouse == null)
        {
            SyncTextInput();
            SyncCursor();
            return;
        }

        Float2 position = new Float2(mouse.X, mouse.Y);
        if (IsTouchCopy(position))
        {
            SyncTextInput();
            SyncCursor();

            // The mouse is the platform's copy of a finger this frame.
            return;
        }

        // While the pointer is locked (a viewport's mouselook: relative mode, the cursor hidden),
        // the platform still moves the position it reports, though nothing is shown there. The GUI
        // keeps the position where the lock began: what lies under the hidden pointer is neither
        // hovered nor given the release's context menu.
        if (mouse.RelativeMode)
        {
            if (!m_pointerLocked)
            {
                m_pointerLocked = true;
                m_lockedAt = m_lastPointer;
            }

            position = m_lockedAt;
        }
        else
        {
            m_pointerLocked = false;
            m_lastPointer = position;
        }

        uint modifiers = (keyboard != null) ? MapModifiers(keyboard.Modifiers) : 0;

        // The frame's moves and button changes in order, each where it happened and with the
        // modifiers held then (a Shift and click extending a text selection). Polled, a click
        // would land where the pointer ended the frame, two clicks in one frame would be one, and
        // a release then a press would arrive as a press then a release. While the pointer is
        // locked they happen where the lock began.
        foreach (Diligent.Shell.MouseStep step in mouse.Steps)
        {
            Float2 at = m_pointerLocked ? m_lockedAt : step.At;
            if (IsTouchCopy(at))
            {
                continue;
            }

            uint held = MapModifiers(step.Modifiers);
            switch (step.Kind)
            {
                case Diligent.Shell.MouseStepKind.Move:
                    _ = m_dispatcher.InjectMouseMove(at, held);
                    break;

                case Diligent.Shell.MouseStepKind.Down:
                    _ = m_dispatcher.InjectMouseDown(at, MapButton(step.Button), held);
                    break;

                case Diligent.Shell.MouseStepKind.Up:
                    _ = m_dispatcher.InjectMouseUp(at, MapButton(step.Button), held);
                    break;
            }
        }

        // Hover where the pointer is now, also on a frame it did not move: what lies under it may
        // have moved.
        _ = m_dispatcher.InjectMouseMove(position, modifiers);

        float scrollX = mouse.ScrollX;
        float scrollY = mouse.ScrollY;
        if ((scrollX != 0.0f) || (scrollY != 0.0f))
        {
            _ = m_dispatcher.InjectMouseWheel(
                position, new Float2(scrollX, scrollY), modifiers);
        }

        // A click this frame may have focused (or blurred) an editable widget.
        SyncTextInput();
        SyncCursor();
    }

    /// The GUI's cursor as the shell has it; the shell has no grab, help, copy or alias cursors,
    /// so those take the nearest it has.
    private static Diligent.Shell.CursorType MapCursor(Cursor cursor) => cursor switch
    {
        Cursor.Pointer => Diligent.Shell.CursorType.Pointer,
        Cursor.Text => Diligent.Shell.CursorType.Text,
        Cursor.Move or Cursor.Grab or Cursor.Grabbing => Diligent.Shell.CursorType.Move,
        Cursor.NotAllowed or Cursor.NoDrop => Diligent.Shell.CursorType.NotAllowed,

        // No copy or alias cursor: the preview's badge says.
        Cursor.Copy or Cursor.Alias => Diligent.Shell.CursorType.Pointer,
        Cursor.Wait => Diligent.Shell.CursorType.Wait,
        Cursor.Progress => Diligent.Shell.CursorType.Progress,
        Cursor.Crosshair => Diligent.Shell.CursorType.Crosshair,
        Cursor.EwResize => Diligent.Shell.CursorType.ResizeEW,
        Cursor.NsResize => Diligent.Shell.CursorType.ResizeNS,
        Cursor.NwseResize => Diligent.Shell.CursorType.ResizeNWSE,
        Cursor.NeswResize => Diligent.Shell.CursorType.ResizeNESW,
        _ => Diligent.Shell.CursorType.Default,
    };

    /// The shell's MouseButton order is Left, Middle, Right: map explicitly, not by value.
    private static MouseButton MapButton(Diligent.Shell.MouseButton button) => button switch
    {
        Diligent.Shell.MouseButton.Left => MouseButton.Left,
        Diligent.Shell.MouseButton.Right => MouseButton.Right,
        Diligent.Shell.MouseButton.Middle => MouseButton.Middle,
        Diligent.Shell.MouseButton.X1 => MouseButton.X1,
        Diligent.Shell.MouseButton.X2 => MouseButton.X2,
        _ => MouseButton.Left,
    };

    /// The rest of the keyboard: runs of keys the shell and the GUI list in the same order. The
    /// Beef asserted each run's length at COMPILE time, so a key added to one list broke the build
    /// rather than the map; BridgeTests checks the same five facts.
    private static KeyCode MapKeyRange(Diligent.Shell.KeyCode key)
    {
        uint k = (uint)key;
        foreach (Run run in Runs)
        {
            if ((k >= (uint)run.First) && (k <= (uint)run.Last))
            {
                return (KeyCode)((uint)run.To + (k - (uint)run.First));
            }
        }

        return KeyCode.Unknown;
    }

    /// An event's text, which arrives as null terminated UTF-8 bytes, decoded into `into`.
    private static ReadOnlySpan<char> TextOf(Diligent.Shell.EventText text, Span<char> into)
    {
        ReadOnlySpan<byte> bytes = text;
        int n = 0;
        while ((n < bytes.Length) && (bytes[n] != 0))
        {
            n++;
        }

        return into[..Encoding.UTF8.GetChars(bytes[..n], into)];
    }

    private static NavDirection DirectionOf(bool horizontal, int sign) => horizontal
        ? ((sign > 0) ? NavDirection.Right : NavDirection.Left)
        : ((sign > 0) ? NavDirection.Down : NavDirection.Up);

    private Float2 ToContent(Float2 windowPos)
    {
        if (!m_hasFit)
        {
            return windowPos;
        }

        // Set regardless.
        _ = m_fit.ToContent(windowPos, out Float2 result);
        return result;
    }

    /// A finger's event to the dispatcher, remembering where it was for IsTouchCopy.
    private bool ForwardTouch(Diligent.Shell.InputEventKind kind, ulong finger, Float2 at)
    {
        m_touchSeen = true;
        m_lastTouchAt = at;
        return kind switch
        {
            Diligent.Shell.InputEventKind.TouchDown => m_dispatcher!.InjectTouchDown(finger, at),
            Diligent.Shell.InputEventKind.TouchMove => m_dispatcher!.InjectTouchMove(finger, at),
            _ => m_dispatcher!.InjectTouchUp(finger, at),
        };
    }

    /// The polled fingers against the ones last seen: down when one appears, moves while it stays,
    /// up when it is gone (every finger: two make a gesture).
    private void PumpTouch(Diligent.Shell.ITouch touch)
    {
        List<PumpedFinger> now = [];
        for (int i = 0; i < touch.TouchCount; i++)
        {
            if (touch.GetTouchPoint(i, out Diligent.Shell.TouchPoint point))
            {
                now.Add(new PumpedFinger(
                    point.Id, new Float2(point.PointerX, point.PointerY)));
            }
        }

        foreach (PumpedFinger was in m_pumpedFingers)
        {
            bool stays = false;
            for (int n = 0; n < now.Count; n++)
            {
                stays = stays || (now[n].Id == was.Id);
            }

            if (!stays)
            {
                _ = ForwardTouch(Diligent.Shell.InputEventKind.TouchUp, was.Id, was.At);
            }
        }

        for (int n = 0; n < now.Count; n++)
        {
            PumpedFinger isNow = now[n];
            int was = -1;
            for (int f = 0; f < m_pumpedFingers.Count; f++)
            {
                if (m_pumpedFingers[f].Id == isNow.Id)
                {
                    was = f;
                }
            }

            if (was < 0)
            {
                _ = ForwardTouch(Diligent.Shell.InputEventKind.TouchDown, isNow.Id, isNow.At);
            }
            else if ((m_pumpedFingers[was].At.X != isNow.At.X)
                || (m_pumpedFingers[was].At.Y != isNow.At.Y))
            {
                _ = ForwardTouch(Diligent.Shell.InputEventKind.TouchMove, isNow.Id, isNow.At);
            }
        }

        m_pumpedFingers.Clear();
        m_pumpedFingers.AddRange(now);
    }

    /// The platform copies a finger into mouse events by default: a mouse event while a finger is
    /// down, or at the place a finger last was, is taken for that copy and ignored. The mouse
    /// moving anywhere else is the mouse again.
    private bool IsTouchCopy(Float2 at)
    {
        if (!m_touchSeen)
        {
            return false;
        }

        if (m_dispatcher!.IsTouchActive)
        {
            return true;
        }

        float dx = at.X - m_lastTouchAt.X;
        float dy = at.Y - m_lastTouchAt.Y;
        if ((dx * dx) + (dy * dy) <= 4.0f)
        {
            return true;
        }

        m_touchSeen = false;
        return false;
    }

    /// A gamepad: the d-pad holds a direction (focus moves, then repeats); the face, shoulder and
    /// menu buttons are keystrokes for the keymap (South activates when unbound). A button acts on
    /// its release, armed by its press with the focus unchanged since, as a click is: a game under
    /// the GUI reads the press, so a menu's Resume taken on the press would hand the game that
    /// same press (South a jump) the moment it resumes.
    private bool DispatchPadButton(Diligent.Shell.GamepadButton button, bool down)
    {
        NavDirection direction = NavDirection.Up;
        bool isDirection = true;
        switch (button)
        {
            case Diligent.Shell.GamepadButton.DPadUp: direction = NavDirection.Up; break;
            case Diligent.Shell.GamepadButton.DPadDown: direction = NavDirection.Down; break;
            case Diligent.Shell.GamepadButton.DPadLeft: direction = NavDirection.Left; break;
            case Diligent.Shell.GamepadButton.DPadRight: direction = NavDirection.Right; break;
            default: isDirection = false; break;
        }

        if (isDirection)
        {
            if (down)
            {
                m_dispatcher!.PressDirection(direction);
            }
            else
            {
                m_dispatcher!.ReleaseDirection(direction);
            }

            return true;
        }

        if (!MapPadButton(button, out PadButton pad))
        {
            return false;
        }

        uint bit = (uint)1 << (int)pad;
        if (down)
        {
            if (m_padArmed == 0)
            {
                // Compared only, never followed.
                m_padArmedOn = m_dispatcher!.FocusNode;
            }

            m_padArmed |= bit;
            return true;
        }

        bool armed = (m_padArmed & bit) != 0;
        m_padArmed &= ~bit;
        if (armed && ReferenceEquals(m_dispatcher!.FocusNode, m_padArmedOn))
        {
            m_dispatcher.InjectPadButton(pad);
        }

        return true;
    }

    /// The left stick as a d-pad: past half way it holds a direction, back under a third it lets
    /// go (the gap keeps a stick resting near the threshold from chattering). The right stick
    /// scrolls.
    private bool DispatchStick(Diligent.Shell.GamepadAxis axis, float value)
    {
        // The right stick scrolls the nearest scroller around the focus (the dispatcher's).
        if ((axis == Diligent.Shell.GamepadAxis.RightX)
            || (axis == Diligent.Shell.GamepadAxis.RightY))
        {
            Float2 stick = m_dispatcher!.ScrollStick;
            if (axis == Diligent.Shell.GamepadAxis.RightX)
            {
                stick.X = value;
            }
            else
            {
                stick.Y = value;
            }

            m_dispatcher.ScrollStick = stick;
            return true;
        }

        if ((axis != Diligent.Shell.GamepadAxis.LeftX)
            && (axis != Diligent.Shell.GamepadAxis.LeftY))
        {
            return false;
        }

        bool horizontal = axis == Diligent.Shell.GamepadAxis.LeftX;

        // -1, 0, +1.
        int held = horizontal ? m_stickX : m_stickY;
        int now = (value > StickPress)
            ? 1
            : (value < -StickPress) ? -1 : ((CoreMath.Abs(value) < StickRelease) ? 0 : held);

        if (now == held)
        {
            return true;
        }

        if (held != 0)
        {
            m_dispatcher!.ReleaseDirection(DirectionOf(horizontal, held));
        }

        held = now;
        if (horizontal)
        {
            m_stickX = held;
        }
        else
        {
            m_stickY = held;
        }

        if (held != 0)
        {
            m_dispatcher!.PressDirection(DirectionOf(horizontal, held));
        }

        return true;
    }

    /// A shell key run and the GUI key it starts at: the two list the run in the same order.
    private readonly struct Run
    {
        public Run(Diligent.Shell.KeyCode first, Diligent.Shell.KeyCode last, KeyCode to)
        {
            First = first;
            Last = last;
            To = to;
        }

        public Diligent.Shell.KeyCode First { get; }

        public Diligent.Shell.KeyCode Last { get; }

        public KeyCode To { get; }
    }

    private readonly struct PumpedFinger
    {
        public PumpedFinger(ulong id, Float2 at)
        {
            Id = id;
            At = at;
        }

        public ulong Id { get; }

        public Float2 At { get; }
    }
}
