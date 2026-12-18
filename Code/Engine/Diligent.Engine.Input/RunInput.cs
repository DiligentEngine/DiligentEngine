using System.Text;
using Diligent.Core;
using Diligent.Input;

namespace Diligent.Engine.Input;

/// `Input`: the run's actions, by name. Each run has its own action runtime and its own one of
/// these among its services (an application run's), so instance A's code never sees B's keys; the
/// subsystem offers an idle one, over no runtime, outside every run.
///
/// WHY THIS TYPE STILL EXISTS, now that nothing scripts. The Beef declared it
/// `[ServiceFacade("Input")]` with every member `[Scriptable]`, and a facade that only presented a
/// scriptable surface would go with the scripting (decision 35). This one BINDS CONTEXT: the run's
/// action runtime, that run's player bindings and the subsystem's input kind tracker, so a game
/// asks `IsDown("jump")` and `Describe("jump")` names the control for the device in hand.
public sealed class RunInput
{
    /// BORROWED: the run's runtime.
    private readonly ActionRuntime? m_runtime;

    /// BORROWED: the run's player bindings, which the rebinding goes through; null outside a run.
    private readonly PlayerBindings? m_bindings;

    public RunInput(ActionRuntime? runtime, PlayerBindings? bindings = null)
    {
        m_runtime = runtime;
        m_bindings = bindings;
    }

    /// The input kind Describe follows: the input subsystem points its own and each run's at its
    /// tracker, and clears them as it goes. BORROWED.
    public InputKindTracker? InputKinds { get; set; }

    // ---- the player's rebinding, kept in the game's save ----

    /// Takes the player's next press on the device in hand (the keyboard and mouse, or a pad) as
    /// `action`'s binding for that device, in place of its old one; every action reads released
    /// until then. Escape, or the pad's Back, cancels. False when the action is not a button of the
    /// game's controls.
    public bool Rebind(string action) => Rebind(action, string.Empty);

    /// The same, for the action in `set`.
    public bool Rebind(string action, string set) =>
        (m_bindings != null)
        && m_bindings.BeginCapture(set, action, InputKinds?.Kind ?? InputKind.Keyboard);

    /// Whether a rebind is waiting for the player's press.
    public bool IsRebinding() => (m_bindings != null) && m_bindings.IsCapturing;

    /// Stops waiting; the action keeps its binding.
    public void CancelRebind() => m_bindings?.CancelCapture();

    /// Binds `action` to a control by name ("Key.Space", "Mouse.Left", "Pad.South",
    /// "PadAxis.RightTrigger"), in place of its binding for that device. False for an unknown
    /// control or action, or a two dimensional action.
    public bool SetBinding(string action, string control) =>
        SetBinding(action, control, string.Empty);

    /// The same, for the action in `set`.
    public bool SetBinding(string action, string control, string set)
    {
        if (m_bindings == null)
        {
            return false;
        }

        if (!PlayerBindings.ParseControl(control, out Binding binding))
        {
            return false;
        }

        return m_bindings.Set(set, action, binding);
    }

    /// Gives `action` the game's own bindings again. False for an unknown action.
    public bool ResetBinding(string action) => ResetBinding(action, string.Empty);

    /// The same, for the action in `set`.
    public bool ResetBinding(string action, string set) =>
        (m_bindings != null) && m_bindings.Reset(set, action);

    /// Every action back to the game's own bindings.
    public void ResetAllBindings() => m_bindings?.ResetAll();

    /// Held this frame.
    public bool IsDown(string action) =>
        (m_runtime != null) && m_runtime.IsDown(m_runtime.Resolve(action));

    /// Went down this frame.
    public bool WasPressed(string action) =>
        (m_runtime != null) && m_runtime.WasPressed(m_runtime.Resolve(action));

    public bool WasReleased(string action) =>
        (m_runtime != null) && m_runtime.WasReleased(m_runtime.Resolve(action));

