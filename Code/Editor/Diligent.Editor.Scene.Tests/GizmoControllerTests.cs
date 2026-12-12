using System;
using System.Globalization;
using Diligent.Core;
using Diligent.Editor.Core;
using Xunit;
using static Diligent.Editor.Scene.Tests.GizmoFixture;

namespace Diligent.Editor.Scene.Tests;

/// The controller over the edit context: one undo entry per drag, parent space conversion, mode
/// keys, Select's hidden handles and Snap's every drag, and pose tracking while the pointer is
/// away.
public class GizmoControllerTests
{
    [Fact]
    public void ADragSessionIsExactlyOneUndoEntryRestoringTheStart()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        GizmoController ctl = new GizmoController(edit);

        Guid id = edit.CreateEntity("Box");
        edit.EntitySelection.Set(id);

        // Forget the create, so the counts below are the drags only.
        commands.Clear();

        float size = TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, Float3.Zero);
        Float3 grab = new Float3(size * 0.6f, 0.0f, 0.0f);

        Assert.True(ctl.Update(Frame(grab, false, false, false)));
        Assert.Equal(GizmoAxis.X, ctl.Gizmo.Hovered);
        Assert.False(commands.CanUndo);

        Assert.True(ctl.Update(Frame(grab, true, true, false)));
        Assert.True(ctl.Gizmo.IsDragging);
        Assert.True(ctl.Update(Frame(grab + new Float3(1.0f, 0, 0), false, true, false)));
        Assert.True(ctl.Update(Frame(grab + new Float3(2.0f, 0, 0), false, true, false)));
        Assert.True(ctl.Update(Frame(grab + new Float3(2.0f, 0, 0), false, false, true)));
        Assert.False(ctl.Gizmo.IsDragging);

        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.X, 2.0f, 0.05f));

        Assert.True(commands.CanUndo);
        commands.Undo();
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.X, 0.0f, 0.0001f));
        Assert.False(commands.CanUndo);
        commands.Redo();
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.X, 2.0f, 0.05f));

        // A second drag is its own entry, never merged into the first.
        Assert.True(ctl.Update(Frame(grab + new Float3(2.0f, 0, 0), true, true, false)));
        Assert.True(ctl.Update(Frame(grab + new Float3(3.0f, 0, 0), false, true, false)));
        Assert.True(ctl.Update(Frame(grab + new Float3(3.0f, 0, 0), false, false, true)));
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.X, 3.0f, 0.05f));
        commands.Undo();
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.X, 2.0f, 0.05f));
        commands.Undo();
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.X, 0.0f, 0.0001f));
    }

    [Fact]
    public void SelectHidesTheHandlesUntilAModeSnapSnapsEveryDragAsCtrlDoesOne()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        GizmoController ctl = new GizmoController(edit);
        Guid id = edit.CreateEntity("Box");
        edit.EntitySelection.Set(id);

        float size = TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, Float3.Zero);
        Float3 grab = new Float3(size * 0.6f, 0.0f, 0.0f);

        // Q: no handles, so the shaft is not hot and a click goes to picking.
        GizmoFrameInput input = Frame(grab, false, false, false);
        input.KeySelect = true;
        Assert.False(ctl.Update(input));
        Assert.False(ctl.HandlesShown);
        Assert.False(ctl.IsActive);

        // Kept for when they show again.
        Assert.Equal(GizmoMode.Translate, ctl.Mode);
        Assert.False(ctl.Update(Frame(grab, true, true, false)));
        Assert.False(ctl.Gizmo.IsDragging);
        _ = ctl.Update(Frame(grab, false, false, true));

        // W brings them back.
        input = Frame(grab, false, false, false);
        input.KeyTranslate = true;
        Assert.True(ctl.Update(input));
        Assert.True(ctl.HandlesShown);
        ctl.SetHandlesShown(false);

        // The bar's Move does the same.
        ctl.SetMode(GizmoMode.Translate);
        Assert.True(ctl.HandlesShown);

        // Snap on: a drag of 1.3 lands on the nearest 0.5 step, with no Ctrl.
        ctl.SnapMode = true;
        ctl.Gizmo.TranslateSnap = 0.5f;
        Assert.True(ctl.Update(Frame(grab, true, true, false)));
        Assert.True(ctl.Update(Frame(grab + new Float3(1.3f, 0, 0), false, true, false)));
        Assert.True(ctl.Update(Frame(grab + new Float3(1.3f, 0, 0), false, false, true)));
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.X, 1.5f, 0.05f));
    }

    [Fact]
    public void WorldDragsConvertIntoARotatedParentsSpace()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        GizmoController ctl = new GizmoController(edit);

        Guid parentId = edit.CreateEntity("Parent");
        Guid childId = edit.CreateEntity("Child", parentId);

        Transform parentPose = new Transform
        {
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), System.MathF.PI * 0.5f),
        };

        scene.SetLocalTransform(edit.Resolve(parentId), parentPose);
        edit.EntitySelection.Set(childId);

        float size = TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, Float3.Zero);
        Float3 grab = new Float3(size * 0.6f, 0.0f, 0.0f);

        Assert.True(ctl.Update(Frame(grab, false, false, false)));
        Assert.Equal(GizmoAxis.X, ctl.Gizmo.Hovered);
        Assert.True(ctl.Update(Frame(grab, true, true, false)));
        Assert.True(ctl.Update(Frame(grab + new Float3(1.0f, 0, 0), false, true, false)));
        Assert.True(ctl.Update(Frame(grab + new Float3(1.0f, 0, 0), false, false, true)));

        // Moved one unit along world X...
        Float4x4 world = scene.ComposeWorldMatrix(edit.Resolve(childId));
        Assert.True(Near(world.M[3][0], 1.0f, 0.05f));
        Assert.True(Near(world.M[3][1], 0.0f));
        Assert.True(Near(world.M[3][2], 0.0f, 0.05f));

        // ...which is the parent's local Z.
        Transform local = scene.GetLocalTransform(edit.Resolve(childId));
        Assert.True(System.Math.Abs(local.Position.X) < 0.05f);
        Assert.True(Near(System.Math.Abs(local.Position.Z), 1.0f, 0.05f));
    }

    [Fact]
    public void ModeKeysSpaceToggleAndScaleForcingLocal()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        GizmoController ctl = new GizmoController(edit);

        Guid id = edit.CreateEntity("Thing");
        Transform pose = new Transform
        {
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.7f),
        };

        scene.SetLocalTransform(edit.Resolve(id), pose);
        edit.EntitySelection.Set(id);

        Assert.Equal(GizmoMode.Translate, ctl.Mode);
        Assert.Equal(GizmoSpace.World, ctl.Space);

        GizmoFrameInput input = Frame(new Float3(5, 5, 0), false, false, false);
        input.KeyRotate = true;
        _ = ctl.Update(input);
        Assert.Equal(GizmoMode.Rotate, ctl.Mode);

        input = Frame(new Float3(5, 5, 0), false, false, false);
        input.KeyScale = true;
        _ = ctl.Update(input);
        Assert.Equal(GizmoMode.Scale, ctl.Mode);

        // Scale is always local: the handles take the entity's orientation.
        Quaternion q = ctl.Gizmo.Orientation;
        Assert.True(System.Math.Abs(q.Y) > 0.1f);

        input = Frame(new Float3(5, 5, 0), false, false, false);
        input.KeyTranslate = true;
        _ = ctl.Update(input);
        Assert.Equal(GizmoMode.Translate, ctl.Mode);

        // World again.
        Assert.True(Near(ctl.Gizmo.Orientation.Y, 0.0f, 0.001f));

        input = Frame(new Float3(5, 5, 0), false, false, false);
        input.KeyToggleSpace = true;
        _ = ctl.Update(input);
        Assert.Equal(GizmoSpace.Local, ctl.Space);

        // Local: the entity's orientation.
        Assert.True(System.Math.Abs(ctl.Gizmo.Orientation.Y) > 0.1f);

        edit.EntitySelection.Clear();
        Assert.False(ctl.Update(Frame(Float3.Zero, false, false, false)));
        Assert.False(ctl.IsActive);
    }

    [Fact]
    public void PoseTracksSelectionEvenWhileThePointerIsOffTheViewport()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        GizmoController ctl = new GizmoController(edit);

        Guid a = edit.CreateEntity("A");
        Guid b = edit.CreateEntity("B");

        Transform pose = new Transform
        {
            Position = new Float3(5.0f, 0.0f, 0.0f),
        };

        scene.SetLocalTransform(edit.Resolve(b), pose);

        GizmoFrameInput away = Frame(Float3.Zero, false, false, false);
        away.PointerValid = false;

        edit.EntitySelection.Set(a);

        // A pose sync only, never consuming the mouse.
        Assert.False(ctl.Update(away));
        Assert.True(ctl.IsActive);
        Assert.True(Near(ctl.Gizmo.Position.X, 0.0f, 0.0001f));

        edit.EntitySelection.Set(b);
        _ = ctl.Update(away);
        Assert.True(ctl.IsActive);
        Assert.True(Near(ctl.Gizmo.Position.X, 5.0f, 0.0001f));

        // Hover clears when the pointer leaves.
        float size = TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, new Float3(5, 0, 0));
        _ = ctl.Update(Frame(new Float3(5.0f + (size * 0.6f), 0, 0), false, false, false));
        Assert.Equal(GizmoAxis.X, ctl.Gizmo.Hovered);
        _ = ctl.Update(away);
        Assert.Equal(GizmoAxis.None, ctl.Gizmo.Hovered);

        // A drag in flight when the pointer leaves is closed out, as one entry.
        commands.Clear();
        Assert.True(ctl.Update(Frame(new Float3(5.0f + (size * 0.6f), 0, 0), true, true, false)));
        Assert.True(ctl.Update(Frame(new Float3(6.0f + (size * 0.6f), 0, 0), false, true, false)));
        Assert.True(ctl.Gizmo.IsDragging);

        // Consumed: the drag is being closed out.
        Assert.True(ctl.Update(away));
        Assert.False(ctl.Gizmo.IsDragging);
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(b)).Position.X, 6.0f, 0.05f));
        Assert.True(commands.CanUndo);
        commands.Undo();
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(b)).Position.X, 5.0f));
        Assert.False(commands.CanUndo);
    }

    [Fact]
    public void APointerlessUpdateFollowsAnEntityTheSimulationMoves()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        GizmoController ctl = new GizmoController(edit);

        Guid crate = edit.CreateEntity("box");
        edit.EntitySelection.Set(crate);

        GizmoFrameInput away = Frame(Float3.Zero, false, false, false);
        away.PointerValid = false;
        _ = ctl.Update(away);
        Assert.True(Near(ctl.Gizmo.Position.Y, 0.0f, 0.0001f));

        Transform t = new Transform
        {
            Position = new Float3(0.0f, -3.0f, 2.0f),
        };

        scene.SetLocalTransform(edit.Resolve(crate), t);

        _ = ctl.Update(away);
        Assert.True(ctl.IsActive);
        Assert.True(Near(ctl.Gizmo.Position.Y, -3.0f, 0.0001f));
        Assert.True(Near(ctl.Gizmo.Position.Z, 2.0f, 0.0001f));
    }

    /// The gizmo moved the primary only, the rest of the selection staying put.
    [Fact]
    public void ADragMovesEverySelectedEntityOnceAsOneUndoEntry()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        GizmoController ctl = new GizmoController(edit);
        Guid a = edit.CreateEntity("A");
        Guid b = edit.CreateEntity("B");
        Guid child = edit.CreateEntity("Child", b);

        Transform pose = new Transform
        {
            Position = new Float3(0.0f, 3.0f, 0.0f),
        };

        scene.SetLocalTransform(edit.Resolve(b), pose);

        // The child moves with B, not twice.
        Guid[] picked = [a, b, child];
        edit.EntitySelection.Set(picked);
        commands.Clear();

        float size = TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, Float3.Zero);
        Float3 grab = new Float3(size * 0.6f, 0.0f, 0.0f);
        Assert.True(ctl.Update(Frame(grab, false, false, false)));
        Assert.True(ctl.Update(Frame(grab, true, true, false)));
        Assert.True(ctl.Update(Frame(grab + new Float3(2.0f, 0, 0), false, true, false)));
        Assert.True(ctl.Update(Frame(grab + new Float3(2.0f, 0, 0), false, false, true)));

        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(a)).Position.X, 2.0f, 0.1f));
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(b)).Position.X, 2.0f, 0.1f));
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(b)).Position.Y, 3.0f, 0.0001f));

        // Moved by its parent only.
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(child)).Position.X, 0.0f, 0.0001f));
        commands.Undo();
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(a)).Position.X, 0.0f, 0.0001f));
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(b)).Position.X, 0.0f, 0.0001f));
        Assert.False(commands.CanUndo);
    }

    /// Each axis was clamped to at least 0.001, so a negative scale became 0.001 on the first
    /// frame.
    [Fact]
    public void ScalingAMirroredEntityKeepsItMirrored()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        GizmoController ctl = new GizmoController(edit);
        Guid id = edit.CreateEntity("Mirrored");

        Transform pose = new Transform
        {
            Scale = new Float3(-1.0f, 1.0f, 1.0f),
        };

        scene.SetLocalTransform(edit.Resolve(id), pose);
        edit.EntitySelection.Set(id);

        GizmoFrameInput input = Frame(new Float3(5, 5, 0), false, false, false);
        input.KeyScale = true;
        _ = ctl.Update(input);
        Assert.Equal(GizmoMode.Scale, ctl.Mode);

        // The centre (uniform) handle, dragged outward a little: the magnitude grows on every
        // axis.
        Assert.True(ctl.Update(Frame(new Float3(0, 0, 0), false, false, false)));
        Assert.True(ctl.Update(Frame(new Float3(0, 0, 0), true, true, false)));
        Assert.True(ctl.Update(Frame(new Float3(0.3f, 0.3f, 0.0f), false, true, false)));
        Assert.True(ctl.Update(Frame(new Float3(0.3f, 0.3f, 0.0f), false, false, true)));

        Float3 s = scene.GetLocalTransform(edit.Resolve(id)).Scale;
        Assert.True(s.X < -1.0f, string.Create(CultureInfo.InvariantCulture, $"x {s.X}"));
        Assert.True(s.Y > 1.0f, string.Create(CultureInfo.InvariantCulture, $"y {s.Y}"));
        Assert.True(Near(s.X, -s.Y, 0.0001f));
    }
}
