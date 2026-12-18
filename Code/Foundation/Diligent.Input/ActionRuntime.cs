using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Shell;

namespace Diligent.Input;

/// Per frame evaluation of an input map against polled devices.
///
/// The value model: bindings FOLD by largest magnitude per component, digital presses OR, dead
/// zones on a stick are circular, and an edge is exact against a frame counter rather than
/// approximated from the value.
///
/// The set model is layered on top: every enabled set evaluates, a query resolves flat by set
/// priority, and an exclusive push makes one set modal. What makes the modal case behave is HELD
/// SUPPRESSION LATCHING: an action suppressed while physically held stays released until it is
/// physically released, so closing a menu never re-fires a Fire the player has been holding down
/// through it.
public sealed class ActionRuntime
{
    /// Where an analog value starts counting as a press.
    public const float PressPoint = 0.5f;

    private readonly InputMap m_map = new InputMap();

    /// Per action, flat and parallel to (set, action) in map order.
    private readonly List<ActionState> m_states = [];
    private readonly List<bool> m_setEnabled = [];
    private readonly List<string> m_exclusiveStack = [];
    private readonly List<RefEntry> m_refs = [];
    private readonly List<RumbleRequest> m_rumble = [];

    /// ExclusiveTopSet, kept as the stack changes (queries compare no names).
    private int m_exclusiveTop = -1;

    /// From 1: an edge's frame 0 means none (EdgeSeen).
    private ulong m_frame = 1;
    private float m_timeScale = 1.0f;
    private ConsumptionMask m_consumed = new ConsumptionMask();

    /// Set by an exclusive push or pop, consumed by the next Update.
    private bool m_latchHeldOnce;
    private ulong m_bindingsVersion;

    /// A press is being taken for a binding: every action reads released.
    private bool m_listening;

    /// StopRumble: every pad, at the next Update.
    private bool m_stopRumble;

    /// SetPointerLock.
    private Float2 m_pointer;
    private bool m_hasPointer;
    private bool m_pointerLockAsked;

    /// What the last Update told the mouse.
    private bool m_pointerLockApplied;

    /// Asked and granted, as of the last Update.
    private bool m_pointerLockLocked;

    /// BORROWED, and only compared: the last Update's mouse, so a host that swaps its devices
    /// hands the lock on to the new one.
    private IMouse? m_pointerLockMouse;

    /// A lock was applied since the last ResetPointerLock.
    private bool m_pointerLockUsed;

    /// The installed copy. Read only to a caller: editing it desynchronises the state tables that
    /// are indexed against it.
    public InputMap Map => m_map;

    /// Counts up whenever what a binding resolves to may have changed (a map installed, a set
    /// enabled or disabled, an exclusive set pushed or popped): a reader of the bindings (a GUI's
    /// prompts) reads them again when it moves, rather than each frame.
    public ulong BindingsVersion => m_bindingsVersion;

    public bool IsListening => m_listening;

    public int ExclusiveDepth => m_exclusiveStack.Count;

    /// The frame counter an edge is exact against. Starts at zero, so the first Update is frame one
    /// and a state that never fired cannot look like it fired on frame zero.
    public ulong Frame => m_frame;

    public float TimeScale => m_timeScale;

    /// Whether the pointer is locked as of the last Update: asked, and granted by the host. A lock
    /// the host ended (a browser's Escape) reads false while it is still asked.
    public bool PointerLocked => m_pointerLockLocked;

    /// Where the pointer is over the game's view as of the last Update: 0 to 1 across and down from
    /// the view's top left, through the fit the game's screens read (outside 0 to 1 over a
    /// letterbox bar). On a touch screen, the first finger. Meaningful while HasPointer.
    public Float2 Pointer => m_pointer;

    /// Whether there is a pointer to read: a finger down, or a mouse over a view of known size that
    /// is not locked for mouse look.
    public bool HasPointer => m_hasPointer;

    /// Whether the last Update told the mouse to lock (granted or still waiting for it).
    public bool PointerLockApplied => m_pointerLockApplied;

    public static bool IsPointerSource(BindingSource source) =>
        (source == BindingSource.MouseButton) || (source == BindingSource.MouseAxis)
        || (source == BindingSource.MouseDelta) || (source == BindingSource.TouchButton)
        || (source == BindingSource.TouchStick) || (source == BindingSource.TouchDrag);

    public static bool IsKeyboardSource(BindingSource source) =>
        (source == BindingSource.Key) || (source == BindingSource.Composite2D);

    /// Stops every pad of devices rumbling (a run's end: no pad is left buzzing after it).
    public static void StopAllRumble(IInputSourceProvider devices)
    {
        ArgumentNullException.ThrowIfNull(devices);

        for (int i = 0; i < devices.GamepadCount; i++)
        {
            devices.GetGamepad(i)?.SetRumble(0.0f, 0.0f, 0);
        }
    }

    /// Frees the pointer of devices and shows it (a run's end, when its runtime locked it: no
    /// pointer is left held after it, nor a lock still waiting for a click).
    public static void ReleasePointerLock(IInputSourceProvider devices)
    {
        ArgumentNullException.ThrowIfNull(devices);

        IMouse? mouse = devices.Mouse;
        if (mouse != null)
        {
            mouse.SetRelativeMode(false);
            mouse.SetCursorVisible(true);
        }
    }

