using System.Collections.Generic;
using Diligent.Core;
using Diligent.VFS;
using Xunit;

namespace Diligent.Sprites.Pipeline.Tests;

/// Real sheets (Data/Tests/SpriteSheets, CC0 from OpenDuelyst) read as their lists give them, and
/// every frame of them kept exactly by the one-line form an atlas stores.
public class SpriteSheetFixtureTests
{
    private static PropertyListSpriteSheet Read(string name)
    {
        string path = DataRoot.DataPath(DataRoot.FindDataRoot(), $"Tests/SpriteSheets/{name}.plist");
        List<byte> bytes = [];
        Assert.True(Core.IO.FileSystem.ReadFile(path, bytes).IsOk);
        Result<PropertyListSpriteSheet> sheet = PropertyListSpriteSheet.Read(
            System.Text.Encoding.UTF8.GetString(bytes.ToArray()));
        Assert.True(sheet.IsOk);
        return sheet.Value;
    }

    [Theory]
    [InlineData("fx_distortion_hex_shield", 10, 7)]
    [InlineData("tiles_board", 23, 2)]
    [InlineData("tiles_action", 9, 1)]
    [InlineData("rays", 6, 2)]
    public void EveryFrameOfARealSheetSurvivesTheStoredForm(string name, int frames, int rotated)
    {
        PropertyListSpriteSheet sheet = Read(name);
        Assert.Equal(frames, sheet.Frames.Count);
        Assert.Equal(rotated, sheet.Frames.FindAll(frame => frame.Rotated).Count);
        foreach (SpriteFrame frame in sheet.Frames)
        {
            Assert.True(SpriteFrameList.TryParse(SpriteFrameList.Format(frame), out SpriteFrame read));
            Assert.Equal((frame.Name, frame.X, frame.Y, frame.Width, frame.Height),
                (read.Name, read.X, read.Y, read.Width, read.Height));
            Assert.Equal((frame.Offset.X, frame.Offset.Y), (read.Offset.X, read.Offset.Y));
            Assert.Equal((frame.SourceWidth, frame.SourceHeight, frame.Rotated),
                (read.SourceWidth, read.SourceHeight, read.Rotated));
        }
    }

    [Fact]
    public void ASheetsTrimRotationAndFractionalOffsetReadAsTheListGivesThem()
    {
        PropertyListSpriteSheet sheet = Read("rays");
        Assert.Equal((1024, 1024), (sheet.Width, sheet.Height));

        SpriteFrame far = sheet.Frames.Find(frame => frame.Name == "ray_004.png")!;
        Assert.Equal((2, 1006, 1, 1), (far.X, far.Y, far.Width, far.Height));
        Assert.Equal(new Float2(-80.5f, 499.5f), far.Offset);
        Assert.Equal((162, 1000), (far.SourceWidth, far.SourceHeight));
        Assert.False(far.Rotated);
        Assert.Equal("2 1006 1 1 t -80.5 499.5 162 1000 ray_004.png", SpriteFrameList.Format(far));

        SpriteFrame turned = sheet.Frames.Find(frame => frame.Name == "ray_002.png")!;
        Assert.True(turned.Rotated);
        Assert.Equal((192, 698, 192, 826), (turned.Width, turned.Height, turned.SourceWidth,
            turned.SourceHeight));
        Assert.Equal(new Float2(0.0f, -64.0f), turned.Offset);
    }
}
