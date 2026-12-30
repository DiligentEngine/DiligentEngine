using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Fonts.Coverage.Baker;
using Diligent.Fonts.Resource;
using Diligent.GUI;
using Diligent.GUI.Resources;
using Diligent.Render;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Scenes;
using Xunit;

using Math = Diligent.Core.Math;

namespace Diligent.Engine.GUI.Tests;

/// The subsystem's core: the screen tier (the screen stack under the overlay layer) and the scene
/// tier (a root per scene); the game's sheets in order over the theme, restyled when one is cooked
/// again; the fonts; both tiers drawn into the engine's overlay passes (the Null device, the
/// shaders from the data root), the screen's placed at the game's resolution and orientation (its
/// pointer taken to the tier's pixels), a tier per run; the overlay layer, modal while it shows; an
/// editor's preview.
[Collection("EngineGui")]
public sealed class GuiSubsystemTests
{
    [Fact]
    public void TheScreenTierHoldsTheTouchGuideUnderTheScreenStackUnderTheOverlayLayerAndEachSceneARootOfItsOwn()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        SceneRoot? screen = engine.Gui.ScreenRoot;
        Assert.NotNull(screen);
        Assert.Equal(3, screen.ChildCount);
        Assert.Same(engine.Gui.TouchGuide, screen.GetChildAt(0));
        Assert.Same(engine.Gui.Screens, screen.GetChildAt(1));
        Assert.Same(engine.Gui.OverlayLayer, screen.GetChildAt(2));
        Assert.Same(engine.Gui.Resources, engine.Gui.GuiContext.ResourceProvider);
        Assert.NotNull(engine.Gui.Fonts);

        Scene level = engine.Scenes.CreateScene("level");
        SceneRoot? root = engine.Gui.SceneRootFor(level);
        Assert.NotNull(root);
        Assert.NotSame(screen, root);
        engine.Scenes.DestroyScene(level);

