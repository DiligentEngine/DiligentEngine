using System;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Json;

namespace Diligent.Editor.Scene;

/// A page running the game in a scene (a Game tab), as the scene tools read it: entity_inspect with
/// `pie` reads the scene of the one with that id. Play in editor implements it, through its
/// IPieInstancePage; a module reaches it with `page as IGameScenePage`.
public interface IGameScenePage
{
    /// The tab's id: `game-page` (GameScenePages.PrimaryPieId) for the primary, `game-page-1`,
    /// `game-page-2`, ... for the instances Play New Instance opens. The dock persists the tab
    /// under it too.
    string PieId { get; }

    /// A run is going.
    bool IsRunning { get; }

    /// The scene the run is in now; null when it has none.
    Diligent.Scenes.Scene? RunningScene { get; }
}

/// The open Game tabs, as the scene tools find them.
public static class GameScenePages
{
    /// The primary Game tab's id.
    public const string PrimaryPieId = "game-page";

    /// The open Game tab with this id, or null.
    public static IGameScenePage? Find(EditorContext context, string id)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (EditorPage page in context.OpenPages)
        {
            if ((page is IGameScenePage game) && (game.PieId == id))
            {
                return game;
            }
        }

        return null;
    }

    /// The Game tab a call's `pie` names (absent or empty: the primary); null, with the reason for
    /// the agent to read, when none is open.
    public static IGameScenePage? Resolve(EditorContext context, JsonValue? arguments,
        System.Text.StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(outError);

        JsonValue? arg = arguments?.Get("pie");
        string id = ((arg != null) && arg.IsString && (arg.AsString().Length > 0))
            ? arg.AsString()
            : PrimaryPieId;

        IGameScenePage? game = Find(context, id);
        if (game != null)
        {
            return game;
        }

        if (id == PrimaryPieId)
        {
            _ = outError.Append("no Game tab is open (pie_start opens and runs one)");
        }
        else
        {
            _ = outError.Append($"no PIE instance '{id}' (pie_list names them)");
        }

        return null;
    }
}
