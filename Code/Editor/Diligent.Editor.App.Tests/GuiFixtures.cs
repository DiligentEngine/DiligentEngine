using Diligent.Core;
using Diligent.GUI;

namespace Diligent.Editor.App.Tests;

/// The GUI a headless case builds its view in.
///
/// The Beef made a context, made the root over it and gave the context's reference away, because
/// the root held one of its own. Nothing is counted here: the root owns its context and the tree
/// owns its nodes, so a case makes a root and lets it go.
internal static class GuiFixtures
{
    /// A root of a GUI of its own, `width` by `height`, unsized for 0 by 0.
    internal static SceneRoot NewScene(float width = 0.0f, float height = 0.0f)
    {
        SceneRoot root = new SceneRoot(new GUIContext());
        if ((width > 0.0f) || (height > 0.0f))
        {
            root.Size = new Float2(width, height);
        }

        return root;
    }
}
