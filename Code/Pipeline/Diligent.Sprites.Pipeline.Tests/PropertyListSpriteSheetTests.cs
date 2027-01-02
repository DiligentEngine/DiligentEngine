using Diligent.Core;
using Xunit;

namespace Diligent.Sprites.Pipeline.Tests;

/// Reading a sprite sheet's property list.
public class PropertyListSpriteSheetTests
{
    private const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
        + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" "
        + "\"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n<plist version=\"1.0\">";

    /// Format two, as TexturePacker writes it: one plain frame, one trimmed, one
    /// turned.
    public const string FormatTwo = Head + "<dict><key>frames</key><dict>"
        + "<key>hero_idle_001.png</key><dict>"
        + "<key>frame</key><string>{{2,2},{32,48}}</string>"
        + "<key>offset</key><string>{0,0}</string>"
        + "<key>rotated</key><false/>"
        + "<key>sourceColorRect</key><string>{{0,0},{32,48}}</string>"
        + "<key>sourceSize</key><string>{32,48}</string></dict>"
        + "<key>hero_idle_000.png</key><dict>"
        + "<key>frame</key><string>{{36,2},{20,30}}</string>"
        + "<key>offset</key><string>{1,-4}</string>"
        + "<key>rotated</key><false/>"
        + "<key>sourceSize</key><string>{32,48}</string></dict>"
        + "<key>hero_idle_002.png</key><dict>"
        + "<key>frame</key><string>{{58,2},{32,48}}</string>"
        + "<key>offset</key><string>{0,0}</string>"
        + "<key>rotated</key><true/>"
        + "<key>sourceSize</key><string>{32,48}</string></dict>"
        + "</dict><key>metadata</key><dict>"
        + "<key>format</key><integer>2</integer>"
        + "<key>realTextureFileName</key><string>hero.png</string>"
        + "<key>size</key><string>{128,64}</string>"
        + "<key>textureFileName</key><string>hero.png</string>"
        + "</dict></dict></plist>";

    [Fact]
    public void AFormatTwoSheetReadsItsTextureSizeAndFramesByName()
    {
        Assert.True(PropertyListSpriteSheet.IsSpriteSheet(FormatTwo));
        Result<PropertyListSpriteSheet> read = PropertyListSpriteSheet.Read(FormatTwo);
        Assert.True(read.IsOk);
        PropertyListSpriteSheet sheet = read.Value;
        Assert.Equal("hero.png", sheet.TextureFileName);
        Assert.Equal(128, sheet.Width);
        Assert.Equal(64, sheet.Height);
        Assert.Equal(["hero_idle_000.png", "hero_idle_001.png", "hero_idle_002.png"],
            sheet.Frames.ConvertAll(frame => frame.Name));

        SpriteFrame trimmed = sheet.Frames[0];
        Assert.Equal((36, 2, 20, 30), (trimmed.X, trimmed.Y, trimmed.Width, trimmed.Height));
        Assert.Equal(new Float2(1.0f, -4.0f), trimmed.Offset);
        Assert.Equal((32, 48), (trimmed.SourceWidth, trimmed.SourceHeight));
        Assert.False(trimmed.Rotated);
        Assert.True(sheet.Frames[2].Rotated);
    }

    [Fact]
    public void AFormatThreeSheetReadsItsOwnKeys()
    {
        const string text = Head + "<dict><key>frames</key><dict><key>a.png</key><dict>"
            + "<key>textureRect</key><string>{{4,6},{10,12}}</string>"
            + "<key>spriteOffset</key><string>{2,3}</string>"
            + "<key>spriteSourceSize</key><string>{16,20}</string>"
            + "<key>textureRotated</key><true/></dict></dict>"
            + "<key>metadata</key><dict><key>format</key><integer>3</integer>"
            + "<key>textureFileName</key><string>a_sheet.png</string></dict></dict></plist>";
        Result<PropertyListSpriteSheet> read = PropertyListSpriteSheet.Read(text);
        Assert.True(read.IsOk);
        SpriteFrame frame = Assert.Single(read.Value.Frames);
        Assert.Equal((4, 6, 10, 12), (frame.X, frame.Y, frame.Width, frame.Height));
        Assert.Equal(new Float2(2.0f, 3.0f), frame.Offset);
        Assert.Equal((16, 20), (frame.SourceWidth, frame.SourceHeight));
        Assert.True(frame.Rotated);
        Assert.Equal("a_sheet.png", read.Value.TextureFileName);
        Assert.Equal(0, read.Value.Width); // the list did not say
    }

    [Fact]
    public void AParticleSystemsListIsNotASpriteSheet()
    {
        const string particles = Head + "<dict><key>maxParticles</key><integer>50</integer>"
            + "<key>textureFileName</key><string>spark.png</string></dict></plist>";
        Assert.False(PropertyListSpriteSheet.IsSpriteSheet(particles));
        Assert.Equal(ErrorCode.InvalidArgument, PropertyListSpriteSheet.Read(particles).Error);
        Assert.False(PropertyListSpriteSheet.IsSpriteSheet("not xml"));

        const string unknown = Head + "<dict><key>frames</key><dict/><key>metadata</key><dict>"
            + "<key>format</key><integer>7</integer></dict></dict></plist>";
        Assert.Equal(ErrorCode.NotSupported, PropertyListSpriteSheet.Read(unknown).Error);

        const string noRect = Head + "<dict><key>frames</key><dict><key>a</key><dict/></dict>"
            + "<key>metadata</key><dict><key>format</key><integer>2</integer></dict></dict>"
            + "</plist>";
        Assert.Equal(ErrorCode.InvalidArgument, PropertyListSpriteSheet.Read(noRect).Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("two\nlines.png")]
    [InlineData("return\r.png")]
    public void AFrameNameALineCannotHoldIsRefused(string name)
    {
        string text = Head + "<dict><key>frames</key><dict><key>" + name + "</key><dict>"
            + "<key>frame</key><string>{{0,0},{4,4}}</string></dict></dict>"
            + "<key>metadata</key><dict><key>format</key><integer>2</integer></dict></dict>"
            + "</plist>";
        Assert.Equal(ErrorCode.InvalidArgument, PropertyListSpriteSheet.Read(text).Error);
    }
}
