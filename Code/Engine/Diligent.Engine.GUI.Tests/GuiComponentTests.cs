using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.GUI.Tests;

/// The GUI's components through the scene format: what is authored comes back, under its fixed
/// keys.
public sealed class GuiComponentTests
{
    [Fact]
    public void ACanvasComponentRoundTripsThroughTheSceneFormat()
    {
        Guid document = Guid.NewGuid();
        Guid sheet = Guid.NewGuid();
        using Scene authored = new Scene();
        GuiScene.AddGuiSceneManagers(authored);
        EntityHandle entity = authored.CreateEntity("hud");
        ref GuiCanvasComponent a = ref authored.GetSystem<GuiCanvasComponentManager>()!.Add(entity);
        a.Document.SetId(document);
        a.Sheet.SetId(sheet);
        a.Order = 7;
        a.Visible = false;
        a.Interactive = false;
        a.ScalerMode = GuiScalerMode.ReferenceResolution;
        a.ReferenceResolution = new Float2(1280.0f, 800.0f);
        a.RenderMode = GuiCanvasRenderMode.RenderTexture;
        a.RenderTextureWidth = 256;
        a.RenderTextureHeight = 128;
        Guid id = authored.GetEntityId(entity);

        using Scene loaded = new Scene();
        GuiScene.AddGuiSceneManagers(loaded);
        RoundTrip(authored, loaded);

        EntityHandle found = loaded.FindEntity(id);
        Assert.True(loaded.IsValid(found));
        GuiCanvasComponentManager canvases = loaded.GetSystem<GuiCanvasComponentManager>()!;
        Assert.True(canvases.Has(found));
        ref GuiCanvasComponent b = ref canvases.Edit(found);
        Assert.Equal(document, b.Document.Id);
        Assert.Equal(sheet, b.Sheet.Id);
        Assert.Equal(7, b.Order);
        Assert.False(b.Visible);
        Assert.False(b.Interactive);
        Assert.Equal(GuiScalerMode.ReferenceResolution, b.ScalerMode);
        Assert.Equal(1280.0f, b.ReferenceResolution.X);
        Assert.Equal(800.0f, b.ReferenceResolution.Y);
        Assert.Equal(GuiCanvasRenderMode.RenderTexture, b.RenderMode);
        Assert.Equal(256u, b.RenderTextureWidth);
        Assert.Equal(128u, b.RenderTextureHeight);
    }

    [Fact]
    public void ABillboardAndAWorldPanelRoundTripThroughTheSceneFormat()
    {
        Guid document = Guid.NewGuid();
        Guid sheet = Guid.NewGuid();
        using Scene authored = new Scene();
        GuiScene.AddGuiSceneManagers(authored);
        EntityHandle entity = authored.CreateEntity("guard");
        ref GuiBillboardComponent plate =
            ref authored.GetSystem<GuiBillboardComponentManager>()!.Add(entity);
        plate.Document.SetId(document);
        plate.Sheet.SetId(sheet);
        plate.Offset = new Float3(0.0f, 2.0f, 0.5f);
        plate.Orientation = GuiBillboardOrientation.Screen;
        plate.ScaleMode = GuiBillboardScale.Distance;
        plate.ReferenceDistance = 6.0f;
        plate.MinScale = 0.5f;
        plate.MaxScale = 3.0f;
        plate.Visible = false;
        plate.ScalerMode = GuiScalerMode.ReferenceResolution;
        plate.ReferenceResolution = new Float2(1280.0f, 800.0f);
        ref GuiWorldPanelComponent panel =
            ref authored.GetSystem<GuiWorldPanelComponentManager>()!.Add(entity);
        panel.Document.SetId(document);
        panel.Sheet.SetId(sheet);
        panel.SizeMeters = new Float2(2.0f, 1.0f);
        panel.PixelsPerMeter = 300.0f;
        panel.Interactive = false;
        panel.Visible = false;
        Guid id = authored.GetEntityId(entity);

        using Scene loaded = new Scene();
        GuiScene.AddGuiSceneManagers(loaded);
        RoundTrip(authored, loaded);

        EntityHandle found = loaded.FindEntity(id);
        Assert.True(loaded.IsValid(found));
        GuiBillboardComponentManager billboards =
            loaded.GetSystem<GuiBillboardComponentManager>()!;
        Assert.True(billboards.Has(found));
        ref GuiBillboardComponent b = ref billboards.Edit(found);
        Assert.True((b.Document.Id == document) && (b.Sheet.Id == sheet));
        Assert.True((b.Offset.Y == 2.0f) && (b.Offset.Z == 0.5f));
        Assert.Equal(GuiBillboardOrientation.Screen, b.Orientation);
        Assert.Equal(GuiBillboardScale.Distance, b.ScaleMode);
        Assert.Equal(6.0f, b.ReferenceDistance);
        Assert.True((b.MinScale == 0.5f) && (b.MaxScale == 3.0f));
        Assert.False(b.Visible);
        Assert.Equal(GuiScalerMode.ReferenceResolution, b.ScalerMode);
        Assert.True((b.ReferenceResolution.X == 1280.0f) && (b.ReferenceResolution.Y == 800.0f));
        GuiWorldPanelComponentManager panels =
            loaded.GetSystem<GuiWorldPanelComponentManager>()!;
        Assert.True(panels.Has(found));
        ref GuiWorldPanelComponent p = ref panels.Edit(found);
        Assert.True((p.Document.Id == document) && (p.Sheet.Id == sheet));
        Assert.True((p.SizeMeters.X == 2.0f) && (p.SizeMeters.Y == 1.0f));
        Assert.Equal(300.0f, p.PixelsPerMeter);
        Assert.False(p.Interactive);
        Assert.False(p.Visible);
    }

