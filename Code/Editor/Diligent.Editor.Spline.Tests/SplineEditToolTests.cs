using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Engine.Spline;
using Diligent.Scenes;
using Diligent.Spline;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Editor.Spline.Tests;

/// The spline tool over a headless scene: availability, picking, a point drag as one undo step, a
/// Ctrl-click insert, and the provider.
public sealed class SplineEditToolTests
{
    private static Float3 CamPos => new Float3(0.0f, 0.0f, 10.0f);

    [Fact]
    public void AvailableOnlyWhileASelectedEntityCarriesASpline()
    {
        using Scene scene = new Scene();
        EditorCommandStack commands = new EditorCommandStack();
        Selection<Guid> selection = new Selection<Guid>();
        SplineEditTool tool = new SplineEditTool(Host(scene, commands, selection));
        Assert.Equal("spline.edit", tool.Id);
        Assert.False(tool.IsAvailable);

        // The toolbar's refusal notice names what the scene lacks.
        Assert.NotEqual(string.Empty, tool.UnavailableReason);
        _ = Rig(scene, selection, out _);
        Assert.True(tool.IsAvailable);
        selection.Clear();
        Assert.False(tool.IsAvailable);
        Assert.False(tool.Update(Frame(Float3.Zero, false, false, false)));
    }

    [Fact]
    public void DraggingAPointMovesItAsOneUndoStep()
    {
        using Scene scene = new Scene();
        EditorCommandStack commands = new EditorCommandStack();
        Selection<Guid> selection = new Selection<Guid>();
        SplineCurve curve = Rig(scene, selection, out _);
        SplineEditTool tool = new SplineEditTool(Host(scene, commands, selection));

        // Hover the middle point, press, drag it up two units, release.
        Assert.True(tool.Update(Frame(Float3.Zero, false, false, false)));
        Assert.Equal(1, tool.HoverPoint);
        Assert.True(tool.Update(Frame(Float3.Zero, true, true, false)));
        Assert.True(tool.IsDragging);
        Assert.Equal(1, tool.SelectedPoint);
        Assert.True(tool.Update(Frame(new Float3(0.0f, 2.0f, 0.0f), false, true, false)));
        Assert.True(Abs(curve.Points[1].Position.Y - 2.0f) < 0.01f);
        Assert.True(tool.Update(Frame(new Float3(0.0f, 2.0f, 0.0f), false, false, true)));
        Assert.False(tool.IsDragging);
        Assert.True(commands.CanUndo);

        // Undo restores the whole table; redo brings the move back.
        commands.Undo();
        Assert.True(Abs(curve.Points[1].Position.Y) < 0.01f);
        commands.Redo();
        Assert.True(Abs(curve.Points[1].Position.Y - 2.0f) < 0.01f);

        // A drag cut by a lock reverts without a command.
        int before = commands.Count;
        _ = tool.Update(Frame(Float3.Zero, false, false, false));
        Assert.True(tool.Update(Frame(new Float3(-2.0f, 0.0f, 0.0f), true, true, false)));
        Assert.True(tool.Update(Frame(new Float3(-2.0f, 1.0f, 0.0f), false, true, false)));
        ViewportToolInput locked = Frame(new Float3(-2.0f, 1.0f, 0.0f), false, true, false);
        locked.EditingLocked = true;
        _ = tool.Update(locked);
        Assert.False(tool.IsDragging);
        Assert.True(Abs(curve.Points[0].Position.Y) < 0.01f);
        Assert.Equal(before, commands.Count);
    }

    [Fact]
    public void CtrlClickOnASegmentInsertsAPoint()
    {
        using Scene scene = new Scene();
        EditorCommandStack commands = new EditorCommandStack();
        Selection<Guid> selection = new Selection<Guid>();
        SplineCurve curve = Rig(scene, selection, out _);
        SplineEditTool tool = new SplineEditTool(Host(scene, commands, selection));

        // Between the first two points, off any point: the preview appears with Ctrl held.
        Assert.False(tool.Update(Frame(new Float3(-1.0f, 0.0f, 0.0f), false, false, false)));
        Assert.False(tool.HasInsertPreview);
        _ = tool.Update(Frame(new Float3(-1.0f, 0.0f, 0.0f), false, false, false, true));
        Assert.True(tool.HasInsertPreview);
        Assert.True(tool.Update(Frame(new Float3(-1.0f, 0.0f, 0.0f), true, true, false, true)));
        Assert.Equal(4, curve.Points.Count);
        Assert.True(Abs(curve.Points[1].Position.X + 1.0f) < 0.15f);
        Assert.True(commands.CanUndo);
        commands.Undo();
        Assert.Equal(3, curve.Points.Count);
    }

