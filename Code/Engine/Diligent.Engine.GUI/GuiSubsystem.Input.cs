using Diligent.Core;
using Diligent.Engine.Input;
using Diligent.Engine.Render;
using Diligent.GUI;
using Diligent.Input;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Shell;

namespace Diligent.Engine.GUI;

/// The input: the engine's active input source (the player's window, an editor Game tab's view)
/// into ONE root a frame, through GUI.Shell's bridge (one per root, each root its own dispatcher).
/// An occupied overlay layer is modal; else the root whose GUI is under the pointer (the screen
/// tier first, then a scene's, then a world panel's by a ray through its scene's camera); else the
/// screen tier while it holds a screen; else the first scene root with content. A press stays with
/// its root until every button is up. Which scenes input may reach follows the input subsystem's
/// binding. The action layer is told what the GUI took, added to what an earlier pump in the lane
/// claims. The input kind is the input subsystem's, tracked from the same source.
///
/// It reads the SAME device facades the action layer evaluates, so the player's window coordinates
/// and an editor viewport's content coordinates both arrive in the right space.
public sealed partial class GuiSubsystem
{
    /// The root this frame's input went to; null before any input.
    public SceneRoot? ActiveInputRoot => m_activeRoot;

    /// Whether the GUI took the pointer this frame (what the action layer was told).
    public bool PointerOverGui => m_pointerTaken;

    /// The kind of input in use (the pointer, the keys, a pad), as the input subsystem tracks it;
    /// null before it is found, or with none.
    private InputKindTracker? InputKinds => m_input?.InputKinds;

    /// The window whose platform text input (IME) follows the GUI's focus (the player's main
    /// window); null leaves it alone (an editor, whose own bridge owns it). BORROWED.
    public void SetTextInputTarget(IWindow? window)
    {
        m_textInputTarget = window;
        m_screen.Bridge?.SetTextInputTarget(window);
        foreach (GuiScreenTier tier in m_runTiers)
        {
            tier.Bridge?.SetTextInputTarget(window);
        }

        foreach (GuiSceneTier tier in m_sceneTiers)
        {
            tier.Bridge?.SetTextInputTarget(window);
        }
    }

    /// Points every bridge at InputKinds: the ones made before the input subsystem was found (the
    /// shared tier's, at init), and none once it is gone.
    private void PointBridgesAtInputKinds()
    {
        InputKindTracker? kinds = InputKinds;
        m_screen.Bridge?.SetInputKindTracker(kinds);
        foreach (GuiScreenTier tier in m_runTiers)
        {
            tier.Bridge?.SetInputKindTracker(kinds);
        }

        foreach (GuiSceneTier tier in m_sceneTiers)
        {
            tier.Bridge?.SetInputKindTracker(kinds);
        }

        foreach (GuiTextureRoot texture in m_textureRoots)
        {
            texture.Bridge?.SetInputKindTracker(kinds);
        }
    }

    /// A bridge into `root`'s dispatcher, passing the tracker's kind on and the platform's text
    /// input following its focus. It BORROWS the dispatcher, so it is dropped with the tier whose
    /// root holds that dispatcher and never outlives it.
    private GuiInputBridge MakeBridge(SceneRoot root)
    {
        GuiInputBridge bridge = new GuiInputBridge(root.EventDispatcher);

        // The pointer, the keys or a pad.
        bridge.SetInputKindTracker(InputKinds);
        bridge.SetTextInputTarget(m_textInputTarget);
        return bridge;
    }

    /// `root` going: neither the root input went to nor the one a press began in is it any more
    /// (both are compared, and pumped into, after it is dropped otherwise).
    private void ForgetInputRoot(SceneRoot? root)
    {
        if (ReferenceEquals(m_activeRoot, root))
        {
            m_activeRoot = null;
        }

        if (ReferenceEquals(m_pressRoot, root))
        {
            m_pressRoot = null;
        }
    }

    /// The bridge into `root`: its screen tier's, its scene tier's or its texture root's; null for
    /// none.
    private GuiInputBridge? BridgeOf(SceneRoot? root)
    {
        if (root == null)
        {
            return null;
        }

        GuiScreenTier? screen = TierOfRoot(root);
        if (screen != null)
        {
            return screen.Bridge;
        }

        foreach (GuiSceneTier tier in m_sceneTiers)
        {
            if (ReferenceEquals(tier.Root, root))
            {
                return tier.Bridge;
            }
        }

        foreach (GuiTextureRoot texture in m_textureRoots)
        {
            if (ReferenceEquals(texture.Root, root))
            {
                return texture.Bridge;
            }
        }

        return null;
    }

