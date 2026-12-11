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

/// A GUI document shown in its scene's GUI: a menu, a HUD. Spawned it opens, despawned it closes,
/// so a menu riding in a scene or a prefab has no lifetime of its own to keep in step.
///
/// The tree, its host and a render texture's root are the SUBSYSTEM's to build: a component is a
/// struct in a packed pool, and building needs the GUI's context, which a headless scene consumer
/// never has. The component holds its own reference to each, which its manager lets go when the
/// component is removed.
[SerializableComponent("gui.Canvas")]
[Reflect]
[DisplayName("GUI Canvas")]
[Category("GUI")]
[Description("Shows a GUI document in its scene, as a menu or a HUD, or draws it into a texture.")]
public struct GuiCanvasComponent : ISerializable, IComponentResources
{
    // ---- authored ----

    public Ref<GuiDocument> Document = new Ref<GuiDocument>(Guid.Empty);

    /// Over the game's sheets, for this canvas alone. Optional.
    public Ref<GuiStyleSheet> Sheet = new Ref<GuiStyleSheet>(Guid.Empty);

    /// Among the scene's canvases: higher on top.
    public int Order = 0;

    public bool Visible = true;

    public bool Interactive = true;

    public GuiScalerMode ScalerMode = GuiScalerMode.ConstantPixel;

    public Float2 ReferenceResolution = new Float2(1920.0f, 1080.0f);

    public GuiCanvasRenderMode RenderMode = GuiCanvasRenderMode.ScreenOverlay;

    /// Render texture mode: the texture's size, in pixels.
    public uint RenderTextureWidth = 512;

    public uint RenderTextureHeight = 512;

    // ---- runtime, never serialized ----

    /// The tree built from the document. A HELD reference.
    [Hidden]
    public Node? Root = null;

    /// Its place in the scene's root, which carries the order and the scaler. A HELD reference.
    [Hidden]
    public UIWidget? Host = null;

    /// The document product it was built from, compared by reference so a re-cook rebuilds (the
    /// resource manager parks a replaced product for frames, so a new one never takes its address
    /// while the GUI polls each frame). Borrowed.
    [Hidden]
    public GuiDocument? BuiltFrom = null;

    /// The sheet product applied, compared as BuiltFrom is. Borrowed.
    [Hidden]
    public GuiStyleSheet? SheetFrom = null;

    /// Render texture mode: a root of its own, never in a scene's GUI. A HELD reference.
    [Hidden]
    public SceneRoot? RenderRoot = null;

    /// Render texture mode: the subsystem's, and null until first drawn.
    [Hidden]
    public TextureHandle RenderTexture = TextureHandle.Invalid;

    [Hidden]
    public TextureViewHandle RenderTextureView = TextureViewHandle.Invalid;

    public GuiCanvasComponent()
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
        SerializeValue(ar, "order", ref Order);
        SerializeValue(ar, "visible", ref Visible);
        SerializeValue(ar, "interactive", ref Interactive);

        ar.Key("scalerMode");
        SerializeEnum(ar, ref ScalerMode);

        SerializeValue(ar, "referenceResolution", ref ReferenceResolution);

        ar.Key("renderMode");
        SerializeEnum(ar, ref RenderMode);

        SerializeValue(ar, "renderTextureWidth", ref RenderTextureWidth);
        SerializeValue(ar, "renderTextureHeight", ref RenderTextureHeight);
    }
}
