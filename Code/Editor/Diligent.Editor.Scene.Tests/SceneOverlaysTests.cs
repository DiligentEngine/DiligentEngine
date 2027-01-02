namespace Diligent.Editor.Scene.Tests;

using Diligent.Core;
using Diligent.Editor.Camera;
using Diligent.Render;
using Xunit;

/// A scene page's overlays drawn into a debug list of the test's own.
public class SceneOverlaysTests
{
    [Fact]
    public void TheEntityTheAnimationPanelPosesIsMarkedASphereAndPreviewOverIt()
    {
        using Diligent.Scene.Scene scene = new Diligent.Scene.Scene("overlays");
        Diligent.Scene.EntityHandle e = scene.CreateEntity("Door");
        scene.SetLocalPosition(e, new Float3(2.0f, 1.0f, 0.0f));
        scene.UpdateTransforms();

        EditorCamera camera = new EditorCamera();
        SceneOverlays overlays = new SceneOverlays();
        overlays.Settings.ShowGrid = false;

        SceneOverlayFrame frame = new SceneOverlayFrame
        {
            Scene = scene,
            Camera = camera,
        };

        DebugDraw plain = new DebugDraw();
        overlays.Draw(plain, frame);
        Assert.Equal(0, plain.TextCommands3D.Length);

        frame.Previewed = scene.GetEntityId(e);

        DebugDraw marked = new DebugDraw();
        overlays.Draw(marked, frame);
        Assert.Equal(1, marked.TextCommands3D.Length);

        Debug3DTextCommand text = marked.TextCommands3D[0];
        Assert.True(System.Math.Abs(text.WorldPosition.X - 2.0f) < 0.001f);
        Assert.True(System.Math.Abs(text.WorldPosition.Y - 1.0f) < 0.001f);
        Assert.Equal("preview", System.Text.Encoding.UTF8.GetString(
            marked.TextChars.Slice((int)text.TextStart, (int)text.TextLength)));
        Assert.True(marked.OverlayLineVertices.Length > plain.OverlayLineVertices.Length);
    }
}