    /// The mouse's steps in a mapped target's pixels (m_mappedSteps): a fitted tier's by its fit, a
    /// panel's by the ray through each step's place. A move or a press off the panel is not the
    /// panel's and is left out; a release is kept, at the last place on it, since the press it ends
    /// was.
    private void MapSteps(IMouse mouse, GuiInputTarget target, bool centreAim)
    {
        m_mappedSteps.Clear();
        GuiScreenTier? tier = target.Panel ? null : TierOfRoot(target.Root);
        Float2 last = target.Point;
        foreach (MouseStep raw in mouse.Steps)
        {
            MouseStep step = raw;
            if (tier != null)
            {
                step.At = ScreenPointerPoint(tier, step.At);
            }
            else
            {
                GuiInputTarget hit = PanelUnderPointer(step.At, centreAim);
                if (ReferenceEquals(hit.Root, target.Root))
                {
                    step.At = hit.Point;
                }
                else if (step.Kind == MouseStepKind.Up)
                {
                    step.At = last;
                }
                else
                {
                    continue;
                }
            }

            last = step.At;
            m_mappedSteps.Add(step);
        }
    }

    /// The nearest interactive world panel the pointer's ray crosses, through each reachable
    /// scene's camera at the shape its GUI last drew (through the view's centre when the mouse is
    /// captured: the crosshair is the pointer), and the point in its pixels; none: no root.
    private GuiInputTarget PanelUnderPointer(Float2 point, bool centreAim)
    {
        GuiInputTarget found = new GuiInputTarget();
        float nearest = 0.0f;
        foreach (GuiSceneTier tier in m_sceneTiers)
        {
            GuiWorldPanelComponentManager? panels =
                tier.Scene!.GetSystem<GuiWorldPanelComponentManager>();
            if ((panels == null) || !InputReaches(tier))
            {
                continue;
            }

            Float2 viewSize = tier.Root!.ViewportSize;
            if ((viewSize.X <= 0.0f) || (viewSize.Y <= 0.0f))
            {
                // Not drawn yet: no shape to cast through.
                continue;
            }

            ViewCamera camera = new ViewCamera();
            if (!RenderExtract.ExtractPrimaryCamera(tier.Scene, ref camera,
                viewSize.X / viewSize.Y))
            {
                continue;
            }

            Float2 aim = centreAim
                ? new Float2(viewSize.X * 0.5f, viewSize.Y * 0.5f)
                : point;
            GuiWorldMath.GuiPointerRay(camera, aim, viewSize, out Float3 origin,
                out Float3 direction);
            GuiInputTarget carried = found;
            float carriedNearest = nearest;
            panels.ForEach((ref GuiWorldPanelComponent c, EntityHandle entity) =>
            {
                if (!c.Interactive || !c.Visible || (c.RenderRoot == null)
                    || !tier.Scene!.IsEffectivelyActive(entity))
                {
                    return;
                }

                GuiPanelHit hit = GuiWorldMath.RayHitGuiPanel(origin, direction,
                    tier.Scene.GetWorldMatrix(entity), c.SizeMeters);
                if (!hit.Hit || ((carried.Root != null) && (hit.Distance >= carriedNearest)))
                {
                    return;
                }

                Float2 pixels = GuiWorldMath.WorldPanelPixels(c);
                carried = new GuiInputTarget(c.RenderRoot,
                    new Float2(hit.Uv.X * pixels.X, hit.Uv.Y * pixels.Y), true, true);
                carriedNearest = hit.Distance;
            });
            found = carried;
            nearest = carriedNearest;
        }

        return found;
    }

    /// Whether this frame's input may reach `tier`'s scene: the source's own scene when it is bound
    /// to one (an editor Game tab), else every scene or none, as the input subsystem's policy says.
    private bool InputReaches(GuiSceneTier tier)
    {
        if (m_input == null)
        {
            return false;
        }

        SceneKey bound = m_input.BoundSceneKey;
        if (bound.IsAssigned)
        {
            return (tier.Scene != null) && (tier.Scene.Key == bound);
        }

        return m_input.UnboundScenePolicy == UnboundInputScenePolicy.AllScenes;
    }

