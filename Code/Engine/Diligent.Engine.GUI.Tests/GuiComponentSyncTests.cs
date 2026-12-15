using System;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.GUI;
using Diligent.GUI.Resources;
using Diligent.Render;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Scenes;
using Xunit;

using Math = Diligent.Core.Math;

namespace Diligent.Engine.GUI.Tests;

/// The components as the subsystem runs them: a canvas's tree in its scene's root (ordered, shown,
/// inert, rebuilt, swept, scaled, its own sheet), billboards placed as each view draws, a
/// render-texture canvas's texture shown on its entity's sprite, and a world panel's sprite and the
/// pointer reaching it by a ray.
[Collection("EngineGui")]
public sealed class GuiComponentSyncTests
{
    /// Input too: what a canvas takes is its tree's inertness, checked here; the pointer reaching
    /// it is the input pump's, with its own cases (GuiInputTests).
    [Fact]
    public void ACanvasShowsItsDocumentInItsScenesGuiOrderedShownAndTakingInputAsItSaysRebuiltWhenItsDocumentChangesGoneWhenDespawned()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        Scene level = engine.Scenes.CreateScene("level");
        GuiCanvasComponentManager? canvases = level.GetSystem<GuiCanvasComponentManager>();
        Assert.True(canvases != null, "installed by the scene composition");
        EntityHandle hud = level.CreateEntity("hud");
        EntityHandle pause = level.CreateEntity("pause");

        // BORROWED by the components, which compare them and never free them.
        GuiDocument pauseMenu = GuiTestEngine.MakeDocument("<Panel id=\"pause-menu\"/>");
        GuiDocument score = GuiTestEngine.MakeDocument("<Panel id=\"score\"/>");
        GuiDocument lives = GuiTestEngine.MakeDocument("<Panel id=\"lives\"/>");
        {
            ref GuiCanvasComponent c = ref canvases.Add(pause);
            c.Document.SetDirect(pauseMenu);
            c.Order = 5;
        }

        {
            ref GuiCanvasComponent c = ref canvases.Add(hud);
            c.Document.SetDirect(score);
            c.Order = 1;
        }

        engine.Frame();
        SceneRoot? root = engine.Gui.SceneRootFor(level);
        Assert.NotNull(root);
        Assert.True(root.ChildCount == 3, "the billboards' layer, then the canvases");
        Assert.Equal("billboards", ((UIWidget)root.GetChildAt(0)!).Tag);
        Assert.True(root.GetChildAt(1)!.FindElement("score") != null, "order 1 under order 5");
        Assert.NotNull(root.GetChildAt(2)!.FindElement("pause-menu"));
        Assert.Equal("canvas", ((UIWidget)root.GetChildAt(1)!).Tag);

        // Reordered.
        canvases.Edit(hud).Order = 9;
        engine.Frame();
        Assert.NotNull(root.GetChildAt(2)!.FindElement("score"));

        // Hidden, then its entity inactive; not interactive.
        Node? tree = canvases.Edit(hud).Root;
        Assert.NotNull(tree);
        canvases.Edit(hud).Visible = false;
        engine.Frame();
        Assert.False(tree.Displayed);
        canvases.Edit(hud).Visible = true;
        level.SetActive(hud, false);
        engine.Frame();
        Assert.False(tree.Displayed);
        level.SetActive(hud, true);
        canvases.Edit(hud).Interactive = false;
        engine.Frame();
        Assert.True(tree.Displayed);
        Assert.True(tree.IsTreeInert);

        // A new document product rebuilds the tree.
        canvases.Edit(hud).Document.SetDirect(lives);
        engine.Frame();
        Assert.NotNull(root.FindElement("lives"));
        Assert.Null(root.FindElement("score"));