    /// A component added bare, before its Initialize phase seeded it: no points at all. The tool
    /// builds the curve from Ctrl-clicks, one undo step each.
    [Fact]
    public void AnEmptySplineTakesItsFirstPointsFromCtrlClicksUndoably()
    {
        using Scene scene = new Scene();
        EditorCommandStack commands = new EditorCommandStack();
        Selection<Guid> selection = new Selection<Guid>();
        SplineComponentManager splines = scene.AddSystem<SplineComponentManager>();
        EntityHandle entity = scene.CreateEntity("Path");
        ref SplineComponent component = ref splines.Add(entity);
        Assert.False(Unsafe.IsNullRef(ref component));
        SplineCurve curve = component.Curve!;
        selection.Set(scene.GetEntityId(entity));
        SplineEditTool tool = new SplineEditTool(Host(scene, commands, selection));

        // The component is there, even with nothing to draw.
        Assert.True(tool.IsAvailable);

        // Without Ctrl nothing happens; with Ctrl the place preview appears where the ray meets the
        // camera-facing plane through the entity.
        Assert.False(tool.Update(Frame(new Float3(-1.0f, 0.0f, 0.0f), false, false, false)));
        Assert.False(tool.HasPlacePreview);
        _ = tool.Update(Frame(new Float3(-1.0f, 0.0f, 0.0f), false, false, false, true));
        Assert.True(tool.HasPlacePreview);
        Assert.False(tool.HasInsertPreview);

        // Two Ctrl-clicks: a two-point curve, each click one undo step, the last point selected.
        Assert.True(tool.Update(Frame(new Float3(-1.0f, 0.0f, 0.0f), true, true, false, true)));
        Assert.Single(curve.Points);
        Assert.True(Near(curve.Points[0].Position.X, -1.0f));
        Assert.Equal(0, tool.SelectedPoint);

        // Release.
        _ = tool.Update(Frame(new Float3(1.0f, 0.0f, 0.0f), false, false, true, true));
        Assert.True(tool.Update(Frame(new Float3(1.0f, 0.0f, 0.0f), true, true, false, true)));
        Assert.Equal(2, curve.Points.Count);
        Assert.True(Near(curve.Points[1].Position.X, 1.0f));
        Assert.Equal(1u, curve.SegmentCount);
        _ = tool.Update(Frame(new Float3(1.0f, 0.0f, 0.0f), false, false, true, true));

        // From here Ctrl-click is the insert-on-segment gesture, not placement.
        _ = tool.Update(Frame(new Float3(0.0f, 0.0f, 0.0f), false, false, false, true));
        Assert.True(tool.HasInsertPreview);
        Assert.False(tool.HasPlacePreview);

        commands.Undo();
        Assert.Single(curve.Points);
        commands.Undo();
        Assert.Empty(curve.Points);
        commands.Redo();
        Assert.Single(curve.Points);
    }

    [Fact]
    public void TheProviderAddsTheToolOnce()
    {
        using Scene scene = new Scene();
        EditorCommandStack commands = new EditorCommandStack();
        Selection<Guid> selection = new Selection<Guid>();
        int before = ViewportToolProviderRegistry.Count;
        SplineEditor.RegisterViewportTools();
        SplineEditor.RegisterViewportTools();
        Assert.Equal(before + 1, ViewportToolProviderRegistry.Count);
        ViewportToolManager manager = new ViewportToolManager();
        ViewportToolProviderRegistry.CreateAll(manager, Host(scene, commands, selection));
        bool found = false;
        for (int i = 0; i < manager.Count; i++)
        {
            if (manager.ToolAt(i)!.Id == "spline.edit")
            {
                found = true;
            }
        }

        Assert.True(found);
    }

    private static bool Near(float a, float b) => Abs(a - b) < 0.01f;

    private static ViewportToolInput Frame(Float3 through, bool pressed, bool down, bool released,
        bool ctrl = false)
    {
        ViewportToolInput input = new ViewportToolInput();
        input.Ray.Origin = CamPos;
        input.Ray.Direction = Normalized(through - CamPos);
        input.CameraPosition = CamPos;
        input.CameraForward = new Float3(0.0f, 0.0f, -1.0f);
        input.LeftPressed = pressed;
        input.LeftDown = down;
        input.LeftReleased = released;
        input.Ctrl = ctrl;
        return input;
    }

    /// A three point spline along X on one entity, selected; its curve, which the component holds by
    /// reference, so a case reads the live points through it.
    private static SplineCurve Rig(Scene scene, Selection<Guid> selection, out Guid id)
    {
        SplineComponentManager splines = scene.AddSystem<SplineComponentManager>();
        EntityHandle entity = scene.CreateEntity("Path");
        id = scene.GetEntityId(entity);
        ref SplineComponent component = ref splines.Add(entity);
        Assert.False(Unsafe.IsNullRef(ref component));
        SplineCurve curve = component.Curve!;
        curve.Points.Add(new SplinePoint(new Float3(-2.0f, 0.0f, 0.0f)));
        curve.Points.Add(new SplinePoint(new Float3(0.0f, 0.0f, 0.0f)));
        curve.Points.Add(new SplinePoint(new Float3(2.0f, 0.0f, 0.0f)));
        curve.UpdateAutoHandles();
        curve.RebuildArcLength();
        selection.Set(id);
        return curve;
    }

    private static ViewportToolHostContext Host(Scene scene, EditorCommandStack commands,
        Selection<Guid> selection)
    {
        ViewportToolHostContext host = new ViewportToolHostContext();
        host.Scene = scene;
        host.Commands = commands;
        host.EntitySelection = selection;
        return host;
    }
}
