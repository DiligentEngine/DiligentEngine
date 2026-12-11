using System.Collections.Generic;
using System.Text;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Run.Tests;

/// One store of a run's saves: the values a game keeps between runs, in a file the host names.
[Collection("RunSaves")]
public sealed class RunSaveTests
{
    [Fact]
    public void ASaveFileWritesWhatChangedReadsItBackAndSurvivesABadFile()
    {
        const string Scratch = "scratch_run_save";
        _ = RemoveDirectoryRecursive(Scratch);
        try
        {
            // The directory is the save's to make: a first write creates it.
            string path = Core.IO.Path.Join(Scratch, "run_save.xml");

            SaveFile save = new SaveFile();
            Assert.True(!save.Flush(0), "no file named: nowhere to write");

            // Absent: an empty save.
            _ = save.Open(path);
            Assert.True(save.IsOpen);
            Assert.Equal(0, save.Values.Count);
            Assert.True(save.Flush(0),
                "nothing changed: nothing to write, and that is fine");
            Assert.False(FileExists(path));

            _ = save.Values.SetInt("best.level2", 4210);
            _ = save.Values.SetFloat("time.level2", 41.5f);
            save.MarkChanged();
            Assert.True(save.Flush(0));
            Assert.False(save.HasChanges);
            Assert.True(FileExists(path));

            SaveFile reread = new SaveFile();
            _ = reread.Open(path);
            Assert.Equal(4210, reread.Values.GetInt("best.level2", 0));
            Assert.Equal(41.5f, reread.Values.GetFloat("time.level2", 0.0f));

            // A file that is not a save: an empty save, and the file is set aside, so the game's
            // next write never replaces what the player had.
            byte[] garbage = Encoding.UTF8.GetBytes("not a save");
            string aside = path + ".unreadable";
            Assert.True(WriteFile(path, garbage).IsOk);
            SaveFile damaged = new SaveFile();
            _ = damaged.Open(path);
            Assert.Equal(0, damaged.Values.Count);
            _ = damaged.Values.SetInt("best.level1", 99);
            damaged.MarkChanged();
            Assert.True(damaged.Flush(0));
            List<byte> bytes = [];
            Assert.True(ReadFile(aside, bytes).IsOk);
            Assert.Equal(garbage.Length, bytes.Count);
            SaveFile after = new SaveFile();
            _ = after.Open(path);
            Assert.Equal(99, after.Values.GetInt("best.level1", 0));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Scratch);
        }
    }
}