    /// A one dimensional action's value, a trigger or a stick axis.
    public float Value(string action) =>
        (m_runtime != null) ? m_runtime.Value(m_runtime.Resolve(action)) : 0.0f;

    /// A two dimensional action's value, a stick or a d-pad.
    public Float2 Value2D(string action) =>
        (m_runtime != null) ? m_runtime.Value2D(m_runtime.Resolve(action)) : Float2.Zero;

    /// Runs gamepad 0's motors for `seconds`: `low` the heavy, low frequency motor and `high` the
    /// light, high frequency one, each 0 to 1 (a crash 0.8, 0.4, 0.25; a footstep 0, 0.2, 0.05). It
    /// reaches the calling run's own pad (an editor Game tab's, the player's).
    public void Rumble(float low, float high, float seconds) => Rumble(0, low, high, seconds);

    /// The same, for pad `gamepad` (0 first).
    public void Rumble(int gamepad, float low, float high, float seconds) =>
        m_runtime?.Rumble(gamepad, low, high, seconds);

    /// Stops every pad's rumble (a run's end stops it too).
    public void StopRumble() => m_runtime?.StopRumble();

    /// Locks the pointer for mouse look (hidden, held in place, only its movement read: bind
    /// MouseDelta to a look action), or frees it with false. A browser grants a lock only on a
    /// click, so on the web it takes effect at the player's next click in the game. A run's end
    /// frees it.
    public void LockPointer(bool locked) => m_runtime?.SetPointerLock(locked);

    /// Whether the pointer is locked: asked and granted. False after a browser's Escape freed it (a
    /// game shows its pause then).
    public bool PointerLocked() => (m_runtime != null) && m_runtime.PointerLocked;

    /// Where the pointer is over the game's view: 0 to 1 across and down from its top left,
    /// through the same fit the game's screens read, so it is right in a letterboxed or turned
    /// view (outside 0 to 1 over a bar). On a touch screen, the first finger. Pass it to
    /// ScenePicking.ViewRay or ScenePicking.Pick. Read it while HasPointer().
    public Float2 Pointer() => (m_runtime != null) ? m_runtime.Pointer : new Float2(0.0f, 0.0f);

    /// Whether there is a pointer to read: a finger down, or a mouse that is not locked for mouse
    /// look (LockPointer).
    public bool HasPointer() => (m_runtime != null) && m_runtime.HasPointer;

    /// What the player presses for `action` on the device in hand ("Space", "Pad South"): the
    /// control a GUI prompt for it shows, for a sentence that names it. Read from the
    /// highest-priority enabled set with the action, after the player's rebinding; "" when it has
    /// no binding (or there is no runtime).
    ///
    /// Returns the STRING rather than the Beef's view into a buffer this kept: a C# string is
    /// the caller's and needs no "until its next call" rule.
    public string Describe(string action) => Describe(action, string.Empty);

    /// The same, for the action in `set`, enabled or not.
    public string Describe(string action, string set)
    {
        InputKind kind = InputKinds?.Kind ?? InputKind.Pointer;
        Binding? binding = ShownBinding.For(m_runtime, action, set, kind);
        if (!binding.HasValue)
        {
            return string.Empty;
        }

        StringBuilder described = new StringBuilder();
        BindingNames.DescribeBinding(binding.Value, described);
        return described.ToString();
    }

    // ---- action sets: a menu over gameplay ----

    /// Makes the set `name` modal: while it is on top only its actions read, so a "Menu" set
    /// silences gameplay under a menu. What is held across the change needs a fresh press, so a
    /// held Jump neither confirms the menu that opened nor fires as it closes.
    public void PushSet(string name) => m_runtime?.PushExclusiveSet(name);

    /// The last pushed set comes off; the one under it, or every enabled set, reads again.
    public void PopSet() => m_runtime?.PopExclusiveSet();

    /// Turns a set's actions on or off, outside the modal stack.
    public void EnableSet(string name, bool enabled) => m_runtime?.EnableSet(name, enabled);
}
