using System.Collections.Generic;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Run.Tests;

/// Each player's slots in a folder of their own, the global store shared by all: setting a player,
/// what a switch lets go of, listing and deleting players, taking older slots into a player's, and
/// the key's rule and length.
public sealed class RunSavesPlayerTests
{
    private const string KeyA = "0f8fad5bd9cb469fa16570867728950e";
    private const string KeyB = "7c9e6679742540de944be07fc1f90ae7";

    private readonly long m_now = 1000;

    [Fact]
    public void APlayersSlotsAreTheirOwnAndTheGlobalStoreIsShared()
    {
        string folder = FreshFolder("own");
        RunSaves saves = Open(folder);
        SaveStoreHandle global = saves.GlobalHandle;

        Assert.True(saves.SetPlayer(KeyA.ToUpperInvariant()));
        Assert.Equal(KeyA, saves.Player);
        _ = saves.Resolve(saves.OpenSlot("1"))!.Values.SetInt("level", 3);
        _ = saves.Global.Values.SetText("lastPlayer", KeyA);
        Assert.True(saves.Flush());
        Assert.True(FileExists(Core.IO.Path.Join(RunSaves.PlayerFolder(folder, KeyA), "slot-1.save.xml")));

        Assert.True(saves.SetPlayer(KeyB));
        Assert.False(saves.HasSlot("1"), "the other player has no slot 1");
        List<string> slots = [];
        saves.Slots(slots);
        Assert.Empty(slots);
        Assert.Equal(global, saves.GlobalHandle);
        Assert.NotNull(saves.Resolve(global));
        Assert.Equal(KeyA, saves.Global.Values.GetText("lastPlayer", string.Empty));

        Assert.True(saves.SetPlayer(KeyA));
        Assert.Equal(3, saves.Resolve(saves.ReadSlot("1"))!.Values.GetInt("level", 0));

        Assert.True(saves.SetPlayer(string.Empty));
        Assert.Equal(string.Empty, saves.Player);
        Assert.False(saves.HasSlot("1"), "the folder's own slots are apart from every player's");
    }

    [Fact]
    public void ASwitchWritesTheOpenSlotAndLeavesNoHandleOfThePlayerBefore()
    {
        string folder = FreshFolder("switch");
        RunSaves saves = Open(folder);
        Assert.True(saves.SetPlayer(KeyA));
        SaveStoreHandle open = saves.OpenSlot("1");
        _ = saves.Resolve(open)!.Values.SetInt("coins", 9);
        SaveStoreHandle read = saves.ReadSlot("1");
        Assert.NotNull(saves.Resolve(read));

        Assert.True(saves.SetPlayer(KeyB));
        Assert.Null(saves.Resolve(open));
        Assert.Null(saves.Resolve(read));
        Assert.Equal(string.Empty, saves.OpenedSlotName);

        Assert.True(saves.SetPlayer(KeyA));
        Assert.Equal(9, saves.Resolve(saves.ReadSlot("1"))!.Values.GetInt("coins", 0));

        // The same player again lets nothing go.
        SaveStoreHandle again = saves.OpenSlot("1");
        Assert.True(saves.SetPlayer(KeyA));
        Assert.NotNull(saves.Resolve(again));
    }

    [Fact]
    public void PlayersAreListedAndDeletedButNotTheOneSet()
    {
        string folder = FreshFolder("list");
        RunSaves saves = Open(folder);
        Assert.True(saves.SetPlayer(KeyB));
        _ = saves.OpenSlot("1");
        Assert.True(saves.SetPlayer(KeyA));
        _ = saves.OpenSlot("1");

        List<string> players = [];
        saves.Players(players);
        Assert.Equal([KeyA, KeyB], players);

        Assert.False(saves.DeletePlayer(KeyA), "the player set now");
        Assert.True(saves.DeletePlayer(KeyB));
        Assert.False(saves.DeletePlayer(KeyB), "none left");
        saves.Players(players);
        Assert.Equal([KeyA], players);
    }

    [Fact]
    public void ASlotFromBeforePlayersIsCopiedIntoAPlayers()
    {
        string folder = FreshFolder("adopt");
        RunSaves saves = Open(folder);
        _ = saves.Resolve(saves.OpenSlot("old"))!.Values.SetInt("level", 5);
        saves.CloseSlot();

        Assert.True(saves.SetPlayer(KeyA));
        Assert.True(saves.CopySlotFromPlayer(string.Empty, "old", "1"));
        Assert.Equal(5, saves.Resolve(saves.ReadSlot("1"))!.Values.GetInt("level", 0));
        Assert.False(saves.CopySlotFromPlayer(KeyB, "1", "2"), "that player has no such slot");
    }

    [Fact]
    public void AKeyBreakingTheRuleOrTooLongForTheSystemIsRefused()
    {
        string folder = FreshFolder("refused");
        RunSaves saves = Open(folder);
        Assert.False(saves.SetPlayer("a/b"));
        Assert.False(saves.SetPlayer(new string('a', 33)));
        Assert.True(saves.SetPlayer(KeyA));

        // A system whose paths stop short of where this player's slot files would reach.
        saves.PathLimit = 40;
        Assert.False(saves.SetPlayer(KeyB));
        Assert.Equal(KeyA, saves.Player);
    }

    private RunSaves Open(string folder)
    {
        RunSaves saves = new RunSaves();
        saves.SetClock(() => m_now);
        saves.Open(folder);
        return saves;
    }

    private static string FreshFolder(string name)
    {
        string folder = Core.IO.Path.Join("scratch_saves_players", name);
        _ = RemoveDirectoryRecursive(folder);
        _ = CreateDirectory("scratch_saves_players");
        _ = CreateDirectory(folder);
        return folder;
    }
}
