using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.GUI;
using Diligent.GUI.Resources;
using Diligent.Resource;
using Diligent.Scenes;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.GUI;

/// A GUI document over its entity, facing the view: a nameplate, a health bar.
///
/// Its trees live in a layer under the scene's canvases, each placed through the view's camera as
/// it draws (GuiWorldMath.PlaceBillboard): hung by its bottom centre on the projected point,
/// hidden behind the camera, scaled with distance and with the view's resolution when asked.
[SerializableComponent("gui.Billboard", 2, 1)]
[Reflect]
[DisplayName("GUI Billboard")]
[Category("GUI")]
[Description("Shows a GUI document over the entity, such as a nameplate or a health bar.")]
public struct GuiBillboardComponent : ISerializable, IComponentResources
{
    // ---- authored ----

    public Ref<GuiDocument> Document = new Ref<GuiDocument>(Guid.Empty);

    /// Over the game's sheets, for this billboard alone. Optional.
    public Ref<GuiStyleSheet> Sheet = new Ref<GuiStyleSheet>(Guid.Empty);

    public Float3 Offset = new Float3(0.0f, 0.0f, 0.0f);

    public GuiBillboardOrientation Orientation = GuiBillboardOrientation.Cylindrical;

    public GuiBillboardScale ScaleMode = GuiBillboardScale.Fixed;

    /// Distance mode: the scale is this over the distance, within MinScale and MaxScale.
    public float ReferenceDistance = 10.0f;

    public float MinScale = 0.3f;

    public float MaxScale = 2.0f;

    /// ReferenceResolution: sized as at the reference resolution, scaled with the view as a canvas
    /// is, so a label keeps its share of the screen at any resolution. ConstantPixel: the same
    /// pixels at any resolution.
    public GuiScalerMode ScalerMode = GuiScalerMode.ConstantPixel;

    public Float2 ReferenceResolution = new Float2(1920.0f, 1080.0f);

    public bool Visible = true;

    // ---- runtime, never serialized ----

    /// The tree built from the document. A HELD reference.
    [Hidden]
    public Node? Root = null;

    /// What the tree was built from and the sheet applied, compared by reference (see
    /// GuiCanvasComponent.BuiltFrom). Borrowed.
    [Hidden]
    public GuiDocument? BuiltFrom = null;

    [Hidden]
    public GuiStyleSheet? SheetFrom = null;

    public GuiBillboardComponent()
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
        SerializeValue(ar, "offset", ref Offset);

        ar.Key("orientation");
        SerializeEnum(ar, ref Orientation);

        ar.Key("scaleMode");
        SerializeEnum(ar, ref ScaleMode);

        SerializeValue(ar, "referenceDistance", ref ReferenceDistance);
        SerializeValue(ar, "minScale", ref MinScale);
        SerializeValue(ar, "maxScale", ref MaxScale);
        SerializeValue(ar, "visible", ref Visible);

        // Data version 2: the scaler; a version 1 record reads as ConstantPixel.
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 2))
        {
            ar.Key("scalerMode");
            SerializeEnum(ar, ref ScalerMode);

            SerializeValue(ar, "referenceResolution", ref ReferenceResolution);
        }
    }
}
