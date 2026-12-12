using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Run;
using Diligent.Runtime.Client;

namespace Diligent.Editor.Play;

/// Wires play in editor into the editor, beside the scene editor: the Game tab's factory (Play and
/// Play New Instance open one, each on the editor's GUI from its markup), its stored resolution
/// choice, the game-audio preference, and the PIE tools on the editor's MCP host.
public static class PlayInEditor
{
    /// `context`, `host` and `app` are borrowed and outlive what it registers.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A run's loads and spawns reflect; the editor is not trimmed.")]
    public static void Register(EditorContext context, IApplicationHost host,
        EditorApplication app)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(app);

        PlayEditorSerializables.Register();
        GameAudioEditorSettings.Register(context);

        // The Game tab (the player's behaviour, in process): the primary, or another instance's.
        context.GamePageFactory = (newInstance, pieId) =>
        {
            DefaultApplication? embedded = app.EmbeddedApplication;
            if (embedded == null)
            {
                return null;
            }

            ApplicationRun? instance = newInstance
                ? embedded.CreateInstance()
                : embedded.Instance;
            EditorWindow window = app.Window;
            return new GameEditorPage(context, host, new GameEditorPageServices
            {
                Gui = window.Host,
                LoadMarkup = window.LoadMarkup,
            }, embedded, instance, pieId);
        };

        // Play in editor for agents: start, stop, state and capture, per Game tab.
        context.RegisterMcpToolContribution(server => PieMcpTools.Register(server, context));
    }
}