    /// The tier input reaches: the run of the scene the input is bound to, when run screens are on
    /// and that run has a tier; the shared tier otherwise.
    private GuiScreenTier InputTier()
    {
        SceneKey bound = (m_runScreens && (m_input != null)) ? m_input.BoundSceneKey : SceneKey.None;
        if (!bound.IsAssigned)
        {
            return m_screen;
        }

        foreach (GuiSceneTier scene in m_sceneTiers)
        {
            if ((scene.Scene == null) || (scene.Scene.Key != bound))
            {
                continue;
            }

            GuiScreenTier? tier = FindRunTier(scene.Scene!.Run);
            if (tier != null)
            {
                return tier;
            }

            break;
        }

        return m_screen;
    }

    /// The root this frame's input goes to, and where the pointer falls in it.
    private GuiInputTarget PickInputRoot(bool pointer, Float2 point, bool centreAim)
    {
        if (m_screen.Root == null)
        {
            return new GuiInputTarget();
        }

        // The shared tier's overlay layer, occupied (a system menu, a loading screen), is modal; a
        // passive one (a watermark, `pointer-events: none`) draws over everything and takes
        // nothing.
        if (m_overlay != null)
        {
            for (int i = 0; i < m_overlay.ChildCount; i++)
            {
                Node? overlay = m_overlay.GetChildAt(i);
                if ((overlay != null) && overlay.Displayed && overlay.HitTestVisible)
                {
                    return new GuiInputTarget(m_screen.Root,
                        ScreenPointerPoint(m_screen, point), m_screen.HasResolution, false);
                }
            }
        }

        // The screen tier input reaches (the bound run's), its pointer in its own pixels.
        GuiScreenTier tier = InputTier();
        GuiInputTarget screen = new GuiInputTarget(tier.Root, ScreenPointerPoint(tier, point),
            tier.HasResolution, false);

        // The GUI under the pointer, the screen tier's over a scene's, then a world panel's.
        if (pointer)
        {
            if (tier.Root!.EventDispatcher.IsPointerOver(screen.Point))
            {
                return screen;
            }

            foreach (GuiSceneTier scene in m_sceneTiers)
            {
                if (InputReaches(scene) && scene.Root!.EventDispatcher.IsPointerOver(point))
                {
                    return new GuiInputTarget(scene.Root, point, false, false);
                }
            }

            GuiInputTarget panel = PanelUnderPointer(point, centreAim);
            if (panel.Root != null)
            {
                return panel;
            }
        }

        // The keys and a pad: the screens a game pushed, else a scene's GUI.
        if (tier.Screens!.Count > 0)
        {
            return screen;
        }

        foreach (GuiSceneTier scene in m_sceneTiers)
        {
            if (InputReaches(scene) && HasContent(scene))
            {
                return new GuiInputTarget(scene.Root, point, false, false);
            }
        }

        return screen;
    }

