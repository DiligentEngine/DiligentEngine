using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.GUI;
using Diligent.GUI.Resources;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.RHI;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.GUI;

/// A GUI document on a quad in the world, in its entity's plane: a sign, a terminal.
///
/// Drawn into a texture at a density of its own (GuiWorldMath.WorldPanelPixels), its entity's
/// sprite driven to show it (added when missing), so it sits in the scene with its depth; the
/// pointer reaches it by a ray through the scene's camera when it is interactive.
[SerializableComponent("gui.WorldPanel")]
[Reflect]
[DisplayName("GUI World Panel")]
[Category("GUI")]
[Description("Shows a GUI document on a panel in the world, in the entity's plane, optionally taking the pointer.")]
public struct GuiWorldPanelComponent : ISerializable, IComponentResources
{
    // ---- authored ----

    public Ref<GuiDocument> Document = new Ref<GuiDocument>(Guid.Empty);

    /// Over the game's sheets, for this panel alone. Optional.
    public Ref<GuiStyleSheet> Sheet = new Ref<GuiStyleSheet>(Guid.Empty);

    /// The quad's extent in the world.
    public Float2 SizeMeters = new Float2(1.6f, 0.9f);

    /// The texture's density.
    public float PixelsPerMeter = 200.0f;

    public bool Interactive = true;

    public bool Visible = true;

    // ---- runtime, never serialized ----

    /// The tree built from the document. A HELD reference.
    [Hidden]
    public Node? Root = null;

    /// Its own root, never in a scene's GUI. A HELD reference.
    [Hidden]
    public SceneRoot? RenderRoot = null;

    /// What the tree was built from and the sheet applied, compared by reference (see
    /// GuiCanvasComponent.BuiltFrom). Borrowed.
    [Hidden]
    public GuiDocument? BuiltFrom = null;

    [Hidden]
    public GuiStyleSheet? SheetFrom = null;

    /// The subsystem's, and null until first drawn.
    [Hidden]
    public TextureHandle RenderTexture = TextureHandle.Invalid;

    [Hidden]
    public TextureViewHandle RenderTextureView = TextureViewHandle.Invalid;

    public GuiWorldPanelComponent()
    {
    }

    public void ResolveResources(ResourceManager manager)
    {
        Document.Bind(manager);
        Sheet.Bind(manager);
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "document", ref Document.Id);
        SerializeValue(ar, "sheet", ref Sheet.Id);
        SerializeValue(ar, "sizeMeters", ref SizeMeters);
        SerializeValue(ar, "pixelsPerMeter", ref PixelsPerMeter);
        SerializeValue(ar, "interactive", ref Interactive);
        SerializeValue(ar, "visible", ref Visible);
    }
}
