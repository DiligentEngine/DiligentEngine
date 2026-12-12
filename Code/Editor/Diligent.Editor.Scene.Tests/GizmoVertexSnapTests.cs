using System;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Scenes;
using Xunit;
using static Diligent.Editor.Scene.Tests.GizmoFixture;

namespace Diligent.Editor.Scene.Tests;

/// Vertex snap: a move drag puts the pivot on the vertex under the cursor, never onto the dragged
/// entity itself, plain over no surface, one undo entry, and the toolbar's mode without V.
public class GizmoVertexSnapTests
{
    [Fact]
    public void VertexSnapPutsThePivotOnTheVertexUnderTheCursor()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        GizmoController ctl = new GizmoController(edit);
        StaticMesh cube = Primitives.Cube(2.0f);

        // A cube to snap onto at (3, 0, 0): its face toward the camera at z = 1, corners
        // (2..4, -1..1).
        Guid targetId = edit.CreateEntity("Wall");
        EntityHandle target = edit.Resolve(targetId);
        scene.SetLocalPosition(target, new Float3(3, 0, 0));
        meshes.Add(target).Mesh.SetDirect(cube);

        // The dragged box has a mesh of its own: once moved in front of the wall it must not snap
        // onto itself.
        Guid id = edit.CreateEntity("Box");
        meshes.Add(edit.Resolve(id)).Mesh.SetDirect(cube);
        edit.EntitySelection.Set(id);
        scene.UpdateTransforms();

        // The drags' entries only.
        commands.Clear();

        float size = TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, Float3.Zero);

        // The X shaft.
        Float3 grab = new Float3(size * 0.6f, 0.0f, 0.0f);

        Assert.True(ctl.Update(Frame(grab, true, true, false)));

        // Over the wall's face near its (4, 1, 1) corner: the pivot exactly there, though the drag
        // holds the X shaft.
        Assert.True(ctl.Update(Snapping(Frame(new Float3(3.8f, 0.8f, 1.0f), false, true, false))));
        Assert.True(ctl.SnapTarget.HasValue);

        Float3 at = scene.GetLocalTransform(edit.Resolve(id)).Position;
        Assert.True(Near(at.X, 4.0f) && Near(at.Y, 1.0f) && Near(at.Z, 1.0f));

        // Again with the box now in front of the wall: it never snaps onto itself.
        scene.UpdateTransforms();
        Assert.True(ctl.Update(Snapping(Frame(new Float3(3.8f, 0.8f, 1.0f), false, true, false))));
        at = scene.GetLocalTransform(edit.Resolve(id)).Position;
        Assert.True(Near(at.X, 4.0f) && Near(at.Y, 1.0f));

        // Over no surface: the drag as it is (along X, y back to 0), and nothing marked.
        Assert.True(ctl.Update(Snapping(Frame(grab + new Float3(0, 40.0f, 0), false, true,
            false))));
        Assert.False(ctl.SnapTarget.HasValue);
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.Y, 0.0f));

        // Without vertex snap, over the wall: the plain axis drag.
        Assert.True(ctl.Update(Frame(grab + new Float3(1.0f, 0.5f, 0), false, true, false)));
        Assert.False(ctl.SnapTarget.HasValue);
        at = scene.GetLocalTransform(edit.Resolve(id)).Position;
        Assert.True(Near(at.X, 1.0f, 0.05f) && Near(at.Y, 0.0f));

        // One drag, one undo entry, back to the start.
        Assert.True(ctl.Update(Frame(grab + new Float3(1.0f, 0.5f, 0), false, false, true)));
        Assert.False(ctl.SnapTarget.HasValue);
        commands.Undo();
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.X, 0.0f));
        Assert.False(commands.CanUndo);

        // The toolbar's mode snaps every drag, V or not.
        scene.UpdateTransforms();
        ctl.VertexSnapMode = true;
        Assert.True(ctl.Update(Frame(grab, true, true, false)));
        Assert.True(ctl.Update(Frame(new Float3(3.8f, 0.8f, 1.0f), false, true, false)));
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.Y, 1.0f));
        Assert.True(ctl.Update(Frame(new Float3(3.8f, 0.8f, 1.0f), false, false, true)));
    }

    private static GizmoFrameInput Snapping(GizmoFrameInput frame)
    {
        GizmoFrameInput snapping = frame;
        snapping.VertexSnap = true;
        return snapping;
    }
}