    /// A billboard saved before the scaler loads (the manager reads version 1 as well as the
    /// current one: Lamplight's scenes hold such records) and keeps its pixels, consuming nothing
    /// past its fields.
    [Fact]
    public void AVersionOneBillboardRecordReadsAsConstantPixel()
    {
        Guid document = Guid.NewGuid();
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            // A version 1 record, as a scene saved before the scaler holds it.
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            VersionedPayload.Begin(writer, TypeId.Of("gui.Billboard"), 1);
            Guid id = document;
            SerializeValue(writer, "document", ref id);
            Guid sheet = Guid.Empty;
            SerializeValue(writer, "sheet", ref sheet);
            Float3 offset = new Float3(0.0f, 2.0f, 0.0f);
            SerializeValue(writer, "offset", ref offset);
            GuiBillboardOrientation orientation = GuiBillboardOrientation.Screen;
            writer.Key("orientation");
            SerializeEnum(writer, ref orientation);
            GuiBillboardScale scaleMode = GuiBillboardScale.Distance;
            writer.Key("scaleMode");
            SerializeEnum(writer, ref scaleMode);
            float referenceDistance = 6.0f;
            SerializeValue(writer, "referenceDistance", ref referenceDistance);
            float minScale = 0.5f;
            SerializeValue(writer, "minScale", ref minScale);
            float maxScale = 3.0f;
            SerializeValue(writer, "maxScale", ref maxScale);
            bool visible = false;
            SerializeValue(writer, "visible", ref visible);
            VersionedPayload.End(writer);
            uint trailing = 77;
            SerializeValue(writer, "trailing", ref trailing);
            Assert.True(writer.IsOk);
        }

        using Scene scene = new Scene();
        GuiScene.AddGuiSceneManagers(scene);
        GuiBillboardComponentManager billboards = scene.GetSystem<GuiBillboardComponentManager>()!;
        EntityHandle entity = scene.CreateEntity("guard");
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        billboards.ReadComponent(reader, entity);
        uint read = 0;
        SerializeValue(reader, "trailing", ref read);
        Assert.True(reader.IsOk, "a version 1 record loads");
        Assert.True(billboards.Has(entity));
        ref GuiBillboardComponent b = ref billboards.Edit(entity);
        Assert.True((b.Document.Id == document) && (b.MaxScale == 3.0f) && !b.Visible);
        Assert.Equal(GuiScalerMode.ConstantPixel, b.ScalerMode);
        Assert.True(read == 77, "nothing past the version 1 fields was consumed");
    }

    /// `authored` written as a scene and read back into `loaded`, which has the same managers.
    private static void RoundTrip(Scene authored, Scene loaded)
    {
        Core.IO.MemoryStream blob = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, authored);
            Assert.True(writer.IsOk);
        }

        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        {
            BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
            SceneSerializer.SerializeScene(reader, loaded);
            Assert.True(reader.IsOk);
        }
    }
}
