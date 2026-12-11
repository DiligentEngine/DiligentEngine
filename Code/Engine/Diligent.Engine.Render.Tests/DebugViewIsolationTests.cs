using Diligent.Core;
using Diligent.Render;
using Diligent.RHI.Null;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Render.Tests;

/// Per view gizmos stay in their own view, and a keyed view still draws its scene's list.
public sealed class DebugViewIsolationTests
{
    /// The camera preview contract: an editor viewport's grid and gizmos can never bleed into
    /// a second view of the same scene.
    [Fact]
    public void EachViewportKeyGetsItsOwnStableBuffer()
    {
        using NullDevice device = new NullDevice();
        using RenderSubsystem subsystem = new RenderSubsystem(device, 2, null);

        // View frustum culling is on by default for every host of the subsystem, the editor,
        // the player and the samples alike; a per view DisableCulling override is the A/B.
        Assert.True(subsystem.ViewCulling);

        // Two distinct keys, which is the main editor viewport and the camera preview inset.
        object mainKey = new object();
        object previewKey = new object();

        DebugDraw main = subsystem.DebugView(mainKey);
        DebugDraw preview = subsystem.DebugView(previewKey);
        Assert.NotSame(preview, main);
        Assert.Same(main, subsystem.DebugView(mainKey));
        Assert.Same(preview, subsystem.DebugView(previewKey));

        // And a keyed buffer is distinct from the shared global one.
        Assert.NotSame(subsystem.DebugGlobal, subsystem.DebugView(mainKey));

        // Draw into the MAIN view's buffer; the preview's stays empty.
        main.DrawLine(new Float3(0, 0, 0), new Float3(1, 0, 0), new Color(1, 1, 1, 1));
        Assert.True(main.HasAnyDraws);
        Assert.False(preview.HasAnyDraws);

        // The per scene list is a THIRD, independent buffer. A keyed view draws both its own
        // list and the scene's: the either/or this replaced made a keyed view, the edit
        // viewport, silently drop every scene level debug drawing, so physics and navigation
        // were invisible there while a play session showed them.
        using Scene world = new Scene("debug-scene");
        DebugDraw sceneDebug = subsystem.DebugScene(world);
        Assert.NotSame(main, sceneDebug);
        Assert.NotSame(preview, sceneDebug);
        sceneDebug.DrawLine(new Float3(0, 0, 0), new Float3(0, 1, 0), new Color(1, 1, 1, 1));
        Assert.True(sceneDebug.HasAnyDraws);

        // A scene draw never mutates a view list.
        Assert.False(preview.HasAnyDraws);
    }

    /// The debug lists empty at every host iteration's end, whether or not a frame rendered: a
    /// minimised window renders nothing, and lists cleared only by EndRendering grew by every
    /// update's drawing until it came back.
    [Fact]
    public void TheDebugListsEmptyAtEveryIterationsEndAFrameRenderedOrNot()
    {
        using NullDevice device = new NullDevice();
        using RenderSubsystem subsystem = new RenderSubsystem(device, 2, null);
        object key = new object();
        using Scene world = new Scene("debug-scene");
        for (int i = 0; i < 100; i++)
        {
            subsystem.DebugGlobal.DrawLine(new Float3(0, 0, 0), new Float3(1, 0, 0),
                new Color(1, 1, 1, 1));
            subsystem.DebugScreen.DrawLine(new Float3(0, 0, 0), new Float3(1, 0, 0),
                new Color(1, 1, 1, 1));
            subsystem.DebugScene(world).DrawLine(new Float3(0, 0, 0), new Float3(1, 0, 0),
                new Color(1, 1, 1, 1));
            subsystem.DebugView(key).DrawLine(new Float3(0, 0, 0), new Float3(1, 0, 0),
                new Color(1, 1, 1, 1));
            Assert.True(subsystem.DebugView(key).HasAnyDraws);

            // No rendering this iteration.
            subsystem.EndFrame();
            Assert.False(subsystem.DebugGlobal.HasAnyDraws);
            Assert.False(subsystem.DebugScreen.HasAnyDraws);
            Assert.False(subsystem.DebugScene(world).HasAnyDraws);
            Assert.False(subsystem.DebugView(key).HasAnyDraws);
        }
    }

    /// The plumbing behind the fix: a view carries BOTH lists, and an unkeyed one carries no
    /// view list at all.
    [Fact]
    public void AViewCarriesTheSceneAndViewListsIndependently()
    {
        RenderView view = new RenderView();
        object sceneList = new object();
        object viewList = new object();

        view.SetDebugScene(sceneList);
        view.SetDebugView(viewList);
        Assert.Same(sceneList, view.DebugScene);
        Assert.Same(viewList, view.DebugViewList);

        view.SetDebugView(null);
        Assert.Same(sceneList, view.DebugScene);
        Assert.Null(view.DebugViewList);
    }
}