    /// The frame's input into one root, before the GUI's clock: the pointer polled, the keys, text
    /// and the pad through their events, then what the GUI took told to the action layer.
    private void PumpInput()
    {
        m_pointerTaken = false;
        m_backUnhandled = false;
        if ((m_input == null) || (m_screen.Root == null))
        {
            return;
        }

        IInputSourceProvider devices = m_input.ActiveSource;
        IMouse? mouse = devices.Mouse;
        ITouch? touch = devices.Touch;
        bool fingers = (touch != null) && (touch.TouchCount > 0);
        Float2 point = new Float2(0.0f, 0.0f);
        if (fingers)
        {
            if (touch!.GetTouchPoint(0, out TouchPoint finger))
            {
                point = new Float2(finger.PointerX, finger.PointerY);
            }
        }
        else if (mouse != null)
        {
            point = new Float2(mouse.X, mouse.Y);
        }

        bool pointer = fingers || (mouse != null);

        // The touch guide: from the first touch on, the controls of the sets in effect. A tap can
        // land and lift within one frame (a slow frame's events arrive together), which the count
        // of fingers down now never sees, so a finger that went down this frame counts too.
        if (!m_touchSeen)
        {
            m_touchSeen = fingers;
            foreach (InputEvent queued in devices.Events)
            {
                m_touchSeen = m_touchSeen || (queued.Kind == InputEventKind.TouchDown);
            }
        }

        m_touchGuide?.Update(m_input, m_touchSeen);
        bool held = fingers || ((mouse != null) && (mouse.IsButtonDown(Diligent.Shell.MouseButton.Left)
            || mouse.IsButtonDown(Diligent.Shell.MouseButton.Right)
            || mouse.IsButtonDown(Diligent.Shell.MouseButton.Middle)));

        // One root a frame; a held press stays with the root it began in, so its release lands (on
        // a panel, where the ray crosses it still, else where it last did).
        bool centreAim = (mouse != null) && mouse.RelativeMode;
        GuiInputTarget target = PickInputRoot(pointer, point, centreAim);
        if (held && (m_pressRoot != null) && !ReferenceEquals(target.Root, m_pressRoot))
        {
            bool panel = false;
            foreach (GuiTextureRoot texture in m_textureRoots)
            {
                panel = panel || ReferenceEquals(texture.Root, m_pressRoot);
            }

            if (panel)
            {
                target = new GuiInputTarget(m_pressRoot, m_panelPoint, true, true);
            }
            else
            {
                GuiScreenTier? tier = TierOfRoot(m_pressRoot);
                target = (tier != null)
                    ? new GuiInputTarget(m_pressRoot, ScreenPointerPoint(tier, point),
                        tier.HasResolution, false)
                    : new GuiInputTarget(m_pressRoot, point, false, false);
            }
        }

        if (target.Panel)
        {
            m_panelPoint = target.Point;
        }

        SceneRoot? root = target.Root;
        if (!ReferenceEquals(root, m_activeRoot) && (m_activeRoot != null) && pointer)
        {
            // The root input leaves: nothing in it stays hovered.
            _ = m_activeRoot.EventDispatcher.InjectMouseMove(new Float2(-1.0e6f, -1.0e6f));
        }

        m_activeRoot = root;
        GuiInputBridge? bridge = BridgeOf(root);
        if (bridge == null)
        {
            return;
        }

        if (held && (m_pressRoot == null))
        {
            // The press begins: where it began says whether the GUI took it.
            m_pressRoot = root;
            m_pressTaken = target.Panel
                || root!.EventDispatcher.IsPointerOver(target.Point);
        }

        if (target.Mapped)
        {
            // A panel's pointer is where the ray crosses it, a fitted screen tier's where the
            // render-space pointer falls in its pixels (fingers come as the mouse SDL copies them
            // to). The frame's steps are mapped the same way, each from its own place.
            if (mouse != null)
            {
                MapSteps(mouse, target, centreAim);
                bridge.PumpDevices(new GuiPanelMouse(mouse, target.Point, m_mappedSteps), null,
                    devices.Keyboard);
            }
            else
            {
                bridge.PumpDevices(null, null, devices.Keyboard);
            }
        }
        else
        {
            bridge.PumpDevices(mouse, touch, devices.Keyboard);
        }

        // Keys, text and the pad through their events, in order; the pointer was polled above.
        bool backPressed = false;
        bool backUsed = false;
        foreach (InputEvent queued in devices.Events)
        {
            switch (queued.Kind)
            {
                case InputEventKind.KeyDown:
                case InputEventKind.KeyUp:
                case InputEventKind.TextInput:
                case InputEventKind.TextEditing:
                case InputEventKind.GamepadButtonDown:
                case InputEventKind.GamepadButtonUp:
                case InputEventKind.GamepadAxis:
                    // The back button: whether the GUI used it decides, with the game's bindings,
                    // whether it was handled (BackUnhandled).
                    if ((queued.Kind == InputEventKind.KeyDown) && (queued.Key == Diligent.Shell.KeyCode.Back))
                    {
                        backPressed = true;
                        backUsed = bridge.Dispatch(queued) || backUsed;
                    }
                    else
                    {
                        _ = bridge.Dispatch(queued);
                    }

                    break;

                default:
                    break;
            }
        }

        // A pad or keys with no event this frame still count.
        bridge.SyncInputKind();

        // What the action layer is told the GUI took: the pointer over GUI that takes it, or a
        // press that began there while it is held; the keys while text is edited. Added to any
        // earlier claim in this lane; EndFrame clears them after the frame read them.
        m_pointerTaken = pointer && (held
            ? m_pressTaken
            : (target.Panel || root!.EventDispatcher.IsPointerOver(target.Point)));
        bool keys = root!.EventDispatcher.WantsTextInput;
        m_textWanted = keys;
        if (!held)
        {
            m_pressRoot = null;
            m_pressTaken = false;
        }

        bool pointerTaken = m_pointerTaken;
        bool backBound = false;
        m_input.ForEachActionRuntime(runtime =>
        {
            ConsumptionMask mask = runtime.GetConsumptionMask();
            mask.Pointer = mask.Pointer || pointerTaken;
            mask.Keyboard = mask.Keyboard || keys;
            runtime.SetConsumptionMask(mask);
            backBound = backBound || runtime.IsKeyBound(Diligent.Shell.KeyCode.Back);
        });
        m_backUnhandled = backPressed && !backUsed && !backBound;
    }
}
