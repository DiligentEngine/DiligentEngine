using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Dialogue.Tests;

/// The levels the cook checks a conversation's entities against, read from a real saved scene (the
/// check tests use a stand-in): its entities' names come back, each level is loaded once, and a
/// level that is not there is null.
public class DialogueLevelsTests
{
    [Fact]
    public void ASavedScenesEntitiesByNameEachLevelLoadedOnceAMissingOneNull()
    {
        // ITS OWN SCRATCH FOLDER, where the Beef shared one name: xunit runs test classes in
        // parallel, so a shared folder is two tests in one directory.
        const string Root = "scratch_dialogue_levels";
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            SceneResources.RegisterAll(serializables);
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory factory = (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase db = new ContentDatabase(mount, factory, "asset", serializables);

            using Scene village = new Scene("village");
            _ = village.CreateEntity("Keeper");
            _ = village.CreateEntity("Gate");
            Instance? level = db.RootGroup!.CreateInstance("village",
                "Diligent.Scenes.Resource.SceneDocument");
            Assert.NotNull(level);
            Assert.True(SceneStorage.SaveScene(village, level).IsOk);

            LoadedLevels levels = new LoadedLevels(db);
            IReadOnlyList<string>? names = levels.EntityNames(level.Id);
            Assert.NotNull(names);
            Assert.Equal(2, names.Count);
            Assert.Contains("Keeper", names);
            Assert.Contains("Gate", names);
            Assert.Same(names, levels.EntityNames(level.Id));

            Guid missing = new Guid(7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7);
            Assert.Null(levels.EntityNames(missing));
            Assert.Null(levels.EntityNames(missing));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }
}