    /// Installs a COPY of the map and rebuilds every piece of state. Every set starts enabled.
    ///
    /// A copy because the runtime's state is indexed positionally against the map: a caller that
    /// edited the map underneath it would silently reindex everything.
    public void SetMap(InputMap map)
    {
        ArgumentNullException.ThrowIfNull(map);

        map.CopyTo(m_map);

        m_states.Clear();
        m_setEnabled.Clear();
        m_exclusiveStack.Clear();
        m_exclusiveTop = -1;
        m_refs.Clear();

        int actionTotal = 0;
        foreach (ActionSet set in m_map.Sets)
        {
            actionTotal += set.Actions.Count;
        }

        for (int i = 0; i < actionTotal; i++)
        {
            m_states.Add(new ActionState());
        }

        for (int i = 0; i < m_map.Sets.Count; i++)
        {
            m_setEnabled.Add(true);
        }

        m_bindingsVersion++;
    }

    /// While listening, every action reads released, as in a disabled set (a held press is latched,
    /// so it does not fire once listening ends): the player's next press is being taken for a
    /// binding, not played.
    public void SetListening(bool listening) => m_listening = listening;

    /// The action named action in the set named set, or null. BORROWED.
    public InputAction? FindAction(string set, string action)
    {
        foreach (ActionSet candidate in m_map.Sets)
        {
            if (!string.Equals(candidate.Name, set, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (InputAction a in candidate.Actions)
            {
                if (string.Equals(a.Name, action, StringComparison.Ordinal))
                {
                    return a;
                }
            }
        }

        return null;
    }

    /// The set action is read from: the highest priority enabled set that has it, else the highest
    /// priority set that has it; empty when none has.
    public string SetOf(string action)
    {
        ActionSet? best = null;
        bool bestEnabled = false;
        for (int i = 0; i < m_map.Sets.Count; i++)
        {
            ActionSet candidate = m_map.Sets[i];
            bool has = false;
            foreach (InputAction a in candidate.Actions)
            {
                has = has || string.Equals(a.Name, action, StringComparison.Ordinal);
            }

            if (!has)
            {
                continue;
            }

            bool enabled = m_setEnabled[i];
            if ((best == null) || (enabled && !bestEnabled)
                || ((enabled == bestEnabled) && (candidate.Priority > best.Priority)))
            {
                best = candidate;
                bestEnabled = enabled;
            }
        }

        return (best != null) ? best.Name : string.Empty;
    }

    /// Gives action in set these bindings, keeping every set's enabled state, the exclusive stack
    /// and the actions' states (a player's rebinding mid-game). False when there is no such action.
    public bool ReplaceBindings(string set, string action, ReadOnlySpan<Binding> bindings)
    {
        InputAction? found = FindAction(set, action);
        if (found == null)
        {
            return false;
        }

        found.Bindings.Clear();
        found.Bindings.AddRange(bindings);
        m_bindingsVersion++;
        return true;
    }

    // ---- sets ----

    public void EnableSet(string name, bool enabled = true)
    {
        for (int i = 0; i < m_map.Sets.Count; i++)
        {
            if (string.Equals(m_map.Sets[i].Name, name, StringComparison.Ordinal)
                && (m_setEnabled[i] != enabled))
            {
                m_setEnabled[i] = enabled;
                m_bindingsVersion++;
            }
        }
    }

    public void DisableSet(string name) => EnableSet(name, false);

    public bool IsSetEnabled(string name)
    {
        for (int i = 0; i < m_map.Sets.Count; i++)
        {
            if (string.Equals(m_map.Sets[i].Name, name, StringComparison.Ordinal))
            {
                return m_setEnabled[i];
            }
        }

        return false;
    }

    /// Makes a set MODAL: while the stack is non empty only the top set's actions read active, and
    /// everything else reads released with proper release edges.
    ///
    /// Every exclusive transition also latches whatever is physically held. A modal boundary
    /// demands a fresh press, so a held Fire neither confirms the menu that just opened nor fires
    /// again when it closes.
    public void PushExclusiveSet(string name)
    {
        m_exclusiveStack.Add(name);
        m_exclusiveTop = ExclusiveTopSet();
        m_latchHeldOnce = true;
        m_bindingsVersion++;
    }

    public void PopExclusiveSet()
    {
        if (m_exclusiveStack.Count == 0)
        {
            return;
        }

        m_exclusiveStack.RemoveAt(m_exclusiveStack.Count - 1);
        m_exclusiveTop = ExclusiveTopSet();
        m_latchHeldOnce = true;
        m_bindingsVersion++;
    }

    // ---- resolution ----

    /// Resolves a name across ALL sets, caching the candidates sorted by set priority.
    ///
    /// FLAT rather than per set: a caller asks for "Jump", not for "Gameplay's Jump". At query time
    /// the highest priority candidate in an enabled set answers, which is what lets a menu take
    /// Cancel while gameplay still declares its own.
    public ActionRef Resolve(string name)
    {
        for (int i = 0; i < m_refs.Count; i++)
        {
            if (string.Equals(m_refs[i].Name, name, StringComparison.Ordinal))
            {
                return new ActionRef((uint)i);
            }
        }

        RefEntry entry = new RefEntry(name);

        int flat = 0;
        for (int s = 0; s < m_map.Sets.Count; s++)
        {
            for (int a = 0; a < m_map.Sets[s].Actions.Count; a++, flat++)
            {
                if (string.Equals(m_map.Sets[s].Actions[a].Name, name, StringComparison.Ordinal))
                {
                    entry.Candidates.Add(new Candidate(s, flat));
                }
            }
        }

        // Highest priority first, and STABLE for ties so map order decides them: an insertion
        // sort, because a name lives in two or three sets, not in hundreds.
        for (int i = 1; i < entry.Candidates.Count; i++)
        {
            for (int j = i; j > 0; j--)
            {
                if (m_map.Sets[entry.Candidates[j].Set].Priority
                    <= m_map.Sets[entry.Candidates[j - 1].Set].Priority)
                {
                    break;
                }

                (entry.Candidates[j - 1], entry.Candidates[j]) =
                    (entry.Candidates[j], entry.Candidates[j - 1]);
            }
        }

        m_refs.Add(entry);
        return new ActionRef((uint)(m_refs.Count - 1));
    }

    // ---- the touch controls, for an on-screen guide ----

    /// Whether an action of the sets in effect (the enabled ones, or the exclusive top alone while
    /// one is pushed) listens to key: a Key binding of it, or a Composite2D naming it. A host asks
    /// it of a key the platform takes when the game does not (a phone's back button): a game takes
    /// such a key by binding it.
    public bool IsKeyBound(KeyCode key)
    {
        uint code = (uint)key;
        int exclusiveTop = ExclusiveTopSet();
        for (int s = 0; s < m_map.Sets.Count; s++)
        {
            if (!m_setEnabled[s] || ((exclusiveTop >= 0) && (s != exclusiveTop)))
            {
                continue;
            }

            foreach (InputAction action in m_map.Sets[s].Actions)
            {
                foreach (Binding binding in action.Bindings)
                {
                    if (((binding.Source == BindingSource.Key) && (binding.Code == code))
                        || ((binding.Source == BindingSource.Composite2D)
                            && ((binding.NegX == code) || (binding.PosX == code)
                                || (binding.NegY == code) || (binding.PosY == code))))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// Every touch binding (TouchButton, TouchStick) of the sets in effect: the enabled ones, or
    /// the exclusive top alone while one is pushed. In map order.
    public void ForEachTouchControl(Action<TouchControl> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);

        int exclusiveTop = ExclusiveTopSet();
        int flat = 0;
        for (int s = 0; s < m_map.Sets.Count; s++)
        {
            bool inEffect = m_setEnabled[s] && ((exclusiveTop < 0) || (s == exclusiveTop));
            for (int a = 0; a < m_map.Sets[s].Actions.Count; a++, flat++)
            {
                if (!inEffect)
                {
                    continue;
                }

                InputAction action = m_map.Sets[s].Actions[a];
                ActionState state = m_states[flat];
                foreach (Binding binding in action.Bindings)
                {
                    if ((binding.Source != BindingSource.TouchButton)
                        && (binding.Source != BindingSource.TouchStick))
                    {
                        continue;
                    }

                    TouchControl control = default;
                    control.Action = action.Name;
                    control.Binding = binding;
                    control.Down = state.Pressed;
                    control.Held = (binding.Source == BindingSource.TouchStick)
                        && state.TouchHeld;
                    control.Anchor = state.TouchAnchor;
                    control.Finger = state.TouchPoint;
                    visit(control);
                }
            }
        }
    }

    // ---- per frame evaluation ----

    public void Update(IInputSourceProvider devices, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(devices);

        m_frame++;
        int exclusiveTop = ExclusiveTopSet();

        int flat = 0;
        for (int s = 0; s < m_map.Sets.Count; s++)
        {
            // A disabled set behaves exactly like an exclusively suppressed one: released, and
            // latching. Two ways to say "not now" that differ only in who said it.
            bool suppressed = m_listening || !m_setEnabled[s]
                || ((exclusiveTop >= 0) && (s != exclusiveTop));

            for (int a = 0; a < m_map.Sets[s].Actions.Count; a++, flat++)
            {
                EvaluateAction(m_map.Sets[s].Actions[a], m_states[flat], devices, deltaTime,
                    suppressed, m_latchHeldOnce);
            }
        }

        m_latchHeldOnce = false;
        ApplyRumble(devices);
        ApplyPointerLock(devices);
        ReadPointer(devices);
    }

    // ---- rumble ----
    // A request waits for the next Update and reaches the pad through that frame's devices: a
    // runtime holds no device between frames, and each run's runtime reaches only its own source.

    /// Runs pad gamepad's two motors for seconds: low the heavy, low frequency one and high the
    /// light, high frequency one, each 0 to 1. Zeros stop it. A later request for the same pad
    /// replaces this one.
    public void Rumble(int gamepad, float low, float high, float seconds)
    {
        if (gamepad < 0)
        {
            return;
        }

        RumbleRequest request = new RumbleRequest
        {
            Gamepad = gamepad,
            Low = float.Clamp(low, 0.0f, 1.0f),
            High = float.Clamp(high, 0.0f, 1.0f),
            DurationMs = (uint)((float.Max(seconds, 0.0f) * 1000.0f) + 0.5f),
        };

        for (int i = 0; i < m_rumble.Count; i++)
        {
            if (m_rumble[i].Gamepad == gamepad)
            {
                m_rumble[i] = request;
                return;
            }
        }

        m_rumble.Add(request);
    }

    /// Stops every pad's rumble at the next Update, and drops any request still waiting.
    public void StopRumble()
    {
        m_rumble.Clear();
        m_stopRumble = true;
    }

    // ---- pointer lock ----

    /// Locks the pointer (hidden, held in place, only its movement read: mouse look), or frees it.
    /// A host that grants a lock only on a user action (a browser: on a click) holds it asked until
    /// then.
    public void SetPointerLock(bool locked) => m_pointerLockAsked = locked;

    /// Forgets a lock without touching a device (a run's end, after ReleasePointerLock).
    public void ResetPointerLock()
    {
        m_pointerLockAsked = false;
        m_pointerLockApplied = false;
        m_pointerLockLocked = false;
        m_pointerLockMouse = null;
        m_pointerLockUsed = false;
    }

    /// Every action's name, value and held state on one line, "Move=(0.00,1.00) Jump=down": what a
    /// trace of the input path prints.
    public void AppendStateSummary(StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        int flat = 0;
        foreach (ActionSet set in m_map.Sets)
        {
            foreach (InputAction action in set.Actions)
            {
                ActionState state = m_states[flat++];
                _ = outText.Append(CultureInfo.InvariantCulture,
                    $"{((outText.Length == 0) ? string.Empty : " ")}{action.Name}=({state.Smoothed.X:0.00},{state.Smoothed.Y:0.00}){(state.Pressed ? " down" : string.Empty)}");
            }
        }
    }

    /// The engine time scale, applied to actions whose processors ask for it: their VALUE
    /// multiplies by it, so a rate driving per second gameplay slows with the world.
    ///
    /// A pointer rate simply does not set the flag. Slowing time must not slow the mouse.
    public void SetTimeScale(float scale) => m_timeScale = (scale < 0.0f) ? 0.0f : scale;

    public void SetConsumptionMask(ConsumptionMask mask) => m_consumed = mask;

    public ConsumptionMask GetConsumptionMask() => m_consumed;

    public bool IsConsumed(BindingSource source) =>
        (m_consumed.Pointer && IsPointerSource(source))
        || (m_consumed.Keyboard && IsKeyboardSource(source));

    // ---- queries ----

    public bool IsDown(ActionRef reference) =>
        StateFor(reference, out int index) && m_states[index].Pressed;

    public bool WasPressed(ActionRef reference) =>
        StateFor(reference, out int index) && EdgeSeen(m_states[index].PressedFrame);

    public bool WasReleased(ActionRef reference) =>
        StateFor(reference, out int index) && EdgeSeen(m_states[index].ReleasedFrame);

    public float Value(ActionRef reference) =>
        StateFor(reference, out int index) ? m_states[index].Value.X : 0.0f;

    public Float2 Value2D(ActionRef reference) =>
        StateFor(reference, out int index) ? m_states[index].Value : Float2.Zero;

    /// A signed axis from two actions, for a caller composing one on the spot rather than
    /// declaring it in the map.
    public float Axis(ActionRef negative, ActionRef positive) =>
        Value(positive) - Value(negative);

    /// The same for a vector, CLAMPED to length one so a diagonal is not faster than a cardinal.
    public Float2 Vector2(ActionRef negX, ActionRef posX, ActionRef negY, ActionRef posY)
    {
        Float2 value = new Float2(Value(posX) - Value(negX), Value(posY) - Value(negY));
        float length = float.Sqrt((value.X * value.X) + (value.Y * value.Y));
        if (length > 1.0f)
        {
            value.X /= length;
            value.Y /= length;
        }

        return value;
    }

    // ---- internals ----

    private static float ApplyDeadZone(float value, float deadZone)
    {
        float magnitude = float.Abs(value);
        if (magnitude <= deadZone)
        {
            return 0.0f;
        }

        // Rescaled rather than clipped, so the value still reaches one at full deflection and the
        // first movement out of the zone is not a jump.
        float rescaled = (magnitude - deadZone) / (1.0f - deadZone);
        return (value < 0.0f) ? -rescaled : rescaled;
    }

    /// CIRCULAR, which is the whole reason a stick gets its own: a per axis zone leaves the
    /// diagonals live inside the corners of a square, so a stick at rest drifts diagonally.
    private static Float2 ApplyCircularDeadZone(Float2 value, float deadZone)
    {
        float length = float.Sqrt((value.X * value.X) + (value.Y * value.Y));
        if (length <= deadZone)
        {
            return Float2.Zero;
        }

        float rescaled = float.Min((length - deadZone) / (1.0f - deadZone), 1.0f);
        float factor = rescaled / length;
        return new Float2(value.X * factor, value.Y * factor);
    }

    /// Whether a key is down AND its required modifiers are satisfied.
    ///
    /// Each modifier GROUP is satisfied by any of its bits: a binding asking for Shift means either
    /// shift, not both at once. Requiring every bit of the mask would make a Shift binding
    /// unreachable, since nobody holds both shifts to fire one action. A specific side still works,
    /// because naming one bit leaves one bit to match.
    private static bool KeyDown(IKeyboard? keyboard, uint code, uint modifiers)
    {
        if (keyboard == null)
        {
            return false;
        }

        // Pressed as well as down: a key pressed and released inside one frame is up at the frame's
        // end, and reads as held for this one frame rather than not at all.
        KeyCode key = (KeyCode)code;
        if (!keyboard.IsKeyDown(key) && !keyboard.IsKeyPressed(key))
        {
            return false;
        }

        if (modifiers == 0)
        {
            return true;
        }

        uint held = (uint)keyboard.Modifiers;
        ReadOnlySpan<uint> groups =
        [
            (uint)KeyModifiers.Shift, (uint)KeyModifiers.Ctrl,
            (uint)KeyModifiers.Alt, (uint)KeyModifiers.Gui,
        ];

        uint remaining = modifiers;
        foreach (uint group in groups)
        {
            uint wanted = modifiers & group;
            if (wanted == 0)
            {
                continue;
            }

            if ((held & wanted) == 0)
            {
                return false;
            }

            remaining &= ~group;
        }

        // The locks, and anything else outside the paired groups, are single bits: there is no
        // "either" to take, so every one of them must be held.
        return (held & remaining) == remaining;
    }

    private static Contribution EvaluateBinding(Binding binding, IInputSourceProvider devices)
    {
        Contribution result = default;
        float sign = binding.Invert ? -1.0f : 1.0f;

        switch (binding.Source)
        {
            case BindingSource.Key:
                if (KeyDown(devices.Keyboard, binding.Code, binding.Modifiers))
                {
                    result.Value.X = binding.Scale * sign;
                    result.DigitalDown = true;
                }

                break;

            case BindingSource.MouseButton:
            {
                IMouse? mouse = devices.Mouse;
                MouseButton button = (MouseButton)binding.Code;
                if ((mouse != null)
                    && (mouse.IsButtonDown(button) || mouse.IsButtonPressed(button)))
                {
                    result.Value.X = binding.Scale * sign;
                    result.DigitalDown = true;
                }

                break;
            }

            case BindingSource.MouseAxis:
            {
                IMouse? mouse = devices.Mouse;
                if (mouse != null)
                {
                    float value = (MouseAxisCode)binding.Code switch
                    {
                        MouseAxisCode.DeltaX => mouse.DeltaX,
                        MouseAxisCode.DeltaY => mouse.DeltaY,
                        MouseAxisCode.Wheel => mouse.ScrollY,
                        _ => 0.0f,
                    };
                    result.Value.X = value * binding.Scale * sign;
                }

                break;
            }

            case BindingSource.MouseDelta:
            {
                IMouse? mouse = devices.Mouse;
                if (mouse != null)
                {
                    // X is NOT inverted: Invert on a 2D source flips Y, which is the axis people
                    // actually disagree about.
                    result.Value.X = mouse.DeltaX * binding.Scale;
                    result.Value.Y = mouse.DeltaY * binding.Scale * sign;
                }

                break;
            }

            case BindingSource.GamepadButton:
            {
                GamepadButton button = (GamepadButton)binding.Code;
                int count = devices.GamepadCount;
                for (int i = 0; i < count; i++)
                {
                    IGamepad? pad = PadAt(devices, i, binding.Device);
                    if ((pad == null) || (!pad.IsButtonDown(button)
                        && !pad.IsButtonPressed(button)))
                    {
                        continue;
                    }

                    result.Value.X = binding.Scale * sign;
                    result.DigitalDown = true;
                }

                break;
            }

            case BindingSource.GamepadAxis:
            {
                int count = devices.GamepadCount;
                for (int i = 0; i < count; i++)
                {
                    IGamepad? pad = PadAt(devices, i, binding.Device);
                    if (pad == null)
                    {
                        continue;
                    }

                    float value = ApplyDeadZone(pad.Axis((GamepadAxis)binding.Code),
                        binding.DeadZone) * binding.Scale * sign;

                    // Largest magnitude across pads wins, so two players on one action do not
                    // cancel each other out.
                    if (float.Abs(value) > float.Abs(result.Value.X))
                    {
                        result.Value.X = value;
                    }
                }

                break;
            }

            case BindingSource.GamepadStick:
            {
                bool left = (StickCode)binding.Code == StickCode.Left;
                GamepadAxis axisX = left ? GamepadAxis.LeftX : GamepadAxis.RightX;
                GamepadAxis axisY = left ? GamepadAxis.LeftY : GamepadAxis.RightY;
                int count = devices.GamepadCount;
                for (int i = 0; i < count; i++)
                {
                    IGamepad? pad = PadAt(devices, i, binding.Device);
                    if (pad == null)
                    {
                        continue;
                    }

                    Float2 value = ApplyCircularDeadZone(
                        new Float2(pad.Axis(axisX), pad.Axis(axisY)), binding.DeadZone);
                    value.X *= binding.Scale;
                    value.Y *= binding.Scale * sign;

                    // Compared by LENGTH rather than per component, because the two components of
                    // a stick are one reading and splitting them would build a direction no pad
                    // reported.
                    if (((value.X * value.X) + (value.Y * value.Y))
                        > ((result.Value.X * result.Value.X)
                            + (result.Value.Y * result.Value.Y)))
                    {
                        result.Value = value;
                    }
                }

                break;
            }

            case BindingSource.Composite2D:
            {
                IKeyboard? keyboard = devices.Keyboard;
                float x = (KeyDown(keyboard, binding.PosX, 0) ? 1.0f : 0.0f)
                    - (KeyDown(keyboard, binding.NegX, 0) ? 1.0f : 0.0f);
                float y = (KeyDown(keyboard, binding.PosY, 0) ? 1.0f : 0.0f)
                    - (KeyDown(keyboard, binding.NegY, 0) ? 1.0f : 0.0f);
                result.Value = new Float2(x * binding.Scale, y * binding.Scale * sign);

                if (binding.Normalize)
                {
                    float length = float.Sqrt((result.Value.X * result.Value.X)
                        + (result.Value.Y * result.Value.Y));
                    if (length > 1.0f)
                    {
                        result.Value.X /= length;
                        result.Value.Y /= length;
                    }
                }

                result.DigitalDown = (x != 0.0f) || (y != 0.0f);
                break;
            }

            default:
                // STATEFUL: a touch stick or drag has to remember its own contact, so the touch
                // sources are evaluated by the caller, which has the action's state to hand.
                break;
        }

        return result;
    }

    /// The pad at index, or null when it is not connected or not the one the binding wants.
    ///
    /// The Beef passed a delegate to ForEachPad; a plain helper and the caller's own loop avoid a
    /// closure per binding per frame on the hottest path in the module.
    private static IGamepad? PadAt(IInputSourceProvider devices, int index, int wanted)
    {
        IGamepad? pad = devices.GetGamepad(index);
        if ((pad == null) || !pad.Connected)
        {
            return null;
        }

        // Negative means any pad, which is what a single player game wants and what a binding
        // defaults to.
        if ((wanted >= 0) && (pad.Index != wanted))
        {
            return null;
        }

        return pad;
    }

    /// The touch sources, which carry per action state and so cannot live in the stateless helper
    /// above.
    private static Contribution EvaluateTouchBinding(Binding binding,
        IInputSourceProvider devices, ActionState state)
    {
        Contribution result = default;
        ITouch? touch = devices.Touch;
        if (touch == null)
        {
            // No touch device: drop the anchor, so plugging one in later does not resume a stick
            // from a contact that ended long ago.
            state.TouchHeld = false;
            state.DragHeld = false;
            return result;
        }

        int count = touch.TouchCount;

        if (binding.Source == BindingSource.TouchButton)
        {
            for (int i = 0; i < count; i++)
            {
                if (touch.GetTouchPoint(i, out TouchPoint point)
                    && InRegion(binding, point.X, point.Y))
                {
                    result.Value.X = binding.Scale;
                    result.DigitalDown = true;
                    break;
                }
            }

            return result;
        }

        if (binding.Source == BindingSource.TouchDrag)
        {
            // A drag: the touch it captured (one that came down inside the region) moves the value
            // by how far it went since last frame, until it lifts. A touch that came down elsewhere
            // (on a stick, a button) and slides in is not taken.
            bool alive = false;
            for (int i = 0; i < count; i++)
            {
                if (!touch.GetTouchPoint(i, out TouchPoint point))
                {
                    continue;
                }

                if (state.DragHeld && (point.Id == state.DragId))
                {
                    alive = true;
                    result.Value.X = (point.X - state.DragLast.X) * binding.Scale;
                    result.Value.Y = (point.Y - state.DragLast.Y) * binding.Scale
                        * (binding.Invert ? -1.0f : 1.0f);
                    state.DragLast = new Float2(point.X, point.Y);
                    result.DigitalDown = (result.Value.X != 0.0f) || (result.Value.Y != 0.0f);
                }
                else if (!state.DragHeld && !alive && !state.DragSawBefore(point.Id)
                    && InRegion(binding, point.X, point.Y))
                {
                    // Captured: no movement yet this frame.
                    alive = true;
                    state.DragId = point.Id;
                    state.DragLast = new Float2(point.X, point.Y);
                }
            }

            state.DragHeld = alive;
            state.DragSeenCount = 0;
            for (int i = 0; (i < count) && (state.DragSeenCount < ActionState.DragSeen); i++)
            {
                if (touch.GetTouchPoint(i, out TouchPoint point))
                {
                    state.DragSeenIds[state.DragSeenCount++] = point.Id;
                }
            }

            return result;
        }

        // TouchStick: a FLOATING stick, anchored where its owning contact started rather than
        // where any art sits. That is what makes one usable without looking at it.
        if (state.TouchHeld)
        {
            TouchPoint owning = default;
            bool alive = false;
            for (int i = 0; i < count; i++)
            {
                if (touch.GetTouchPoint(i, out TouchPoint point) && (point.Id == state.TouchId))
                {
                    owning = point;
                    alive = true;
                    break;
                }
            }

            if (!alive)
            {
                state.TouchHeld = false;
            }
            else
            {
                state.TouchPoint = new Float2(owning.X, owning.Y);
                float radius = (binding.StickRadius > 0.0f) ? binding.StickRadius : 0.15f;
                Float2 value = new Float2((owning.X - state.TouchAnchor.X) / radius,
                    (owning.Y - state.TouchAnchor.Y) / radius);

                float length = float.Sqrt((value.X * value.X) + (value.Y * value.Y));
                if (length > 1.0f)
                {
                    value.X /= length;
                    value.Y /= length;
                }

                value = ApplyCircularDeadZone(value, binding.DeadZone);

                result.Value.X = value.X * binding.Scale;
                result.Value.Y = value.Y * binding.Scale * (binding.Invert ? -1.0f : 1.0f);
                result.DigitalDown = length > binding.DeadZone;
            }
        }

        if (!state.TouchHeld)
        {
            for (int i = 0; i < count; i++)
            {
                if (touch.GetTouchPoint(i, out TouchPoint point)
                    && InRegion(binding, point.X, point.Y))
                {
                    state.TouchHeld = true;
                    state.TouchId = point.Id;
                    state.TouchAnchor = new Float2(point.X, point.Y);
                    state.TouchPoint = state.TouchAnchor;

                    // The value stays zero this frame: the anchor IS the position.
                    break;
                }
            }
        }

        return result;
    }

    private static bool InRegion(Binding binding, float x, float y) =>
        (x >= binding.RegionX) && (x <= (binding.RegionX + binding.RegionW))
        && (y >= binding.RegionY) && (y <= (binding.RegionY + binding.RegionH));

    private static float ApplyResponse(float value, float exponent)
    {
        if ((exponent == 1.0f) || (value == 0.0f))
        {
            return value;
        }

        float curved = float.Pow(float.Abs(value), exponent);
        return (value < 0.0f) ? -curved : curved;
    }

    private static float MoveToward(float current, float target, float maxDelta)
    {
        float difference = target - current;
        if (float.Abs(difference) <= maxDelta)
        {
            return target;
        }

        return current + ((difference > 0.0f) ? maxDelta : -maxDelta);
    }

    private int ExclusiveTopSet()
    {
        if (m_exclusiveStack.Count == 0)
        {
            return -1;
        }

        string top = m_exclusiveStack[^1];
        for (int i = 0; i < m_map.Sets.Count; i++)
        {
            if (string.Equals(m_map.Sets[i].Name, top, StringComparison.Ordinal))
            {
                return i;
            }
        }

        // A push of a set that is not in the map suppresses nothing rather than everything: a typo
        // should not silently make the game unplayable.
        return -1;
    }

    /// An edge recorded in frame is seen now: in the frame's update, the frame it happened; in a
    /// fixed step, the first step of a frame, for every frame since the step before it. Frame 0 is
    /// never: an action that never moved has no edge.
    private unsafe bool EdgeSeen(ulong frame)
    {
        if (frame == 0)
        {
            return false;
        }

        FixedStepFrame* step = FixedStepFrames.Current;
        if (step != null)
        {
            return (step->Index == 0) && (m_frame - frame < step->FramesSinceLastStep);
        }

        return frame == m_frame;
    }

    /// The state index the reference resolves to right now, or false when nothing answers.
    ///
    /// Recomputed per query rather than cached, because enabling a set changes the answer and a
    /// cached one would keep reporting the set that was on when Resolve ran.
    private bool StateFor(ActionRef reference, out int index)
    {
        index = 0;
        if (!reference.IsValid || (reference.Index >= (uint)m_refs.Count))
        {
            return false;
        }

        // The first set in effect: enabled, and the exclusive top while one is pushed. An enabled
        // set under an exclusive one only reads released, so an action a menu set repeats (Pause in
        // Gameplay and in Menu) answers from the menu's while it is up.
        int suppressed = -1;
        foreach (Candidate candidate in m_refs[(int)reference.Index].Candidates)
        {
            if (!m_setEnabled[candidate.Set])
            {
                continue;
            }

            if ((m_exclusiveTop < 0) || (candidate.Set == m_exclusiveTop))
            {
                index = candidate.FlatIndex;
                return true;
            }

            if (suppressed < 0)
            {
                // Released, as every set under it.
                suppressed = candidate.FlatIndex;
            }
        }

        if (suppressed >= 0)
        {
            index = suppressed;
            return true;
        }

        return false;
    }

    private void ApplyRumble(IInputSourceProvider devices)
    {
        if (m_stopRumble)
        {
            StopAllRumble(devices);
            m_stopRumble = false;
        }

        foreach (RumbleRequest request in m_rumble)
        {
            devices.GetGamepad(request.Gamepad)?.SetRumble(request.Low, request.High,
                request.DurationMs);
        }

        m_rumble.Clear();
    }

    private void ReadPointer(IInputSourceProvider devices)
    {
        m_hasPointer = false;
        ITouch? touch = devices.Touch;
        if (touch != null && touch.TouchCount > 0 && touch.GetTouchPoint(0, out TouchPoint finger))
        {
            m_pointer = new Float2(finger.X, finger.Y); // touches are normalized already
            m_hasPointer = true;
            return;
        }

        Float2 area = devices.PointerArea;
        IMouse? mouse = devices.Mouse;
        if (mouse == null || m_pointerLockLocked || mouse.RelativeMode || area.X <= 0.0f || area.Y <= 0.0f)
        {
            return;
        }

        m_pointer = new Float2(mouse.X / area.X, mouse.Y / area.Y);
        m_hasPointer = true;
    }

    private void ApplyPointerLock(IInputSourceProvider devices)
    {
        IMouse? mouse = devices.Mouse;
        if (mouse == null)
        {
            m_pointerLockLocked = false;
            return;
        }

        // Another mouse (the host swapped its devices) has not been told: once this runtime has
        // locked, it gets the lock as asked, rather than a lock reading as ended by the host or a
        // freed one staying held.
        bool newMouse = !ReferenceEquals(mouse, m_pointerLockMouse);
        m_pointerLockMouse = mouse;
        m_pointerLockUsed = m_pointerLockUsed || m_pointerLockAsked;
        if ((newMouse && m_pointerLockUsed) || (m_pointerLockAsked != m_pointerLockApplied))
        {
            mouse.SetRelativeMode(m_pointerLockAsked);
            mouse.SetCursorVisible(!m_pointerLockAsked);
            m_pointerLockApplied = m_pointerLockAsked;
        }

        m_pointerLockLocked = m_pointerLockApplied && mouse.RelativeMode;
    }

    private void EvaluateAction(InputAction action, ActionState state,
        IInputSourceProvider devices, float deltaTime, bool suppressed, bool latchHeld)
    {
        // Fold: largest magnitude per component, digital presses OR'd. A key and a stick can drive
        // one action at once without the quieter one dragging the value down.
        Float2 target = Float2.Zero;
        bool digitalDown = false;

        foreach (Binding binding in action.Bindings)
        {
            if (IsConsumed(binding.Source))
            {
                continue;
            }

            Contribution contribution =
                ((binding.Source == BindingSource.TouchButton)
                    || (binding.Source == BindingSource.TouchStick)
                    || (binding.Source == BindingSource.TouchDrag))
                ? EvaluateTouchBinding(binding, devices, state)
                : EvaluateBinding(binding, devices);

            if (float.Abs(contribution.Value.X) > float.Abs(target.X))
            {
                target.X = contribution.Value.X;
            }

            if (float.Abs(contribution.Value.Y) > float.Abs(target.Y))
            {
                target.Y = contribution.Value.Y;
            }

            digitalDown = digitalDown || contribution.DigitalDown;
        }

        ActionProcessors processors = action.Processors;
        target.X = ApplyResponse(target.X, processors.ResponseExponent);
        target.Y = ApplyResponse(target.Y, processors.ResponseExponent);

        // Smoothing is what gives a keyboard the feel of a stick. Never on a Button: a press has no
        // ramp, and one would only delay the edge.
        if ((processors.Sensitivity > 0.0f) && (action.Kind != ActionKind.Button))
        {
            state.Smoothed = new Float2(
                Smooth(processors, state.Smoothed.X, target.X, deltaTime),
                Smooth(processors, state.Smoothed.Y, target.Y, deltaTime));
        }
        else
        {
            state.Smoothed = target;
        }

        float strength = float.Max(float.Abs(state.Smoothed.X), float.Abs(state.Smoothed.Y));
        bool physicallyPressed = digitalDown || (strength > PressPoint);

        // A press that lives through a suppression window must not fire when the window ends, and
        // an exclusive transition latches everything held for the same reason.
        if ((suppressed || latchHeld) && physicallyPressed)
        {
            state.Latched = true;
        }

        if (!physicallyPressed)
        {
            state.Latched = false;
        }

        bool effective = physicallyPressed && !suppressed && !state.Latched;

        Float2 reportedValue = state.Smoothed;
        if (processors.TimeScale)
        {
            reportedValue.X *= m_timeScale;
            reportedValue.Y *= m_timeScale;
        }

        state.Value = (suppressed || state.Latched) ? Float2.Zero : reportedValue;

        // An interaction reshapes the effective press into the reported one: Hold delays it, Tap
        // and DoubleTap turn it into a single frame pulse. None passes through.
        bool reported = effective;
        switch (action.Interaction.Kind)
        {
            case InteractionKind.None:
                break;

            case InteractionKind.Hold:
                if (effective)
                {
                    state.HeldSeconds += deltaTime;

                    // HoldFired latches: once the threshold is crossed the press STAYS reported,
                    // rather than pulsing on the one frame that crossed it.
                    reported = state.HoldFired
                        || (state.HeldSeconds >= action.Interaction.Seconds);
                    state.HoldFired = reported;
                }
                else
                {
                    state.HeldSeconds = 0.0f;
                    state.HoldFired = false;
                    reported = false;
                }

                break;

            case InteractionKind.Tap:
                reported = false;
                if (effective)
                {
                    state.HeldSeconds += deltaTime;
                }
                else
                {
                    // The pulse is at RELEASE, and only if the press was short enough. A tap cannot
                    // be recognised while it is still going on.
                    if (state.RawHeld && (state.HeldSeconds <= action.Interaction.Seconds))
                    {
                        reported = true;
                    }

                    state.HeldSeconds = 0.0f;
                }

                break;

            case InteractionKind.DoubleTap:
                state.SinceLastTap += deltaTime;
                reported = false;
                if (effective && !state.RawHeld)
                {
                    if (state.SinceLastTap <= action.Interaction.Seconds)
                    {
                        reported = true;

                        // Consumed, so a third press starts a new pair rather than firing again.
                        state.SinceLastTap = 1.0e9f;
                    }
                    else
                    {
                        state.SinceLastTap = 0.0f;
                    }
                }

                break;

            default:
                break;
        }

        state.RawHeld = effective;

        if (reported && !state.Pressed)
        {
            state.PressedFrame = m_frame;
        }

        if (!reported && state.Pressed)
        {
            state.ReleasedFrame = m_frame;
        }

        state.Pressed = reported;
    }

    private static float Smooth(ActionProcessors processors, float current, float wanted,
        float deltaTime)
    {
        float from = current;

        // Snap: zero first on a reversal, so a flip is immediate instead of having to travel back
        // through the middle.
        if (processors.Snap && (wanted != 0.0f) && (from != 0.0f)
            && ((wanted > 0.0f) != (from > 0.0f)))
        {
            from = 0.0f;
        }

        // Recentring falls back to the ramp rate when no gravity is stated, so an asymmetric feel
        // is something you ask for rather than something you get.
        float rate = ((wanted == 0.0f) && (processors.Gravity > 0.0f))
            ? processors.Gravity : processors.Sensitivity;
        return MoveToward(from, wanted, rate * deltaTime);
    }

    /// A touch control of the sets in effect, for an on-screen guide to them.
    public struct TouchControl
    {
        /// The action it drives.
        public string Action;

        /// Its region, and a stick's reach (normalized).
        public Binding Binding;

        /// The action is held.
        public bool Down;

        /// A stick a finger holds: the anchor and the finger follow it.
        public bool Held;

        /// Where that finger came down (normalized).
        public Float2 Anchor;

        /// Where it is now (normalized).
        public Float2 Finger;
    }

    /// One place an action name was found.
    private readonly struct Candidate
    {
        public Candidate(int set, int flatIndex)
        {
            Set = set;
            FlatIndex = flatIndex;
        }

        public int Set { get; }

        public int FlatIndex { get; }
    }

    /// A resolved name and every action carrying it, sorted by set priority.
    private sealed class RefEntry
    {
        public RefEntry(string name) => Name = name;

        public string Name { get; }

        public List<Candidate> Candidates { get; } = [];
    }

    private struct RumbleRequest
    {
        public int Gamepad;
        public float Low;
        public float High;
        public uint DurationMs;
    }

    /// What one binding contributed this frame.
    private struct Contribution
    {
        public Float2 Value;

        /// A digital source that is down. Kept apart from the value because a button at full scale
        /// and an axis at full deflection are not the same claim: only the former is a press
        /// regardless of the press point.
        public bool DigitalDown;
    }

    /// Per action state.
    ///
    /// A CLASS where the Beef had a struct it took by `ref`. The evaluation mutates it through
    /// several helpers, and a struct in a List is a copy: every write would be lost.
    private sealed class ActionState
    {
        /// The touches down last frame, because a drag takes only a touch that has just come down.
        public const int DragSeen = 10;

        /// After processors and after suppression: what a query reports.
        public Float2 Value;

        /// The smoothing integrator, BEFORE suppression, so a suppressed ramp does not silently
        /// keep climbing.
        public Float2 Smoothed;
        public bool Pressed;

        /// Held through a suppression: stays released until a fresh press.
        public bool Latched;
        public ulong PressedFrame;
        public ulong ReleasedFrame;

        /// The interaction machine, for a Button action whose kind is not None.
        public bool RawHeld;
        public float HeldSeconds;
        public float SinceLastTap = 1.0e9f;
        public bool HoldFired;

        /// A touch stick's owning contact: whether one holds it (a flag, not an id of 0: a browser
        /// numbers fingers from 0), which, where it anchored and where it is now.
        public bool TouchHeld;
        public ulong TouchId;
        public Float2 TouchAnchor;
        public Float2 TouchPoint;

        /// A touch drag's contact: whether one holds it, which, and where it was last frame.
        public bool DragHeld;
        public ulong DragId;
        public Float2 DragLast;
        public int DragSeenCount;

        public ulong[] DragSeenIds { get; } = new ulong[DragSeen];

        /// Whether the touch id was down last frame, for a drag that takes only a fresh one.
        public bool DragSawBefore(ulong id)
        {
            for (int i = 0; i < DragSeenCount; i++)
            {
                if (DragSeenIds[i] == id)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
