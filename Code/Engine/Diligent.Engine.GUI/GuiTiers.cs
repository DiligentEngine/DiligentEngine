using System.Collections.Generic;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Run;
using Diligent.Scenes;

namespace Diligent.Engine.GUI;

/// A screen tier: a root outside any scene holding a screen stack (the shared tier the overlay
/// layer above it too), and the game's screen it lays out for. With run screens on, each run (an
/// editor Game tab's game) has one of its own.
///
/// THE BEEF'S "A HELD REFERENCE EACH, RELEASED IN REVERSE" IS GONE from all three tier types: the
/// GUI counts no references, so a tier holds its root and its stack plainly and the collector takes
/// what nothing holds. The BRIDGE was the one piece the Beef deleted by hand, because it borrows
/// the root's dispatcher and a freed root would have left it dangling; it holds nothing to release
/// here, so a teardown drops the reference and the order no longer carries that weight. The
/// SCREENS are still cleared by hand on the way out, which is not about memory: a screen's hooks
/// run as it leaves the stack, and they must run while the tier is still whole.
public sealed class GuiScreenTier
{
    /// The run it belongs to, by id; nought for the shared tier.
    public RunId Run;

    /// The stack is the root's child (its id "screens").
    public SceneRoot? Root;

    public ScreenStack? Screens;

    /// Its input, into the root's dispatcher (MakeBridge).
    public GuiInputBridge? Bridge;

    /// The game's render resolution (nought: none) and how it fits its target.
    public Float2 Resolution = Float2.Zero;

    public FitMode Fit = FitMode.Letterbox;

    public ScreenOrientation Orientation = ScreenOrientation.Any;

    /// The target it last drew into, and the turn it took there: what the pointer maps against.
    public Float2 TargetSize = Float2.Zero;

    public ContentRotation Turn = ContentRotation.None;

    /// The part of the target it was fitted into (empty: all of it).
    public Rectangle Area;

    public bool HasResolution => (Resolution.X > 0.0f) && (Resolution.Y > 0.0f);
}

/// One scene's GUI: a root of its own, drawn wherever the scene renders, with the layer its
/// billboards are in under its canvases.
public sealed class GuiSceneTier
{
    /// BORROWED: the scene outlives its tier, which goes as it is destroyed.
    public Scene? Scene;

    public SceneRoot? Root;

    /// Under every canvas; it paints nothing, so it takes no pointer.
    public UIWidget? Billboards;

    /// Its canvases' hosts, in the root, in no order.
    public List<GuiCanvasHost> Canvases { get; } = [];

    /// Its input, into the root's dispatcher (MakeBridge).
    public GuiInputBridge? Bridge;
}

/// A root of its own a texture's content is drawn in (a render-texture canvas's, a world panel's),
/// never in a scene's tier: made for its entity the first time, holding that content alone, kept
/// while its component claims it each frame.
public sealed class GuiTextureRoot
{
    /// BORROWED, and with the entity the key: compared, never followed once the scene goes.
    public Scene? Scene;

    public EntityHandle Entity = EntityHandle.Invalid;

    public SceneRoot? Root;

    /// Claimed this frame; an unclaimed root goes at the end of the sync.
    public bool Seen;

    /// Its input, into the root's dispatcher (MakeBridge).
    public GuiInputBridge? Bridge;
}
