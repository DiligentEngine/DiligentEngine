using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Editor.Scene.Tests.GizmoFixture;

namespace Diligent.Editor.Scene.Tests;

/// The select tool: picking, the gizmo taking the pointer first, the locked page, the GPU pick and
/// the marquee.
public class SelectToolTests
{
    [Fact]
    public void IdentityAndDefaultAvailability()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        SelectTransformTool tool = new SelectTransformTool(edit);
        Assert.Equal("select", tool.Id);

        // The default tool must never report unavailable.
        Assert.True(tool.IsAvailable);
    }

    [Fact]
    public void ClickPicksTheNearestEntityCtrlTogglesEmptySpaceClears()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        SelectTransformTool tool = new SelectTransformTool(edit);

        Guid nearId = edit.CreateEntity("Near");
        Guid farId = edit.CreateEntity("Far");

        // Behind Near along the same click ray.
        PlaceAt(edit, scene, farId, new Float3(0.0f, 0.0f, -5.0f));

        Selection<Guid> selection = edit.EntitySelection;
        selection.Clear();

        Assert.False(tool.Update(ToolFrame(Float3.Zero, true, true, false)));
        Assert.True(selection.Contains(nearId));
        Assert.False(selection.Contains(farId));
        _ = tool.Update(ToolFrame(Float3.Zero, false, false, true));

        // Ctrl-click on nothing keeps the selection.
        Assert.False(tool.Update(ToolFrame(new Float3(50.0f, 0.0f, 0.0f), true, true, false,
            true)));
        Assert.True(selection.Contains(nearId));
        _ = tool.Update(ToolFrame(new Float3(50.0f, 0.0f, 0.0f), false, false, true));

        // A plain click on nothing clears.
        Assert.False(tool.Update(ToolFrame(new Float3(50.0f, 0.0f, 0.0f), true, true, false)));
        Assert.False(selection.Contains(nearId));

        // A press while the pointer is off the viewport picks nothing.
        _ = tool.Update(ToolFrame(new Float3(50.0f, 0.0f, 0.0f), false, false, true));
        ViewportToolInput away = ToolFrame(Float3.Zero, true, true, false);
        away.PointerOver = false;
        Assert.False(tool.Update(away));
        Assert.False(selection.Contains(nearId));
    }

    [Fact]
    public void AGizmoDragConsumesThePointerIsOneUndoEntryAndSuppressesPicking()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        SelectTransformTool tool = new SelectTransformTool(edit);

        Guid boxId = edit.CreateEntity("Box");
        Guid otherId = edit.CreateEntity("Other");

        // Out of the way; must stay unselected.
        PlaceAt(edit, scene, otherId, new Float3(20.0f, 0.0f, 0.0f));
        edit.EntitySelection.Set(boxId);

        // Forget the creates, so the counts below are the drag only.
        commands.Clear();

        float size = TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, Float3.Zero);
        Float3 grab = new Float3(size * 0.6f, 0.0f, 0.0f);

        Assert.True(tool.Update(ToolFrame(grab, false, false, false)));
        Assert.False(commands.CanUndo);

        Assert.True(tool.Update(ToolFrame(grab, true, true, false)));
        Assert.True(tool.Update(ToolFrame(grab + new Float3(1.0f, 0, 0), false, true, false)));
        Assert.True(tool.Update(ToolFrame(grab + new Float3(2.0f, 0, 0), false, true, false)));
        Assert.True(tool.Update(ToolFrame(grab + new Float3(2.0f, 0, 0), false, false, true)));

        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(boxId)).Position.X, 2.0f, 0.05f));

        // The consumed press never picked.
        Assert.True(edit.EntitySelection.Contains(boxId));
        Assert.False(edit.EntitySelection.Contains(otherId));
        Assert.True(commands.CanUndo);
        commands.Undo();
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(boxId)).Position.X, 0.0f, 0.0001f));
        Assert.False(commands.CanUndo);
    }

    [Fact]
    public void EditingLockedBlocksDragsButSelectionPickingStillWorks()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        SelectTransformTool tool = new SelectTransformTool(edit);

        Guid boxId = edit.CreateEntity("Box");
        edit.EntitySelection.Set(boxId);
        commands.Clear();

        float size = TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, Float3.Zero);
        Float3 grab = new Float3(size * 0.6f, 0.0f, 0.0f);

        // A press on a handle while locked is a pick of empty space, not a drag.
        ViewportToolInput locked = ToolFrame(grab, true, true, false);
        locked.EditingLocked = true;
        Assert.False(tool.Update(locked));
        Assert.False(commands.CanUndo);
        Assert.False(edit.EntitySelection.Contains(boxId));

        ViewportToolInput pick = ToolFrame(Float3.Zero, true, true, false);
        pick.EditingLocked = true;
        Assert.False(tool.Update(pick));
        Assert.True(edit.EntitySelection.Contains(boxId));
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(boxId)).Position.X, 0.0f, 0.0001f));
    }

    [Fact]
    public void OnDeactivateEndsAnInFlightDragWithNoHalfAppliedGroup()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        SelectTransformTool tool = new SelectTransformTool(edit);

        Guid boxId = edit.CreateEntity("Box");
        edit.EntitySelection.Set(boxId);
        commands.Clear();

        float size = TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, Float3.Zero);
        Float3 grab = new Float3(size * 0.6f, 0.0f, 0.0f);

        Assert.True(tool.Update(ToolFrame(grab, false, false, false)));
        Assert.True(tool.Update(ToolFrame(grab, true, true, false)));
        Assert.True(tool.Update(ToolFrame(grab + new Float3(1.0f, 0, 0), false, true, false)));

        // A tool switch mid drag.
        tool.OnDeactivate();

        if (commands.CanUndo)
        {
            commands.Undo();
        }

        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(boxId)).Position.X, 0.0f, 0.0001f));
        Assert.False(commands.CanUndo);
    }

    // ---- GPU picking and the marquee ----

    [Fact]
    public void WithAPickerAClickAsksTheGpuAndAppliesTheAnswer()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        SelectTransformTool tool = new SelectTransformTool(edit);
        FakePicker picker = new FakePicker();
        tool.SetPicker(picker);

        Guid nearId = edit.CreateEntity("Near");
        Guid farId = edit.CreateEntity("Far");
        PlaceAt(edit, scene, farId, new Float3(0.0f, 0.0f, -5.0f));

        Selection<Guid> selection = edit.EntitySelection;
        selection.Clear();

        // Press: a 1x1 request at the pointer pixel; nothing selected until the answer lands.
        Assert.False(tool.Update(PixelFrame(Float3.Zero, true, 123, 45)));
        Assert.Equal(1u, picker.Requests);
        Assert.Equal(123, picker.LastX);
        Assert.Equal(45, picker.LastY);
        Assert.Equal(1u, picker.LastW);
        Assert.Equal(1u, picker.LastH);
        Assert.True(tool.HasPendingPick);
        Assert.True(selection.IsEmpty);

        // The GPU saw the FAR entity's surface, it being what is drawn under the pointer whatever
        // the CPU origin pick would say: the answer wins.
        picker.Answer(1, edit.Resolve(farId));
        _ = tool.Update(PixelFrame(Float3.Zero, false, 123, 45));
        Assert.False(tool.HasPendingPick);
        Assert.True(selection.Contains(farId));
        Assert.False(selection.Contains(nearId));
    }

    [Fact]
    public void AGpuMissFallsBackToTheCpuPickCtrlRidesAlongNewestClickWins()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        SelectTransformTool tool = new SelectTransformTool(edit);
        FakePicker picker = new FakePicker();
        tool.SetPicker(picker);

        Guid nearId = edit.CreateEntity("Near");
        Guid farId = edit.CreateEntity("Far");
        PlaceAt(edit, scene, farId, new Float3(0.0f, 0.0f, -5.0f));

        Selection<Guid> selection = edit.EntitySelection;
        selection.Clear();

        // Click through both origins: the GPU answers nothing drawn there, an empty or a light, so
        // the CPU origin pick's nearest entity is selected.
        Assert.False(tool.Update(PixelFrame(Float3.Zero, true, 10, 10)));
        picker.Answer(1);
        _ = tool.Update(PixelFrame(Float3.Zero, false, 10, 10));
        Assert.True(selection.Contains(nearId));
        Assert.False(selection.Contains(farId));

        // Ctrl-click answered with the far entity: toggled INTO the selection, Ctrl having been
        // captured with the click, not read at answer time. The current selection is an entity OFF
        // the click ray, so its gizmo does not consume the press.
        _ = tool.Update(PixelFrame(Float3.Zero, false, 10, 10));
        Guid asideId = edit.CreateEntity("Aside");
        PlaceAt(edit, scene, asideId, new Float3(20.0f, 0.0f, 0.0f));
        selection.Set(asideId);
        Assert.False(tool.Update(PixelFrame(Float3.Zero, true, 10, 10, true)));
        picker.Answer(2, edit.Resolve(farId));

        // No Ctrl now.
        _ = tool.Update(PixelFrame(Float3.Zero, false, 10, 10));
        Assert.True(selection.Contains(asideId));
        Assert.True(selection.Contains(farId));
        Assert.False(selection.Contains(nearId));

        // Two clicks before any answer: the FIRST request's answer is ignored, the second applies.
        selection.Clear();
        Assert.False(tool.Update(PixelFrame(Float3.Zero, true, 10, 10)));
        _ = tool.Update(PixelFrame(Float3.Zero, false, 10, 10));
        Assert.False(tool.Update(PixelFrame(Float3.Zero, true, 11, 11)));
        Assert.Equal(4u, picker.Requests);

        // The stale one.
        picker.Answer(3, edit.Resolve(farId));
        _ = tool.Update(PixelFrame(Float3.Zero, false, 11, 11));
        Assert.True(selection.IsEmpty);
        Assert.True(tool.HasPendingPick);
        picker.Answer(4, edit.Resolve(nearId));
        _ = tool.Update(PixelFrame(Float3.Zero, false, 11, 11));
        Assert.True(selection.Contains(nearId));
        Assert.False(selection.Contains(farId));

        // A dead handle in the answer, the entity destroyed while the pick was in flight, is
        // skipped: the CPU answer stands.
        selection.Clear();
        EntityHandle farHandle = edit.Resolve(farId);
        Assert.False(tool.Update(PixelFrame(Float3.Zero, true, 10, 10)));
        scene.DestroyEntity(farHandle);
        picker.Answer(5, farHandle);
        _ = tool.Update(PixelFrame(Float3.Zero, false, 10, 10));
        Assert.True(selection.Contains(nearId));
    }

    [Fact]
    public void NoPixelOrARefusingPickerPicksOnTheCpuAtOnce()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        SelectTransformTool tool = new SelectTransformTool(edit);
        FakePicker picker = new FakePicker();
        tool.SetPicker(picker);

        Guid nearId = edit.CreateEntity("Near");
        Selection<Guid> selection = edit.EntitySelection;
        selection.Clear();

        // No viewport size on the input, a host without pixels: an immediate CPU pick, no request.
        Assert.False(tool.Update(ToolFrame(Float3.Zero, true, true, false)));
        Assert.Equal(0u, picker.Requests);
        Assert.True(selection.Contains(nearId));
        _ = tool.Update(ToolFrame(Float3.Zero, false, false, true));

        // The picker refuses, the renderer not ready: an immediate CPU pick.
        selection.Clear();
        picker.Refuse = true;
        Assert.False(tool.Update(PixelFrame(Float3.Zero, true, 5, 5)));
        Assert.Equal(1u, picker.Requests);
        Assert.False(tool.HasPendingPick);
        Assert.True(selection.Contains(nearId));

        // A pointer outside the view never asks the GPU; the selection is cleared first, a selected
        // entity under the ray handing the press to its gizmo.
        picker.Refuse = false;
        _ = tool.Update(PixelFrame(Float3.Zero, false, 5, 5));
        selection.Clear();
        Assert.False(tool.Update(PixelFrame(Float3.Zero, true, 640, 5)));
        Assert.Equal(1u, picker.Requests);

        // The CPU pick answered instead.
        Assert.True(selection.Contains(nearId));
    }

    [Fact]
    public void ADragPastTheThresholdBecomesAMarqueeAndTheClickIsUndone()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        SelectTransformTool tool = new SelectTransformTool(edit);
        FakePicker picker = new FakePicker();
        tool.SetPicker(picker);

        Guid nearId = edit.CreateEntity("Near");
        Guid farId = edit.CreateEntity("Far");
        PlaceAt(edit, scene, farId, new Float3(0.0f, 0.0f, -5.0f));

        Selection<Guid> selection = edit.EntitySelection;
        selection.Clear();

        // Press on empty space far to the side: the click asks the GPU, request one.
        Float3 empty = new Float3(50.0f, 0.0f, 0.0f);
        Assert.False(tool.Update(PixelFrame(empty, true, 100, 80)));
        Assert.True(tool.HasPendingPick);
        Assert.False(tool.IsMarqueeActive);

        // A two pixel wobble stays a click.
        Assert.False(tool.Update(DragFrame(empty, 102, 81)));
        Assert.False(tool.IsMarqueeActive);
        Assert.True(tool.HasPendingPick);

        // Past the threshold it is a marquee: the click's pick is dropped, the pointer consumed.
        Assert.True(tool.Update(DragFrame(empty, 160, 140)));
        Assert.True(tool.IsMarqueeActive);
        Assert.False(tool.HasPendingPick);
        Assert.Equal(1u, picker.Requests);

        // Release: ONE rect request over the dragged pixels, inclusive, any corner order.
        _ = tool.Update(ReleaseFrame(empty, 40, 140));
        Assert.False(tool.IsMarqueeActive);
        Assert.True(tool.HasPendingMarquee);
        Assert.Equal(2u, picker.Requests);
        Assert.Equal(40, picker.LastX);
        Assert.Equal(80, picker.LastY);
        Assert.Equal(61u, picker.LastW);
        Assert.Equal(61u, picker.LastH);

        // Nothing until the answer lands.
        Assert.True(selection.IsEmpty);

        // The answer: both entities drawn in the rect, so both selected; a dead handle is skipped.
        picker.Answer(2, edit.Resolve(nearId), edit.Resolve(farId), new EntityHandle(999, 7));
        _ = tool.Update(ReleaseFrame(empty, 40, 140));
        Assert.False(tool.HasPendingMarquee);
        Assert.True(selection.Contains(nearId));
        Assert.True(selection.Contains(farId));
        Assert.Equal(2, selection.Count);

        // A marquee that answers nothing clears, plain; the stale click's answer never applies.
        Assert.False(tool.Update(PixelFrame(empty, true, 300, 300)));
        _ = tool.Update(DragFrame(empty, 340, 340));
        _ = tool.Update(ReleaseFrame(empty, 340, 340));

        // The click's id: ignored.
        picker.Answer(3);
        _ = tool.Update(ReleaseFrame(empty, 340, 340));
        Assert.Equal(2, selection.Count);

        // The rect's id.
        picker.Answer(4);
        _ = tool.Update(ReleaseFrame(empty, 340, 340));
        Assert.True(selection.IsEmpty);
    }

    [Fact]
    public void CtrlMarqueeAddsAndThePressClickIsRestored()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        SelectTransformTool tool = new SelectTransformTool(edit);
        FakePicker picker = new FakePicker();
        tool.SetPicker(picker);

        Guid nearId = edit.CreateEntity("Near");
        Guid farId = edit.CreateEntity("Far");
        Guid asideId = edit.CreateEntity("Aside");
        PlaceAt(edit, scene, farId, new Float3(0.0f, 0.0f, -5.0f));
        PlaceAt(edit, scene, asideId, new Float3(20.0f, 0.0f, 0.0f));

        Selection<Guid> selection = edit.EntitySelection;
        selection.Set(asideId);

        Float3 empty = new Float3(50.0f, 0.0f, 0.0f);
        Assert.False(tool.Update(PixelFrame(empty, true, 10, 10, true)));
        _ = tool.Update(DragFrame(empty, 90, 90, true));

        // Ctrl captured at press, not here.
        _ = tool.Update(ReleaseFrame(empty, 90, 90));
        picker.Answer(2, edit.Resolve(nearId), edit.Resolve(farId));
        _ = tool.Update(ReleaseFrame(empty, 90, 90));
        Assert.True(selection.Contains(asideId));
        Assert.True(selection.Contains(nearId));
        Assert.True(selection.Contains(farId));
        Assert.Equal(3, selection.Count);

        // A plain press on empty space with a synchronous CPU click, the picker refusing: the click
        // CLEARS the selection; dragging into a marquee puts it back first, then the rect's answer
        // replaces it.
        picker.Refuse = true;
        Assert.False(tool.Update(PixelFrame(empty, true, 200, 200)));

        // The click's CPU answer: nothing there.
        Assert.True(selection.IsEmpty);
        _ = tool.Update(DragFrame(empty, 260, 260));

        // Restored while the marquee is dragged.
        Assert.Equal(3, selection.Count);
        picker.Refuse = false;
        _ = tool.Update(ReleaseFrame(empty, 260, 260));
        picker.Answer(picker.NextId - 1, edit.Resolve(farId));
        _ = tool.Update(ReleaseFrame(empty, 260, 260));
        Assert.Equal(1, selection.Count);
        Assert.True(selection.Contains(farId));
    }

    [Fact]
    public void WithoutAPickerTheMarqueeSelectsTheOriginsProjectingInsideIt()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        // No picker.
        SelectTransformTool tool = new SelectTransformTool(edit);
        Guid nearId = edit.CreateEntity("Near");
        Guid farId = edit.CreateEntity("Far");
        Guid asideId = edit.CreateEntity("Aside");
        Guid behindId = edit.CreateEntity("Behind");
        PlaceAt(edit, scene, farId, new Float3(0.0f, 0.0f, -5.0f));
        PlaceAt(edit, scene, asideId, new Float3(3.0f, 1.0f, 0.0f));

        // Behind the camera.
        PlaceAt(edit, scene, behindId, new Float3(0.0f, 0.0f, 20.0f));

        // The CPU marquee reads world matrices.
        scene.UpdateTransforms();

        Selection<Guid> selection = edit.EntitySelection;
        selection.Clear();
        Float3 empty = new Float3(50.0f, 0.0f, 0.0f);

        // The whole view: everything in front of the camera.
        Assert.False(tool.Update(PixelFrame(empty, true, 0, 0)));
        _ = tool.Update(DragFrame(empty, 639, 359));
        _ = tool.Update(ReleaseFrame(empty, 639, 359));
        Assert.True(selection.Contains(nearId));
        Assert.True(selection.Contains(farId));
        Assert.True(selection.Contains(asideId));
        Assert.False(selection.Contains(behindId));
        Assert.Equal(3, selection.Count);

        // A tight rect around the aside entity's pixel: only it.
        FixturePixel(new Float3(3.0f, 1.0f, 0.0f), out int ax, out int ay);
        Assert.False(tool.Update(PixelFrame(empty, true, ax - 6, ay - 6)));
        _ = tool.Update(DragFrame(empty, ax + 6, ay + 6));
        _ = tool.Update(ReleaseFrame(empty, ax + 6, ay + 6));
        Assert.Equal(1, selection.Count);
        Assert.True(selection.Contains(asideId));

        // OnDeactivate mid drag drops the marquee: nothing applied, the selection untouched.
        Assert.False(tool.Update(PixelFrame(empty, true, 0, 0)));
        _ = tool.Update(DragFrame(empty, 639, 359));
        Assert.True(tool.IsMarqueeActive);
        tool.OnDeactivate();
        Assert.False(tool.IsMarqueeActive);
        _ = tool.Update(ReleaseFrame(empty, 639, 359));
        Assert.Equal(1, selection.Count);
        Assert.True(selection.Contains(asideId));
    }

    /// Under an orthographic view 8 m tall the marquee projects origins without perspective: a
    /// point lands by its offset across the view alone, so an entity 40 m further back along the
    /// same line lands on the same pixel (in perspective it would move toward the centre).
    [Fact]
    public void UnderAnOrthographicViewTheMarqueeProjectsOriginsWithoutPerspective()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        // No picker.
        SelectTransformTool tool = new SelectTransformTool(edit);
        Guid asideId = edit.CreateEntity("Aside");
        Guid behindItId = edit.CreateEntity("BehindIt");
        Guid centreId = edit.CreateEntity("Centre");
        PlaceAt(edit, scene, asideId, new Float3(3.0f, 1.0f, 0.0f));
        PlaceAt(edit, scene, behindItId, new Float3(3.0f, 1.0f, -40.0f));
        scene.UpdateTransforms();

        Selection<Guid> selection = edit.EntitySelection;
        selection.Clear();

        // (3, 1) across a view 8 tall and 8 * 640 / 360 wide.
        int ax = (int)((((3.0f / (4.0f * 640.0f / 360.0f)) * 0.5f) + 0.5f) * 640.0f);
        int ay = (int)((0.5f - ((1.0f / 4.0f) * 0.5f)) * 360.0f);
        Float3 empty = new Float3(50.0f, 0.0f, 0.0f);
        Assert.False(tool.Update(Ortho(PixelFrame(empty, true, ax - 6, ay - 6))));
        _ = tool.Update(Ortho(DragFrame(empty, ax + 6, ay + 6)));
        _ = tool.Update(Ortho(ReleaseFrame(empty, ax + 6, ay + 6)));
        Assert.True(selection.Contains(asideId));

        // The same pixel, 40 m further back.
        Assert.True(selection.Contains(behindItId));
        Assert.False(selection.Contains(centreId));
        Assert.Equal(2, selection.Count);
    }

    private static ViewportToolInput Ortho(ViewportToolInput input)
    {
        ViewportToolInput orthographic = input;
        orthographic.OrthoHeight = 8.0f;
        return orthographic;
    }

    /// A press or release frame with the pointer at a pixel of a 640 by 360 view.
    private static ViewportToolInput PixelFrame(Float3 through, bool pressed, int px, int py,
        bool ctrl = false)
    {
        ViewportToolInput input = ToolFrame(through, pressed, pressed, !pressed, ctrl);
        input.PointerX = px;
        input.PointerY = py;
        input.ViewportWidth = 640;
        input.ViewportHeight = 360;
        return input;
    }

    /// A frame mid drag: button held, pointer at the pixel.
    private static ViewportToolInput DragFrame(Float3 through, int px, int py, bool ctrl = false)
    {
        ViewportToolInput input = ToolFrame(through, false, true, false, ctrl);
        input.PointerX = px;
        input.PointerY = py;
        input.ViewportWidth = 640;
        input.ViewportHeight = 360;
        return input;
    }

    private static ViewportToolInput ReleaseFrame(Float3 through, int px, int py,
        bool ctrl = false)
    {
        ViewportToolInput input = ToolFrame(through, false, false, true, ctrl);
        input.PointerX = px;
        input.PointerY = py;
        input.ViewportWidth = 640;
        input.ViewportHeight = 360;
        return input;
    }

    /// Where a world point lands in the 640 by 360 fixture view: the tool's CPU projection.
    private static void FixturePixel(Float3 world, out int px, out int py)
    {
        Float3 d = world - CamPos;
        float z = Dot(d, CamFwd);
        float tanY = System.MathF.Tan(1.0472f * 0.5f);
        float tanX = tanY * (640.0f / 360.0f);
        px = (int)((((Dot(d, new Float3(1, 0, 0)) / (z * tanX)) * 0.5f) + 0.5f) * 640.0f);
        py = (int)((0.5f - ((Dot(d, new Float3(0, 1, 0)) / (z * tanY)) * 0.5f)) * 360.0f);
    }

    private static void PlaceAt(SceneEditContext edit, Diligent.Scenes.Scene scene, Guid id,
        Float3 position)
    {
        Transform t = new Transform
        {
            Position = position,
        };

        scene.SetLocalTransform(edit.Resolve(id), t);
    }

    /// A scripted picker: counts requests, records the last rect, hands back an answer for one
    /// request when told to, and can refuse.
    private sealed class FakePicker : IViewportPicker
    {
        private readonly List<EntityHandle> m_answer = [];
        private uint m_answerFor;
        private bool m_answerReady;

        internal uint Requests { get; private set; }

        internal int LastX { get; private set; } = -1;

        internal int LastY { get; private set; } = -1;

        internal uint LastW { get; private set; }

        internal uint LastH { get; private set; }

        internal uint NextId { get; private set; } = 1;

        internal bool Refuse { get; set; }

        public uint RequestPick(int x, int y, uint width, uint height)
        {
            Requests++;
            LastX = x;
            LastY = y;
            LastW = width;
            LastH = height;
            return Refuse ? 0 : NextId++;
        }

        public bool TryTakePick(uint request, List<EntityHandle> hits)
        {
            ArgumentNullException.ThrowIfNull(hits);

            if (!m_answerReady || (request != m_answerFor))
            {
                return false;
            }

            hits.Clear();
            hits.AddRange(m_answer);
            m_answerReady = false;
            return true;
        }

        internal void Answer(uint request, params EntityHandle[] hits)
        {
            m_answerFor = request;
            m_answer.Clear();
            m_answer.AddRange(hits);
            m_answerReady = true;
        }
    }
}