        // Despawned: its host goes.
        level.DestroyEntity(hud);
        engine.Frame();
        Assert.Equal(2, root.ChildCount);
        Assert.Null(root.FindElement("lives"));
        engine.Scenes.DestroyScene(level);
    }

    [Fact]
    public void ACanvasScaledFromAReferenceResolutionFitsTheViewCentredAtConstantPixelsItFillsIt()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        Scene level = engine.Scenes.CreateScene("level");
        GuiCanvasComponentManager canvases = level.GetSystem<GuiCanvasComponentManager>()!;
        EntityHandle hud = level.CreateEntity("hud");
        GuiDocument frame = GuiTestEngine.MakeDocument("<Panel id=\"frame\"/>");
        {
            ref GuiCanvasComponent added = ref canvases.Add(hud);
            added.Document.SetDirect(frame);
            added.ScalerMode = GuiScalerMode.ReferenceResolution;
            added.ReferenceResolution = new Float2(400.0f, 300.0f);
        }

        engine.Frame();
        SceneRoot root = engine.Gui.SceneRootFor(level)!;
        Node? tree = canvases.Edit(hud).Root;
        Assert.NotNull(tree);

        LayOut(engine.Gui, root, new Float2(1000.0f, 600.0f));
        Assert.True(Near(tree.Size.X, 400.0f), "laid out at the reference");
        Assert.True(Near(tree.Size.Y, 300.0f));
        Assert.True(Near(tree.Scale.X, 2.0f), "scaled to fit the height");
        Assert.True(Near(tree.Position.X, 100.0f), "centred across");
        Assert.True(Near(tree.Position.Y, 0.0f));

        canvases.Edit(hud).ScalerMode = GuiScalerMode.ConstantPixel;
        engine.Frame();
        LayOut(engine.Gui, root, new Float2(1000.0f, 600.0f));
        Assert.True(Near(tree.Size.X, 1000.0f));
        Assert.True(Near(tree.Scale.X, 1.0f));
        engine.Scenes.DestroyScene(level);
    }

    [Fact]
    public void ACanvasesOwnSheetStylesItsDocumentAloneOverTheGames()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        Scene level = engine.Scenes.CreateScene("level");
        GuiCanvasComponentManager canvases = level.GetSystem<GuiCanvasComponentManager>()!;
        EntityHandle styled = level.CreateEntity("styled");
        EntityHandle plain = level.CreateEntity("plain");
        GuiStyleSheet sheet = new GuiStyleSheet
        {
            Css = ".title { width: 77px; height: 5px; }",
        };

        // The root is the canvas's area: the titles inside it are what the sheet sizes.
        GuiDocument styledDocument =
            GuiTestEngine.MakeDocument("<Panel><Panel class=\"title\" id=\"a\"/></Panel>");
        GuiDocument plainDocument =
            GuiTestEngine.MakeDocument("<Panel><Panel class=\"title\" id=\"b\"/></Panel>");
        {
            ref GuiCanvasComponent c = ref canvases.Add(styled);
            c.Document.SetDirect(styledDocument);
            c.Sheet.SetDirect(sheet);
        }

        canvases.Add(plain).Document.SetDirect(plainDocument);
        engine.Frame();
        SceneRoot root = engine.Gui.SceneRootFor(level)!;
        LayOut(engine.Gui, root, new Float2(800.0f, 600.0f));
        Node? a = root.FindElement("a");
        Node? b = root.FindElement("b");
        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.True(Near(a.Size.X, 77.0f));
        Assert.False(Near(b.Size.X, 77.0f));
        engine.Scenes.DestroyScene(level);
    }

    [Fact]
    public void BillboardsLiveInALayerUnderTheCanvasesPlacedAsEachViewDrawsAndGoWhenDespawned()
    {
        // DISPOSED LAST: the GUI's shutdown releases its renderers through it.
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        Assert.True(engine.Gui.IsRenderReady);
        Scene level = engine.Scenes.CreateScene("level");
        GuiBillboardComponentManager? billboards =
            level.GetSystem<GuiBillboardComponentManager>();
        Assert.NotNull(billboards);
        EntityHandle guard = level.CreateEntity("guard");
        level.SetLocalPosition(guard, new Float3(0.0f, 0.0f, 1.0f));
        level.UpdateTransforms();
        GuiDocument plateDocument =
            GuiTestEngine.MakeDocument("<Panel width=\"40\" height=\"20\" id=\"plate\"/>");
        billboards.Add(guard).Document.SetDirect(plateDocument);
        engine.Frame();
        SceneRoot root = engine.Gui.SceneRootFor(level)!;
        Node layer = root.GetChildAt(0)!;
        Assert.Equal(1, layer.ChildCount);
        Node? plate = billboards.Edit(guard).Root;
        Assert.Same(layer.GetChildAt(0), plate);

        SceneOverlayView view = new SceneOverlayView
        {
            SceneKey = level.Key,
            ViewProjection = SimpleProjection(),
            ViewportWidth = 200,
            ViewportHeight = 100,
            TargetWidth = 200,
            TargetHeight = 100,
            TargetFormat = TextureFormat.RGBA8Unorm,
        };
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            IRenderPassEncoder? pass = encoder!.BeginRenderPass(new RenderPassDesc());
            Assert.NotNull(pass);

            // Its size is known after this layout.
            engine.Gui.Render(pass, view);
            engine.Gui.Render(pass, view);
            Assert.True(Near(plate!.Size.X, 40.0f));
            Assert.True(Near(plate.Position.X, 80.0f), "centred on 100");
            Assert.True(Near(plate.Position.Y, 30.0f), "its bottom on 50");
            Assert.True(plate.Visible);

            // A canvas over the whole view (its content passing the pointer through, as a HUD's
            // frame does) leaves the billboard under it reachable: the canvas's host and the
            // billboards' layer take no pointer themselves.
            GuiCanvasComponentManager canvases = level.GetSystem<GuiCanvasComponentManager>()!;
            EntityHandle hud = level.CreateEntity("hud");
            GuiDocument hudDocument = GuiTestEngine.MakeDocument(
                "<Panel pointer-events=\"none\"><Label text=\"title\"/></Panel>");
            canvases.Add(hud).Document.SetDirect(hudDocument);
            engine.Frame();
            engine.Gui.Render(pass, view);
            Assert.Same(plate, root.EventDispatcher.NodeAt(new Float2(100.0f, 40.0f)));
            Assert.False(root.EventDispatcher.IsPointerOver(new Float2(10.0f, 90.0f)),
                "nothing that takes it there");
            Node? under = root.EventDispatcher.NodeAt(new Float2(10.0f, 90.0f));
            Assert.True(!ReferenceEquals(under, layer) && (under is not GuiCanvasHost),
                "the layer and the host are passed through");

            // Behind the camera.
            level.SetLocalPosition(guard, new Float3(0.0f, 0.0f, -1.0f));
            level.UpdateTransforms();
            engine.Gui.Render(pass, view);
            Assert.False(plate.Visible);
            pass.End();
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
        }

        level.DestroyEntity(guard);
        engine.Frame();
        Assert.Equal(0, layer.ChildCount);
        engine.Scenes.DestroyScene(level);
    }

    /// Removing a render-texture canvas, or resizing one, waited for the GPU inside the frame (on
    /// the web that drops the frame's submit). The old textures are destroyed through the device,
    /// which keeps them while the frames in flight sample them.
    [Fact]
    public void RemovedAndResizedTexturesAreDestroyedThroughTheDeviceNeverWaitedFor()
    {
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        Assert.True(engine.Gui.IsRenderReady);
        Scene level = engine.Scenes.CreateScene("level");
        SpriteComponentManager sprites = level.AddSystem<SpriteComponentManager>();
        GuiCanvasComponentManager canvases = level.GetSystem<GuiCanvasComponentManager>()!;
        GuiDocument monitor = GuiTestEngine.MakeDocument("<Panel/>");
        EntityHandle[] screens = new EntityHandle[3];
        for (int i = 0; i < 3; i++)
        {
            screens[i] = level.CreateEntity("screen");
            _ = sprites.Add(screens[i]);
            ref GuiCanvasComponent added = ref canvases.Add(screens[i]);
            added.Document.SetDirect(monitor);
            added.RenderMode = GuiCanvasRenderMode.RenderTexture;
            added.RenderTextureWidth = 64;
            added.RenderTextureHeight = 32;
        }

        engine.Frame();
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            engine.Gui.RenderTextures(encoder!, 0);
            Assert.Equal(3, engine.Gui.TextureCount);
            uint texturesBefore = device.Textures.Count;
            int waitsBefore = device.WaitCount;

            // A resize remakes the texture and destroys the old one (the device keeps it while
            // the frames in flight sample it).
            canvases.Edit(screens[0]).RenderTextureWidth = 128;
            engine.Frame();
            engine.Gui.RenderTextures(encoder!, 1);
            Assert.Equal(3, engine.Gui.TextureCount);
            Assert.True(device.Textures.Count == texturesBefore,
                "the old one left the device's table");

            // Two removed in one frame: both destroyed.
            level.DestroyEntity(screens[1]);
            level.DestroyEntity(screens[2]);
            engine.Frame();
            engine.Gui.RenderTextures(encoder!, 0);
            Assert.Equal(1, engine.Gui.TextureCount);
            Assert.True(device.Textures.Count + 2 <= texturesBefore);
            Assert.True(device.WaitCount == waitsBefore, "and never a wait for the GPU");
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
        }

        engine.Scenes.DestroyScene(level);
    }

    [Fact]
    public void ARenderTextureCanvasDrawsIntoATextureOfItsOwnItsEntitysSpriteShowsItAndItGoesWithTheCanvas()
    {
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        Assert.True(engine.Gui.IsRenderReady);
        Scene level = engine.Scenes.CreateScene("level");

        // The render managers come from the render subsystem normally; added by hand here.
        SpriteComponentManager sprites = level.AddSystem<SpriteComponentManager>();
        GuiCanvasComponentManager canvases = level.GetSystem<GuiCanvasComponentManager>()!;
        EntityHandle screen = level.CreateEntity("screen");
        _ = sprites.Add(screen);
        GuiDocument monitor = GuiTestEngine.MakeDocument("<Panel id=\"monitor\"/>");
        {
            ref GuiCanvasComponent added = ref canvases.Add(screen);
            added.Document.SetDirect(monitor);
            added.RenderMode = GuiCanvasRenderMode.RenderTexture;
            added.RenderTextureWidth = 128;
            added.RenderTextureHeight = 64;
        }

        engine.Frame();
        Assert.NotNull(canvases.Edit(screen).RenderRoot);
        SceneRoot root = engine.Gui.SceneRootFor(level)!;
        Assert.True(root.ChildCount == 1,
            "the billboards' layer alone: not in the scene's GUI");
        Assert.NotNull(canvases.Edit(screen).RenderRoot!.FindElement("monitor"));

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            ulong passesBefore = device.Counters().RenderPasses;
            engine.Gui.RenderTextures(encoder!, 0);
            Assert.Equal(1, engine.Gui.TextureCount);
            Assert.True(canvases.Edit(screen).RenderTextureView.IsValid);
            Assert.True(sprites.Edit(screen).Texture
                == canvases.Edit(screen).RenderTextureView);
            Assert.True(Near(canvases.Edit(screen).RenderRoot!.ViewportSize.X, 128.0f));
            ulong passes = device.Counters().RenderPasses;
            Assert.True(passes > passesBefore, "its own pass");

            // Once a frame.
            engine.Gui.RenderTextures(encoder!, 0);
            Assert.Equal(passes, device.Counters().RenderPasses);

            // Back over the view: in the scene's GUI again, the texture let go next time.
            canvases.Edit(screen).RenderMode = GuiCanvasRenderMode.ScreenOverlay;
            engine.Frame();
            Assert.NotNull(root.FindElement("monitor"));
            engine.Gui.RenderTextures(encoder!, 1);
            Assert.Equal(0, engine.Gui.TextureCount);
            Assert.False(sprites.Edit(screen).Texture.IsValid);

            // Into a texture again, then despawned: the texture goes.
            canvases.Edit(screen).RenderMode = GuiCanvasRenderMode.RenderTexture;
            engine.Frame();
            engine.Gui.RenderTextures(encoder!, 0);
            Assert.Equal(1, engine.Gui.TextureCount);
            level.DestroyEntity(screen);
            engine.Frame();
            engine.Gui.RenderTextures(encoder!, 1);
            Assert.Equal(0, engine.Gui.TextureCount);
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
        }

        engine.Scenes.DestroyScene(level);
    }

    [Fact]
    public void AWorldPanelDrivesItsSpriteAndThePointerReachesItByARayHoveredClickedTheGameTold()
    {
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        Assert.True(engine.Gui.IsRenderReady);
        Scene level = engine.Scenes.CreateScene("level");
        SpriteComponentManager sprites = level.AddSystem<SpriteComponentManager>();
        CameraComponentManager cameras = level.AddSystem<CameraComponentManager>();
        EntityHandle camera = level.CreateEntity("camera");
        level.SetLocalPosition(camera, new Float3(0.0f, 2.0f, 10.0f));
        _ = cameras.Add(camera);
        EntityHandle kiosk = level.CreateEntity("kiosk");
        level.SetLocalPosition(kiosk, new Float3(0.0f, 2.0f, 0.0f));
        level.UpdateTransforms();
        GuiWorldPanelComponentManager panels =
            level.GetSystem<GuiWorldPanelComponentManager>()!;
        GuiDocument tap = GuiTestEngine.MakeDocument("<Button id=\"tap\" text=\"Tap\"/>");
        {
            ref GuiWorldPanelComponent added = ref panels.Add(kiosk);
            added.Document.SetDirect(tap);
            added.SizeMeters = new Float2(2.0f, 1.0f);
            added.PixelsPerMeter = 100.0f;
        }

        engine.Frame();
        Assert.NotNull(panels.Edit(kiosk).RenderRoot);
        Assert.False(sprites.Has(kiosk));

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            engine.Gui.RenderTextures(encoder!, 0);
            Assert.True(sprites.Has(kiosk), "added for it");
            Assert.True(panels.Edit(kiosk).RenderTextureView.IsValid);
            Assert.True(sprites.Edit(kiosk).Texture == panels.Edit(kiosk).RenderTextureView);
            Assert.Equal(SpriteOrientation.EntityOriented, sprites.Edit(kiosk).Orientation);
            Assert.True(sprites.Edit(kiosk).PostTonemap);
            Assert.True(sprites.Edit(kiosk).Visible);
            Assert.True(Near(sprites.Edit(kiosk).Size.X, 2.0f * 204.0f / 200.0f),
                "the transparent edge's share");
            Assert.True(Near(panels.Edit(kiosk).RenderRoot!.ViewportSize.X, 200.0f));
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
        }

        // The scene's GUI drew at 800 by 600: its camera's ray through the middle meets the panel,
        // at its pixels' middle (the root laid out there by the textures' draw above).
        int clicks = 0;
        SceneRoot panelRoot = panels.Edit(kiosk).RenderRoot!;
        _ = panels.Edit(kiosk).Root!.AddEventListener(EventType.MouseClick, e => clicks++);
        engine.Gui.SceneRootFor(level)!.ViewportSize = new Float2(800.0f, 600.0f);
        GuiFakeMouse mouse = engine.Devices.FakeMouse;
        mouse.X = 400.0f;
        mouse.Y = 300.0f;
        engine.Frame();
        Assert.Same(panelRoot, engine.Gui.ActiveInputRoot);
        Assert.True(engine.Gui.PointerOverGui);
        Assert.True(engine.PointerClaimed);
        Assert.True(Near(panelRoot.EventDispatcher.MousePosition.X, 100.0f),
            "the hit's uv in its pixels");
        Assert.True(Near(panelRoot.EventDispatcher.MousePosition.Y, 50.0f));
        mouse.Down = true;
        engine.Frame();
        mouse.Down = false;
        engine.Frame();
        Assert.Equal(1, clicks);

        // Off the panel: the game's.
        mouse.X = 10.0f;
        mouse.Y = 10.0f;
        engine.Frame();
        Assert.NotSame(panelRoot, engine.Gui.ActiveInputRoot);
        Assert.False(engine.Gui.PointerOverGui);
        engine.Scenes.DestroyScene(level);
    }

    private static bool Near(float actual, float expected, float tolerance = 0.001f) =>
        Math.Abs(actual - expected) < tolerance;

    /// The scene's GUI styled and laid out at `size`, as a frame's draw does.
    private static void LayOut(GuiSubsystem gui, SceneRoot root, Float2 size)
    {
        root.ViewportSize = size;
        gui.Styles.MediaContext = root.MediaContext;
        gui.Styles.ApplyTree(root);
        _ = root.UpdateLayout();
    }

    /// A projection a test reads at a glance: clip = (x, y, z, z), so a point's place on screen is
    /// (x / z, y / z) and it is behind the camera when z &lt;= 0.
    private static Float4x4 SimpleProjection()
    {
        Float4x4 m = Float4x4.Identity();
        m[2, 3] = 1.0f;
        m[3, 3] = 0.0f;
        return m;
    }
}