        // Compared, never followed.
        Assert.Null(engine.Gui.SceneRootFor(level));
        Assert.True(ReferenceEquals(engine.Gui.ScreenRoot, screen),
            "the screen tier outlives a scene");
    }

    [Fact]
    public void TheGamesSheetsApplyInOrderOverTheThemeRestyleWhenOneIsCookedAgainAndADocumentPushesByItsGuid()
    {
        // DISPOSED LAST: the provider lets go of its bindings through it.
        using GuiTestProject project = new GuiTestProject("scratch_engine_gui_sheets");
        Guid shared = project.Sheet("base", "#box { width: 120px; height: 10px; }");
        Guid game = project.Sheet("game", "#box { width: 200px; }");
        Guid menu = project.Document("menu", "<Screen><Panel id=\"box\"/></Screen>");
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.SetResourceManager(project.Resources);
        try
        {
            engine.Gui.SetStyleSheets([shared, game]);
            Assert.Equal(2, engine.Gui.StyleSheets.Count);

            Assert.NotNull(engine.Gui.Screens!.PushDocument(GuiTestProject.Braced(menu)));
            engine.Gui.ScreenRoot!.ViewportSize = new Float2(800.0f, 600.0f);
            engine.Frame();
            Node? box = engine.Gui.ScreenRoot.FindElement("box");
            Assert.NotNull(box);
            Assert.True(Near(box.Size.X, 200.0f), "the game's over the shared one");
            Assert.True(Near(box.Size.Y, 10.0f), "what it leaves is the shared one's");

            ulong generation = engine.Gui.SheetGeneration;
            engine.Frame();
            Assert.True(engine.Gui.SheetGeneration == generation,
                "nothing changed: nothing re-applied");
            project.RewriteSheet(game, "#box { width: 150px; }");
            engine.Frame();
            Assert.Equal(generation + 1, engine.Gui.SheetGeneration);
            Assert.True(Near(box.Size.X, 150.0f));
        }
        finally
        {
            // Before the project goes.
            engine.Gui.SetResourceManager(null);
        }
    }

    /// Both tiers drawn, the screen half: the scene half is the case after.
    [Fact]
    public void TheScreenTierDrawsIntoTheEnginesOverlayPassItsLayersBeforeItsPass()
    {
        // DISPOSED LAST: the GUI's shutdown releases its renderers through it.
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        Assert.True(engine.Gui.IsRenderReady);
        Assert.NotNull(engine.Gui.GuiContext.PictureBaker);

        // A faded group on a screen: its layer is drawn before the screen's pass.
        Panel group = new Panel
        {
            Size = new Float2(60.0f, 40.0f),
        };
        NodeBox look = new NodeBox
        {
            BackgroundColor = new Color(1.0f, 0.0f, 0.0f, 1.0f),
        };
        group.SetBox(look);
        group.Alpha = 0.5f;
        Panel inner = new Panel
        {
            Size = new Float2(20.0f, 20.0f),
        };
        NodeBox innerLook = new NodeBox
        {
            BackgroundColor = new Color(0.0f, 0.0f, 1.0f, 1.0f),
        };
        inner.SetBox(innerLook);
        _ = group.AddChild(inner);
        Assert.NotNull(engine.Gui.Screens!.Push(group));
        engine.Frame();

        ScreenOverlayView view = new ScreenOverlayView
        {
            Width = 320,
            Height = 180,
            TargetFormat = TextureFormat.RGBA8UnormSrgb,
        };
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            ulong passesBefore = device.Counters().RenderPasses;
            engine.Gui.PrepareOverlay(encoder!, view);
            ulong layerPasses = device.Counters().RenderPasses - passesBefore;
            Assert.True(layerPasses == 1,
                "the faded group's layer, before the overlay pass opens");
            Assert.True(Near(engine.Gui.ScreenRoot!.ViewportSize.X, 320.0f));
            IRenderPassEncoder? pass = encoder!.BeginRenderPass(new RenderPassDesc());
            Assert.NotNull(pass);
            ulong drawsBefore = device.Counters().Draws;
            engine.Gui.Render(pass, view);
            Assert.True(device.Counters().Draws > drawsBefore);
            Assert.True(device.Counters().RenderPasses - passesBefore == layerPasses + 1,
                "Render opened none");

            // Unprepared (another view): drawn in the pass all the same.
            ulong drawsUnprepared = device.Counters().Draws;
            engine.Gui.Render(pass, view);
            Assert.True(device.Counters().Draws > drawsUnprepared);
            pass.End();
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
        }
    }

    /// Both tiers drawn, the scene half: the view's scene root, laid out at its viewport, drawn
    /// while a canvas shows something; another scene's view draws nothing of it.
    [Fact]
    public void TheSceneTierDrawsIntoTheEnginesOverlayPassForItsOwnScenesViewAlone()
    {
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        Assert.True(engine.Gui.IsRenderReady);

        Scene level = engine.Scenes.CreateScene("level");
        SceneRoot? root = engine.Gui.SceneRootFor(level);
        Assert.NotNull(root);
        Panel badge = new Panel
        {
            Size = new Float2(30.0f, 30.0f),
        };
        NodeBox badgeLook = new NodeBox
        {
            BackgroundColor = new Color(0.0f, 1.0f, 0.0f, 1.0f),
        };
        badge.SetBox(badgeLook);

        // A canvas holds it: a scene's GUI draws while it shows something.
        GuiCanvasComponentManager canvases = level.GetSystem<GuiCanvasComponentManager>()!;
        EntityHandle hudEntity = level.CreateEntity("hud");
        GuiDocument document = GuiTestEngine.MakeDocument("<Panel/>");
        canvases.Add(hudEntity).Document.SetDirect(document);
        engine.Frame();
        Assert.NotNull(canvases.Edit(hudEntity).Root);
        _ = canvases.Edit(hudEntity).Root!.AddChild(badge);

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            IRenderPassEncoder? pass = encoder!.BeginRenderPass(new RenderPassDesc());
            Assert.NotNull(pass);
            SceneOverlayView sceneView = new SceneOverlayView
            {
                SceneKey = level.Key,
                ViewportX = 160,
                ViewportWidth = 160,
                ViewportHeight = 180,
                TargetWidth = 320,
                TargetHeight = 180,
                TargetFormat = TextureFormat.RGBA8Unorm,
            };
            ulong drawsScene = device.Counters().Draws;
            engine.Gui.Render(pass, sceneView);
            engine.Gui.Render(pass, sceneView);
            Assert.True(device.Counters().Draws > drawsScene);
            Assert.True(Near(root.ViewportSize.X, 160.0f));

            // A view of no scene of the GUI's draws nothing of this one.
            sceneView.SceneKey = SceneKey.None;
            ulong drawsOther = device.Counters().Draws;
            engine.Gui.Render(pass, sceneView);
            Assert.Equal(drawsOther, device.Counters().Draws);

            // A scene showing nothing is not even laid out for the view.
            Scene empty = engine.Scenes.CreateScene("empty");
            SceneRoot? emptyRoot = engine.Gui.SceneRootFor(empty);
            Assert.NotNull(emptyRoot);
            Float2 before = emptyRoot.ViewportSize;
            sceneView.SceneKey = empty.Key;
            engine.Gui.Render(pass, sceneView);
            Assert.True(emptyRoot.ViewportSize == before,
                "no canvas, no billboard: nothing done");
            pass.End();
            pool!.DestroyEncoder(ref encoder);
            engine.Scenes.DestroyScene(empty);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
        }

        engine.Scenes.DestroyScene(level);
    }

    /// A faded group in a scene's GUI: the prepare step draws its layer before the view's pass,
    /// as the screen's does, and the pass then only composites it. What was prepared is drawn once;
    /// the view drawn again records in place.
    [Fact]
    public void TheSceneTierDrawsItsLayersBeforeTheViewsPass()
    {
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        Assert.True(engine.Gui.IsRenderReady);

        Scene level = engine.Scenes.CreateScene("level");
        Panel group = new Panel
        {
            Size = new Float2(30.0f, 30.0f),
            Alpha = 0.5f,
        };
        group.SetBox(new NodeBox { BackgroundColor = new Color(0.0f, 1.0f, 0.0f, 1.0f) });
        Panel mark = new Panel
        {
            Size = new Float2(10.0f, 10.0f),
        };
        mark.SetBox(new NodeBox { BackgroundColor = new Color(1.0f, 1.0f, 1.0f, 1.0f) });
        _ = group.AddChild(mark);
        GuiCanvasComponentManager canvases = level.GetSystem<GuiCanvasComponentManager>()!;
        EntityHandle hudEntity = level.CreateEntity("hud");
        canvases.Add(hudEntity).Document.SetDirect(GuiTestEngine.MakeDocument("<Panel/>"));
        engine.Frame();
        _ = canvases.Edit(hudEntity).Root!.AddChild(group);

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            SceneOverlayView sceneView = new SceneOverlayView
            {
                SceneKey = level.Key,
                ViewportWidth = 160,
                ViewportHeight = 180,
                TargetWidth = 160,
                TargetHeight = 180,
                TargetFormat = TextureFormat.RGBA8Unorm,
            };
            ulong passesBefore = device.Counters().RenderPasses;
            engine.Gui.PrepareOverlay(encoder!, sceneView);
            Assert.True(device.Counters().RenderPasses - passesBefore == 1, "the group's layer");

            // Changed after the prepare step: the prepared draw lays nothing out, so the mark stays
            // waiting for layout; a draw that recorded in place instead would lay it out.
            mark.Size = new Float2(12.0f, 12.0f);
            Assert.True(mark.IsLayoutDirty);

            IRenderPassEncoder? pass = encoder!.BeginRenderPass(new RenderPassDesc());
            Assert.NotNull(pass);
            ulong drawsPrepared = device.Counters().Draws;
            engine.Gui.Render(pass, sceneView);
            Assert.True(device.Counters().Draws > drawsPrepared);
            Assert.True(device.Counters().RenderPasses - passesBefore == 2, "Render opened none");
            Assert.True(mark.IsLayoutDirty, "drawn from what was prepared");

            ulong drawsAgain = device.Counters().Draws;
            engine.Gui.Render(pass, sceneView);
            Assert.True(device.Counters().Draws > drawsAgain);
            Assert.False(mark.IsLayoutDirty, "laid out where it records");
            pass.End();
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
        }

        engine.Scenes.DestroyScene(level);
    }

    /// The built-in font is the GUI's own, not a data file: with no data mount (an exported
    /// player's data folder has none) it still serves, so a project naming no default font draws
    /// text.
    [Fact]
    public void TheBuiltInFontServesWithNoDataMount()
    {
        using GuiTestEngine engine = new GuiTestEngine(withoutData: true);
        IFontService? fonts = engine.Gui.Fonts;
        Assert.NotNull(fonts);
        Assert.Equal("Roboto", fonts.DefaultFontFamily);
        Assert.NotNull(fonts.GetFont("Roboto", 24.0f));
    }

    [Fact]
    public void TheProjectsFontsADefaultAndOthersEachAFamilyElseTheBuiltInFont()
    {
        Font body = new Font();
        MakeFontProduct(body, "Body");
        Font title = new Font();
        MakeFontProduct(title, "Title");
        using GuiTestEngine engine = new GuiTestEngine();
        IFontService? builtIn = engine.Gui.Fonts;
        Assert.NotNull(builtIn);
        Font?[] others = [title];

        engine.Gui.SetFonts(null, others);
        Assert.True(ReferenceEquals(engine.Gui.Fonts, builtIn), "others wait for a default");

        engine.Gui.SetFonts(body, others);
        IFontService? project = engine.Gui.Fonts;
        Assert.NotNull(project);
        Assert.NotSame(builtIn, project);
        Assert.True(ReferenceEquals(engine.Gui.GuiContext.FontService, project),
            "what text measures and draws with");
        Assert.Equal("Body", project.DefaultFontFamily);
        CachedFont? bodyFont = project.GetFont("Body", 24.0f);
        CachedFont? titleFont = project.GetFont("Title", 24.0f);
        Assert.NotNull(bodyFont);
        Assert.NotNull(titleFont);
        Assert.True(!ReferenceEquals(titleFont, bodyFont),
            "a label naming the title family gets the title face");

        engine.Gui.SetFonts(null, default);
        Assert.True(ReferenceEquals(engine.Gui.Fonts, builtIn));
        Assert.True(ReferenceEquals(engine.Gui.GuiContext.FontService, builtIn));
    }

    /// The fonts set again: the same ones keep the service; new ones restyle every label from the
    /// new service, the old one kept to the end (a label measured with it held its fonts, and a
    /// cook finishing mid-play sets the fonts again: freeing it at once left labels on freed
    /// fonts).
    [Fact]
    public void FontsSetAgainKeepTheirServiceOrRestyleEveryLabelFromTheNewOne()
    {
        Font body = new Font();
        MakeFontProduct(body, "Body");
        Font heading = new Font();
        MakeFontProduct(heading, "Heading");
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.SetFonts(body, default);
        IFontService? first = engine.Gui.Fonts;
        Label label = new Label
        {
            Text = "Lamp",
        };
        _ = engine.Gui.ScreenRoot!.AddChild(label);
        engine.Gui.ScreenRoot.ViewportSize = new Float2(800.0f, 600.0f);
        engine.Frame();
        Assert.True(label.GetTextLayout().Font != null, "measured with the project's font");

        engine.Gui.SetFonts(body, default);
        Assert.True(ReferenceEquals(engine.Gui.Fonts, first),
            "the same fonts: the same service");

        engine.Gui.SetFonts(heading, default);
        Assert.True(!ReferenceEquals(engine.Gui.Fonts, first));

        // Styled and measured again: no read of the first service's fonts.
        engine.Frame();
        Assert.NotNull(label.GetTextLayout().Font);
        Assert.True(engine.Gui.Fonts!.DefaultFontFamily == "Heading", "the new service's");
    }

    /// A game sheet's @font-face names a font asset by its guid, as every url() of a game's sheet
    /// does: the font joins the project's fonts under the face's name, and a label asking for
    /// that family and weight draws with it. With no project font, the built-in draws and the
    /// face waits.
    [Fact]
    public void AGameSheetsFontFaceIsAFontAssetALabelDrawsWith()
    {
        using GuiTestProject project = new GuiTestProject("scratch_engine_gui_font_face");
        Guid brand = project.Font("brand", "Fredoka");
        Guid game = project.Sheet("game",
            "@font-face { font-family: Brand; font-weight: 600; src: url(\"{" + brand + "}\"); }"
            + "#title { font-family: Brand; font-weight: 600; font-size: 24px; }");
        Guid menu = project.Document("menu", "<Screen><Label id=\"title\" text=\"A\"/></Screen>");
        Font body = new Font();
        MakeFontProduct(body, "Body");
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.SetResourceManager(project.Resources);
        try
        {
            engine.Gui.SetStyleSheets([game]);
            Assert.NotNull(engine.Gui.Screens!.PushDocument(GuiTestProject.Braced(menu)));
            engine.Gui.ScreenRoot!.ViewportSize = new Float2(800.0f, 600.0f);
            engine.Frame();
            Assert.False(engine.Gui.Fonts!.HasFamily("Brand SemiBold"), "no project font yet");

            engine.Gui.SetFonts(body, default);
            engine.Frame();
            IFontService fonts = engine.Gui.Fonts!;
            Assert.True(fonts.HasFamily("Brand SemiBold"));
            Label title = (Label)engine.Gui.ScreenRoot.FindElement("title")!;
            TextLayout layout = title.GetTextLayout().LayoutFor(
                new Rect(0.0f, 0.0f, 400.0f, 40.0f));
            Assert.NotEmpty(layout.GlyphRuns);
            Assert.Same(fonts.GetFont("Brand SemiBold", 24.0f), layout.GlyphRuns[0].Font);
            Assert.False(layout.GlyphRuns[0].SyntheticBold);
            Assert.NotSame(fonts.GetFont("Body", 24.0f), layout.GlyphRuns[0].Font);
        }
        finally
        {
            engine.Gui.SetResourceManager(null);
        }
    }

    /// The owners given with the fonts are held by the service made from them, still held once it
    /// is retired (labels may hold its fonts), and let go when the GUI goes.
    ///
    /// The Beef counted REFERENCES on a SharedObject stand-in. A hold here is one object whose
    /// handle counts it while it lives, so what the service does with it is measured on the
    /// HANDLE's count: it stands while the service lives and while a retired service keeps it, and
    /// it is given back when the GUI disposes both.
    [Fact]
    public void TheFontServiceHoldsTheFontsOwnersWhileItLives()
    {
        using GuiTestProject project = new GuiTestProject("scratch_engine_gui_font_owners");
        Guid menu = project.Document("menu", "<Panel/>");
        Guid other = project.Document("other", "<Panel/>");
        ResourceHandle? firstHandle = project.Resources.Bind<GuiDocument>(menu).Handle;
        ResourceHandle? secondHandle = project.Resources.Bind<GuiDocument>(other).Handle;
        Assert.NotNull(firstHandle);
        Assert.NotNull(secondHandle);

        Font body = new Font();
        MakeFontProduct(body, "Body");
        Font heading = new Font();
        MakeFontProduct(heading, "Heading");
        {
            using GuiTestEngine engine = new GuiTestEngine();
            ResourceHold first = new ResourceHold(firstHandle);
            engine.Gui.SetFonts(body, default, [first]);
            Assert.True(firstHandle.Holds == 1, "the service holds it");
            ResourceHold second = new ResourceHold(secondHandle);
            engine.Gui.SetFonts(heading, default, [second]);
            Assert.Equal(1, secondHandle.Holds);
            Assert.True(firstHandle.Holds == 1, "the retired service still holds it");
        }

        Assert.True((firstHandle.Holds == 0) && (secondHandle.Holds == 0),
            "let go with the GUI");
    }

    /// A window drawn pre-rotated (a phone held landscape, its display presenting a quarter turn):
    /// the screen is placed in the window's space, where the pointer is, and drawn onto the target
    /// turned with the window, so it lands where the display shows it upright.
    [Fact]
    public void AScreenPlacedInTheWindowIsDrawnOntoAPreRotatedTargetTurnedWithIt()
    {
        Float2 window = new Float2(2400.0f, 1080.0f);

        // A plain draw becomes the whole window, turned: the target is the window's sides swapped.
        GuiScreenPlacement plain = GuiSubsystem.PlaceScreen(Float2.Zero, FitMode.Letterbox,
            ScreenOrientation.Any, window);
        Assert.False(plain.Fitted);
        GuiScreenPlacement onTarget = GuiSubsystem.PlaceOnTarget(plain, window,
            ContentRotation.Quarter);
        Assert.True(onTarget.Fitted);
        Assert.Equal(ContentRotation.Quarter, onTarget.Turn);
        Assert.True(Near(onTarget.Rect.Width, 1080.0f) && Near(onTarget.Rect.Height, 2400.0f));
        Assert.True(Near(onTarget.DrawSize.X, 2400.0f) && Near(onTarget.DrawSize.Y, 1080.0f),
            "laid out as the window stands");

        // The root's top-left lands at the target's top-right, its x running down the target.
        Assert.True(Near(onTarget.Transform[3, 0], 1080.0f)
            && Near(onTarget.Transform[3, 1], 0.0f));
        Assert.True(Near(onTarget.Transform[0, 0], 0.0f)
            && Near(onTarget.Transform[0, 1], 1.0f));

        // A fitted screen inside a safe area keeps its place, turned with the window.
        Rectangle safe = new Rectangle(100.0f, 0.0f, 2300.0f, 1080.0f);
        GuiScreenPlacement fitted = GuiSubsystem.PlaceScreen(new Float2(1920.0f, 1080.0f),
            FitMode.Letterbox, ScreenOrientation.Any, window, safe);
        GuiScreenPlacement turned = GuiSubsystem.PlaceOnTarget(fitted, window,
            ContentRotation.ThreeQuarter);
        Rectangle expected = ContentFit.TurnRectangle(fitted.Rect, ContentRotation.ThreeQuarter,
            window);
        Assert.True(Near(turned.Rect.X, expected.X) && Near(turned.Rect.Y, expected.Y));
        Assert.True(Near(turned.Rect.Width, expected.Width)
            && Near(turned.Rect.Height, expected.Height));
        Assert.True(Near(turned.DpiScale, fitted.DpiScale));

        // A landscape game turned for a window held upright, on a display turned the other way:
        // the turns cancel, and nothing is turned on the target.
        Float2 upright = new Float2(1080.0f, 2400.0f);
        GuiScreenPlacement own = GuiSubsystem.PlaceScreen(Float2.Zero, FitMode.Letterbox,
            ScreenOrientation.Landscape, upright);
        Assert.Equal(ContentRotation.ThreeQuarter, own.Turn);
        Assert.Equal(ContentRotation.None,
            GuiSubsystem.PlaceOnTarget(own, upright, ContentRotation.Quarter).Turn);

        // Nothing turned: the placement as it was.
        GuiScreenPlacement same = GuiSubsystem.PlaceOnTarget(fitted, window,
            ContentRotation.None);
        Assert.True(Near(same.Rect.X, fitted.Rect.X) && (same.Turn == fitted.Turn));
    }

    [Fact]
    public void TheScreenIsPlacedAsTheGamesImageIsFittedAtItsResolutionTurnedForItsOrientation()
    {
        // No resolution, any orientation: the plain draw.
        Assert.False(GuiSubsystem.PlaceScreen(Float2.Zero, FitMode.Letterbox,
            ScreenOrientation.Any, new Float2(1280.0f, 720.0f)).Fitted);

        // 320 by 180 fitted into 1280 by 800: letterboxed, laid out at 320 by 180 four times over.
        GuiScreenPlacement place = GuiSubsystem.PlaceScreen(new Float2(320.0f, 180.0f),
            FitMode.Letterbox, ScreenOrientation.Any, new Float2(1280.0f, 800.0f));
        Assert.True(place.Fitted);
        Assert.True(Near(place.Rect.X, 0.0f));
        Assert.True(Near(place.Rect.Y, 40.0f));
        Assert.True(Near(place.Rect.Width, 1280.0f));
        Assert.True(Near(place.Rect.Height, 720.0f));
        Assert.True(Near(place.DrawSize.X, 1280.0f));
        Assert.True(Near(place.DpiScale, 4.0f), "1280 / 4 = 320 laid out");

        // A landscape game on a portrait target: turned a quarter, laid out at its own shape.
        place = GuiSubsystem.PlaceScreen(Float2.Zero, FitMode.Letterbox,
            ScreenOrientation.Landscape, new Float2(720.0f, 1280.0f));
        Assert.True(place.Fitted);
        Assert.NotEqual(ContentRotation.None, place.Turn);
        Assert.True(Near(place.DrawSize.X, 1280.0f), "the target's sides swapped");
        Assert.True(Near(place.DrawSize.Y, 720.0f));
        Assert.True(Near(place.Transform[0, 0], 0.0f), "x runs down the target");

        // Inside a safe area (a phone's status bar over the top 62 pixels of 2400 by 1080), a 16:9
        // game is letterboxed into what is left, and a game with no resolution lays out at its
        // size.
        Rectangle safe = new Rectangle(0.0f, 62.0f, 2400.0f, 1018.0f);
        place = GuiSubsystem.PlaceScreen(new Float2(1920.0f, 1080.0f), FitMode.Letterbox,
            ScreenOrientation.Any, new Float2(2400.0f, 1080.0f), safe);
        Assert.True(place.Fitted);
        Assert.True(Near(place.Rect.Y, 62.0f));
        Assert.True(Near(place.Rect.Height, 1018.0f));
        Assert.True(Near(place.Rect.Width, 1018.0f * 16.0f / 9.0f));
        Assert.True(Near(place.Rect.X, (2400.0f - (1018.0f * 16.0f / 9.0f)) * 0.5f));
        place = GuiSubsystem.PlaceScreen(Float2.Zero, FitMode.Letterbox, ScreenOrientation.Any,
            new Float2(2400.0f, 1080.0f), safe);
        Assert.True(place.Fitted);
        Assert.True(Near(place.Rect.Y, 62.0f));
        Assert.True(Near(place.DrawSize.X, 2400.0f));
        Assert.True(Near(place.DrawSize.Y, 1018.0f));
        Assert.True(Near(place.DpiScale, 1.0f));

        // A safe area that is the whole target changes nothing.
        Assert.False(GuiSubsystem.PlaceScreen(Float2.Zero, FitMode.Letterbox,
            ScreenOrientation.Any, new Float2(2400.0f, 1080.0f),
            new Rectangle(0.0f, 0.0f, 2400.0f, 1080.0f)).Fitted);
    }

    [Fact]
    public void AtARenderResolutionTheScreenTierLaysOutAtItDrawsFittedAndTakesThePointerInRenderSpace()
    {
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        Assert.True(engine.Gui.IsRenderReady);
        engine.Gui.SetScreenResolution(400, 300, FitMode.Letterbox);
        Assert.True(engine.Gui.HasScreenResolution);
        Assert.NotNull(engine.Gui.Screens!.Push(GuiTestEngine.MakeMenu("play")));

        ScreenOverlayView view = new ScreenOverlayView
        {
            Width = 800,
            Height = 600,
            TargetFormat = TextureFormat.RGBA8UnormSrgb,
        };
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            engine.Gui.PrepareOverlay(encoder!, view);
            SceneRoot root = engine.Gui.ScreenRoot!;
            Assert.True(Near(root.Size.X, 400.0f), "laid out at the game's resolution");
            Assert.True(Near(root.Size.Y, 300.0f));
            Assert.True(Near(root.DisplayScale, 2.0f), "drawn crisp at the target's");
            IRenderPassEncoder? pass = encoder!.BeginRenderPass(new RenderPassDesc());
            Assert.NotNull(pass);
            ulong draws = device.Counters().Draws;
            engine.Gui.Render(pass, view);
            Assert.True(device.Counters().Draws > draws);
            pass.End();

            // The pointer arrives in render space (the game's fitted source): the tier takes it to
            // its pixels, against the target it last drew into.
            engine.Devices.FakeMouse.X = 50.0f;
            engine.Devices.FakeMouse.Y = 30.0f;
            engine.Frame();
            Assert.Same(root, engine.Gui.ActiveInputRoot);
            Assert.True(Near(root.EventDispatcher.MousePosition.X, 100.0f));
            Assert.True(Near(root.EventDispatcher.MousePosition.Y, 60.0f));

            // Back to the target's own size.
            engine.Gui.SetScreenResolution(0, 0, FitMode.Letterbox);
            Assert.False(engine.Gui.HasScreenResolution);
            engine.Gui.PrepareOverlay(encoder!, view);
            Assert.True(Near(root.Size.X, 800.0f));
            Assert.True(Near(root.DisplayScale, 1.0f));
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
        }
    }

    /// With a screen reference the tier lays out as if at it, scaled by how many times it fits the
    /// target on its tighter axis, the rest of the longer axis widening the layout; a click in the
    /// window's pixels lands on what was written at the reference. Under a render resolution the
    /// reference scales against the render resolution instead.
    [Fact]
    public void AScreenReferenceScalesTheScreenTierWithTheWindowAndTheClickFollows()
    {
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        engine.Gui.SetScreenReference(400, 300);
        UIWidget menu = new UIWidget();
        Button play = GuiTestEngine.MakeButton("play", new Float2(20.0f, 20.0f));
        _ = menu.AddChild(play);
        Assert.NotNull(engine.Gui.Screens!.Push(menu));
        int clicks = 0;
        play.SetOnClick(() => clicks++);

        ScreenOverlayView view = new ScreenOverlayView
        {
            Width = 800,
            Height = 600,
            TargetFormat = TextureFormat.RGBA8UnormSrgb,
        };
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            engine.Gui.PrepareOverlay(encoder!, view);
            SceneRoot root = engine.Gui.ScreenRoot!;
            Assert.True(Near(root.DisplayScale, 2.0f), "twice the reference fits");
            Assert.True(Near(root.Size.X, 400.0f));
            Assert.True(Near(root.Size.Y, 300.0f));

            // Play at (40, 25) as written is at (80, 50) in the window.
            engine.Frame();
            GuiFakeMouse mouse = engine.Devices.FakeMouse;
            mouse.X = 80.0f;
            mouse.Y = 50.0f;
            mouse.Written.Add(new Diligent.Shell.MouseStep(Diligent.Shell.MouseStepKind.Down,
                Diligent.Shell.MouseButton.Left, new Float2(80.0f, 50.0f)));
            mouse.Written.Add(new Diligent.Shell.MouseStep(Diligent.Shell.MouseStepKind.Up,
                Diligent.Shell.MouseButton.Left, new Float2(80.0f, 50.0f)));
            engine.Frame();
            Assert.Equal(1, clicks);

            // A wider window: the height decides, and the width left over widens the layout.
            view.Width = 1000;
            engine.Gui.PrepareOverlay(encoder!, view);
            Assert.True(Near(root.DisplayScale, 2.0f));
            Assert.True(Near(root.Size.X, 500.0f));
            Assert.True(Near(root.Size.Y, 300.0f));

            // Under a render resolution of 400 x 300 drawn twice over, a 200 x 150 reference fits
            // it twice: four target pixels to a unit.
            view.Width = 800;
            engine.Gui.SetScreenResolution(400, 300, FitMode.Letterbox);
            engine.Gui.SetScreenReference(200, 150);
            engine.Gui.PrepareOverlay(encoder!, view);
            Assert.True(Near(root.DisplayScale, 4.0f));
            Assert.True(Near(root.Size.X, 200.0f));
            Assert.True(Near(root.Size.Y, 150.0f));

            // None: the target's own pixels again.
            engine.Gui.SetScreenResolution(0, 0, FitMode.Letterbox);
            engine.Gui.SetScreenReference(0, 0);
            Assert.Equal(Float2.Zero, engine.Gui.ScreenReference);
            engine.Gui.PrepareOverlay(encoder!, view);
            Assert.True(Near(root.DisplayScale, 1.0f));
            Assert.True(Near(root.Size.X, 800.0f));
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
        }
    }

    /// A slow frame on a screen drawn at its own resolution: the press and release were over Play,
    /// and the pointer had moved off it by the frame's end. Each is mapped into the tier's pixels
    /// from where it happened, so the click lands on Play.
    [Fact]
    public void AtARenderResolutionAClickLandsOnTheButtonItWasMadeOverWhereverThePointerEndedTheFrame()
    {
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        engine.Gui.SetScreenResolution(400, 300, FitMode.Letterbox);
        UIWidget menu = new UIWidget();
        Button play = GuiTestEngine.MakeButton("play", new Float2(20.0f, 20.0f));
        _ = menu.AddChild(play);
        Assert.NotNull(engine.Gui.Screens!.Push(menu));
        int clicks = 0;
        play.SetOnClick(() => clicks++);

        ScreenOverlayView view = new ScreenOverlayView
        {
            Width = 800,
            Height = 600,
            TargetFormat = TextureFormat.RGBA8UnormSrgb,
        };
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            // The tier is placed: twice its pixels on the target.
            engine.Gui.PrepareOverlay(encoder!, view);
            engine.Frame();

            GuiFakeMouse mouse = engine.Devices.FakeMouse;

            // Where the frame ended: off Play.
            mouse.X = 350.0f;
            mouse.Y = 250.0f;
            mouse.Written.Add(new Diligent.Shell.MouseStep(Diligent.Shell.MouseStepKind.Down,
                Diligent.Shell.MouseButton.Left, new Float2(40.0f, 25.0f)));
            mouse.Written.Add(new Diligent.Shell.MouseStep(Diligent.Shell.MouseStepKind.Up,
                Diligent.Shell.MouseButton.Left, new Float2(44.0f, 25.0f)));
            mouse.Written.Add(new Diligent.Shell.MouseStep(Diligent.Shell.MouseStepKind.Move,
                Diligent.Shell.MouseButton.Left, new Float2(350.0f, 250.0f)));
            engine.Frame();
            Assert.Same(engine.Gui.ScreenRoot, engine.Gui.ActiveInputRoot);
            Assert.Equal(1, clicks);
            engine.Gui.SetScreenResolution(0, 0, FitMode.Letterbox);
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
        }
    }

    [Fact]
    public void WithRunScreensOnEachRunHasItsOwnScreenTierDrawnForItsTabAndGoneWithItsRun()
    {
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        Assert.True(engine.Gui.IsRenderReady);
        using GuiTestRun runA = new GuiTestRun();
        using GuiTestRun runB = new GuiTestRun();
        engine.Runs.Add(runA);
        engine.Runs.Add(runB);
        runA.Start();
        runB.Start();
        Assert.True(ReferenceEquals(engine.Gui.ScreensFor(runA), engine.Gui.Screens),
            "off: one tier for every run");
        engine.Gui.RunScreens = true;
        ScreenStack? a = engine.Gui.ScreensFor(runA);
        ScreenStack? b = engine.Gui.ScreensFor(runB);
        Assert.NotNull(a);
        Assert.NotSame(b, a);
        Assert.NotSame(engine.Gui.Screens, a);
        Assert.True(ReferenceEquals(engine.Gui.ScreensFor(runA), a), "made once");
        Assert.True(ReferenceEquals(engine.Gui.ScreensFor(null), engine.Gui.Screens));
        Assert.Equal(2, engine.Gui.RunScreenCount);
        Assert.True(a.Id == "screens", "what a host finds under its root");

        // A's tab draws A's screens under the shared tier; a run's resolution is its own.
        Assert.NotNull(a.Push(GuiTestEngine.MakeMenu("play")));
        engine.Gui.SetScreenResolution(runA, 320, 180, FitMode.Letterbox);
        Assert.True(!engine.Gui.HasScreenResolution, "the shared tier's untouched");
        ScreenOverlayView view = new ScreenOverlayView
        {
            Width = 640,
            Height = 360,
            TargetFormat = TextureFormat.RGBA8UnormSrgb,
        };
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            engine.Gui.SetRenderRun(runA);
            engine.Gui.PrepareOverlay(encoder!, view);
            Assert.True(Near(engine.Gui.ScreenRootFor(runA)!.Size.X, 320.0f));
            IRenderPassEncoder? pass = encoder!.BeginRenderPass(new RenderPassDesc());
            Assert.NotNull(pass);
            ulong draws = device.Counters().Draws;
            engine.Gui.Render(pass, view);
            Assert.True(device.Counters().Draws > draws);
            pass.End();
            engine.Gui.SetRenderRun(null);
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
        }

        // Its run's session ends (the tab's Stop): its tier goes, with no call to the GUI. A run
        // gone without a stop takes its tier too.
        runA.Stop();
        Assert.Equal(1, engine.Gui.RunScreenCount);
        runB.Dispose();
        Assert.Equal(0, engine.Gui.RunScreenCount);

        // A's next session starts with a new tier, which its stop ends in turn.
        runA.Start();
        Assert.NotNull(engine.Gui.ScreensFor(runA));
        Assert.Equal(1, engine.Gui.RunScreenCount);
        runA.Stop();
        Assert.Equal(0, engine.Gui.RunScreenCount);
    }

    /// A run's screens go with its run, and with them what their handlers hold: the style
    /// manager had kept every node a run showed, so a game's objects outlived its run (and a
    /// reloaded game's old code stayed loaded).
    [Fact]
    public void WhatARunsScreensHoldGoesWithTheRun()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        using GuiTestRun run = new GuiTestRun();
        engine.Runs.Add(run);
        run.Start();
        engine.Gui.RunScreens = true;

        WeakReference held = PushAScreenHolding(engine, run);
        engine.Frame();
        run.Stop();
        Assert.Equal(0, engine.Gui.RunScreenCount);
        for (int i = 0; (i < 4) && held.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(held.IsAlive, "a stopped run's screen still holds what its handler captured");
    }

    /// A screen on the run's tier with a button whose click handler captures an object, styled by
    /// a frame; the object, weakly. In a method of its own, so no local outlives it.
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference PushAScreenHolding(GuiTestEngine engine, GuiTestRun run)
    {
        object captured = new object();
        UIWidget menu = GuiTestEngine.MakeMenu("play");
        Button button = new Button();
        _ = button.AddEventListener(EventType.MouseClick, _ => GC.KeepAlive(captured));
        _ = menu.AddChild(button);
        Assert.NotNull(engine.Gui.ScreensFor(run)!.Push(menu));
        engine.Frame();
        return new WeakReference(captured);
    }

    [Fact]
    public void AButtonOnAScreenAGamePushedTakesTheClickTheEmptyOverlayLayerOverItTakesNothing()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.ScreenRoot!.ViewportSize = new Float2(800.0f, 600.0f);
        UIWidget menu = GuiTestEngine.MakeMenu("play");
        Assert.NotNull(engine.Gui.Screens!.Push(menu));
        Button? play = menu.FindElement("play") as Button;
        Assert.NotNull(play);
        int clicks = 0;
        play.SetOnClick(() => clicks++);
        Assert.NotNull(engine.Gui.OverlayLayer);
        Assert.Equal(0, engine.Gui.OverlayCount);
        engine.Frame();

        engine.Devices.FakeMouse.X = 50.0f;
        engine.Devices.FakeMouse.Y = 30.0f;
        engine.Frame();
        Assert.Same(engine.Gui.ScreenRoot, engine.Gui.ActiveInputRoot);
        Assert.Same(play,
            engine.Gui.ScreenRoot.EventDispatcher.NodeAt(new Float2(50.0f, 30.0f)));
        engine.Devices.FakeMouse.Down = true;
        engine.Frame();
        engine.Devices.FakeMouse.Down = false;
        engine.Frame();
        Assert.Equal(1, clicks);
    }

    /// The input pump holds the tier's root while it dispatches. A handler that ends a run (a "quit
    /// to menu" button) removed the run's tier, root and screens with it, under the pump: they wait
    /// now until the pump returns.
    [Fact]
    public void ARunEndedByAClickLosesItsScreensAfterTheInputPump()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.ScreenRoot!.ViewportSize = new Float2(800.0f, 600.0f);
        using GuiTestRun run = new GuiTestRun();
        engine.Runs.Add(run);
        run.Start();
        engine.Gui.RunScreens = true;
        Assert.NotNull(engine.Gui.ScreensFor(run));
        Assert.Equal(1, engine.Gui.RunScreenCount);

        UIWidget menu = GuiTestEngine.MakeMenu("quit");
        Assert.NotNull(engine.Gui.Screens!.Push(menu));
        Button? quit = menu.FindElement("quit") as Button;
        Assert.NotNull(quit);
        int duringClick = -1;
        quit.SetOnClick(() =>
        {
            run.Stop();
            duringClick = engine.Gui.RunScreenCount;
        });
        engine.Frame();
        engine.Devices.FakeMouse.X = 50.0f;
        engine.Devices.FakeMouse.Y = 30.0f;
        engine.Frame();
        engine.Devices.FakeMouse.Down = true;
        engine.Frame();
        engine.Devices.FakeMouse.Down = false;
        engine.Frame();
        Assert.True(duringClick == 1,
            $"under the pump the run's tier stays ({duringClick})");
        Assert.True(engine.Gui.RunScreenCount == 0, "and goes when the pump returns");
    }

    [Fact]
    public void ADocumentOnTheOverlayLayerShowsAboveEveryScreenModalUntilItIsTakenOff()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.ScreenRoot!.ViewportSize = new Float2(800.0f, 600.0f);
        Scene level = engine.Scenes.CreateScene("level");
        SceneRoot? hud = engine.Gui.SceneRootFor(level);
        Assert.NotNull(hud);
        hud.ViewportSize = new Float2(800.0f, 600.0f);
        _ = hud.AddChild(GuiTestEngine.MakeButton("fire", new Float2(20.0f, 20.0f)));
        engine.Devices.FakeMouse.X = 50.0f;
        engine.Devices.FakeMouse.Y = 30.0f;
        engine.Frame();
        Assert.Same(hud, engine.Gui.ActiveInputRoot);

        GuiDocument loading = GuiTestEngine.MakeDocument("<Panel id=\"loading\"/>");
        Node? splash = engine.Gui.PushOverlay(loading);
        Assert.NotNull(splash);
        Assert.Equal(1, engine.Gui.OverlayCount);
        Assert.NotNull(engine.Gui.OverlayLayer!.FindElement("loading"));
        engine.Frame();
        Assert.True(ReferenceEquals(engine.Gui.ActiveInputRoot, engine.Gui.ScreenRoot),
            "modal while it shows");

        engine.Gui.RemoveOverlay(splash);
        Assert.Equal(0, engine.Gui.OverlayCount);
        engine.Frame();
        Assert.Same(hud, engine.Gui.ActiveInputRoot);

        // A passive overlay (a watermark: pointer-events none on its root) takes nothing.
        GuiDocument badgeDocument = GuiTestEngine.MakeDocument(
            "<Panel pointer-events=\"none\"><Label text=\"badge\"/></Panel>");
        Node? badge = engine.Gui.PushOverlay(badgeDocument);
        Assert.NotNull(badge);
        Assert.False(badge.HitTestVisible);
        engine.Frame();
        Assert.Same(hud, engine.Gui.ActiveInputRoot);
        engine.Gui.RemoveOverlay(badge);

        GuiDocument empty = GuiTestEngine.MakeDocument(string.Empty);
        Assert.True(engine.Gui.PushOverlay(empty) == null, "nothing to build");
        engine.Scenes.DestroyScene(level);
    }

    [Fact]
    public void AnEditorsPreviewBuildsInTheGuisContextASheetOverItAloneAndDrawsIntoTheEditorsTarget()
    {
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        Assert.True(engine.Gui.IsRenderReady);
        List<GuiDiagnostic> found = [];
        Assert.True(engine.Gui.CreatePreview("<NoSuchElement/>", "", found) == null,
            "nothing builds");
        Assert.NotEmpty(found);

        SceneRoot? preview = engine.Gui.CreatePreview(
            "<Panel><Panel class=\"title\" id=\"t\"/></Panel>",
            ".title { width: 66px; height: 4px; }");
        Assert.NotNull(preview);
        Assert.True(engine.Gui.ScreenRoot!.ChildCount == 3,
            "not in a tier: the screen's guide, stack and overlays alone");

        TextureHandle texture = device.CreateTexture(
            TextureDesc.RenderTarget(TextureFormat.RGBA8UnormSrgb, 320, 200)).Value;
        TextureViewHandle target = device.CreateTextureView(texture, new TextureViewDesc()).Value;
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            ulong passes = device.Counters().RenderPasses;
            engine.Gui.RenderPreview(preview, encoder!, target, TextureFormat.RGBA8UnormSrgb,
                320, 200, 0);
            Assert.True(device.Counters().RenderPasses == passes + 1, "its own pass");
            Assert.True(Near(preview.ViewportSize.X, 320.0f));
            Node? title = preview.FindElement("t");
            Assert.NotNull(title);
            Assert.True(Near(title.Size.X, 66.0f), "the sheet styled it");
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref target);
            device.DestroyTexture(ref texture);
        }
    }

    [Fact]
    public void APreviewDrawsWithAStencilAttachmentAsTheGamesOverlayDoesOnePerSizeItDrawsAt()
    {
        using NullDevice device = new NullDevice();
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.EnsureRenderReady(device, 2);
        SceneRoot? preview = engine.Gui.CreatePreview(
            "<Panel width=\"200px\" height=\"100px\" overflow=\"hidden\" border-radius=\"20px\"><Panel width=\"300px\" height=\"150px\" background-color=\"#ff0000\"/></Panel>");
        Assert.NotNull(preview);
        TextureHandle texture = device.CreateTexture(
            TextureDesc.RenderTarget(TextureFormat.RGBA8UnormSrgb, 320, 200)).Value;
        TextureViewHandle target = device.CreateTextureView(texture, new TextureViewDesc()).Value;
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        try
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            NullCommandEncoder? recorded = encoder as NullCommandEncoder;
            Assert.NotNull(recorded);

            engine.Gui.RenderPreview(preview, encoder!, target, TextureFormat.RGBA8UnormSrgb,
                320, 200, 0);
            TextureViewHandle first = recorded.LastDepthStencilView;
            Assert.True(first.IsValid,
                "a rounded clip is then a stencil clip, not a square scissor");

            engine.Gui.RenderPreview(preview, encoder!, target, TextureFormat.RGBA8UnormSrgb,
                320, 200, 1);
            Assert.True(recorded.LastDepthStencilView == first,
                "the same size keeps its attachment");
            engine.Gui.RenderPreview(preview, encoder!, target, TextureFormat.RGBA8UnormSrgb,
                160, 100, 2);
            Assert.True(recorded.LastDepthStencilView.IsValid);
            Assert.True(recorded.LastDepthStencilView != first, "another size has its own");
            pool!.DestroyEncoder(ref encoder);
        }
        finally
        {
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref target);
            device.DestroyTexture(ref texture);
        }
    }

    [Fact]
    public void AGamesTextDrawsInTheDefaultFamilyWithNoSheetNamingOneAndASheetStillChoosesItsOwn()
    {
        // The style applier gives text a font only where a family is declared: the GUI's own sheet
        // declares the default family on every tree's top elements (the editor showed text missing
        // from a document's preview before it did).
        using GuiTestEngine engine = new GuiTestEngine();
        Assert.NotNull(engine.Gui.Fonts);
        string family = engine.Gui.Fonts.DefaultFontFamily;
        Assert.True(!string.IsNullOrEmpty(family), "the built-in font loaded");
        SceneRoot? preview = engine.Gui.CreatePreview(
            "<Panel flex-direction=\"column\" align-items=\"center\" padding=\"24\"><Label id=\"title\" text=\"New document\"/><Button id=\"ok\" text=\"OK\"/></Panel>");
        Assert.NotNull(preview);
        preview.ViewportSize = new Float2(800.0f, 500.0f);
        engine.Gui.Styles.MediaContext = preview.MediaContext;
        engine.Gui.Styles.ApplyTree(preview);
        _ = preview.UpdateLayout();
        Node? title = preview.FindElement("title");
        Node? ok = preview.FindElement("ok");
        Assert.NotNull(title);
        Assert.NotNull(ok);
        Assert.True(title.Size.X > 0.0f, "its text measured");
        Assert.True(title.Size.Y > 0.0f);
        Assert.True(ok.Size.Y > 0.0f);
        Assert.Equal(family, ((UINode)title).GetTextStyle().FontFamily);
    }

    [Fact]
    public void APromptNamesTheGamesBindingWithNoHostWiringAndFollowsARebindingAndTheRuntimeNamed()
    {
        using GuiTestEngine engine = new GuiTestEngine();

        // The input subsystem's runtime by default.
        engine.Input.SetMap(MapWith(Shell.KeyCode.E));
        Prompt prompt = new Prompt
        {
            ActionName = "Deliver",
        };
        _ = engine.Gui.ScreenRoot!.AddChild(prompt);
        engine.Frame();
        _ = engine.Gui.ScreenRoot.UpdateLayout();
        Assert.True(ReferenceEquals(engine.Gui.PromptRuntime, engine.Input.Runtime));
        Assert.True(prompt.Text == "E", prompt.Text);

        // A rebinding (a map installed again) shows at the next frame.
        engine.Input.SetMap(MapWith(Shell.KeyCode.F));
        engine.Frame();
        _ = engine.Gui.ScreenRoot.UpdateLayout();
        Assert.True(prompt.Text == "F", prompt.Text);

        // The runtime the host names (an application run's) instead.
        Diligent.Input.ActionRuntime game = new Diligent.Input.ActionRuntime();
        game.SetMap(MapWith(Shell.KeyCode.G));
        engine.Gui.SetPromptRuntime(game);
        engine.Frame();
        _ = engine.Gui.ScreenRoot.UpdateLayout();
        Assert.True(prompt.Text == "G", prompt.Text);
        engine.Gui.SetPromptRuntime(null);
        engine.Frame();
    }

    /// The prompts follow the input subsystem's input kind: the GUI keeps no tracker of its own,
    /// and its shared tier's bridge, made before the input subsystem was found, reads it too.
    [Fact]
    public void APromptFollowsTheInputSubsystemsKindOfInput()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        Diligent.Input.InputMap map = MapWith(Shell.KeyCode.E);
        Diligent.Input.Binding pad = new Diligent.Input.Binding
        {
            Source = Diligent.Input.BindingSource.GamepadButton,
            Code = (uint)Shell.GamepadButton.South,
        };
        map.Sets[0].Actions[0].Bindings.Add(pad);
        engine.Input.SetMap(map);
        Prompt prompt = new Prompt
        {
            ActionName = "Deliver",
        };
        _ = engine.Gui.ScreenRoot!.AddChild(prompt);
        engine.Frame();
        _ = engine.Gui.ScreenRoot.UpdateLayout();

        // The pointer: the keyboard's control.
        Assert.True(prompt.Text == "E", prompt.Text);

        // A pad picked up, as the input subsystem tracks it.
        engine.Input.InputKinds.SetKind(Diligent.Input.InputKind.Pad);
        engine.Frame();
        _ = engine.Gui.ScreenRoot.UpdateLayout();
        Assert.True(prompt.Text == "Pad South", prompt.Text);
        engine.Input.InputKinds.SetKind(Diligent.Input.InputKind.Keyboard);
        engine.Frame();
        _ = engine.Gui.ScreenRoot.UpdateLayout();
        Assert.True(prompt.Text == "E", prompt.Text);
    }

    [Fact]
    public void TheDefaultLoadingScreenIsTheLogoOverABarAndLoadingOnTheOverlayLayerItsBarThePlayersToDrive()
    {
        const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 885 200\"><rect width=\"885\" height=\"200\"/></svg>";
        GuiLoadingScreen screen = GuiLoadingScreen.Build(Svg);
        Assert.NotNull(screen.Root);
        Assert.NotNull(screen.Progress);
        Assert.True(screen.Root.ChildCount == 3, "the logo, the bar, the status");
        Assert.True(screen.Root.GetChildAt(0) is Diligent.GUI.Image);
        Assert.Same(screen.Progress, screen.Root.GetChildAt(1));
        Label? status = screen.Root.GetChildAt(2) as Label;
        Assert.True((status != null) && (status.Text == "Loading"));
        screen.Progress.Value = 0.5;
        Assert.True(System.Math.Abs(screen.Progress.Value - 0.5) < 1e-6);

        // No logo it can read: the bar and the line alone.
        GuiLoadingScreen bare = GuiLoadingScreen.Build("");
        Assert.Equal(2, bare.Root!.ChildCount);
        GuiLoadingScreen unreadable = GuiLoadingScreen.Build("not svg");
        Assert.Equal(2, unreadable.Root!.ChildCount);

        using GuiTestEngine engine = new GuiTestEngine();
        int before = engine.Gui.OverlayCount;
        engine.Gui.PushOverlay(screen.Root);
        Assert.Equal(before + 1, engine.Gui.OverlayCount);
        engine.Gui.RemoveOverlay(screen.Root);
        Assert.Equal(before, engine.Gui.OverlayCount);
    }

    [Fact]
    public void TheTouchGuideShowsTheGamesTouchControlsOnceAFingerHasTouchedTheScreen()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Devices.TouchPresent = true;
        engine.Gui.ScreenRoot!.ViewportSize = new Float2(800.0f, 600.0f);
        Diligent.Input.InputMap map = new Diligent.Input.InputMap();
        Diligent.Input.ActionSet set = new Diligent.Input.ActionSet
        {
            Name = "Gameplay",
        };
        Diligent.Input.InputAction move = new Diligent.Input.InputAction
        {
            Name = "Move",
            Kind = Diligent.Input.ActionKind.Axis2D,
        };
        Diligent.Input.Binding stick = new Diligent.Input.Binding
        {
            Source = Diligent.Input.BindingSource.TouchStick,
            RegionW = 0.5f,
        };
        move.Bindings.Add(stick);
        set.Actions.Add(move);
        Diligent.Input.InputAction jump = new Diligent.Input.InputAction
        {
            Name = "Jump",
        };
        Diligent.Input.Binding zone = new Diligent.Input.Binding
        {
            Source = Diligent.Input.BindingSource.TouchButton,
            RegionX = 0.5f,
            RegionW = 0.5f,
        };
        jump.Bindings.Add(zone);
        set.Actions.Add(jump);
        map.Sets.Add(set);
        engine.Input.SetMap(map);

        GuiTouchGuide? guide = engine.Gui.TouchGuide;
        Assert.NotNull(guide);
        Assert.Same(engine.Gui.ScreenRoot, guide.Parent);
        Assert.True(ReferenceEquals(guide.Parent!.GetChildAt(0), guide),
            "beneath the screens and the overlays");
        Assert.False(guide.HitTestVisible);

        // No finger yet (a desktop player): nothing shown.
        engine.Frame();
        Assert.Equal(0, guide.ControlCount);
        Assert.False(guide.Visible);

        // A finger: both controls, and they stay after it lifts.
        engine.Devices.FakeTouch.Put(1, 600.0f, 300.0f);
        engine.Frame();
        Assert.Equal(2, guide.ControlCount);
        Assert.True(guide.Visible);
        engine.Devices.FakeTouch.Points.Clear();
        engine.Frame();
        Assert.Equal(2, guide.ControlCount);

        // It covers the screen, and the Jump button's name is shown.
        Assert.True(Math.Abs(guide.Size.X - 800.0f) < 0.5f);
        Assert.True(Math.Abs(guide.Size.Y - 600.0f) < 0.5f);
        bool shown = false;
        for (int i = 0; i < guide.ChildCount; i++)
        {
            if ((guide.GetChildAt(i) is Label label) && (label.Text == "Jump"))
            {
                shown = label.Visible;
            }
        }

        Assert.True(shown);
    }

    [Fact]
    public void TheTouchGuideShowsAfterATapThatLandsAndLiftsWithinOneFrame()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Devices.TouchPresent = true;
        engine.Gui.ScreenRoot!.ViewportSize = new Float2(800.0f, 600.0f);
        Diligent.Input.InputMap map = new Diligent.Input.InputMap();
        Diligent.Input.ActionSet set = new Diligent.Input.ActionSet
        {
            Name = "Gameplay",
        };
        Diligent.Input.InputAction jump = new Diligent.Input.InputAction
        {
            Name = "Jump",
        };
        Diligent.Input.Binding zone = new Diligent.Input.Binding
        {
            Source = Diligent.Input.BindingSource.TouchButton,
            RegionW = 1.0f,
        };
        jump.Bindings.Add(zone);
        set.Actions.Add(jump);
        map.Sets.Add(set);
        engine.Input.SetMap(map);

        GuiTouchGuide? guide = engine.Gui.TouchGuide;
        Assert.NotNull(guide);
        engine.Frame();
        Assert.Equal(0, guide.ControlCount);

        // A slow frame: the finger's down and up both arrive in it, so no finger is down when the
        // GUI looks, and the touch shows only in the frame's events.
        Shell.InputEvent down = default;
        down.Kind = Shell.InputEventKind.TouchDown;
        down.TouchId = 1;
        down.X = 0.5f;
        down.Y = 0.5f;
        engine.Devices.Queue.Add(down);
        Shell.InputEvent up = down;
        up.Kind = Shell.InputEventKind.TouchUp;
        engine.Devices.Queue.Add(up);
        engine.Frame();
        Assert.Equal(1, guide.ControlCount);
        Assert.True(guide.Visible);
    }

    [Fact]
    public void TheGuiSaysItWantsTextInputWhileATextFieldInputReachesHasTheFocus()
    {
        using GuiTestEngine engine = new GuiTestEngine();
        engine.Gui.ScreenRoot!.ViewportSize = new Float2(800.0f, 600.0f);
        UIWidget form = new UIWidget();
        TextField name = new TextField
        {
            Size = new Float2(200.0f, 30.0f),
        };
        _ = form.AddChild(name);
        Assert.True(engine.Gui.Screens!.Push(form) != null,
            "a pushed screen focuses its first field");
        engine.Frame();
        Assert.True(engine.Gui.WantsTextInput,
            "the editor's Game tab starts the window's text input on it");
        engine.Gui.ScreenRoot.EventDispatcher.FocusNode = null;
        engine.Frame();
        Assert.False(engine.Gui.WantsTextInput);
        engine.Gui.ScreenRoot.EventDispatcher.FocusNode = name;
        engine.Frame();
        Assert.True(engine.Gui.WantsTextInput);
    }

    private static bool Near(float actual, float expected, float tolerance = 0.001f) =>
        Math.Abs(actual - expected) < tolerance;

    /// A font product of `family` baked at 24 pixels: a family to resolve by name.
    ///
    /// The Beef made the entry EMPTY, carrying a pixel height and nothing else, because its
    /// ResourceFontService added whatever entry a product had. This one skips an entry with no
    /// tables (a cooked font that failed to read must not stand in a service as a family that
    /// resolves), so the product is a real bake of the built-in face under the asked for family.
    private static void MakeFontProduct(Font font, string family)
    {
        font.SetFamily(family);
        byte[] bytes = BuiltInFontBytes();
        FontLoadOptions options = FontLoadOptions.Default();
        options.PixelHeight = 24.0f;
        Assert.True(FontBaker.Bake(bytes, options).TryGetValue(out BakedFontData? baked),
            "the built-in face bakes");
        baked!.Detach(out Fonts.Coverage.BakedFont? bakedFont,
            out Fonts.Coverage.BakedFontAtlas? bakedAtlas);
        FontEntry entry = new FontEntry
        {
            PixelHeight = 24.0f,
            Font = bakedFont,
            Atlas = bakedAtlas,
            AtlasImage = FontAtlasTexture.ExpandR8ToRGBA8(bakedAtlas!),
        };
        font.AddEntry(entry);
    }

    /// The built-in face from the data root, which is where the GUI reads it from too.
    private static byte[] BuiltInFontBytes()
    {
        string root = VFS.DataRoot.FindDataRoot();
        Assert.True(!string.IsNullOrEmpty(root), "a data root to read the built-in face from");
        string path = VFS.DataRoot.DataPath(root, "Engine/Fonts/roboto/Roboto-Regular.ttf");
        return System.IO.File.ReadAllBytes(path);
    }

    /// A map with one action, Deliver, on `key`.
    private static Diligent.Input.InputMap MapWith(Shell.KeyCode key)
    {
        Diligent.Input.InputMap map = new Diligent.Input.InputMap();
        Diligent.Input.ActionSet set = new Diligent.Input.ActionSet
        {
            Name = "Gameplay",
        };
        Diligent.Input.InputAction deliver = new Diligent.Input.InputAction
        {
            Name = "Deliver",
        };
        Diligent.Input.Binding binding = new Diligent.Input.Binding
        {
            Source = Diligent.Input.BindingSource.Key,
            Code = (uint)key,
        };
        deliver.Bindings.Add(binding);
        set.Actions.Add(deliver);
        map.Sets.Add(set);
        return map;
    }
}
